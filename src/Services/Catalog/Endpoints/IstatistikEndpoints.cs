using Dapper;
using OkumaListem.Shared;

namespace OkumaListem.Catalog.Endpoints;

/// <summary>
/// Yönetici › İstatistik Raporları (#10). Sorgular ve ölçümler: docs/istatistik-raporlari.md
///
/// Ortak parametreler:
///  * gun   — dönem (son N gün); verilmezse tüm zamanlar. 1..3650.
///  * limit — satır sayısı, 1..100 (varsayılan 10).
/// Kullanılan indeksler (#8): okuma_durumu (kitap_id, durum), (durum, guncelleme_tarihi); kitap_tur (tur_id).
/// </summary>
public static class IstatistikEndpoints
{
    public sealed record PopulerKitap(int KitapId, string Baslik, string? Yazarlar, int OkurSayisi, int Okuyan,
        int Bitiren, int YarimBirakan, decimal? OrtalamaPuan);

    public sealed record DnfKitap(int KitapId, string Baslik, string? Yazarlar, int Baslayan, int YarimBirakan,
        decimal DnfOrani, decimal? OrtalamaPuan);

    public sealed record TurOkuma(int TurId, string Ad, int KitapSayisi, int OkurSayisi, int RafKaydi, int Bitirilen,
        int YarimBirakilan, decimal? DnfOrani, decimal? OrtalamaPuan, int IlgilenenOkur);

    public sealed record AktifOkur(int KullaniciId, string KullaniciAdi, string? AdSoyad, int Bitirilen,
        long OkunanSayfa, int Review, int AldigiBegeni, DateTime? SonGiris);

    public sealed record Ozet(int Kitap, int Okuyucu, int RafKaydi, int Okunuyor, int Bitirilen, int YarimBirakilan,
        int Review, decimal? DnfOrani);

    public static RouteGroupBuilder MapIstatistik(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/yonetim/istatistik").WithTags("İstatistik Raporları");
        g.MapGet("/ozet", OzetAsync);
        g.MapGet("/populer-kitaplar", PopulerAsync);
        g.MapGet("/dnf-oranlari", DnfAsync);
        g.MapGet("/turler", TurlerAsync);
        g.MapGet("/aktif-okurlar", AktifOkurlarAsync);
        return api;
    }

    private static IResult? Dogrula(int? gun, int limit) =>
        gun is < 1 or > 3650 ? Oturum.Hata(StatusCodes.Status400BadRequest, "Dönem 1 ile 3650 gün arasında olmalı.")
        : limit is < 1 or > 100 ? Oturum.Hata(StatusCodes.Status400BadRequest, "Limit 1 ile 100 arasında olmalı.")
        : null;

    // Kitap başına yazar listesi (raporlarda gösterim için).
    private const string Yazarlar =
        """
        (SELECT string_agg(yz.ad_soyad, ', ' ORDER BY ky.sira)
           FROM kitap_yazar ky JOIN yazar yz USING (yazar_id) WHERE ky.kitap_id = k.kitap_id)
        """;

    /// <summary>Raporların üstündeki genel sayılar (dönemden bağımsız).</summary>
    private static async Task<IResult> OzetAsync(Db db, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        return Results.Ok(await conn.QuerySingleAsync<Ozet>(
            """
            SELECT (SELECT count(*)::int FROM kitap)   AS kitap,
                   (SELECT count(*)::int FROM okuyucu) AS okuyucu,
                   count(*)::int                                          AS raf_kaydi,
                   count(*) FILTER (WHERE durum = 'okunuyor')::int        AS okunuyor,
                   count(*) FILTER (WHERE durum = 'bitirildi')::int       AS bitirilen,
                   count(*) FILTER (WHERE durum = 'DNF')::int             AS yarim_birakilan,
                   (SELECT count(*)::int FROM review) AS review,
                   round(100.0 * count(*) FILTER (WHERE durum = 'DNF')
                         / nullif(count(*) FILTER (WHERE durum IN ('bitirildi', 'DNF')), 0), 1) AS dnf_orani
              FROM okuma_durumu
            """));
    }

