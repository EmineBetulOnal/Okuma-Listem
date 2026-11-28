using Dapper;
using OkumaListem.Shared;

namespace OkumaListem.Social;

public sealed record KullaniciKarti
{
    public int KullaniciId { get; init; }
    public string KullaniciAdi { get; init; } = "";
    public string? AdSoyad { get; init; }
    public int TakipciSayisi { get; init; }
    public bool TakipEdiyorum { get; init; }
    public bool BeniTakipEdiyor { get; init; }
}

public sealed record KullaniciSayfasi(int Toplam, int Sayfa, int Boyut, IReadOnlyList<KullaniciKarti> Kayitlar);

public sealed record Tur
{
    public int TurId { get; init; }
    public string Ad { get; init; } = "";
    public string? Aciklama { get; init; }
    public bool Secili { get; init; }
}

/// <summary>Akıştaki bir öğe: takip edilen bir okurun raf değişikliği ("durum") ya da review'u ("review").</summary>
public sealed record AkisOgesi
{
    public string Tur { get; init; } = "";
    public DateTime Tarih { get; init; }
    public int KullaniciId { get; init; }
    public string KullaniciAdi { get; init; } = "";
    public int KitapId { get; init; }
    public string Baslik { get; init; } = "";
    /// <summary>Yalnızca "durum": TBR / okunuyor / bitirildi / DNF.</summary>
    public string? Durum { get; init; }
    /// <summary>Yalnızca "review".</summary>
    public int? ReviewId { get; init; }
    public short? Puan { get; init; }
    public string? Metin { get; init; }
}

public sealed record OkumaHedefi(int Yil, int? HedefKitap, int? HedefSayfa);

public sealed record TurSayisi(string Ad, int Sayi);

public sealed record Istatistikler
{
    public int Yil { get; init; }
    /// <summary>Raf başına kitap sayısı (TBR, okunuyor, bitirildi, DNF); boş raflar 0.</summary>
    public IReadOnlyDictionary<string, int> Raflar { get; init; } = new Dictionary<string, int>();
    public int ReviewSayisi { get; init; }
    public decimal? OrtalamaPuan { get; init; }
    /// <summary>Seçilen yılda bitirilen kitap ve sayfa sayısı (bitis_tarihi'ne göre).</summary>
    public int YildaBitirilen { get; init; }
    public int YildaOkunanSayfa { get; init; }
    public OkumaHedefi? Hedef { get; init; }
    /// <summary>Bitirilen kitapların en çok görülen 5 türü.</summary>
    public IReadOnlyList<TurSayisi> EnCokOkunanTurler { get; init; } = [];
}

public sealed record KullaniciProfili
{
    public int KullaniciId { get; init; }
    public string KullaniciAdi { get; init; } = "";
    public string? AdSoyad { get; init; }
    public string? Biyografi { get; init; }
    public DateTime KayitTarihi { get; init; }
    public bool ProfilGizli { get; init; }
    public bool Benim { get; init; }
    public bool TakipEdiyorum { get; init; }
    public bool BeniTakipEdiyor { get; init; }
    public int TakipciSayisi { get; init; }
    public int TakipEdilenSayisi { get; init; }
    public IReadOnlyList<string> IlgiTurleri { get; init; } = [];
    /// <summary>Profil gizliyse ve bakan sahibi değilse null.</summary>
    public Istatistikler? Istatistikler { get; init; }
}

/// <summary>
/// Sosyal okuma sorguları: kullanıcı arama, profil + istatistik, akış, türler.
///
/// Gizlilik (okuyucu.profil_gizli, V001): gizli profilin rafları ve istatistikleri yalnızca
/// sahibine görünür. Bu yüzden gizli bir okurun raf değişiklikleri akışta çıkmaz; review'ları
/// ise kitap sayfasında herkese açık olduğu için (reading servisi) akışta da görünür.
/// </summary>
public sealed class SosyalSorgular(Db db, TimeProvider zaman)
{
    public const int AkisEnFazla = 100;

