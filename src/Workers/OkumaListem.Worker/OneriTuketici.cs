using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Options;
using OkumaListem.Shared.Olaylar;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace OkumaListem.Worker;

/// <summary>
/// oneri.yenile kuyruğunu dinler ve Oneri_MV'yi yeniler (#15).
///
/// Toplu işleme: tam yenileme pahalıdır (5.000 okurda ~24 s, db/analysis/14-oneri.md). Bu yüzden
/// gelen olaylar biriktirilir; son olaydan <see cref="OneriAyarlari.SessizlikSuresi"/> boyunca yeni
/// olay gelmezse (ya da ilk olaydan <see cref="OneriAyarlari.EnUzunBekleme"/> geçtiyse) TEK
/// yenileme yapılır ve partideki tüm mesajlar onaylanır (ack). Mesaj, kapsandığı yenileme
/// başarıyla bitmeden onaylanmaz: worker çökerse onaylanmamış mesajlar kuyruğa geri döner.
///
/// Hata yönetimi:
///   * Bozuk / bilinmeyen mesaj     → doğrudan oneri.yenile.dlq (tekrar denemek düzeltmez).
///   * Öneriyi etkilemeyen olay     → yenilemeden onaylanır (<see cref="OneriEtkisi"/>).
///   * Yenileme hatası              → mesaj oneri.yenile.retry.N kuyruğuna, N. gecikmeyle;
///                                    süre dolunca öneri kuyruğuna döner (x-deneme başlığı artar).
///                                    Deneme hakkı bitince → oneri.yenile.dlq (x-hata başlığıyla).
/// </summary>
public sealed class OneriTuketici(
    RabbitBaglantisi rabbit,
    IOneriYenileyici yenileyici,
    IOptions<OneriAyarlari> secenekler,
    ILogger<OneriTuketici> logger) : BackgroundService
{
    public const string DenemeBasligi = "x-deneme";
    public const string HataBasligi = "x-hata";

    private readonly OneriAyarlari _ayar = secenekler.Value;

    // Elde tutulan bir mesajın onayı (ack) ve retry/DLQ'ya yönlendirilmesi kapanışta yarıda kesilmez:
    // DLQ'ya yazılıp onaylanmadan kalan mesaj kuyruğa döner ve iki kez işlenirdi. Kapanışta yalnızca
    // pahalı yenileme iptal edilir; onaylanmamış mesajlar o zaman kuyruğa geri döner.
    private static readonly CancellationToken Iptalsiz = CancellationToken.None;

    /// <summary>Callback'ten kopyalanmış mesaj (gövde yalnızca callback süresince geçerli).</summary>
    private sealed record Mesaj(ulong Etiket, string Tur, string? MesajId, int Deneme, byte[] Govde);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await DinleAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Öneri tüketicisi durdu; 5 sn sonra yeniden bağlanılacak.");
                await Task.Delay(TimeSpan.FromSeconds(5), ct).ContinueWith(_ => { }, CancellationToken.None);
            }
        }
    }

    private async Task DinleAsync(CancellationToken ct)
    {
        var baglanti = await rabbit.AlAsync(ct);
        await using var kanal = await baglanti.CreateChannelAsync(cancellationToken: ct);
        // Retry / DLQ yayınları ayrı kanaldan, broker onayıyla: onay gelmeden asıl mesaj onaylanmaz.
        await using var yayin = await baglanti.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);

        await Topoloji.OneriKuyruguKurAsync(kanal, ct);
        for (var n = 1; n <= _ayar.GecerliGecikmeler.Length; n++)
            await Topoloji.OneriRetryKuyruguKurAsync(kanal, n, ct);
        await kanal.BasicQosAsync(prefetchSize: 0, prefetchCount: _ayar.OnYukleme, global: false, ct);

        var gelen = Channel.CreateUnbounded<Mesaj>(new UnboundedChannelOptions { SingleReader = true });
        var tuketici = new AsyncEventingBasicConsumer(kanal);
        tuketici.ReceivedAsync += (_, ea) =>
        {
            var p = ea.BasicProperties;
            gelen.Writer.TryWrite(new Mesaj(
                ea.DeliveryTag,
                p.Type ?? ea.RoutingKey, // retry'dan dönen mesajın routing key'i kuyruk adıdır; tür Type'ta
                p.MessageId,
                p.Headers?.TryGetValue(DenemeBasligi, out var d) == true && d is not null ? Convert.ToInt32(d) : 0,
                ea.Body.ToArray()));
            return Task.CompletedTask;
        };
        kanal.ChannelShutdownAsync += (_, _) =>
        {
            gelen.Writer.TryComplete(); // bağlantı koptu: döngüden çık, yeniden kur
            return Task.CompletedTask;
        };

        await kanal.BasicConsumeAsync(Topoloji.OneriKuyrugu, autoAck: false, tuketici, ct);
        logger.LogInformation("{Kuyruk} dinleniyor (sessizlik {Sessizlik}, en uzun {EnUzun}, {Deneme} deneme).",
            Topoloji.OneriKuyrugu, _ayar.SessizlikSuresi, _ayar.EnUzunBekleme, _ayar.GecerliGecikmeler.Length);

        while (await gelen.Reader.WaitToReadAsync(ct))
        {
            var parti = await PartiTopla(gelen.Reader, ct);
            await IsleAsync(parti, kanal, yayin, ct);
        }
    }

    /// <summary>İlk mesajdan sonra sessizlik süresi dolana (veya en uzun bekleme aşılana) kadar toplar.</summary>
    private async Task<List<Mesaj>> PartiTopla(ChannelReader<Mesaj> okuyucu, CancellationToken ct)
    {
        var parti = new List<Mesaj>();
        while (okuyucu.TryRead(out var m)) parti.Add(m);
        var sonSinir = DateTime.UtcNow + _ayar.EnUzunBekleme;

        while (true)
        {
            var bekle = _ayar.SessizlikSuresi < sonSinir - DateTime.UtcNow ? _ayar.SessizlikSuresi : sonSinir - DateTime.UtcNow;
            if (bekle <= TimeSpan.Zero) break;

            using var zaman = CancellationTokenSource.CreateLinkedTokenSource(ct);
            zaman.CancelAfter(bekle);
            try
            {
                if (!await okuyucu.WaitToReadAsync(zaman.Token)) break; // kanal kapandı
                while (okuyucu.TryRead(out var m)) parti.Add(m);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                break; // sessizlik süresi doldu
            }
        }
        return parti;
    }

    private async Task IsleAsync(List<Mesaj> parti, IChannel kanal, IChannel yayin, CancellationToken ct)
    {
        var yenilenecek = new List<Mesaj>();
        foreach (var m in parti)
        {
            IOlay? olay;
            try
            {
                olay = OlayTurleri.Coz(m.Tur, m.Govde);
            }
            catch (JsonException ex)
            {
                await DlqyaGonderAsync(m, $"Mesaj okunamadı: {ex.Message}", kanal, yayin);
                continue;
            }

            if (olay is null)
                await DlqyaGonderAsync(m, $"Bilinmeyen olay türü: {m.Tur}", kanal, yayin);
            else if (!OneriEtkisi.Etkiler(olay))
                await kanal.BasicAckAsync(m.Etiket, multiple: false, Iptalsiz);
            else
                yenilenecek.Add(m);
        }

        if (yenilenecek.Count == 0)
            return;

        try
        {
            var sonuc = await yenileyici.YenileAsync(ct);
            foreach (var m in yenilenecek)
                await kanal.BasicAckAsync(m.Etiket, multiple: false, Iptalsiz);
            logger.LogInformation("Oneri_MV yenilendi: {Sayi} olay, {Sure} ms ({Etkisiz} etkisiz olay atlandı).",
                yenilenecek.Count, sonuc.SureMs, parti.Count - yenilenecek.Count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Oneri_MV yenilenemedi; {Sayi} olay yeniden denenecek.", yenilenecek.Count);
            foreach (var m in yenilenecek)
                await TekrarDeneAsync(m, ex.Message, kanal, yayin);
        }
    }

    private async Task TekrarDeneAsync(Mesaj m, string hata, IChannel kanal, IChannel yayin)
    {
        var deneme = m.Deneme + 1;
        if (deneme > _ayar.GecerliGecikmeler.Length)
        {
            await DlqyaGonderAsync(m, $"{m.Deneme} denemeden sonra başarısız: {hata}", kanal, yayin);
            return;
        }

        var ozellikler = Ozellikler(m, deneme, hata);
        // Süre dolunca mesaj retry kuyruğunun dead-letter ayarıyla öneri kuyruğuna döner.
        ozellikler.Expiration = ((long)_ayar.GecerliGecikmeler[deneme - 1].TotalMilliseconds).ToString();
        await yayin.BasicPublishAsync("", Topoloji.OneriRetryKuyrugu(deneme), mandatory: true, ozellikler, m.Govde, Iptalsiz);
        await kanal.BasicAckAsync(m.Etiket, multiple: false, Iptalsiz);
    }

    private async Task DlqyaGonderAsync(Mesaj m, string neden, IChannel kanal, IChannel yayin)
    {
        logger.LogError("Olay DLQ'ya gönderildi ({Tur}, {MesajId}): {Neden}", m.Tur, m.MesajId, neden);
        await yayin.BasicPublishAsync("", Topoloji.OneriDlq, mandatory: true, Ozellikler(m, m.Deneme, neden), m.Govde, Iptalsiz);
        await kanal.BasicAckAsync(m.Etiket, multiple: false, Iptalsiz);
    }

    private static BasicProperties Ozellikler(Mesaj m, int deneme, string hata) => new()
    {
        MessageId = m.MesajId,
        Type = m.Tur,
        ContentType = "application/json",
        DeliveryMode = DeliveryModes.Persistent,
        Headers = new Dictionary<string, object?>
        {
            [DenemeBasligi] = deneme,
            [HataBasligi] = Encoding.UTF8.GetBytes(hata.Length > 1000 ? hata[..1000] : hata),
        },
    };
}
