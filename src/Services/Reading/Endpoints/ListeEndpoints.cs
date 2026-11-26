using System.Data.Common;
using Dapper;
using Npgsql;
using OkumaListem.Shared;

namespace OkumaListem.Reading.Endpoints;

/// <summary>Okuma listeleri: oluştur, düzenle, sil; kitap ekle / çıkar / sırala.</summary>
public static class ListeEndpoints
{
    public const int AdUzunlugu = 100;
    public const int AciklamaUzunlugu = 1000;

    public sealed record ListeOzet
    {
        public int ListeId { get; init; }
        public string Ad { get; init; } = "";
        public string? Aciklama { get; init; }
        public bool Gizli { get; init; }
        public DateTime OlusturmaTarihi { get; init; }
        public int KitapSayisi { get; init; }
        public string SahipKullaniciAdi { get; init; } = "";
        public bool Benim { get; init; }
    }

    public sealed record ListeKitabi
    {
        public int KitapId { get; init; }
        public string Baslik { get; init; } = "";
        public int Sira { get; init; }
        public DateTime EklenmeTarihi { get; init; }
        public decimal? OrtalamaPuan { get; init; }
    }

    public sealed record ListeDetay(ListeOzet Liste, IEnumerable<ListeKitabi> Kitaplar);
    public sealed record ListeIstegi(string Ad, string? Aciklama, bool Gizli);
    public sealed record KitapEkleIstegi(int KitapId);
    public sealed record SiraIstegi(int[] KitapIdler);

    private const string OzetSelect =
        """
        SELECT l.liste_id, l.ad, l.aciklama, l.gizli, l.olusturma_tarihi,
               (SELECT count(*)::int FROM liste_kitap lk WHERE lk.liste_id = l.liste_id) AS kitap_sayisi,
               u.kullanici_adi AS sahip_kullanici_adi,
               l.kullanici_id = @me AS benim
          FROM okuma_listesi l
          JOIN kullanici u ON u.kullanici_id = l.kullanici_id
        """;