    private const string KartSelect =
        """
        SELECT k.kullanici_id, k.kullanici_adi, k.ad_soyad,
               (SELECT count(*)::int FROM takip t WHERE t.takip_edilen_id = k.kullanici_id) AS takipci_sayisi,
               EXISTS (SELECT 1 FROM takip t WHERE t.takip_eden_id = @me AND t.takip_edilen_id = k.kullanici_id) AS takip_ediyorum,
               EXISTS (SELECT 1 FROM takip t WHERE t.takip_eden_id = k.kullanici_id AND t.takip_edilen_id = @me) AS beni_takip_ediyor
          FROM kullanici k
          JOIN okuyucu o ON o.kullanici_id = k.kullanici_id
        """;

    // -------------------------------------------------------------------------
    // Kullanıcı arama ve takip listeleri
    // -------------------------------------------------------------------------

    /// <summary>
    /// Okuyucuları kullanıcı adında veya ad soyadda arar (büyük/küçük harf duyarsız). Kendisi
    /// ve yöneticiler sonuçta yoktur. Önce tam eşleşen kullanıcı adı, sonra takipçi sayısı.
    /// </summary>
    public async Task<KullaniciSayfasi> AraAsync(int me, string? ara, int sayfa = 1, int boyut = 20, CancellationToken ct = default)
    {
        sayfa = Math.Max(sayfa, 1);
        boyut = Math.Clamp(boyut, 1, 50);
        var metin = string.IsNullOrWhiteSpace(ara) ? null : ara.Trim();
        // ILIKE joker karakterleri (% _ \) aranan metinde düz karakter olarak ele alınır.
        var desen = metin is null ? null : "%" + metin.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";

        await using var conn = await db.OpenAsync(ct);
        var satirlar = (await conn.QueryAsync<(long Toplam, int Id)>(
            """
            SELECT count(*) OVER () AS toplam, k.kullanici_id
              FROM kullanici k
              JOIN okuyucu o ON o.kullanici_id = k.kullanici_id
             WHERE k.kullanici_id <> @me
               AND (@desen::text IS NULL OR k.kullanici_adi ILIKE @desen OR k.ad_soyad ILIKE @desen)
             ORDER BY lower(k.kullanici_adi) = lower(@metin::text) DESC,
                      (SELECT count(*) FROM takip t WHERE t.takip_edilen_id = k.kullanici_id) DESC,
                      lower(k.kullanici_adi)
             LIMIT @boyut OFFSET @atla
            """, new { me, desen, metin, boyut, atla = (sayfa - 1) * boyut })).ToList();

        var idler = satirlar.Select(s => s.Id).ToArray();
        var kartlar = (await KartlarAsync(conn, me, idler)).ToDictionary(k => k.KullaniciId);
        return new KullaniciSayfasi(
            satirlar.Count > 0 ? (int)satirlar[0].Toplam : 0, sayfa, boyut,
            idler.Select(id => kartlar[id]).ToList());
    }

    /// <summary>Beni takip edenler (en yeni takip en üstte).</summary>
    public async Task<IReadOnlyList<KullaniciKarti>> TakipcilerAsync(int me, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        return (await conn.QueryAsync<KullaniciKarti>(
            KartSelect + """
              JOIN takip x ON x.takip_eden_id = k.kullanici_id AND x.takip_edilen_id = @me
             ORDER BY x.takip_tarihi DESC
            """, new { me })).ToList();
    }

    /// <summary>Takip ettiklerim (en yeni takip en üstte).</summary>
    public async Task<IReadOnlyList<KullaniciKarti>> TakipEdilenlerAsync(int me, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        return (await conn.QueryAsync<KullaniciKarti>(
            KartSelect + """
              JOIN takip x ON x.takip_edilen_id = k.kullanici_id AND x.takip_eden_id = @me
             ORDER BY x.takip_tarihi DESC
            """, new { me })).ToList();
    }

    private static Task<IEnumerable<KullaniciKarti>> KartlarAsync(Npgsql.NpgsqlConnection conn, int me, int[] idler) =>
        conn.QueryAsync<KullaniciKarti>(KartSelect + " WHERE k.kullanici_id = ANY(@idler)", new { me, idler });

