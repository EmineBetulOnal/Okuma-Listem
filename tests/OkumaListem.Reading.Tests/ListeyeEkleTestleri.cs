using Npgsql;
using OkumaListem.Reading.Islemler;

namespace OkumaListem.Reading.Tests;

/// <summary>Senaryo 3: Listeye ekle (sıraları kaydır, Liste_Kitap INSERT, rafta yoksa TBR).</summary>
[Collection(VeritabaniKoleksiyonu.Ad)]
public sealed class ListeyeEkleTestleri(VeritabaniFixture db)
{
    private sealed record Kurulum(int Okur, int Liste, int A, int B, int C, int Yeni);

    // Liste: [A, B, C]; Yeni kitap rafta değil.
    private async Task<Kurulum> KurAsync()
    {
        var okur = await db.OkuyucuAsync();
        var a = await db.KitapAsync("A");
        var b = await db.KitapAsync("B");
        var c = await db.KitapAsync("C");
        var yeni = await db.KitapAsync("Yeni");
        var liste = await db.ListeAsync(okur, a, b, c);
        return new Kurulum(okur, liste, a, b, c, yeni);
    }

    private Task<string?> RafDurumuAsync(int okur, int kitap) => db.TekAsync<string?>(
        "SELECT durum FROM okuma_durumu WHERE kullanici_id = @okur AND kitap_id = @kitap", new { okur, kitap });

    [Fact]
    public async Task Araya_ekleme_arkadakileri_kaydirir_ve_rafa_TBR_ekler()
    {
        var k = await KurAsync();

        var adimlar = new HataEnjektoru();
        var sonuc = await db.Islemler(adimlar).ListeyeEkleAsync(k.Okur, k.Liste, k.Yeni, sira: 2);

        Assert.Equal([Adimlar.Kaydir, Adimlar.ListeKitap, Adimlar.Tbr], adimlar.GecilenAdimlar);
        Assert.Equal(new ListeyeEkleSonucu(Sira: 2, RafaEklendi: true), sonuc);
        Assert.Equal([k.A, k.Yeni, k.B, k.C], await db.ListeSirasiAsync(k.Liste));
        Assert.Equal("TBR", await RafDurumuAsync(k.Okur, k.Yeni));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(99)]
    public async Task Sira_verilmezse_veya_cok_buyukse_sona_eklenir(int? sira)
    {
        var k = await KurAsync();

        var sonuc = await db.Islemler().ListeyeEkleAsync(k.Okur, k.Liste, k.Yeni, sira);

        Assert.Equal(4, sonuc.Sira);
        Assert.Equal([k.A, k.B, k.C, k.Yeni], await db.ListeSirasiAsync(k.Liste));
    }

    [Fact]
    public async Task En_basa_ekleme()
    {
        var k = await KurAsync();
        await db.Islemler().ListeyeEkleAsync(k.Okur, k.Liste, k.Yeni, sira: 1);
        Assert.Equal([k.Yeni, k.A, k.B, k.C], await db.ListeSirasiAsync(k.Liste));
    }

    [Fact]
    public async Task Kitap_zaten_raftaysa_durumuna_dokunulmaz()
    {
        var k = await KurAsync();
        await db.CalistirAsync(
            "INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum) VALUES (@okur, @kitap, 'okunuyor')",
            new { okur = k.Okur, kitap = k.Yeni });

        var sonuc = await db.Islemler().ListeyeEkleAsync(k.Okur, k.Liste, k.Yeni, sira: null);

        Assert.False(sonuc.RafaEklendi);
        Assert.Equal("okunuyor", await RafDurumuAsync(k.Okur, k.Yeni));
    }

    [Theory]
    [InlineData(Adimlar.Kaydir)]
    [InlineData(Adimlar.ListeKitap)]
    [InlineData(Adimlar.Tbr)]
    public async Task Herhangi_bir_adimda_hata_olursa_hicbir_degisiklik_kalmaz(string adim)
    {
        var k = await KurAsync();
        var once = await db.AnlikGoruntuAsync();

        var hata = new HataEnjektoru(adim);
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Islemler(hata).ListeyeEkleAsync(k.Okur, k.Liste, k.Yeni, sira: 1));

        Assert.True(hata.Tetiklendi);
        Assert.Equal(PostgresErrorCodes.DivisionByZero, ex.SqlState);
        Assert.Equal(once, await db.AnlikGoruntuAsync());
        Assert.Equal([k.A, k.B, k.C], await db.ListeSirasiAsync(k.Liste));
    }

    [Fact]
    public async Task Olmayan_kitapta_FK_hatasi_kaydirmayi_da_geri_alir()
    {
        var k = await KurAsync();
        var once = await db.AnlikGoruntuAsync();

        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Islemler().ListeyeEkleAsync(k.Okur, k.Liste, kitapId: -1, sira: 1));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ex.SqlState);
        Assert.Equal(once, await db.AnlikGoruntuAsync());
    }

    [Fact]
    public async Task Ayni_kitap_iki_kez_eklenemez()
    {
        var k = await KurAsync();
        var ex = await Assert.ThrowsAsync<IslemHatasi>(() => db.Islemler().ListeyeEkleAsync(k.Okur, k.Liste, k.B, sira: 1));
        Assert.Equal(409, ex.DurumKodu);
        Assert.Equal([k.A, k.B, k.C], await db.ListeSirasiAsync(k.Liste));
    }

    [Fact]
    public async Task Baskasinin_listesine_eklenemez()
    {
        var k = await KurAsync();
        var baska = await db.OkuyucuAsync();
        var ex = await Assert.ThrowsAsync<IslemHatasi>(() => db.Islemler().ListeyeEkleAsync(baska, k.Liste, k.Yeni, sira: null));
        Assert.Equal(404, ex.DurumKodu);
    }

    [Fact]
    public async Task Gecersiz_sira_400()
    {
        var k = await KurAsync();
        var ex = await Assert.ThrowsAsync<IslemHatasi>(() => db.Islemler().ListeyeEkleAsync(k.Okur, k.Liste, k.Yeni, sira: 0));
        Assert.Equal(400, ex.DurumKodu);
    }
}
