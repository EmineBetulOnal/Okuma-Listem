using Dapper;
using OkumaListem.Reading.Islemler;
using OkumaListem.Shared;

namespace OkumaListem.Reading.Endpoints;

/// <summary>Yönetici: Review Moderasyonu (#13). Tüm review'ları arar, uygunsuz olanları siler.</summary>
public static class ModerasyonEndpoints
{
    public const int SayfaBoyutu = 25;

    public sealed record ModerasyonReview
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
    }

    public sealed record ModerasyonSayfasi(int Toplam, int Sayfa, int SayfaBoyutu, IEnumerable<ModerasyonReview> Reviewlar);

    public static RouteGroupBuilder MapModerasyon(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/yonetim/reviewlar").WithTags("Moderasyon");

        // ?ara= kitap başlığı, kullanıcı adı veya review metninde geçen ifade (büyük/küçük harf duyarsız).
        // ?puan= yalnızca bu puandaki review'lar. En yeni en üstte.
        g.MapGet("", async (string? ara, short? puan, int? sayfa, Db db, CancellationToken ct) =>
        {
            var s = Math.Max(1, sayfa ?? 1);
            var desen = string.IsNullOrWhiteSpace(ara) ? null : $"%{EscapeLike(ara.Trim())}%";
            var param = new { desen, puan, boyut = SayfaBoyutu, atla = (s - 1) * SayfaBoyutu };
            const string Where =
                """
                 WHERE (@desen::text IS NULL OR k.baslik ILIKE @desen OR u.kullanici_adi ILIKE @desen OR r.metin ILIKE @desen)
                   AND (@puan::smallint IS NULL OR r.puan = @puan)
                """;
            const string From =
                """
                  FROM review r
                  JOIN kitap k     USING (kitap_id)
                  JOIN kullanici u ON u.kullanici_id = r.kullanici_id
                """;

            await using var conn = await db.OpenAsync(ct);
            var toplam = await conn.ExecuteScalarAsync<int>("SELECT count(*)::int" + From + Where, param);
            var reviewlar = await conn.QueryAsync<ModerasyonReview>(
                """
                SELECT r.review_id, r.kitap_id, k.baslik, u.kullanici_adi, r.puan, r.metin,
                       r.olusturma_tarihi, r.guncelleme_tarihi,
                       (SELECT count(*)::int FROM review_begeni b WHERE b.review_id = r.review_id) AS begeni_sayisi
                """ + From + Where + """
                 ORDER BY r.olusturma_tarihi DESC, r.review_id DESC
                 LIMIT @boyut OFFSET @atla
                """, param);
            return Results.Ok(new ModerasyonSayfasi(toplam, s, SayfaBoyutu, reviewlar));
        });

        // Review sil: beğeniler + review + ortalama_puan tek transaction'da (bkz. OkumaIslemleri).
        g.MapDelete("/{reviewId:int}", async (int reviewId, HttpContext http, OkumaIslemleri islem, CancellationToken ct) =>
            Results.Ok(await islem.ModerasyonlaSilAsync(reviewId, http.YoneticiId(), ct)));

        return api;
    }

    // LIKE desenindeki % ve _ karakterleri kullanıcı girdisinde joker sayılmasın.
    private static string EscapeLike(string s) =>
        s.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