    // -------------------------------------------------------------------------
    // Türler (ilgi türü seçimi)
    // -------------------------------------------------------------------------

    public async Task<IReadOnlyList<Tur>> TurlerAsync(int me, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        return (await conn.QueryAsync<Tur>(
            """
            SELECT t.tur_id, t.ad, t.aciklama,
                   EXISTS (SELECT 1 FROM kullanici_ilgi ki WHERE ki.kullanici_id = @me AND ki.tur_id = t.tur_id) AS secili
              FROM tur t
             ORDER BY lower(t.ad)
            """, new { me })).ToList();
    }

    // -------------------------------------------------------------------------
    // Akış
    // -------------------------------------------------------------------------

    /// <summary>
    /// Takip ettiğim okurların son raf değişiklikleri (okuma_durumu.guncelleme_tarihi, trigger ile
    /// tutulur) ve review'ları (review.olusturma_tarihi), en yeni en üstte.
    /// Sayfalama: bir önceki sayfanın son öğesinin tarihi <paramref name="once"/> olarak verilir.
    /// </summary>
    public async Task<IReadOnlyList<AkisOgesi>> AkisAsync(int me, DateTimeOffset? once = null, int limit = 30, CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, AkisEnFazla);

        // Her iki kol da takip edilen başına PK / benzersiz indeksten okunur ve LIMIT'e kadar
        // sıralanır; UNION ALL sonrası tekrar sıralanıp kesilir.
        await using var conn = await db.OpenAsync(ct);
        return (await conn.QueryAsync<AkisOgesi>(
            """
            (SELECT 'durum' AS tur, od.guncelleme_tarihi AS tarih, od.kullanici_id, k.kullanici_adi,
                    od.kitap_id, kt.baslik, od.durum,
                    NULL::int AS review_id, NULL::smallint AS puan, NULL::text AS metin
               FROM takip t
               JOIN okuyucu o       ON o.kullanici_id = t.takip_edilen_id AND NOT o.profil_gizli
               JOIN kullanici k     ON k.kullanici_id = t.takip_edilen_id
               JOIN okuma_durumu od ON od.kullanici_id = t.takip_edilen_id
               JOIN kitap kt        ON kt.kitap_id = od.kitap_id
              WHERE t.takip_eden_id = @me
                AND (@once::timestamptz IS NULL OR od.guncelleme_tarihi < @once)
              ORDER BY od.guncelleme_tarihi DESC
              LIMIT @limit)
            UNION ALL
            (SELECT 'review', r.olusturma_tarihi, r.kullanici_id, k.kullanici_adi,
                    r.kitap_id, kt.baslik, NULL,
                    r.review_id, r.puan, r.metin
               FROM takip t
               JOIN kullanici k ON k.kullanici_id = t.takip_edilen_id
               JOIN review r    ON r.kullanici_id = t.takip_edilen_id
               JOIN kitap kt    ON kt.kitap_id = r.kitap_id
              WHERE t.takip_eden_id = @me
                AND (@once::timestamptz IS NULL OR r.olusturma_tarihi < @once)
              ORDER BY r.olusturma_tarihi DESC
              LIMIT @limit)
            ORDER BY tarih DESC, tur
            LIMIT @limit
            """, new { me, once, limit })).ToList();
    }

    // -------------------------------------------------------------------------
    // Profil ve istatistikler
    // -------------------------------------------------------------------------

    /// <summary>Okuyucu profili; okuyucu değilse (yok / yönetici) null. <paramref name="yil"/> verilmezse bu yıl.</summary>
    public async Task<KullaniciProfili?> ProfilAsync(int me, int kullaniciId, int? yil = null, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        var profil = await conn.QuerySingleOrDefaultAsync<KullaniciProfili>(
            """
            SELECT k.kullanici_id, k.kullanici_adi, k.ad_soyad, o.biyografi, k.kayit_tarihi, o.profil_gizli,
                   k.kullanici_id = @me AS benim,
                   EXISTS (SELECT 1 FROM takip t WHERE t.takip_eden_id = @me AND t.takip_edilen_id = k.kullanici_id) AS takip_ediyorum,
                   EXISTS (SELECT 1 FROM takip t WHERE t.takip_eden_id = k.kullanici_id AND t.takip_edilen_id = @me) AS beni_takip_ediyor,
                   (SELECT count(*)::int FROM takip t WHERE t.takip_edilen_id = k.kullanici_id) AS takipci_sayisi,
                   (SELECT count(*)::int FROM takip t WHERE t.takip_eden_id = k.kullanici_id) AS takip_edilen_sayisi
              FROM kullanici k
              JOIN okuyucu o ON o.kullanici_id = k.kullanici_id
             WHERE k.kullanici_id = @kullaniciId
            """, new { me, kullaniciId });
        if (profil is null)
            return null;

        var ilgiler = (await conn.QueryAsync<string>(
            """
            SELECT t.ad FROM kullanici_ilgi ki JOIN tur t USING (tur_id)
             WHERE ki.kullanici_id = @kullaniciId ORDER BY lower(t.ad)
            """, new { kullaniciId })).ToList();

        var gorunur = profil.Benim || !profil.ProfilGizli;
        return profil with
        {
            IlgiTurleri = ilgiler,
            Istatistikler = gorunur ? await IstatistiklerAsync(conn, kullaniciId, yil ?? zaman.GetLocalNow().Year) : null,
        };
    }

    private static async Task<Istatistikler> IstatistiklerAsync(Npgsql.NpgsqlConnection conn, int id, int yil)
    {
        var raflar = (await conn.QueryAsync<(string Durum, int Sayi)>(
            """
            SELECT d.durum, count(od.kitap_id)::int
              FROM unnest(ARRAY['TBR', 'okunuyor', 'bitirildi', 'DNF']) AS d(durum)
              LEFT JOIN okuma_durumu od ON od.durum = d.durum AND od.kullanici_id = @id
             GROUP BY d.durum
            """, new { id })).ToDictionary(r => r.Durum, r => r.Sayi);

        var (reviewSayisi, ortalama) = await conn.QuerySingleAsync<(int, decimal?)>(
            "SELECT count(*)::int, round(avg(puan), 2) FROM review WHERE kullanici_id = @id", new { id });

        // Yıllık ilerleme (bkz. OKUMA-MODULU-REHBERI §8): bitirilen kitaplar, bitis_tarihi'nin yılına göre.
        var (bitirilen, sayfa) = await conn.QuerySingleAsync<(int, int)>(
            """
            SELECT count(*)::int, coalesce(sum(k.sayfa_sayisi), 0)::int
              FROM okuma_durumu od JOIN kitap k USING (kitap_id)
             WHERE od.kullanici_id = @id AND od.durum = 'bitirildi'
               AND extract(year FROM od.bitis_tarihi) = @yil
            """, new { id, yil });

        var hedef = await conn.QuerySingleOrDefaultAsync<OkumaHedefi>(
            """
            SELECT yil::int AS yil, hedef_kitap AS hedefkitap, hedef_sayfa AS hedefsayfa FROM okuma_hedefi
             WHERE kullanici_id = @id AND yil = @yil
            """, new { id, yil });

        var turler = (await conn.QueryAsync<TurSayisi>(
            """
            SELECT t.ad, count(*)::int AS sayi
              FROM okuma_durumu od
              JOIN kitap_tur kt USING (kitap_id)
              JOIN tur t ON t.tur_id = kt.tur_id
             WHERE od.kullanici_id = @id AND od.durum = 'bitirildi'
             GROUP BY t.tur_id, t.ad
             ORDER BY sayi DESC, lower(t.ad)
             LIMIT 5
            """, new { id })).ToList();

        return new Istatistikler
        {
            Yil = yil,
            Raflar = raflar,
            ReviewSayisi = reviewSayisi,
            OrtalamaPuan = ortalama,
            YildaBitirilen = bitirilen,
            YildaOkunanSayfa = sayfa,
            Hedef = hedef,
            EnCokOkunanTurler = turler,
        };
    }
}
