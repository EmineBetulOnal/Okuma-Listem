using Npgsql;
using OkumaListem.Reading.Islemler;

namespace OkumaListem.Reading.Tests;

/// <summary>Senaryo 1: Kitabı bitir ve değerlendir (raf → bitirildi, review, ortalama_puan).</summary>
[Collection(VeritabaniKoleksiyonu.Ad)]
public sealed class BitirVeDegerlendirTestleri(VeritabaniFixture db)
{
    [Fact]
    public async Task Basarili_islem_raf_review_ve_ortalamayi_birlikte_gunceller()
    {
        var okur = await db.OkuyucuAsync();
        var baska = await db.OkuyucuAsync();
        var kitap = await db.KitapAsync();
        await db.CalistirAsync(
            "INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum, baslama_tarihi) VALUES (@okur, @kitap, 'okunuyor', '2026-11-01')",
            new { okur, kitap });
        await db.CalistirAsync(
            "INSERT INTO review (kullanici_id, kitap_id, puan) VALUES (@baska, @kitap, 2)", new { baska, kitap });

        var adimlar = new HataEnjektoru();
        var sonuc = await db.Islemler(adimlar)
            .BitirVeDegerlendirAsync(okur, kitap, puan: 5, metin: "Çok iyi", bitisTarihi: new DateOnly(2026, 11, 20));

        Assert.Equal([Adimlar.Raf, Adimlar.Review, Adimlar.Ortalama], adimlar.GecilenAdimlar);
        Assert.Equal(3.50m, sonuc.OrtalamaPuan);
        Assert.Equal("bitirildi|2026-11-01|2026-11-20", await db.TekAsync<string>(
            "SELECT durum || '|' || baslama_tarihi || '|' || bitis_tarihi FROM okuma_durumu WHERE kullanici_id = @okur AND kitap_id = @kitap",
            new { okur, kitap }));
        Assert.Equal("5|Çok iyi", await db.TekAsync<string>(
            "SELECT puan || '|' || metin FROM review WHERE kullanici_id = @okur AND kitap_id = @kitap", new { okur, kitap }));
        Assert.Equal(3.50m, await db.TekAsync<decimal>("SELECT ortalama_puan FROM kitap WHERE kitap_id = @kitap", new { kitap }));
    }

    [Fact]
    public async Task Rafta_olmayan_kitap_bitirildi_olarak_eklenir_bitis_bugun()
    {
        var okur = await db.OkuyucuAsync();
        var kitap = await db.KitapAsync();

        await db.Islemler().BitirVeDegerlendirAsync(okur, kitap, puan: 3, metin: null, bitisTarihi: null);

        Assert.True(await db.TekAsync<bool>(
            "SELECT durum = 'bitirildi' AND bitis_tarihi = current_date FROM okuma_durumu WHERE kullanici_id = @okur AND kitap_id = @kitap",
            new { okur, kitap }));
    }

    [Theory]
    [InlineData(Adimlar.Raf)]
    [InlineData(Adimlar.Review)]
    [InlineData(Adimlar.Ortalama)]
    public async Task Herhangi_bir_adimda_hata_olursa_hicbir_degisiklik_kalmaz(string adim)
    {
        var okur = await db.OkuyucuAsync();
        var baska = await db.OkuyucuAsync();
        var kitap = await db.KitapAsync();
        await db.CalistirAsync(
            "INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum, baslama_tarihi) VALUES (@okur, @kitap, 'okunuyor', '2026-11-01')",
            new { okur, kitap });
        await db.CalistirAsync(
            "INSERT INTO review (kullanici_id, kitap_id, puan) VALUES (@baska, @kitap, 2)", new { baska, kitap });
        var once = await db.AnlikGoruntuAsync();

        var hata = new HataEnjektoru(adim);
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Islemler(hata).BitirVeDegerlendirAsync(okur, kitap, puan: 5, metin: "x", bitisTarihi: null));

        Assert.True(hata.Tetiklendi);
        Assert.Equal(PostgresErrorCodes.DivisionByZero, ex.SqlState);
        Assert.Equal(once, await db.AnlikGoruntuAsync());
    }

    [Fact]
    public async Task Kisit_hatasi_da_rollback_yapar_bitis_baslamadan_once()
    {
        var okur = await db.OkuyucuAsync();
        var kitap = await db.KitapAsync();
        await db.CalistirAsync(
            "INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum, baslama_tarihi) VALUES (@okur, @kitap, 'okunuyor', '2026-11-10')",
            new { okur, kitap });
        var once = await db.AnlikGoruntuAsync();

        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Islemler().BitirVeDegerlendirAsync(okur, kitap, puan: 4, metin: null, bitisTarihi: new DateOnly(2026, 11, 1)));

        Assert.Equal("ck_okuma_durumu_tarih_sira", ex.ConstraintName);
        Assert.Equal(once, await db.AnlikGoruntuAsync());
    }

    [Fact]
    public async Task Olmayan_kitap_404()
    {
        var okur = await db.OkuyucuAsync();
        var ex = await Assert.ThrowsAsync<IslemHatasi>(() =>
            db.Islemler().BitirVeDegerlendirAsync(okur, kitapId: -1, puan: 4, metin: null, bitisTarihi: null));
        Assert.Equal(404, ex.DurumKodu);
    }
}
