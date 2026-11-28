namespace OkumaListem.Social.Tests;

/// <summary>#4 Akış (takip edilenlerin raf değişiklikleri + review'ları) ve profil istatistikleri.</summary>
[Collection(VeritabaniKoleksiyonu.Ad)]
public sealed class AkisVeProfilTestleri(VeritabaniFixture db)
{
    private static readonly DateTime T0 = new(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Akis_takip_edilenlerin_hareketlerini_yeniden_eskiye_verir()
    {
        var ben = await db.OkuyucuAsync();
        var acik = await db.OkuyucuAsync();
        var gizli = await db.OkuyucuAsync(gizli: true);
        var yabanci = await db.OkuyucuAsync();
        foreach (var o in new[] { acik, gizli })
            await db.Islemler().TakipEtAsync(ben, o);

        var k1 = await db.KitapAsync("Bir");
        var k2 = await db.KitapAsync("İki");
        await db.RafAsync(acik, k1, "okunuyor", T0.AddMinutes(1));
        var r = await db.ReviewAsync(acik, k2, 5, T0.AddMinutes(3), "Harika");
        await db.RafAsync(gizli, k1, "bitirildi", T0.AddMinutes(2), new DateOnly(2026, 3, 1)); // gizli: görünmez
        var rGizli = await db.ReviewAsync(gizli, k1, 4, T0.AddMinutes(4));                       // review herkese açık
        await db.RafAsync(yabanci, k1, "TBR", T0.AddMinutes(5));                                  // takip edilmiyor
        await db.ReviewAsync(yabanci, k1, 1, T0.AddMinutes(6));

        var akis = await db.Sorgular().AkisAsync(ben);
        Assert.Equal(
            [("review", gizli, (int?)rGizli), ("review", acik, r), ("durum", acik, null)],
            akis.Select(a => (a.Tur, a.KullaniciId, a.ReviewId)));
        Assert.Equal("okunuyor", akis[2].Durum);
        Assert.Equal("Bir", akis[2].Baslik);
        Assert.Equal(await db.KullaniciAdiAsync(acik), akis[1].KullaniciAdi);
        Assert.Equal((short)5, akis[1].Puan);
        Assert.Equal("Harika", akis[1].Metin);

        // Sayfalama: ilk sayfanın son öğesinden öncekiler.
        var ilk = await db.Sorgular().AkisAsync(ben, limit: 2);
        Assert.Equal(2, ilk.Count);
        var ikinci = await db.Sorgular().AkisAsync(ben, once: ilk[^1].Tarih, limit: 2);
        Assert.Equal([("durum", acik)], ikinci.Select(a => (a.Tur, a.KullaniciId)));

        // Takibi bırakınca akıştan düşer.
        await db.Islemler().TakibiBirakAsync(ben, acik);
        Assert.All(await db.Sorgular().AkisAsync(ben), a => Assert.Equal(gizli, a.KullaniciId));
    }

    [Fact]
    public async Task Profil_istatistikleri_raflar_review_yillik_hedef_ve_turler()
    {
        var okur = await db.OkuyucuAsync();
        var bakan = await db.OkuyucuAsync();
        await db.Islemler().TakipEtAsync(bakan, okur);

        var roman = await db.TurAsync($"Roman {Guid.NewGuid():N}");
        var kitaplar = new List<int>();
        for (var i = 0; i < 4; i++)
            kitaplar.Add(await db.KitapAsync($"K{i}", sayfa: 100 * (i + 1)));
        await db.KitapTuruAsync(kitaplar[0], roman);
        await db.KitapTuruAsync(kitaplar[1], roman);

        await db.RafAsync(okur, kitaplar[0], "bitirildi", T0, new DateOnly(2026, 2, 1));  // 100 sayfa
        await db.RafAsync(okur, kitaplar[1], "bitirildi", T0, new DateOnly(2026, 5, 1));  // 200 sayfa
        await db.RafAsync(okur, kitaplar[2], "bitirildi", T0, new DateOnly(2025, 12, 31)); // başka yıl
        await db.RafAsync(okur, kitaplar[3], "TBR", T0);
        await db.ReviewAsync(okur, kitaplar[0], 4, T0);
        await db.ReviewAsync(okur, kitaplar[1], 5, T0);
        await db.Islemler().HedefKoyAsync(okur, 2026, 12, null);
        await db.Islemler().IlgiEkleAsync(okur, roman);

        var p = await db.Sorgular().ProfilAsync(bakan, okur, 2026);
        Assert.NotNull(p);
        Assert.False(p.Benim);
        Assert.True(p.TakipEdiyorum);
        Assert.Equal(1, p.TakipciSayisi);
        Assert.Equal(0, p.TakipEdilenSayisi);
        Assert.Contains(p.IlgiTurleri, t => t.StartsWith("Roman"));

        var s = p.Istatistikler!;
        Assert.Equal(new Dictionary<string, int> { ["TBR"] = 1, ["okunuyor"] = 0, ["bitirildi"] = 3, ["DNF"] = 0 }, s.Raflar);
        Assert.Equal(2, s.ReviewSayisi);
        Assert.Equal(4.5m, s.OrtalamaPuan);
        Assert.Equal(2, s.YildaBitirilen);
        Assert.Equal(300, s.YildaOkunanSayfa);
        Assert.Equal(new OkumaHedefi(2026, 12, null), s.Hedef);
        Assert.Equal(2, Assert.Single(s.EnCokOkunanTurler).Sayi);

        var gecenYil = (await db.Sorgular().ProfilAsync(bakan, okur, 2025))!.Istatistikler!;
        Assert.Equal(1, gecenYil.YildaBitirilen);
        Assert.Null(gecenYil.Hedef);
    }

    [Fact]
    public async Task Gizli_profilin_istatistikleri_yalnizca_sahibine_gorunur()
    {
        var gizli = await db.OkuyucuAsync(gizli: true);
        var bakan = await db.OkuyucuAsync();

        Assert.Null((await db.Sorgular().ProfilAsync(bakan, gizli))!.Istatistikler);
        Assert.NotNull((await db.Sorgular().ProfilAsync(gizli, gizli))!.Istatistikler);

        // Yönetici ya da olmayan kullanıcı okuyucu profili değildir.
        Assert.Null(await db.Sorgular().ProfilAsync(bakan, await db.YoneticiAsync()));
        Assert.Null(await db.Sorgular().ProfilAsync(bakan, int.MaxValue));
    }

    [Fact]
    public async Task Hedef_kurallari_ve_guncelleme()
    {
        var okur = await db.OkuyucuAsync();
        var islem = db.Islemler();

        Assert.Equal(400, (await Assert.ThrowsAsync<IslemHatasi>(() => islem.HedefKoyAsync(okur, 2026, null, null))).DurumKodu);
        Assert.Equal(400, (await Assert.ThrowsAsync<IslemHatasi>(() => islem.HedefKoyAsync(okur, 2026, 0, null))).DurumKodu);
        Assert.Equal(400, (await Assert.ThrowsAsync<IslemHatasi>(() => islem.HedefKoyAsync(okur, 1999, 5, null))).DurumKodu);

        await islem.HedefKoyAsync(okur, 2026, 10, null);
        await islem.HedefKoyAsync(okur, 2026, null, 3000); // aynı yıl: üzerine yazar
        var hedef = (await db.Sorgular().ProfilAsync(okur, okur, 2026))!.Istatistikler!.Hedef;
        Assert.Equal(new OkumaHedefi(2026, null, 3000), hedef);

        Assert.True(await islem.HedefSilAsync(okur, 2026));
        Assert.False(await islem.HedefSilAsync(okur, 2026));
    }
}
