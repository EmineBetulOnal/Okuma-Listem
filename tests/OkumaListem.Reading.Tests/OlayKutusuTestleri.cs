using System.Text.Json;
using OkumaListem.Reading.Islemler;
using OkumaListem.Shared.Olaylar;

namespace OkumaListem.Reading.Tests;

/// <summary>#15 Her değişiklik aynı transaction'da olay kutusuna doğru olayı yazar.</summary>
[Collection(VeritabaniKoleksiyonu.Ad)]
public sealed class OlayKutusuTestleri(VeritabaniFixture db)
{
    private static T Oku<T>((string Tur, string Veri) o) => JsonSerializer.Deserialize<T>(o.Veri, OlayJson.Secenekler)!;

    [Fact]
    public async Task Raf_eklenince_degisince_cikarilinca_status_changed_ayni_durumda_olay_yok()
    {
        var okur = await db.OkuyucuAsync();
        var kitap = await db.KitapAsync();
        var islem = db.Islemler();

        await islem.RafaKoyAsync(okur, kitap, "TBR", null, null);
        await islem.RafaKoyAsync(okur, kitap, "TBR", null, null); // değişiklik yok → olay yok
        await islem.RafaKoyAsync(okur, kitap, "okunuyor", null, null);
        await islem.RaftanCikarAsync(okur, kitap);

        var olaylar = await db.OlaylarAsync(okur);
        Assert.All(olaylar, o => Assert.Equal(OlayTurleri.OkumaDurumuDegisti, o.Tur));
        Assert.Equal(
            [
                new OkumaDurumuDegisti(okur, kitap, null, "TBR"),
                new OkumaDurumuDegisti(okur, kitap, "TBR", "okunuyor"),
                new OkumaDurumuDegisti(okur, kitap, "okunuyor", null),
            ],
            olaylar.Select(Oku<OkumaDurumuDegisti>));
    }

    [Fact]
    public async Task Review_yazilinca_created_duzenlenince_eski_ve_yeni_puanla_updated()
    {
        var okur = await db.OkuyucuAsync();
        var kitap = await db.KitapAsync();
        var islem = db.Islemler();

        await islem.ReviewKaydetAsync(okur, kitap, 3, null);
        await islem.ReviewKaydetAsync(okur, kitap, 5, "Fikrim değişti");

        var olaylar = await db.OlaylarAsync(okur);
        Assert.Equal([OlayTurleri.ReviewOlusturuldu, OlayTurleri.ReviewGuncellendi], olaylar.Select(o => o.Tur));
        var olusturuldu = Oku<ReviewOlusturuldu>(olaylar[0]);
        Assert.Equal(new ReviewOlusturuldu(olusturuldu.ReviewId, okur, kitap, 3), olusturuldu);
        Assert.Equal(new ReviewGuncellendi(olusturuldu.ReviewId, okur, kitap, 3, 5), Oku<ReviewGuncellendi>(olaylar[1]));
    }

    [Fact]
    public async Task Bitir_ve_degerlendir_iki_olay_yazar()
    {
        var okur = await db.OkuyucuAsync();
        var kitap = await db.KitapAsync();
        await db.Islemler().RafaKoyAsync(okur, kitap, "okunuyor", null, null);

        await db.Islemler().BitirVeDegerlendirAsync(okur, kitap, 4, null, null);

        var olaylar = await db.OlaylarAsync(okur);
        Assert.Equal(
            [OlayTurleri.OkumaDurumuDegisti, OlayTurleri.ReviewOlusturuldu, OlayTurleri.OkumaDurumuDegisti],
            olaylar.Select(o => o.Tur));
        Assert.Equal(new OkumaDurumuDegisti(okur, kitap, "okunuyor", "bitirildi"), Oku<OkumaDurumuDegisti>(olaylar[2]));
    }

    [Fact]
    public async Task Moderasyon_silmesi_silen_yoneticiyi_yazar()
    {
        var okur = await db.OkuyucuAsync();
        var yonetici = await db.YoneticiAsync();
        var kitap = await db.KitapAsync();
        await db.Islemler().ReviewKaydetAsync(okur, kitap, 2, "Spam");
        var reviewId = await db.TekAsync<int>("SELECT review_id FROM review WHERE kullanici_id = @okur", new { okur });

        await db.Islemler().ModerasyonlaSilAsync(reviewId, yonetici);

        var son = (await db.OlaylarAsync(okur))[^1];
        Assert.Equal(OlayTurleri.ReviewSilindi, son.Tur);
        Assert.Equal(new ReviewSilindi(reviewId, okur, kitap, 2, yonetici), Oku<ReviewSilindi>(son));
    }

    [Fact]
    public async Task Listeye_ekleme_rafa_TBR_eklediyse_olay_yazar_raftaysa_yazmaz()
    {
        var okur = await db.OkuyucuAsync();
        var yeni = await db.KitapAsync();
        var raftaki = await db.KitapAsync();
        var liste = await db.ListeAsync(okur);
        await db.Islemler().RafaKoyAsync(okur, raftaki, "okunuyor", null, null);
        var once = (await db.OlaylarAsync(okur)).Length;

        await db.Islemler().ListeyeEkleAsync(okur, liste, yeni, null);
        await db.Islemler().ListeyeEkleAsync(okur, liste, raftaki, null);

        var olaylar = (await db.OlaylarAsync(okur)).Skip(once).ToArray();
        Assert.Equal([new OkumaDurumuDegisti(okur, yeni, null, "TBR")], olaylar.Select(Oku<OkumaDurumuDegisti>));
    }

    [Fact]
    public async Task Hata_olursa_olay_da_yazilmaz()
    {
        var okur = await db.OkuyucuAsync();
        var kitap = await db.KitapAsync();

        // Son adımda (olaylar yazıldıktan sonra) hata: transaction geri alınır, olaylar da gider.
        await Assert.ThrowsAnyAsync<Exception>(() =>
            db.Islemler(new HataEnjektoru(Adimlar.Ortalama)).BitirVeDegerlendirAsync(okur, kitap, 5, null, null));

        Assert.Empty(await db.OlaylarAsync(okur));
    }
}
