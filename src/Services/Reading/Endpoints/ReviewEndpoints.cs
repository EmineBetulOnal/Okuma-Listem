using Dapper;
using OkumaListem.Reading.Islemler;
using OkumaListem.Shared;

namespace OkumaListem.Reading.Endpoints;

/// <summary>
/// Review yaz / düzenle / sil, beğeni ve "bitir ve değerlendir". Kitap.ortalama_puan trigger ile güncellenir (V202).
/// Silme ve bitir-değerlendir transaction senaryolarıdır (#13, bkz. <see cref="OkumaIslemleri"/>).
/// </summary>
public static class ReviewEndpoints
{
    public const int MetinUzunlugu = 5000;

    public sealed record ReviewDto
    {
        public int ReviewId { get; init; }
        public int KitapId { get; init; }
        public string Baslik { get; init; } = "";
        public string KullaniciAdi { get; init; } = "";
        public short Puan { get; init; }
        public string? Metin { get; init; }
        public DateTime OlusturmaTarihi { get; init; }
        public DateTime GuncellemeTarihi { get; init; }
        public int BegeniSayisi { get; init; }
        public bool BenBegendim { get; init; }
        public bool Benim { get; init; }
    }

    public sealed record ReviewIstegi(short Puan, string? Metin);
    public sealed record BegeniDurumu(int BegeniSayisi, bool BenBegendim);

    /// <param name="BitisTarihi">Verilmezse bugün (kitap zaten bitirilmişse mevcut tarih korunur).</param>
    public sealed record BitirIstegi(short Puan, string? Metin, DateOnly? BitisTarihi);
    public sealed record BitirYaniti(KutuphaneEndpoints.RafKaydi Raf, ReviewDto Review);

    internal const string ReviewSelect =
        """
        SELECT r.review_id, r.kitap_id, k.baslik, u.kullanici_adi, r.puan, r.metin,
               r.olusturma_tarihi, r.guncelleme_tarihi,
               (SELECT count(*)::int FROM review_begeni b WHERE b.review_id = r.review_id) AS begeni_sayisi,
               EXISTS (SELECT 1 FROM review_begeni b
                        WHERE b.review_id = r.review_id AND b.kullanici_id = @me)      AS ben_begendim,
               r.kullanici_id = @me                                                    AS benim
          FROM review r
          JOIN kitap k     USING (kitap_id)
          JOIN kullanici u ON u.kullanici_id = r.kullanici_id
        """;

