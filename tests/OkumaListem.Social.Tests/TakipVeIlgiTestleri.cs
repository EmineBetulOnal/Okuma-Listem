using System.Text.Json;
using OkumaListem.Shared.Olaylar;

namespace OkumaListem.Social.Tests;

/// <summary>#4 Takip ve ilgi türleri: veri + olay kutusu aynı transaction'da, değişiklik yoksa olay yok.</summary>
[Collection(VeritabaniKoleksiyonu.Ad)]
public sealed class TakipVeIlgiTestleri(VeritabaniFixture db)
{
    private static T Oku<T>((string Tur, string Veri) o) => JsonSerializer.Deserialize<T>(o.Veri, OlayJson.Secenekler)!;

    private Task<int> TakipVarMi(int eden, int edilen) => db.TekAsync<int>(
        "SELECT count(*)::int FROM takip WHERE takip_eden_id = @eden AND takip_edilen_id = @edilen", new { eden, edilen });

    [Fact]
    public async Task Takip_et_tekrar_et_birak_tekrar_birak_yalnizca_degisiklikler_olay_uretir()
    {
        var ben = await db.OkuyucuAsync();
        var o = await db.OkuyucuAsync();
        var islem = db.Islemler();

        Assert.True(await islem.TakipEtAsync(ben, o));
        Assert.False(await islem.TakipEtAsync(ben, o));
        Assert.Equal(1, await TakipVarMi(ben, o));

        Assert.True(await islem.TakibiBirakAsync(ben, o));
        Assert.False(await islem.TakibiBirakAsync(ben, o));
        Assert.Equal(0, await TakipVarMi(ben, o));

        var olaylar = await db.OlaylarAsync(ben);
        Assert.All(olaylar, x => Assert.Equal(OlayTurleri.TakipDegisti, x.Tur));
        Assert.Equal([new TakipDegisti(ben, o, true), new TakipDegisti(ben, o, false)], olaylar.Select(Oku<TakipDegisti>));
    }

    [Fact]
    public async Task Kendini_takip_400_yonetici_ve_olmayan_kullanici_404_olay_yazilmaz()
    {
        var ben = await db.OkuyucuAsync();
        var yonetici = await db.YoneticiAsync();
        var islem = db.Islemler();

        Assert.Equal(400, (await Assert.ThrowsAsync<IslemHatasi>(() => islem.TakipEtAsync(ben, ben))).DurumKodu);
        Assert.Equal(404, (await Assert.ThrowsAsync<IslemHatasi>(() => islem.TakipEtAsync(ben, yonetici))).DurumKodu);
        Assert.Equal(404, (await Assert.ThrowsAsync<IslemHatasi>(() => islem.TakipEtAsync(ben, int.MaxValue))).DurumKodu);

        Assert.Empty(await db.OlaylarAsync(ben));
        Assert.Equal(0, await db.TekAsync<int>("SELECT count(*)::int FROM takip WHERE takip_eden_id = @ben", new { ben }));
    }

    [Fact]
    public async Task Ilgi_ekle_cikar_interest_changed_olmayan_tur_404()
    {
        var ben = await db.OkuyucuAsync();
        var tur = await db.TurAsync();
        var islem = db.Islemler();

        Assert.True(await islem.IlgiEkleAsync(ben, tur));
        Assert.False(await islem.IlgiEkleAsync(ben, tur));
        Assert.Contains(await db.Sorgular().TurlerAsync(ben), t => t.TurId == tur && t.Secili);

        Assert.True(await islem.IlgiCikarAsync(ben, tur));
        Assert.False(await islem.IlgiCikarAsync(ben, tur));
        Assert.DoesNotContain(await db.Sorgular().TurlerAsync(ben), t => t.TurId == tur && t.Secili);

        Assert.Equal(404, (await Assert.ThrowsAsync<IslemHatasi>(() => islem.IlgiEkleAsync(ben, int.MaxValue))).DurumKodu);

        var olaylar = await db.OlaylarAsync(ben);
        Assert.All(olaylar, x => Assert.Equal(OlayTurleri.IlgiDegisti, x.Tur));
        Assert.Equal([new IlgiDegisti(ben, tur, true), new IlgiDegisti(ben, tur, false)], olaylar.Select(Oku<IlgiDegisti>));
    }

    [Fact]
    public async Task Arama_yalnizca_diger_okuyuculari_bulur_takip_bilgisiyle()
    {
        var ek = Guid.NewGuid().ToString("N")[..8];
        var ben = await db.OkuyucuAsync($"Aranan {ek}");
        var a = await db.OkuyucuAsync($"Aranan {ek}");
        var b = await db.OkuyucuAsync($"Aranan {ek}");
        await db.OkuyucuAsync("Başka biri");
        await db.Islemler().TakipEtAsync(ben, a);
        await db.Islemler().TakipEtAsync(b, ben);

        // Joker karakter düz karakter sayılır: "%" her şeyi bulmamalı.
        Assert.Equal(0, (await db.Sorgular().AraAsync(ben, "%")).Toplam);

        var sonuc = await db.Sorgular().AraAsync(ben, ek.ToUpperInvariant());
        Assert.Equal(2, sonuc.Toplam);
        // a'nın 1 takipçisi var → önce o.
        Assert.Equal([a, b], sonuc.Kayitlar.Select(k => k.KullaniciId));
        Assert.True(sonuc.Kayitlar[0].TakipEdiyorum);
        Assert.False(sonuc.Kayitlar[0].BeniTakipEdiyor);
        Assert.True(sonuc.Kayitlar[1].BeniTakipEdiyor);

        Assert.Equal([a], (await db.Sorgular().TakipEdilenlerAsync(ben)).Select(k => k.KullaniciId));
        Assert.Equal([b], (await db.Sorgular().TakipcilerAsync(ben)).Select(k => k.KullaniciId));
    }
}