    /// <summary>
    /// En popüler kitaplar: dönemde rafına ekleyen okur sayısına göre (her durum sayılır: TBR dahil).
    /// Eşitlikte bitiren sayısı, sonra kitap_id.
    /// </summary>
    private static async Task<IResult> PopulerAsync(Db db, CancellationToken ct, int? gun = null, int limit = 10)
    {
        if (Dogrula(gun, limit) is { } hata) return hata;
        await using var conn = await db.OpenAsync(ct);
        return Results.Ok(await conn.QueryAsync<PopulerKitap>(
            $"""
            SELECT k.kitap_id, k.baslik, {Yazarlar} AS yazarlar,
                   s.okur_sayisi, s.okuyan, s.bitiren, s.yarim_birakan, k.ortalama_puan
              FROM (SELECT od.kitap_id,
                           count(*)::int                                        AS okur_sayisi,
                           count(*) FILTER (WHERE od.durum = 'okunuyor')::int   AS okuyan,
                           count(*) FILTER (WHERE od.durum = 'bitirildi')::int  AS bitiren,
                           count(*) FILTER (WHERE od.durum = 'DNF')::int        AS yarim_birakan
                      FROM okuma_durumu od
                     WHERE @gun::int IS NULL OR od.eklenme_tarihi >= now() - make_interval(days => @gun)
                     GROUP BY od.kitap_id
                     ORDER BY okur_sayisi DESC, bitiren DESC, od.kitap_id
                     LIMIT @limit) s
              JOIN kitap k USING (kitap_id)
             ORDER BY s.okur_sayisi DESC, s.bitiren DESC, k.kitap_id
            """, new { gun, limit }));
    }

    /// <summary>
    /// En yüksek DNF oranı: DNF / (bitirildi + DNF), yani kitabı bitiren ya da bırakanlar içinde bırakanların payı.
    /// Az okunan kitapların oranı yanıltıcı olmasın diye en az <paramref name="enAz"/> bitiren/bırakan şartı aranır.
    /// Dönem: bitiş/bırakma günü (bitis_tarihi).
    /// </summary>
    private static async Task<IResult> DnfAsync(Db db, CancellationToken ct, int? gun = null, int limit = 10, int enAz = 20)
    {
        if (Dogrula(gun, limit) is { } hata) return hata;
        if (enAz is < 1 or > 10000) return Oturum.Hata(StatusCodes.Status400BadRequest, "En az okur sayısı 1 ile 10000 arasında olmalı.");
        await using var conn = await db.OpenAsync(ct);
        return Results.Ok(await conn.QueryAsync<DnfKitap>(
            $"""
            SELECT k.kitap_id, k.baslik, {Yazarlar} AS yazarlar, s.baslayan, s.yarim_birakan,
                   round(100.0 * s.yarim_birakan / s.baslayan, 1) AS dnf_orani, k.ortalama_puan
              FROM (SELECT od.kitap_id, count(*)::int AS baslayan,
                           count(*) FILTER (WHERE od.durum = 'DNF')::int AS yarim_birakan
                      FROM okuma_durumu od
                     WHERE od.durum IN ('bitirildi', 'DNF')
                       AND (@gun::int IS NULL OR od.bitis_tarihi >= current_date - @gun)
                     GROUP BY od.kitap_id
                    HAVING count(*) >= @enAz) s
              JOIN kitap k USING (kitap_id)
             ORDER BY dnf_orani DESC, s.baslayan DESC, k.kitap_id
             LIMIT @limit
            """, new { gun, limit, enAz }));
    }