    public static RouteGroupBuilder MapListeler(this RouteGroupBuilder api)
    {
        var benim = api.MapGroup("/listelerim").WithTags("Okuma listeleri");

        benim.MapGet("", async (HttpContext http, Db db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenAsync(ct);
            return Results.Ok(await conn.QueryAsync<ListeOzet>(
                OzetSelect + " WHERE l.kullanici_id = @me ORDER BY l.olusturma_tarihi DESC",
                new { me = http.OkuyucuId() }));
        });

        benim.MapPost("", async (ListeIstegi istek, HttpContext http, Db db, CancellationToken ct) =>
        {
            if (Dogrula(istek) is { } hata) return hata;

            var me = http.OkuyucuId();
            await using var conn = await db.OpenAsync(ct);
            int id;
            try
            {
                id = await conn.ExecuteScalarAsync<int>(
                    """
                    INSERT INTO okuma_listesi (kullanici_id, ad, aciklama, gizli)
                    VALUES (@me, @ad, @aciklama, @gizli) RETURNING liste_id
                    """, new { me, ad = istek.Ad.Trim(), aciklama = Bosalt(istek.Aciklama), istek.Gizli });
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return AyniAd();
            }

            var liste = await conn.QuerySingleAsync<ListeOzet>(OzetSelect + " WHERE l.liste_id = @id", new { me, id });
            return Results.Created($"/api/reading/listeler/{id}", liste);
        });

        var liste = api.MapGroup("/listeler/{listeId:int}").WithTags("Okuma listeleri");

        // Liste ve kitapları. Gizli liste (veya profili gizli okuyucunun listesi) yalnızca sahibine görünür.
        liste.MapGet("", async (int listeId, HttpContext http, Db db, CancellationToken ct) =>
        {
            var me = http.OkuyucuId();
            await using var conn = await db.OpenAsync(ct);
            var ozet = await conn.QuerySingleOrDefaultAsync<ListeOzet>(
                OzetSelect + """
                  JOIN okuyucu o ON o.kullanici_id = l.kullanici_id
                 WHERE l.liste_id = @listeId
                   AND (l.kullanici_id = @me OR (NOT l.gizli AND NOT o.profil_gizli))
                """, new { me, listeId });
            if (ozet is null) return ListeYok();

            var kitaplar = await conn.QueryAsync<ListeKitabi>(
                """
                SELECT lk.kitap_id, k.baslik, lk.sira, lk.eklenme_tarihi, k.ortalama_puan
                  FROM liste_kitap lk JOIN kitap k USING (kitap_id)
                 WHERE lk.liste_id = @listeId
                 ORDER BY lk.sira
                """, new { listeId });
            return Results.Ok(new ListeDetay(ozet, kitaplar));
        });

        liste.MapPut("", async (int listeId, ListeIstegi istek, HttpContext http, Db db, CancellationToken ct) =>
        {
            if (Dogrula(istek) is { } hata) return hata;

            var me = http.OkuyucuId();
            await using var conn = await db.OpenAsync(ct);
            int guncellenen;
            try
            {
                guncellenen = await conn.ExecuteAsync(
                    """
                    UPDATE okuma_listesi SET ad = @ad, aciklama = @aciklama, gizli = @gizli
                     WHERE liste_id = @listeId AND kullanici_id = @me
                    """, new { me, listeId, ad = istek.Ad.Trim(), aciklama = Bosalt(istek.Aciklama), istek.Gizli });
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return AyniAd();
            }
            if (guncellenen == 0) return ListeYok();

            return Results.Ok(await conn.QuerySingleAsync<ListeOzet>(
                OzetSelect + " WHERE l.liste_id = @listeId", new { me, listeId }));
        });

        liste.MapDelete("", async (int listeId, HttpContext http, Db db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenAsync(ct);
            var silinen = await conn.ExecuteAsync(
                "DELETE FROM okuma_listesi WHERE liste_id = @listeId AND kullanici_id = @me",
                new { me = http.OkuyucuId(), listeId });
            return silinen == 0 ? ListeYok() : Results.NoContent();
        });

        // Kitabı listenin sonuna ekle. Liste satırı kilitlenir ki aynı anda iki ekleme aynı sırayı almasın.
        liste.MapPost("/kitaplar", async (int listeId, KitapEkleIstegi istek, HttpContext http, Db db, CancellationToken ct) =>
        {
            var (conn, tx) = await db.BeginAsync(ct);
            await using (conn) await using (tx)
            {
                if (!await KilitleAsync(conn, tx, listeId, http.OkuyucuId())) return ListeYok();
                try
                {
                    await conn.ExecuteAsync(
                        """
                        INSERT INTO liste_kitap (liste_id, kitap_id, sira)
                        VALUES (@listeId, @kitapId,
                                (SELECT COALESCE(max(sira), 0) + 1 FROM liste_kitap WHERE liste_id = @listeId))
                        """, new { listeId, istek.KitapId }, tx);
                }
                catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
                {
                    return Results.Problem(title: "Kitap zaten bu listede.", statusCode: StatusCodes.Status409Conflict);
                }
                await tx.CommitAsync(ct);
            }
            return Results.NoContent();
        });

        // Kitabı listeden çıkar; arkasındaki kitaplar bir sıra yukarı kayar (boşluk kalmaz).
        liste.MapDelete("/kitaplar/{kitapId:int}", async (int listeId, int kitapId, HttpContext http, Db db, CancellationToken ct) =>
        {
            var (conn, tx) = await db.BeginAsync(ct);
            await using (conn) await using (tx)
            {
                if (!await KilitleAsync(conn, tx, listeId, http.OkuyucuId())) return ListeYok();

                var sira = await conn.ExecuteScalarAsync<int?>(
                    "DELETE FROM liste_kitap WHERE liste_id = @listeId AND kitap_id = @kitapId RETURNING sira",
                    new { listeId, kitapId }, tx);
                if (sira is null)
                    return Results.Problem(title: "Kitap bu listede değil.", statusCode: StatusCodes.Status404NotFound);

                await conn.ExecuteAsync(
                    "UPDATE liste_kitap SET sira = sira - 1 WHERE liste_id = @listeId AND sira > @sira",
                    new { listeId, sira }, tx);
                await tx.CommitAsync(ct);
            }
            return Results.NoContent();
        });

        // Yeniden sırala: listedeki tüm kitap id'leri yeni sırayla gönderilir.
        liste.MapPut("/sira", async (int listeId, SiraIstegi istek, HttpContext http, Db db, CancellationToken ct) =>
        {
            var (conn, tx) = await db.BeginAsync(ct);
            await using (conn) await using (tx)
            {
                if (!await KilitleAsync(conn, tx, listeId, http.OkuyucuId())) return ListeYok();

                var mevcut = (await conn.QueryAsync<int>(
                    "SELECT kitap_id FROM liste_kitap WHERE liste_id = @listeId", new { listeId }, tx)).ToHashSet();
                if (istek.KitapIdler.Length != mevcut.Count || !mevcut.SetEquals(istek.KitapIdler))
                    return Results.Problem(title: "Gönderilen kitaplar listedeki kitaplarla birebir aynı olmalı.",
                                           statusCode: StatusCodes.Status400BadRequest);

                // Tek deyim: DEFERRABLE UNIQUE (liste_id, sira) deyim sonunda denetlenir, ara çakışma hata vermez.
                await conn.ExecuteAsync(
                    """
                    UPDATE liste_kitap lk SET sira = y.sira
                      FROM unnest(@ids::int[]) WITH ORDINALITY AS y(kitap_id, sira)
                     WHERE lk.liste_id = @listeId AND lk.kitap_id = y.kitap_id
                    """, new { listeId, ids = istek.KitapIdler }, tx);
                await tx.CommitAsync(ct);
            }
            return Results.NoContent();
        });

        return api;
    }

    /// <summary>Liste okuyucuya aitse satırını kilitler (FOR UPDATE) ve true döner.</summary>
    private static async Task<bool> KilitleAsync(NpgsqlConnection conn, DbTransaction tx, int listeId, int me) =>
        await conn.ExecuteScalarAsync<int?>(
            "SELECT 1 FROM okuma_listesi WHERE liste_id = @listeId AND kullanici_id = @me FOR UPDATE",
            new { listeId, me }, tx) is not null;

    private static IResult? Dogrula(ListeIstegi istek)
    {
        if (string.IsNullOrWhiteSpace(istek.Ad))
            return Results.Problem(title: "Liste adı boş olamaz.", statusCode: StatusCodes.Status400BadRequest);
        if (istek.Ad.Trim().Length > AdUzunlugu)
            return Results.Problem(title: $"Liste adı en fazla {AdUzunlugu} karakter olabilir.", statusCode: StatusCodes.Status400BadRequest);
        if (istek.Aciklama?.Trim().Length > AciklamaUzunlugu)
            return Results.Problem(title: $"Açıklama en fazla {AciklamaUzunlugu} karakter olabilir.", statusCode: StatusCodes.Status400BadRequest);
        return null;
    }

    private static string? Bosalt(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static IResult AyniAd() =>
        Results.Problem(title: "Bu adda bir listen zaten var.", statusCode: StatusCodes.Status409Conflict);

    private static IResult ListeYok() =>
        Results.Problem(title: "Liste bulunamadı.", statusCode: StatusCodes.Status404NotFound);
}
