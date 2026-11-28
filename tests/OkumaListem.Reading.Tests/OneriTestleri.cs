using Dapper;

namespace OkumaListem.Reading.Tests;

/// <summary>#14 Oneri_View ve Oneri_MV (V203, V204).</summary>
[Collection(VeritabaniKoleksiyonu.Ad)]
public sealed class OneriTestleri(VeritabaniFixture db)
{
    private sealed record Satir(int KitapId, int Skor, int OnerenOkurSayisi);

    private async Task<Satir[]> OnerilerAsync(int okur, string kaynak = "oneri_view")
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();
        return (await conn.QueryAsync<(int, int, int)>(
                $"""
                SELECT kitap_id, skor, oneren_okur_sayisi FROM {kaynak}
                 WHERE kullanici_id = @okur ORDER BY skor DESC, oneren_okur_sayisi DESC, kitap_id
                """, new { okur }))
            .Select(x => new Satir(x.Item1, x.Item2, x.Item3)).ToArray();
    }

    private Task MvYenileAsync() => db.CalistirAsync("SELECT fn_oneri_mv_yenile()");

    private sealed record Kurulum(int Okur, int K1, int K2, int K3, int K4, int K5, int K6, int K7, int K8, int K9);

    // Okur: ilgi {1}; K1 (5) ve K2 (4) beğendi, K3'e 2 verdi, K5 rafında (TBR).
    //  v1: ilgi {1,2}; K1, K2 (ortak 2), K4, K5 beğendi; K9'a 3 verdi.
    //  v2: ilgi {1};   K1 (ortak 1), K4, K6 beğendi.
    //  v3: ilgi {3};   K1, K2, K7 beğendi → ortak türü yok, benzer değil.
    //  v4: ilgi {1};   K3 (okurun 2 verdiği), K8 beğendi → ortak beğeni yok, benzer değil.
    // Beklenen: K4 = 2 + 1 = 3 (2 okur), K6 = 1 (1 okur). K5 rafta, K7/K8/K9 dışarıda.
    private async Task<Kurulum> KurAsync()
    {
        var k = new int[10];
        for (var i = 1; i <= 9; i++) k[i] = await db.KitapAsync($"K{i}");

        var okur = await db.OkuyucuAsync();
        await db.IlgiAsync(okur, 1);
        await db.ReviewAsync(okur, k[1], 5);
        await db.ReviewAsync(okur, k[2], 4);
        await db.ReviewAsync(okur, k[3], 2);
        await db.CalistirAsync("INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum) VALUES (@okur, @k, 'TBR')",
                               new { okur, k = k[5] });

        var v1 = await db.OkuyucuAsync();
        await db.IlgiAsync(v1, 1, 2);
        foreach (var (kitap, puan) in new[] { (1, 5), (2, 4), (4, 5), (5, 4), (9, 3) })
            await db.ReviewAsync(v1, k[kitap], (short)puan);

        var v2 = await db.OkuyucuAsync();
        await db.IlgiAsync(v2, 1);
        foreach (var (kitap, puan) in new[] { (1, 4), (4, 4), (6, 5) })
            await db.ReviewAsync(v2, k[kitap], (short)puan);

        var v3 = await db.OkuyucuAsync();
        await db.IlgiAsync(v3, 3);
        foreach (var kitap in new[] { 1, 2, 7 })
            await db.ReviewAsync(v3, k[kitap], 5);

        var v4 = await db.OkuyucuAsync();
        await db.IlgiAsync(v4, 1);
        foreach (var kitap in new[] { 3, 8 })
            await db.ReviewAsync(v4, k[kitap], 5);

        return new Kurulum(okur, k[1], k[2], k[3], k[4], k[5], k[6], k[7], k[8], k[9]);
    }

    [Fact]
    public async Task Skor_benzer_okurlarin_ortak_kitap_sayilarinin_toplamidir()
    {
        var k = await KurAsync();

        Assert.Equal([new Satir(k.K4, 3, 2), new Satir(k.K6, 1, 1)], await OnerilerAsync(k.Okur));
    }

    [Fact]
    public async Task MV_yenilenince_view_ile_ayni_sonucu_verir_oncesinde_eski_kalir()
    {
        var k = await KurAsync();
        Assert.Empty(await OnerilerAsync(k.Okur, "oneri_mv")); // henüz yenilenmedi

        await MvYenileAsync();

        Assert.Equal(await OnerilerAsync(k.Okur), await OnerilerAsync(k.Okur, "oneri_mv"));
        // Bütün veritabanında: MV = view'ın okur başına ilk 100'ü (sıra numarasıyla birlikte).
        Assert.Equal(0, await db.TekAsync<int>(
            """
            WITH v AS (
                SELECT kullanici_id, kitap_id, skor, oneren_okur_sayisi, sira
                  FROM (SELECT *, row_number() OVER (PARTITION BY kullanici_id
                                   ORDER BY skor DESC, oneren_okur_sayisi DESC, kitap_id)::int AS sira
                          FROM oneri_view) x
                 WHERE sira <= 100)
            SELECT count(*)::int FROM (
                (SELECT * FROM v EXCEPT SELECT kullanici_id, kitap_id, skor, oneren_okur_sayisi, sira FROM oneri_mv)
                UNION ALL
                (SELECT kullanici_id, kitap_id, skor, oneren_okur_sayisi, sira FROM oneri_mv EXCEPT SELECT * FROM v)) fark
            """));
    }

    [Fact]
    public async Task MV_okur_basina_en_iyi_100_oneriyi_sakla_sira_skorla_uyumlu()
    {
        // Tek benzer okur 1 ortak kitap + 101 başka kitap beğenmiş → 101 öneri, hepsi skor 1.
        var ortak = await db.KitapAsync("Ortak");
        var okur = await db.OkuyucuAsync();
        var v = await db.OkuyucuAsync();
        await db.IlgiAsync(okur, 1);
        await db.IlgiAsync(v, 1);
        await db.ReviewAsync(okur, ortak, 5);
        await db.ReviewAsync(v, ortak, 5);
        var kitaplar = new List<int>();
        for (var i = 0; i < 101; i++)
        {
            var k = await db.KitapAsync($"Öneri {i}");
            kitaplar.Add(k);
            await db.ReviewAsync(v, k, 4);
        }

        await MvYenileAsync();

        Assert.Equal(101, (await OnerilerAsync(okur)).Length);
        await using var conn = await db.DataSource.OpenConnectionAsync();
        var mv = (await conn.QueryAsync<(int Kitap, int Sira)>(
            "SELECT kitap_id, sira FROM oneri_mv WHERE kullanici_id = @okur ORDER BY sira", new { okur })).ToList();
        // Eşit skorda kitap_id küçük olan önce: en son eklenen kitap (en büyük id) dışarıda kalır.
        Assert.Equal(kitaplar.Take(100), mv.Select(x => x.Kitap));
        Assert.Equal(Enumerable.Range(1, 100), mv.Select(x => x.Sira));
    }

    [Fact]
    public async Task Yenileme_durum_tablosunu_gunceller()
    {
        var once = await db.TekAsync<DateTime>("SELECT yenilenme_tarihi FROM oneri_mv_durum");
        await MvYenileAsync();
        Assert.True(await db.TekAsync<DateTime>("SELECT yenilenme_tarihi FROM oneri_mv_durum") > once);
        Assert.True(await db.TekAsync<int>("SELECT sure_ms FROM oneri_mv_durum") >= 0);
    }

    [Fact]
    public async Task Kitap_rafa_eklenince_oneriden_duser()
    {
        var k = await KurAsync();
        await db.CalistirAsync("INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum) VALUES (@okur, @k, 'okunuyor')",
                               new { okur = k.Okur, k = k.K4 });

        Assert.Equal([new Satir(k.K6, 1, 1)], await OnerilerAsync(k.Okur));
    }

    [Fact]
    public async Task Ilgi_turu_olmayan_okura_oneri_cikmaz()
    {
        var k = await KurAsync();
        await db.CalistirAsync("DELETE FROM kullanici_ilgi WHERE kullanici_id = @okur", new { okur = k.Okur });

        Assert.Empty(await OnerilerAsync(k.Okur));
    }

    [Fact]
    public async Task Yalnizca_en_benzer_50_okur_kullanilir()
    {
        var ortak = await db.KitapAsync("Ortak");
        var yakin = await db.KitapAsync("Yakın");
        var uzak = await db.KitapAsync("Uzak");
        var okur = await db.OkuyucuAsync();
        await db.IlgiAsync(okur, 1);
        await db.ReviewAsync(okur, ortak, 5);

        // 51 okurun hepsi okurla 1 kitap paylaşıyor; eşitlik benzer_id ile bozulur,
        // en son eklenen (en büyük id) 51. sıradadır ve sayılmaz.
        for (var i = 0; i < 51; i++)
        {
            var v = await db.OkuyucuAsync();
            await db.IlgiAsync(v, 1);
            await db.ReviewAsync(v, ortak, 5);
            await db.ReviewAsync(v, i < 50 ? yakin : uzak, 5);
        }

        Assert.Equal([new Satir(yakin, 50, 50)], await OnerilerAsync(okur));
    }
}