    /// <summary>
    /// Tür bazında okuma: türdeki kitapların raf kayıtları (dönem: son durum değişikliği, guncelleme_tarihi),
    /// farklı okur sayısı, bitirilen/bırakılan, DNF oranı, türdeki review'ların ortalaması, türle ilgilenen okur sayısı.
    /// Bir kitap birden çok türde olabildiği için türlerin toplamı genel toplamdan büyüktür.
    /// </summary>
    private static async Task<IResult> TurlerAsync(Db db, CancellationToken ct, int? gun = null)
    {
        if (Dogrula(gun, 10) is { } hata) return hata;
        await using var conn = await db.OpenAsync(ct);
        return Results.Ok(await conn.QueryAsync<TurOkuma>(
            """
            SELECT t.tur_id, t.ad,
                   (SELECT count(*)::int FROM kitap_tur x WHERE x.tur_id = t.tur_id)          AS kitap_sayisi,
                   coalesce(o.okur_sayisi, 0)       AS okur_sayisi,
                   coalesce(o.raf_kaydi, 0)         AS raf_kaydi,
                   coalesce(o.bitirilen, 0)         AS bitirilen,
                   coalesce(o.yarim_birakilan, 0)   AS yarim_birakilan,
                   round(100.0 * o.yarim_birakilan / nullif(o.bitirilen + o.yarim_birakilan, 0), 1) AS dnf_orani,
                   (SELECT round(avg(r.puan), 2) FROM kitap_tur x JOIN review r USING (kitap_id)
                     WHERE x.tur_id = t.tur_id)                                                 AS ortalama_puan,
                   (SELECT count(*)::int FROM kullanici_ilgi ki WHERE ki.tur_id = t.tur_id)    AS ilgilenen_okur
              FROM tur t
              LEFT JOIN (SELECT kt.tur_id,
                                count(DISTINCT od.kullanici_id)::int                AS okur_sayisi,
                                count(*)::int                                       AS raf_kaydi,
                                count(*) FILTER (WHERE od.durum = 'bitirildi')::int AS bitirilen,
                                count(*) FILTER (WHERE od.durum = 'DNF')::int       AS yarim_birakilan
                           FROM kitap_tur kt JOIN okuma_durumu od USING (kitap_id)
                          WHERE @gun::int IS NULL OR od.guncelleme_tarihi >= now() - make_interval(days => @gun)
                          GROUP BY kt.tur_id) o USING (tur_id)
             ORDER BY raf_kaydi DESC, t.ad
            """, new { gun }));
    }

    /// <summary>
    /// En aktif okurlar: dönemde bitirdiği kitap sayısına göre; eşitlikte okunan sayfa.
    /// Yanında dönemde yazdığı review sayısı, review'larının aldığı toplam beğeni ve son giriş (#3).
    /// </summary>
    private static async Task<IResult> AktifOkurlarAsync(Db db, CancellationToken ct, int? gun = null, int limit = 10)
    {
        if (Dogrula(gun, limit) is { } hata) return hata;
        await using var conn = await db.OpenAsync(ct);
        return Results.Ok(await conn.QueryAsync<AktifOkur>(
            """
            SELECT u.kullanici_id, u.kullanici_adi, u.ad_soyad, s.bitirilen, s.okunan_sayfa,
                   (SELECT count(*)::int FROM review r
                     WHERE r.kullanici_id = u.kullanici_id
                       AND (@gun::int IS NULL OR r.olusturma_tarihi >= now() - make_interval(days => @gun))) AS review,
                   (SELECT count(*)::int FROM review r JOIN review_begeni b USING (review_id)
                     WHERE r.kullanici_id = u.kullanici_id)                                           AS aldigi_begeni,
                   u.son_giris
              FROM (SELECT od.kullanici_id, count(*)::int AS bitirilen,
                           coalesce(sum(k.sayfa_sayisi), 0)::bigint AS okunan_sayfa
                      FROM okuma_durumu od JOIN kitap k USING (kitap_id)
                     WHERE od.durum = 'bitirildi'
                       AND (@gun::int IS NULL OR od.bitis_tarihi >= current_date - @gun)
                     GROUP BY od.kullanici_id
                     ORDER BY bitirilen DESC, okunan_sayfa DESC, od.kullanici_id
                     LIMIT @limit) s
              JOIN kullanici u USING (kullanici_id)
             ORDER BY s.bitirilen DESC, s.okunan_sayfa DESC, u.kullanici_id
            """, new { gun, limit }));
    }
}
