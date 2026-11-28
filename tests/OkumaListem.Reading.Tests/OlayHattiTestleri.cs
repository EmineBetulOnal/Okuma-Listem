using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OkumaListem.Shared.Olaylar;
using OkumaListem.Worker;
using RabbitMQ.Client;

namespace OkumaListem.Reading.Tests;

/// <summary>
/// #15 Olay hattı: olay kutusu → OutboxAktarici → RabbitMQ → OneriTuketici → Oneri_MV.
/// Gerçek PostgreSQL ve gerçek RabbitMQ'ya karşı çalışır; süreler testler için kısaltılmıştır.
/// </summary>
[Collection(VeritabaniKoleksiyonu.Ad)]
public sealed class OlayHattiTestleri(VeritabaniFixture db, RabbitFixture rabbit) : IAsyncLifetime
{
    private static readonly OneriAyarlari HizliAyar = new()
    {
        SessizlikSuresi = TimeSpan.FromMilliseconds(300),
        EnUzunBekleme = TimeSpan.FromSeconds(3),
        Gecikmeler = [TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(300)],
    };

    private IChannel _kanal = null!;

    // Her testten önce kuyruklar boşaltılır.
    public async ValueTask InitializeAsync()
    {
        _kanal = await rabbit.KanalAsync();
        await Topoloji.OneriKuyruguKurAsync(_kanal);
        for (var n = 1; n <= HizliAyar.Gecikmeler.Length; n++)
            await Topoloji.OneriRetryKuyruguKurAsync(_kanal, n);
        foreach (var k in Kuyruklar)
            await _kanal.QueuePurgeAsync(k);
    }

    public async ValueTask DisposeAsync() => await _kanal.DisposeAsync();

    private static IEnumerable<string> Kuyruklar =>
        Enumerable.Range(1, HizliAyar.Gecikmeler.Length).Select(Topoloji.OneriRetryKuyrugu)
            .Append(Topoloji.OneriKuyrugu).Append(Topoloji.OneriDlq);

    // -------------------------------------------------------------------------

    [Fact]
    public async Task Uctan_uca_review_yazilinca_oneri_MV_ye_yansir()
    {
        var ortak = await db.KitapAsync("Ortak");
        var oneri = await db.KitapAsync("Önerilecek");
        var okur = await db.OkuyucuAsync();
        var benzer = await db.OkuyucuAsync();
        await db.IlgiAsync(okur, 1);
        await db.IlgiAsync(benzer, 1);
        var islem = db.Islemler();
        await islem.ReviewKaydetAsync(okur, ortak, 5, null);
        await islem.ReviewKaydetAsync(benzer, ortak, 5, null);
        await islem.ReviewKaydetAsync(benzer, oneri, 4, null);

        var yenileyici = new SayanYenileyici(new OneriMvYenileyici(db.DataSource));
        await using (await CalistirAsync(yenileyici))
        {
            var aktarici = new OutboxAktarici(db.DataSource, rabbit.Baglanti, NullLogger<OutboxAktarici>.Instance);
            while (await aktarici.AktarAsync() > 0) { }

            await BekleAsync(async () => await db.TekAsync<bool>(
                "SELECT EXISTS (SELECT 1 FROM oneri_mv WHERE kullanici_id = @okur AND kitap_id = @oneri)",
                new { okur, oneri }), "öneri MV'ye yansısın");
        }

        Assert.Equal(0, await db.TekAsync<int>(
            "SELECT count(*)::int FROM olay_kutusu WHERE (veri->>'kullaniciId')::int IN (@okur, @benzer) AND gonderilme_tarihi IS NULL",
            new { okur, benzer }));
    }

    [Fact]
    public async Task Art_arda_gelen_olaylar_tek_yenilemede_toplanir()
    {
        var yenileyici = new SayanYenileyici();
        await using (await CalistirAsync(yenileyici))
        {
            for (var i = 0; i < 30; i++)
                await YayinlaAsync(new ReviewOlusturuldu(i, 1, 1, 5));

            await BekleAsync(() => Task.FromResult(yenileyici.Cagri >= 1), "yenileme");
            await Task.Delay(1000);
        }

        Assert.Equal(1, yenileyici.Cagri);
        Assert.Equal(0u, await SayAsync(Topoloji.OneriKuyrugu)); // hepsi onaylandı
    }

