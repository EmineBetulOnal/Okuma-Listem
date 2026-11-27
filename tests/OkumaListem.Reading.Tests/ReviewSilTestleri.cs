using Npgsql;
using OkumaListem.Reading.Islemler;

namespace OkumaListem.Reading.Tests;

/// <summary>Senaryo 2: Review sil (beğeniler + review + ortalama_puan). Moderasyon silmesi de aynı transaction'ı kullanır.</summary>
[Collection(VeritabaniKoleksiyonu.Ad)]
public sealed class ReviewSilTestleri(VeritabaniFixture db)
{
    private sealed record Kurulum(int Yazar, int Diger, int Kitap, int ReviewId);

    // Kitapta iki review (5 ve 3 → ortalama 4.00); silinecek review'un (5) iki beğenisi var.
    private async Task<Kurulum> KurAsync()
    {
        var yazar = await db.OkuyucuAsync();
        var diger = await db.OkuyucuAsync();
        var begenen = await db.OkuyucuAsync();
        var kitap = await db.KitapAsync();
        var reviewId = await db.TekAsync<int>(
            "INSERT INTO review (kullanici_id, kitap_id, puan, metin) VALUES (@yazar, @kitap, 5, 'Harika') RETURNING review_id",
            new { yazar, kitap });
        await db.CalistirAsync("INSERT INTO review (kullanici_id, kitap_id, puan) VALUES (@diger, @kitap, 3)", new { diger, kitap });
        await db.CalistirAsync(
            "INSERT INTO review_begeni (kullanici_id, review_id) VALUES (@diger, @reviewId), (@begenen, @reviewId)",
            new { diger, begenen, reviewId });
        Assert.Equal(4.00m, await db.TekAsync<decimal>("SELECT ortalama_puan FROM kitap WHERE kitap_id = @kitap", new { kitap }));
        return new Kurulum(yazar, diger, kitap, reviewId);
    }

    [Fact]
    public async Task Basarili_silme_begenileri_review_u_siler_ortalamayi_yeniler()
    {
        var k = await KurAsync();

        var adimlar = new HataEnjektoru();
        var sonuc = await db.Islemler(adimlar).KendiReviewunuSilAsync(k.Yazar, k.Kitap);

        Assert.Equal([Adimlar.Begeniler, Adimlar.Review, Adimlar.Ortalama], adimlar.GecilenAdimlar);
        Assert.Equal(new ReviewSilSonucu(k.Kitap, SilinenBegeni: 2, OrtalamaPuan: 3.00m), sonuc);
        Assert.Equal(0, await db.TekAsync<int>("SELECT count(*)::int FROM review WHERE review_id = @id", new { id = k.ReviewId }));
        Assert.Equal(0, await db.TekAsync<int>("SELECT count(*)::int FROM review_begeni WHERE review_id = @id", new { id = k.ReviewId }));
        Assert.Equal(3.00m, await db.TekAsync<decimal>("SELECT ortalama_puan FROM kitap WHERE kitap_id = @kitap", new { kitap = k.Kitap }));
    }

    [Fact]
    public async Task Son_review_silinince_ortalama_null_olur()
    {
        var okur = await db.OkuyucuAsync();
        var kitap = await db.KitapAsync();
        await db.CalistirAsync("INSERT INTO review (kullanici_id, kitap_id, puan) VALUES (@okur, @kitap, 4)", new { okur, kitap });

        var sonuc = await db.Islemler().KendiReviewunuSilAsync(okur, kitap);

        Assert.Null(sonuc.OrtalamaPuan);
        Assert.True(await db.TekAsync<bool>("SELECT ortalama_puan IS NULL FROM kitap WHERE kitap_id = @kitap", new { kitap }));
    }

    [Theory]
    [InlineData(Adimlar.Begeniler)]
    [InlineData(Adimlar.Review)]
    [InlineData(Adimlar.Ortalama)]
    public async Task Herhangi_bir_adimda_hata_olursa_hicbir_degisiklik_kalmaz(string adim)
    {
        var k = await KurAsync();
        var once = await db.AnlikGoruntuAsync();

        var hata = new HataEnjektoru(adim);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.Islemler(hata).KendiReviewunuSilAsync(k.Yazar, k.Kitap));

        Assert.True(hata.Tetiklendi);
        Assert.Equal(PostgresErrorCodes.DivisionByZero, ex.SqlState);
        Assert.Equal(once, await db.AnlikGoruntuAsync());
    }

    [Theory]
    [InlineData(Adimlar.Begeniler)]
    [InlineData(Adimlar.Review)]
    [InlineData(Adimlar.Ortalama)]
    public async Task Moderasyon_silmesinde_de_hata_olursa_hicbir_degisiklik_kalmaz(string adim)
    {
        var k = await KurAsync();
        var once = await db.AnlikGoruntuAsync();

        await Assert.ThrowsAsync<PostgresException>(() => db.Islemler(new HataEnjektoru(adim)).ModerasyonlaSilAsync(k.ReviewId));

        Assert.Equal(once, await db.AnlikGoruntuAsync());
    }

    [Fact]
    public async Task Moderasyon_baskasinin_review_unu_silebilir()
    {
        var k = await KurAsync();

        var sonuc = await db.Islemler().ModerasyonlaSilAsync(k.ReviewId);

        Assert.Equal(2, sonuc.SilinenBegeni);
        Assert.Equal(3.00m, sonuc.OrtalamaPuan);
    }

    [Fact]
    public async Task Okuyucu_baskasinin_review_unu_silemez()
    {
        var k = await KurAsync();
        var baska = await db.OkuyucuAsync();
        var once = await db.AnlikGoruntuAsync();

        var ex = await Assert.ThrowsAsync<IslemHatasi>(() => db.Islemler().KendiReviewunuSilAsync(baska, k.Kitap));

        Assert.Equal(404, ex.DurumKodu);
        Assert.Equal(once, await db.AnlikGoruntuAsync());
    }
}
