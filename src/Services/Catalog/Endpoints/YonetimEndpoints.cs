using System.Data.Common;
using Dapper;
using Npgsql;
using OkumaListem.Shared;

namespace OkumaListem.Catalog.Endpoints;

/// <summary>
/// Katalog Yönetimi (#9, yönetici): kitap / yazar / tür / yayınevi ekle-güncelle-sil.
/// Silme kuralları V101 (+ V201) FK'lerinden gelir; RESTRICT hataları bağlı kayıt sayılarıyla 409 döner:
///  * Kitap: okuma kaydı (okuma_durumu) veya review'u varken silinemez; liste kayıtları, yazar ve tür bağlantıları kitapla silinir.
///  * Yazar: kitabı varken silinemez (Kitap_Yazar RESTRICT).
///  * Tür: kitabı varken silinemez (Kitap_Tur RESTRICT); okurların ilgi kayıtları türle silinir (CASCADE).
///  * Yayınevi: silinebilir; kitapları katalogda kalır, yayınevi boşalır (SET NULL).
/// kitap.ortalama_puan'a dokunulmaz: review trigger'ı tutar (V202).
/// </summary>
public static class YonetimEndpoints
{
    public sealed record KitapIstegi(
        string? Baslik, string? Isbn, int? YayineviId, int? YayinYili, int? SayfaSayisi, string? Dil,
        string? Aciklama, int[]? YazarIdler, int[]? TurIdler);

    public sealed record YazarIstegi(string? AdSoyad, int? DogumYili, string? Ulke, string? Biyografi);
    public sealed record TurIstegi(string? Ad, string? Aciklama);
    public sealed record YayineviIstegi(string? Ad, string? Sehir, string? WebSitesi);

    public sealed record YazarSatiri(int YazarId, string AdSoyad, int? DogumYili, string? Ulke, string? Biyografi, int KitapSayisi);
    internal sealed record YazarSayfaSatiri(long Toplam, int YazarId, string AdSoyad, int? DogumYili, string? Ulke,
        string? Biyografi, int KitapSayisi);
    public sealed record TurSatiri(int TurId, string Ad, string? Aciklama, int KitapSayisi, int IlgilenenSayisi);
    public sealed record YayineviSatiri(int YayineviId, string Ad, string? Sehir, string? WebSitesi, int KitapSayisi);

    public static RouteGroupBuilder MapKatalogYonetimi(this RouteGroupBuilder api)
    {
        var y = api.MapGroup("/yonetim").WithTags("Katalog Yönetimi");

        y.MapPost("/kitaplar", KitapEkleAsync);
        y.MapPut("/kitaplar/{id:int}", KitapGuncelleAsync);
        y.MapDelete("/kitaplar/{id:int}", KitapSilAsync);

        y.MapGet("/yazarlar", YazarlarAsync);
        y.MapPost("/yazarlar", YazarEkleAsync);
        y.MapPut("/yazarlar/{id:int}", YazarGuncelleAsync);
        y.MapDelete("/yazarlar/{id:int}", YazarSilAsync);

        y.MapGet("/turler", TurlerAsync);
        y.MapPost("/turler", TurEkleAsync);
        y.MapPut("/turler/{id:int}", TurGuncelleAsync);
        y.MapDelete("/turler/{id:int}", TurSilAsync);

        y.MapGet("/yayinevleri", YayinevleriAsync);
        y.MapPost("/yayinevleri", YayineviEkleAsync);
        y.MapPut("/yayinevleri/{id:int}", YayineviGuncelleAsync);
        y.MapDelete("/yayinevleri/{id:int}", YayineviSilAsync);
        return api;
    }

    private static IResult Gecersiz(string mesaj) => Oturum.Hata(StatusCodes.Status400BadRequest, mesaj);
    private static IResult Bulunamadi(string ne) => Oturum.Hata(StatusCodes.Status404NotFound, $"{ne} bulunamadı.");
    private static IResult Cakisma(string mesaj) => Oturum.Hata(StatusCodes.Status409Conflict, mesaj);