    [Fact]
    public async Task Oneriyi_etkilemeyen_olaylar_yenilemeden_onaylanir()
    {
        var yenileyici = new SayanYenileyici();
        await using (await CalistirAsync(yenileyici))
        {
            await YayinlaAsync(new OkumaDurumuDegisti(1, 1, "TBR", "okunuyor")); // raf içinde değişiklik
            await YayinlaAsync(new ReviewGuncellendi(1, 1, 1, 4, 5));            // eşik (4) aşılmadı
            await Task.Delay(1500);
        }

        Assert.Equal(0, yenileyici.Cagri);
        Assert.Equal(0u, await SayAsync(Topoloji.OneriKuyrugu));
        Assert.Equal(0u, await SayAsync(Topoloji.OneriDlq));
    }

    [Fact]
    public async Task Gecici_hatada_yeniden_dener_ve_basarir()
    {
        var yenileyici = new SayanYenileyici(hataSayisi: 1);
        await using (await CalistirAsync(yenileyici))
        {
            await YayinlaAsync(new IlgiDegisti(1, 3, true));
            await BekleAsync(() => Task.FromResult(yenileyici.Cagri >= 2), "ikinci deneme");
            await Task.Delay(300);
        }

        Assert.Equal(2, yenileyici.Cagri);
        foreach (var k in Kuyruklar)
            Assert.Equal(0u, await SayAsync(k));
    }

    [Fact]
    public async Task Deneme_hakki_bitince_mesaj_DLQ_ya_duser()
    {
        var yenileyici = new SayanYenileyici(hataSayisi: int.MaxValue);
        await using (await CalistirAsync(yenileyici))
        {
            await YayinlaAsync(new ReviewSilindi(7, 1, 1, 5, null));
            await BekleAsync(async () => await SayAsync(Topoloji.OneriDlq) == 1, "DLQ");
        }

        Assert.Equal(1 + HizliAyar.Gecikmeler.Length, yenileyici.Cagri); // ilk deneme + 2 tekrar
        var m = await _kanal.BasicGetAsync(Topoloji.OneriDlq, autoAck: true);
        Assert.NotNull(m);
        Assert.Equal(OlayTurleri.ReviewSilindi, m.BasicProperties.Type);
        Assert.Equal(2, Convert.ToInt32(m.BasicProperties.Headers![OneriTuketici.DenemeBasligi]));
        Assert.Contains("enjekte", Encoding.UTF8.GetString((byte[])m.BasicProperties.Headers[OneriTuketici.HataBasligi]!));
        Assert.Equal(7, JsonSerializer.Deserialize<ReviewSilindi>(m.Body.Span, OlayJson.Secenekler)!.ReviewId);
    }

    [Theory]
    [InlineData(OlayTurleri.ReviewOlusturuldu, "{bozuk json")]
    [InlineData("reading.review.liked", "{}")] // kuyruğa bağlı ama bilinmeyen tür
    public async Task Bozuk_veya_bilinmeyen_mesaj_dogrudan_DLQ_ya_gider(string tur, string govde)
    {
        var yenileyici = new SayanYenileyici();
        await using (await CalistirAsync(yenileyici))
        {
            await HamYayinlaAsync(tur, Encoding.UTF8.GetBytes(govde));
            await BekleAsync(async () => await SayAsync(Topoloji.OneriDlq) == 1, "DLQ");
        }

        Assert.Equal(0, yenileyici.Cagri);
        Assert.Equal(0u, await SayAsync(Topoloji.OneriKuyrugu));
    }

