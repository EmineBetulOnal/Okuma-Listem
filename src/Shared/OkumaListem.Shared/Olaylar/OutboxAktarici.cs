using System.Text;
using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client;

namespace OkumaListem.Shared.Olaylar;

/// <summary>
/// Olay kutusundaki (V205) gönderilmemiş olayları RabbitMQ'ya aktarır (#15).
///
/// Döngü: LISTEN olay_kutusu → bildirim gelince (veya en geç <see cref="YoklamaAraligi"/>'nda bir)
/// partiler halinde aktar. Bir parti:
///   BEGIN
///     SELECT … WHERE gonderilme_tarihi IS NULL ORDER BY olusturma_tarihi LIMIT n FOR UPDATE SKIP LOCKED
///     her satır → BasicPublish (publisher confirm: broker diske yazdı demektir)
///     UPDATE … SET gonderilme_tarihi = now()
///   COMMIT
/// SKIP LOCKED: birden çok aktarıcı (ör. reading ve social servisleri, ya da bir servisin iki kopyası)
/// aynı tabloyu güvenle paylaşır; biri bir satırı alınca diğeri onu atlar.
///
/// Yayın ile COMMIT arasında süreç çökerse olay ikinci kez yayınlanabilir (en az bir kez teslim);
/// tüketiciler message-id (olay_id) ile tekrarı tanıyabilir.
/// </summary>
public sealed class OutboxAktarici(NpgsqlDataSource dataSource, RabbitBaglantisi rabbit, ILogger<OutboxAktarici> logger)
    : BackgroundService
{
    public const int Parti = 100;
    public static readonly TimeSpan YoklamaAraligi = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan HataBeklemesi = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan Saklama = TimeSpan.FromDays(7);

    private IChannel? _kanal;
    private DateTime _sonTemizlik = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var dinleyici = await dataSource.OpenConnectionAsync(ct);
                await dinleyici.ExecuteAsync("LISTEN olay_kutusu");

                while (!ct.IsCancellationRequested)
                {
                    while (await AktarAsync(ct) == Parti) { } // birikmiş olay varsa beklemeden devam
                    await TemizleAsync(ct);
                    await dinleyici.WaitAsync(YoklamaAraligi, ct); // bildirim veya zaman aşımı
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Olay aktarımı başarısız; {Sure} sonra yeniden denenecek.", HataBeklemesi);
                await Task.Delay(HataBeklemesi, ct).ContinueWith(_ => { }, CancellationToken.None);
            }
        }
    }

    /// <summary>Bir parti aktarır, aktarılan olay sayısını döner. Yayın hatasında, o ana kadar
    /// gönderilenleri işaretleyip hatayı yeniden fırlatır.</summary>
    public async Task<int> AktarAsync(CancellationToken ct = default)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var satirlar = (await conn.QueryAsync<(Guid OlayId, string Tur, string Veri, DateTime Olusturma)>(
            """
            SELECT olay_id, tur, veri::text, olusturma_tarihi
              FROM olay_kutusu
             WHERE gonderilme_tarihi IS NULL
             ORDER BY olusturma_tarihi
             LIMIT @Parti
               FOR UPDATE SKIP LOCKED
            """, new { Parti }, tx)).ToList();
        if (satirlar.Count == 0)
            return 0;

        var gonderilen = new List<Guid>(satirlar.Count);
        Exception? hata = null;
        try
        {
            var kanal = await KanalAsync(ct);
            foreach (var s in satirlar)
            {
                var ozellikler = new BasicProperties
                {
                    MessageId = s.OlayId.ToString(),
                    Type = s.Tur,
                    ContentType = "application/json",
                    DeliveryMode = DeliveryModes.Persistent,
                    Timestamp = new AmqpTimestamp(new DateTimeOffset(DateTime.SpecifyKind(s.Olusturma, DateTimeKind.Utc)).ToUnixTimeSeconds()),
                };
                // Confirm takibi açık kanalda await, broker onayına (ack) kadar sürer; nack'te hata fırlatır.
                await kanal.BasicPublishAsync(Topoloji.Exchange, s.Tur, mandatory: false, ozellikler,
                                              Encoding.UTF8.GetBytes(s.Veri), ct);
                gonderilen.Add(s.OlayId);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            hata = ex;
        }

        if (gonderilen.Count > 0)
            await conn.ExecuteAsync(
                "UPDATE olay_kutusu SET gonderilme_tarihi = now() WHERE olay_id = ANY(@ids)",
                new { ids = gonderilen.ToArray() }, tx);
        if (hata is not null)
            await conn.ExecuteAsync(
                "UPDATE olay_kutusu SET deneme_sayisi = deneme_sayisi + 1, son_hata = left(@mesaj, 2000) WHERE olay_id = @id",
                new { id = satirlar[gonderilen.Count].OlayId, mesaj = hata.Message }, tx);
        await tx.CommitAsync(ct);

        if (gonderilen.Count > 0)
            logger.LogDebug("{Sayi} olay yayınlandı.", gonderilen.Count);
        if (hata is not null)
            throw new InvalidOperationException($"Olay yayınlanamadı ({gonderilen.Count}/{satirlar.Count} gönderildi).", hata);
        return gonderilen.Count;
    }

    private async Task<IChannel> KanalAsync(CancellationToken ct)
    {
        if (_kanal is { IsOpen: true }) return _kanal;
        if (_kanal is not null) await _kanal.DisposeAsync();

        var baglanti = await rabbit.AlAsync(ct);
        _kanal = await baglanti.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
        await Topoloji.OneriKuyruguKurAsync(_kanal, ct);
        return _kanal;
    }

    private async Task TemizleAsync(CancellationToken ct)
    {
        if (DateTime.UtcNow - _sonTemizlik < TimeSpan.FromHours(1)) return;
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        var silinen = await conn.ExecuteAsync(
            "DELETE FROM olay_kutusu WHERE gonderilme_tarihi < now() - @saklama::interval",
            new { saklama = $"{Saklama.TotalDays} days" });
        _sonTemizlik = DateTime.UtcNow;
        if (silinen > 0) logger.LogInformation("Olay kutusundan {Sayi} eski olay silindi.", silinen);
    }

    public override async Task StopAsync(CancellationToken ct)
    {
        await base.StopAsync(ct);
        if (_kanal is not null) await _kanal.DisposeAsync();
    }
}