    private static bool RestrictHatasi(PostgresException ex) => ex.SqlState == PostgresErrorCodes.ForeignKeyViolation;

    // =====================================================================================
    // Kitap
    // =====================================================================================

    // Formdan gelen değerleri temizler: boşlukları kırpar, ISBN'deki tire/boşlukları atar.
    private static (KitapIstegi? Temiz, string? Hata) Temizle(KitapIstegi i)
    {
        var baslik = Oturum.Bosa(i.Baslik);
        if (baslik is null)
            return (null, "Kitap başlığı zorunlu.");
        // YAZDI ve TÜRÜ ilişkilerinde kitabın tam katılımı: her kitabın en az bir yazarı ve türü olur.
        // Veritabanında trigger yok; kural burada, kitap ve bağlantıları tek transaction'da yazılır.
        if (i.YazarIdler is not { Length: > 0 })
            return (null, "Kitabın en az bir yazarı olmalı.");
        if (i.TurIdler is not { Length: > 0 })
            return (null, "Kitabın en az bir türü olmalı.");
        var isbn = Oturum.Bosa(i.Isbn)?.Replace("-", "").Replace(" ", "").ToUpperInvariant();
        return (i with
        {
            Baslik = baslik,
            Isbn = isbn,
            Dil = Oturum.Bosa(i.Dil) ?? "Türkçe",
            Aciklama = Oturum.Bosa(i.Aciklama),
            // Yazar sırası formdaki sıradır (1 = ilk yazar); tekrarlar atılır.
            YazarIdler = (i.YazarIdler ?? []).Distinct().ToArray(),
            TurIdler = (i.TurIdler ?? []).Distinct().ToArray(),
        }, null);
    }

    private static Task BaglantilariYazAsync(DbConnection conn, DbTransaction tx, int kitapId, KitapIstegi i) =>
        conn.ExecuteAsync(
            """
            DELETE FROM kitap_yazar WHERE kitap_id = @kitapId;
            DELETE FROM kitap_tur   WHERE kitap_id = @kitapId;
            INSERT INTO kitap_yazar (kitap_id, yazar_id, sira)
            SELECT @kitapId, y, s FROM unnest(@yazarlar::int[]) WITH ORDINALITY AS t(y, s);
            INSERT INTO kitap_tur (kitap_id, tur_id)
            SELECT @kitapId, t FROM unnest(@turler::int[]) AS t;
            """, new { kitapId, yazarlar = i.YazarIdler, turler = i.TurIdler }, tx);

    private static object KitapParametreleri(KitapIstegi i, int id = 0) => new
    {
        id, baslik = i.Baslik, isbn = i.Isbn, yayineviId = i.YayineviId, yayinYili = i.YayinYili,
        sayfaSayisi = i.SayfaSayisi, dil = i.Dil, aciklama = i.Aciklama,
    };