    public static RouteGroupBuilder MapReviewlar(this RouteGroupBuilder api)
    {
        // Review'larım
        api.MapGet("/reviewlarim", async (HttpContext http, Db db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenAsync(ct);
            return Results.Ok(await conn.QueryAsync<ReviewDto>(
                ReviewSelect + " WHERE r.kullanici_id = @me ORDER BY r.guncelleme_tarihi DESC",
                new { me = http.OkuyucuId() }));
        }).WithTags("Review");

        var kitap = api.MapGroup("/kitaplar/{kitapId:int}").WithTags("Review");

        // Bir kitabın review'ları (kitap detay sayfası): en çok beğenilen, sonra en yeni.
        kitap.MapGet("/reviewlar", async (int kitapId, int? sayfa, HttpContext http, Db db, CancellationToken ct) =>
        {
            const int boyut = 20;
            await using var conn = await db.OpenAsync(ct);
            return Results.Ok(await conn.QueryAsync<ReviewDto>(
                ReviewSelect + """
                 WHERE r.kitap_id = @kitapId
                 ORDER BY begeni_sayisi DESC, r.olusturma_tarihi DESC
                 LIMIT @boyut OFFSET @atla
                """,
                new { me = http.OkuyucuId(), kitapId, boyut, atla = Math.Max(0, (sayfa ?? 1) - 1) * boyut }));
        });

        // Kendi review'um (yoksa 404).
        kitap.MapGet("/review", async (int kitapId, HttpContext http, Db db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenAsync(ct);
            var review = await conn.QuerySingleOrDefaultAsync<ReviewDto>(
                ReviewSelect + " WHERE r.kullanici_id = @me AND r.kitap_id = @kitapId",
                new { me = http.OkuyucuId(), kitapId });
            return review is null ? ReviewYok() : Results.Ok(review);
        });

        // Review yaz veya düzenle (okuyucu başına kitap başına bir review).
        kitap.MapPut("/review", async (int kitapId, ReviewIstegi istek, HttpContext http, Db db, CancellationToken ct) =>
        {
            if (Dogrula(istek.Puan, istek.Metin, out var metin) is { } hata) return hata;

            var me = http.OkuyucuId();
            await using var conn = await db.OpenAsync(ct);
            await conn.ExecuteAsync(
                """
                INSERT INTO review (kullanici_id, kitap_id, puan, metin)
                VALUES (@me, @kitapId, @puan, @metin)
                ON CONFLICT (kullanici_id, kitap_id) DO UPDATE SET puan = EXCLUDED.puan, metin = EXCLUDED.metin
                """, new { me, kitapId, puan = istek.Puan, metin });

            return Results.Ok(await conn.QuerySingleAsync<ReviewDto>(
                ReviewSelect + " WHERE r.kullanici_id = @me AND r.kitap_id = @kitapId", new { me, kitapId }));
        });

        // Kendi review'unu sil: beğeniler + review + ortalama_puan tek transaction'da (#13).
        kitap.MapDelete("/review", async (int kitapId, HttpContext http, OkumaIslemleri islem, CancellationToken ct) =>
        {
            await islem.KendiReviewunuSilAsync(http.OkuyucuId(), kitapId, ct);
            return Results.NoContent();
        });

        // Kitabı bitir ve değerlendir: raf → 'bitirildi' + review + ortalama_puan tek transaction'da (#13).
        kitap.MapPost("/bitir", async (int kitapId, BitirIstegi istek, HttpContext http, OkumaIslemleri islem,
                                       Db db, CancellationToken ct) =>
        {
            if (Dogrula(istek.Puan, istek.Metin, out var metin) is { } hata) return hata;

            var me = http.OkuyucuId();
            await islem.BitirVeDegerlendirAsync(me, kitapId, istek.Puan, metin, istek.BitisTarihi, ct);

            await using var conn = await db.OpenAsync(ct);
            var raf = await conn.QuerySingleAsync<KutuphaneEndpoints.RafKaydi>(
                KutuphaneEndpoints.RafSelect + " WHERE od.kullanici_id = @me AND od.kitap_id = @kitapId", new { me, kitapId });
            var review = await conn.QuerySingleAsync<ReviewDto>(
                ReviewSelect + " WHERE r.kullanici_id = @me AND r.kitap_id = @kitapId", new { me, kitapId });
            return Results.Ok(new BitirYaniti(raf, review));
        });

        // Beğen / beğeniyi kaldır. İkisi de idempotent; güncel beğeni sayısını döner.
        var begeni = api.MapGroup("/reviewlar/{reviewId:int}/begeni").WithTags("Review");
        begeni.MapPut("", (int reviewId, HttpContext http, Db db, CancellationToken ct) =>
            BegeniAsync(reviewId, begen: true, http.OkuyucuId(), db, ct));
        begeni.MapDelete("", (int reviewId, HttpContext http, Db db, CancellationToken ct) =>
            BegeniAsync(reviewId, begen: false, http.OkuyucuId(), db, ct));

        return api;
    }

    private static async Task<IResult> BegeniAsync(int reviewId, bool begen, int me, Db db, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        var sahip = await conn.ExecuteScalarAsync<int?>(
            "SELECT kullanici_id FROM review WHERE review_id = @reviewId", new { reviewId });
        if (sahip is null)
            return ReviewYok();
        if (sahip == me)
            return Results.Problem(title: "Kendi review'unu beğenemezsin.", statusCode: StatusCodes.Status400BadRequest);

        await conn.ExecuteAsync(begen
            ? "INSERT INTO review_begeni (kullanici_id, review_id) VALUES (@me, @reviewId) ON CONFLICT DO NOTHING"
            : "DELETE FROM review_begeni WHERE kullanici_id = @me AND review_id = @reviewId",
            new { me, reviewId });

        var sayi = await conn.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM review_begeni WHERE review_id = @reviewId", new { reviewId });
        return Results.Ok(new BegeniDurumu(sayi, begen));
    }

    /// <summary>Puan 1–5, metin en fazla <see cref="MetinUzunlugu"/> karakter. Boş metin NULL olur.</summary>
    internal static IResult? Dogrula(short puan, string? metin, out string? temizMetin)
    {
        temizMetin = string.IsNullOrWhiteSpace(metin) ? null : metin.Trim();
        if (puan is < 1 or > 5)
            return Results.Problem(title: "Puan 1 ile 5 arasında olmalı.", statusCode: StatusCodes.Status400BadRequest);
        if (temizMetin?.Length > MetinUzunlugu)
            return Results.Problem(title: $"Review en fazla {MetinUzunlugu} karakter olabilir.",
                                   statusCode: StatusCodes.Status400BadRequest);
        return null;
    }

    internal static IResult ReviewYok() =>
        Results.Problem(title: "Review bulunamadı.", statusCode: StatusCodes.Status404NotFound);
}
