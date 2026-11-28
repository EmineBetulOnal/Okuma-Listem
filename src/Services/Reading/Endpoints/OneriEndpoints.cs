using Dapper;
using OkumaListem.Shared;

namespace OkumaListem.Reading.Endpoints;

/// <summary>
/// Önerilerim (#14): benzer okurlara dayalı kitap önerileri.
/// Skor tanımı ve view: db/migrations/V203__oneri_view.sql, materialized view: V204.
/// </summary>
public static class OneriEndpoints
{
    public const int VarsayilanLimit = 20;
    public const int EnFazlaLimit = 100;

    public sealed record Oneri
    {
        public int KitapId { get; init; }
        public string Baslik { get; init; } = "";
        public int Skor { get; init; }
        public int OnerenOkurSayisi { get; init; }
        public decimal? OrtalamaPuan { get; init; }
    }

    /// <param name="Kaynak">"mv" (materialized view) veya "canli" (oneri_view, her istekte hesaplanır).</param>
    /// <param name="YenilenmeTarihi">MV'nin son yenilenme zamanı; canlı kaynakta null.</param>
    /// <param name="IlgiTuruVar">false ise okur hiç ilgi türü seçmemiş; benzer okur bulunamaz.</param>
    public sealed record OneriYaniti(string Kaynak, DateTime? YenilenmeTarihi, bool IlgiTuruVar, IEnumerable<Oneri> Oneriler);

    public sealed record YenilemeSonucu(DateTime YenilenmeTarihi, int SureMs, long SatirSayisi);

    /// <summary>Okuyucu: GET /onerilerim</summary>
    public static RouteGroupBuilder MapOneriler(this RouteGroupBuilder api)
    {
        // ?limit= en fazla 100. ?canli=true view'dan anlık hesaplar (karşılaştırma / yeni okuma sonrası).
        api.MapGet("/onerilerim", async (int? limit, bool? canli, HttpContext http, Db db, CancellationToken ct) =>
        {
            var me = http.OkuyucuId();
            var n = Math.Clamp(limit ?? VarsayilanLimit, 1, EnFazlaLimit);
            // MV'de sıra önceden hesaplı (sira sütunu); view'da aynı sıralama anında yapılır.
            // İki SQL de sabit; kullanıcı girdisi yalnızca parametre olarak gider.
            var (kaynak, siralama) = canli == true
                ? ("oneri_view", "o.skor DESC, o.oneren_okur_sayisi DESC, o.kitap_id")
                : ("oneri_mv", "o.sira");

            await using var conn = await db.OpenAsync(ct);
            var oneriler = await conn.QueryAsync<Oneri>(
                $"""
                SELECT o.kitap_id, k.baslik, o.skor, o.oneren_okur_sayisi, k.ortalama_puan
                  FROM {kaynak} o
                  JOIN kitap k USING (kitap_id)
                 WHERE o.kullanici_id = @me
                 ORDER BY {siralama}
                 LIMIT @n
                """, new { me, n });

            var (ilgi, yenilenme) = await conn.QuerySingleAsync<(bool, DateTime)>(
                """
                SELECT EXISTS (SELECT 1 FROM kullanici_ilgi WHERE kullanici_id = @me),
                       (SELECT yenilenme_tarihi FROM oneri_mv_durum)
                """, new { me });

            return Results.Ok(new OneriYaniti(
                canli == true ? "canli" : "mv", canli == true ? null : yenilenme, ilgi, oneriler));
        }).WithTags("Öneriler");

        return api;
    }

    /// <summary>Yönetici: POST /yonetim/oneri/yenile (#15'teki worker gelene kadar elle yenileme).</summary>
    public static RouteGroupBuilder MapOneriYonetimi(this RouteGroupBuilder api)
    {
        api.MapPost("/yonetim/oneri/yenile", async (Db db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenAsync(ct);
            var (tarih, sure) = await conn.QuerySingleAsync<(DateTime, int)>(
                "SELECT yenilenme_tarihi, sure_ms FROM fn_oneri_mv_yenile()",
                commandTimeout: 600);
            var satir = await conn.ExecuteScalarAsync<long>("SELECT count(*) FROM oneri_mv");
            return Results.Ok(new YenilemeSonucu(tarih, sure, satir));
        }).WithTags("Öneriler");

        return api;
    }
}