    // Kitap + yazar + tür bağlantıları tek transaction'da: biri hata verirse hiçbiri yazılmaz.
    private static async Task<IResult> KitapEkleAsync(KitapIstegi istek, Db db, CancellationToken ct)
    {
        var (i, hata) = Temizle(istek);
        if (i is null) return Gecersiz(hata!);

        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn)
        await using (tx)
        {
            var id = await conn.ExecuteScalarAsync<int>(
                """
                INSERT INTO kitap (baslik, isbn, yayinevi_id, yayin_yili, sayfa_sayisi, dil, aciklama)
                VALUES (@baslik, @isbn, @yayineviId, @yayinYili, @sayfaSayisi, @dil, @aciklama)
                RETURNING kitap_id
                """, KitapParametreleri(i), tx);
            await BaglantilariYazAsync(conn, tx, id, i);
            await tx.CommitAsync(ct);
            return Results.Created($"/api/catalog/kitaplar/{id}", new { kitapId = id });
        }
    }

    private static async Task<IResult> KitapGuncelleAsync(int id, KitapIstegi istek, Db db, CancellationToken ct)
    {
        var (i, hata) = Temizle(istek);
        if (i is null) return Gecersiz(hata!);

        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn)
        await using (tx)
        {
            var guncellenen = await conn.ExecuteAsync(
                """
                UPDATE kitap
                   SET baslik = @baslik, isbn = @isbn, yayinevi_id = @yayineviId, yayin_yili = @yayinYili,
                       sayfa_sayisi = @sayfaSayisi, dil = @dil, aciklama = @aciklama
                 WHERE kitap_id = @id
                """, KitapParametreleri(i, id), tx);
            if (guncellenen == 0) return Bulunamadi("Kitap");

            await BaglantilariYazAsync(conn, tx, id, i);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        }
    }

    private static async Task<IResult> KitapSilAsync(int id, Db db, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        try
        {
            // Listelerden de düştüğü için kaç listeden çıkarıldığı yanıtta bildirilir.
            var sonuc = await conn.QuerySingleOrDefaultAsync<(int Id, int Liste)>(
                """
                WITH listeler AS (SELECT count(*)::int AS n FROM liste_kitap WHERE kitap_id = @id)
                DELETE FROM kitap WHERE kitap_id = @id
                RETURNING kitap_id, (SELECT n FROM listeler)
                """, new { id });
            return sonuc.Id == 0 ? Bulunamadi("Kitap") : Results.Ok(new { silinen = id, cikarilanListe = sonuc.Liste });
        }
        catch (PostgresException ex) when (RestrictHatasi(ex))
        {
            var (raf, review) = await conn.QuerySingleAsync<(int, int)>(
                """
                SELECT (SELECT count(*)::int FROM okuma_durumu WHERE kitap_id = @id),
                       (SELECT count(*)::int FROM review       WHERE kitap_id = @id)
                """, new { id });
            var nedenler = new List<string>();
            if (raf > 0) nedenler.Add($"{raf} okurun rafında");
            if (review > 0) nedenler.Add($"{review} review'u");
            return Cakisma($"Bu kitap silinemez: {string.Join(" ve ", nedenler)} var. " +
                           "Okuma kaydı veya review'u olan kitaplar katalogdan kaldırılamaz.");
        }
    }

    // =====================================================================================
    // Yazar
    // =====================================================================================

    private static async Task<IResult> YazarlarAsync(Db db, CancellationToken ct,
        string? ara = null, int sayfa = 1, int boyut = 20)
    {
        sayfa = Math.Max(sayfa, 1);
        boyut = Math.Clamp(boyut, 1, KatalogEndpoints.EnBuyukSayfa);
        await using var conn = await db.OpenAsync(ct);
        var satirlar = (await conn.QueryAsync<YazarSayfaSatiri>(
            """
            SELECT count(*) OVER () AS toplam, y.yazar_id, y.ad_soyad, y.dogum_yili::int AS dogum_yili, y.ulke, y.biyografi,
                   (SELECT count(*)::int FROM kitap_yazar ky WHERE ky.yazar_id = y.yazar_id) AS kitap_sayisi
              FROM yazar y
             WHERE @desen::text IS NULL OR y.ad_soyad ILIKE @desen
             ORDER BY y.ad_soyad, y.yazar_id
             LIMIT @boyut OFFSET @atla
            """, new { desen = Oturum.Desen(ara), boyut, atla = (sayfa - 1) * boyut })).ToList();

        return Results.Ok(new KatalogEndpoints.Sayfa<YazarSatiri>(
            (int)(satirlar.FirstOrDefault()?.Toplam ?? 0), sayfa, boyut,
            satirlar.Select(s => new YazarSatiri(s.YazarId, s.AdSoyad, s.DogumYili, s.Ulke, s.Biyografi, s.KitapSayisi)).ToList()));
    }

    private static object YazarParametreleri(YazarIstegi i, int id = 0) => new
    {
        id, adSoyad = Oturum.Bosa(i.AdSoyad), dogumYili = i.DogumYili, ulke = Oturum.Bosa(i.Ulke),
        biyografi = Oturum.Bosa(i.Biyografi),
    };

    private static async Task<IResult> YazarEkleAsync(YazarIstegi istek, Db db, CancellationToken ct)
    {
        if (Oturum.Bosa(istek.AdSoyad) is null) return Gecersiz("Yazar adı zorunlu.");
        await using var conn = await db.OpenAsync(ct);
        var id = await conn.ExecuteScalarAsync<int>(
            """
            INSERT INTO yazar (ad_soyad, dogum_yili, ulke, biyografi)
            VALUES (@adSoyad, @dogumYili, @ulke, @biyografi) RETURNING yazar_id
            """, YazarParametreleri(istek));
        return Results.Created($"/api/catalog/yonetim/yazarlar/{id}", new { yazarId = id });
    }

    private static async Task<IResult> YazarGuncelleAsync(int id, YazarIstegi istek, Db db, CancellationToken ct)
    {
        if (Oturum.Bosa(istek.AdSoyad) is null) return Gecersiz("Yazar adı zorunlu.");
        await using var conn = await db.OpenAsync(ct);
        var n = await conn.ExecuteAsync(
            """
            UPDATE yazar SET ad_soyad = @adSoyad, dogum_yili = @dogumYili, ulke = @ulke, biyografi = @biyografi
             WHERE yazar_id = @id
            """, YazarParametreleri(istek, id));
        return n == 0 ? Bulunamadi("Yazar") : Results.NoContent();
    }

    private static async Task<IResult> YazarSilAsync(int id, Db db, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        try
        {
            var n = await conn.ExecuteAsync("DELETE FROM yazar WHERE yazar_id = @id", new { id });
            return n == 0 ? Bulunamadi("Yazar") : Results.NoContent();
        }
        catch (PostgresException ex) when (RestrictHatasi(ex))
        {
            var kitap = await conn.ExecuteScalarAsync<int>(
                "SELECT count(*)::int FROM kitap_yazar WHERE yazar_id = @id", new { id });
            return Cakisma($"Bu yazar silinemez: katalogda {kitap} kitabı var. " +
                           "Önce bu kitapları silin ya da kitaplardan yazarı çıkarın.");
        }
    }

    // =====================================================================================
    // Tür
    // =====================================================================================

    private static async Task<IResult> TurlerAsync(Db db, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        return Results.Ok(await conn.QueryAsync<TurSatiri>(
            """
            SELECT t.tur_id, t.ad, t.aciklama,
                   (SELECT count(*)::int FROM kitap_tur kt WHERE kt.tur_id = t.tur_id)          AS kitap_sayisi,
                   (SELECT count(*)::int FROM kullanici_ilgi ki WHERE ki.tur_id = t.tur_id)     AS ilgilenen_sayisi
              FROM tur t ORDER BY t.ad
            """));
    }

    private static async Task<IResult> TurEkleAsync(TurIstegi istek, Db db, CancellationToken ct)
    {
        if (Oturum.Bosa(istek.Ad) is not { } ad) return Gecersiz("Tür adı zorunlu.");
        await using var conn = await db.OpenAsync(ct);
        var id = await conn.ExecuteScalarAsync<int>(
            "INSERT INTO tur (ad, aciklama) VALUES (@ad, @aciklama) RETURNING tur_id",
            new { ad, aciklama = Oturum.Bosa(istek.Aciklama) });
        return Results.Created($"/api/catalog/yonetim/turler/{id}", new { turId = id });
    }

    private static async Task<IResult> TurGuncelleAsync(int id, TurIstegi istek, Db db, CancellationToken ct)
    {
        if (Oturum.Bosa(istek.Ad) is not { } ad) return Gecersiz("Tür adı zorunlu.");
        await using var conn = await db.OpenAsync(ct);
        var n = await conn.ExecuteAsync("UPDATE tur SET ad = @ad, aciklama = @aciklama WHERE tur_id = @id",
            new { id, ad, aciklama = Oturum.Bosa(istek.Aciklama) });
        return n == 0 ? Bulunamadi("Tür") : Results.NoContent();
    }

    private static async Task<IResult> TurSilAsync(int id, Db db, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        try
        {
            // İlgi kayıtları CASCADE ile silinir; kaç okurun ilgisinden çıktığı yanıtta bildirilir.
            var sonuc = await conn.QuerySingleOrDefaultAsync<(int Id, int Ilgi)>(
                """
                WITH ilgi AS (SELECT count(*)::int AS n FROM kullanici_ilgi WHERE tur_id = @id)
                DELETE FROM tur WHERE tur_id = @id RETURNING tur_id, (SELECT n FROM ilgi)
                """, new { id });
            return sonuc.Id == 0 ? Bulunamadi("Tür") : Results.Ok(new { silinen = id, silinenIlgi = sonuc.Ilgi });
        }
        catch (PostgresException ex) when (RestrictHatasi(ex))
        {
            var kitap = await conn.ExecuteScalarAsync<int>(
                "SELECT count(*)::int FROM kitap_tur WHERE tur_id = @id", new { id });
            return Cakisma($"Bu tür silinemez: {kitap} kitap bu türde. Önce kitapların türünü değiştirin.");
        }
    }

    // =====================================================================================
    // Yayınevi
    // =====================================================================================

    private static async Task<IResult> YayinevleriAsync(Db db, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        return Results.Ok(await conn.QueryAsync<YayineviSatiri>(
            """
            SELECT ye.yayinevi_id, ye.ad, ye.sehir, ye.web_sitesi,
                   (SELECT count(*)::int FROM kitap k WHERE k.yayinevi_id = ye.yayinevi_id) AS kitap_sayisi
              FROM yayinevi ye ORDER BY ye.ad
            """));
    }

    private static object YayineviParametreleri(YayineviIstegi i, int id = 0) => new
    {
        id, ad = Oturum.Bosa(i.Ad), sehir = Oturum.Bosa(i.Sehir), webSitesi = Oturum.Bosa(i.WebSitesi),
    };

    private static async Task<IResult> YayineviEkleAsync(YayineviIstegi istek, Db db, CancellationToken ct)
    {
        if (Oturum.Bosa(istek.Ad) is null) return Gecersiz("Yayınevi adı zorunlu.");
        await using var conn = await db.OpenAsync(ct);
        var id = await conn.ExecuteScalarAsync<int>(
            "INSERT INTO yayinevi (ad, sehir, web_sitesi) VALUES (@ad, @sehir, @webSitesi) RETURNING yayinevi_id",
            YayineviParametreleri(istek));
        return Results.Created($"/api/catalog/yonetim/yayinevleri/{id}", new { yayineviId = id });
    }

    private static async Task<IResult> YayineviGuncelleAsync(int id, YayineviIstegi istek, Db db, CancellationToken ct)
    {
        if (Oturum.Bosa(istek.Ad) is null) return Gecersiz("Yayınevi adı zorunlu.");
        await using var conn = await db.OpenAsync(ct);
        var n = await conn.ExecuteAsync(
            "UPDATE yayinevi SET ad = @ad, sehir = @sehir, web_sitesi = @webSitesi WHERE yayinevi_id = @id",
            YayineviParametreleri(istek, id));
        return n == 0 ? Bulunamadi("Yayınevi") : Results.NoContent();
    }

    // SET NULL: yayınevinin kitapları katalogda kalır. Kaç kitabın etkilendiği yanıtta bildirilir.
    private static async Task<IResult> YayineviSilAsync(int id, Db db, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        var sonuc = await conn.QuerySingleOrDefaultAsync<(int Id, int Kitap)>(
            """
            WITH kitaplar AS (SELECT count(*)::int AS n FROM kitap WHERE yayinevi_id = @id)
            DELETE FROM yayinevi WHERE yayinevi_id = @id RETURNING yayinevi_id, (SELECT n FROM kitaplar)
            """, new { id });
        return sonuc.Id == 0 ? Bulunamadi("Yayınevi") : Results.Ok(new { silinen = id, yayinevisizKalanKitap = sonuc.Kitap });
    }
}