    [Fact]
    public async Task Aktarici_olay_id_yi_message_id_olarak_yayinlar_ve_isaretler()
    {
        // Exchange'e gelen her şeyi gören geçici kuyruk.
        var izleme = (await _kanal.QueueDeclareAsync(exclusive: true)).QueueName;
        await _kanal.QueueBindAsync(izleme, Topoloji.Exchange, "#");

        var okur = await db.OkuyucuAsync();
        var kitap = await db.KitapAsync();
        await db.Islemler().RafaKoyAsync(okur, kitap, "TBR", null, null);
        var olayId = await db.TekAsync<Guid>(
            "SELECT olay_id FROM olay_kutusu WHERE (veri->>'kullaniciId')::int = @okur", new { okur });

        var aktarici = new OutboxAktarici(db.DataSource, rabbit.Baglanti, NullLogger<OutboxAktarici>.Instance);
        while (await aktarici.AktarAsync() > 0) { }

        BasicGetResult? bulunan = null;
        while (await _kanal.BasicGetAsync(izleme, autoAck: true) is { } m)
            if (m.BasicProperties.MessageId == olayId.ToString()) bulunan = m;

        Assert.NotNull(bulunan);
        Assert.Equal(OlayTurleri.OkumaDurumuDegisti, bulunan.RoutingKey);
        Assert.Equal(OlayTurleri.OkumaDurumuDegisti, bulunan.BasicProperties.Type);
        Assert.Equal(new OkumaDurumuDegisti(okur, kitap, null, "TBR"),
                     JsonSerializer.Deserialize<OkumaDurumuDegisti>(bulunan.Body.Span, OlayJson.Secenekler));
        Assert.True(await db.TekAsync<bool>(
            "SELECT gonderilme_tarihi IS NOT NULL FROM olay_kutusu WHERE olay_id = @olayId", new { olayId }));
    }

    // -------------------------------------------------------------------------

    private async Task<IAsyncDisposable> CalistirAsync(IOneriYenileyici yenileyici)
    {
        var tuketici = new OneriTuketici(rabbit.Baglanti, yenileyici, Options.Create(HizliAyar),
                                         NullLogger<OneriTuketici>.Instance);
        await tuketici.StartAsync(CancellationToken.None);
        await Task.Delay(300); // tüketici kuyruğa abone olsun
        return new Durdurucu(tuketici);
    }

    private sealed class Durdurucu(OneriTuketici t) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await t.StopAsync(CancellationToken.None); // onaylanmamış mesajlar kuyruğa döner
            t.Dispose();
            await Task.Delay(200);
        }
    }

    private Task YayinlaAsync(IOlay olay) =>
        HamYayinlaAsync(olay.Tur, JsonSerializer.SerializeToUtf8Bytes(olay, olay.GetType(), OlayJson.Secenekler));

    private async Task HamYayinlaAsync(string tur, byte[] govde) =>
        await _kanal.BasicPublishAsync(Topoloji.Exchange, tur, mandatory: false,
            new BasicProperties { Type = tur, MessageId = Guid.NewGuid().ToString(), DeliveryMode = DeliveryModes.Persistent },
            govde);

    private async Task<uint> SayAsync(string kuyruk) => (await _kanal.QueueDeclarePassiveAsync(kuyruk)).MessageCount;

    private static async Task BekleAsync(Func<Task<bool>> kosul, string ne)
    {
        var son = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (!await kosul())
        {
            if (DateTime.UtcNow > son) throw new TimeoutException($"Beklenen olmadı: {ne}");
            await Task.Delay(100);
        }
    }
}

/// <summary>Çağrıları sayar; ilk <c>hataSayisi</c> çağrıda hata fırlatır. Gerçek yenileyici verilmezse DB'ye gitmez.</summary>
public sealed class SayanYenileyici(IOneriYenileyici? gercek = null, int hataSayisi = 0) : IOneriYenileyici
{
    private int _cagri;
    public int Cagri => Volatile.Read(ref _cagri);

    public async Task<YenilemeSonucu> YenileAsync(CancellationToken ct)
    {
        if (Interlocked.Increment(ref _cagri) <= hataSayisi)
            throw new InvalidOperationException("enjekte hata: veritabanına ulaşılamadı");
        return gercek is null ? new YenilemeSonucu(DateTime.UtcNow, 0) : await gercek.YenileAsync(ct);
    }
}
