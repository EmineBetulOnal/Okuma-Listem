using Dapper;
using OkumaListem.Shared;

namespace OkumaListem.Catalog.Endpoints;

/// <summary>Kitap Ara ve Kitap Detayı (#9). Oturum açmış her kullanıcıya açık.</summary>
public static class KatalogEndpoints
{
    public const int EnBuyukSayfa = 100;

    // ---- DTO'lar -------------------------------------------------------------------------
    public sealed record KitapOzeti
    {
        public int KitapId { get; init; }
        public string Baslik { get; init; } = "";
        public string? Isbn { get; init; }
        public int? YayinYili { get; init; }
        public int? SayfaSayisi { get; init; }
        public string? Yayinevi { get; init; }
        public string[] Yazarlar { get; init; } = [];
        public string[] Turler { get; init; } = [];
        public decimal? OrtalamaPuan { get; init; }
        public int ReviewSayisi { get; init; }
        public int OkurSayisi { get; init; }
    }

    internal sealed record KitapSatiri
    {
        public long Toplam { get; init; }
        public int KitapId { get; init; }
        public string Baslik { get; init; } = "";
        public string? Isbn { get; init; }
        public int? YayinYili { get; init; }
        public int? SayfaSayisi { get; init; }
        public string? Yayinevi { get; init; }
        public string[]? Yazarlar { get; init; }
        public string[]? Turler { get; init; }
        public decimal? OrtalamaPuan { get; init; }
        public int ReviewSayisi { get; init; }
        public int OkurSayisi { get; init; }
    }

    public sealed record Sayfa<T>(int Toplam, int SayfaNo, int Boyut, IReadOnlyList<T> Kayitlar);

    public sealed record Secenek(int Id, string Ad, int KitapSayisi);
    public sealed record YazarSecenek(int YazarId, string AdSoyad);

    public sealed record KitapDetayi
    {
        public int KitapId { get; init; }
        public string Baslik { get; init; } = "";
        public string? Isbn { get; init; }
        public int? YayinYili { get; init; }
        public int? SayfaSayisi { get; init; }
        public string Dil { get; init; } = "";
        public string? Aciklama { get; init; }
        public decimal? OrtalamaPuan { get; init; }
        public DateTime EklenmeTarihi { get; init; }
        public int? YayineviId { get; init; }
        public string? Yayinevi { get; init; }
        public IReadOnlyList<YazarSecenek> Yazarlar { get; init; } = [];
        public IReadOnlyList<Secenek> Turler { get; init; } = [];
        public KitapIstatistigi Istatistik { get; init; } = new();
        public IReadOnlyList<string> SuAnOkuyanlar { get; init; } = [];
        public IReadOnlyList<OneCikanReview> OneCikanReviewlar { get; init; } = [];
    }

    public sealed record KitapIstatistigi
    {
        /// <summary>"Şu an okuyanlar": durum = okunuyor; profili gizli okurlar sayılmaz.</summary>
        public int SuAnOkuyan { get; init; }
        public int Okunacak { get; init; }
        public int Bitiren { get; init; }
        public int YarimBirakan { get; init; }
        public int ReviewSayisi { get; init; }
        /// <summary>1..5 yıldız başına review sayısı (indeks 0 = 1 yıldız).</summary>
        public int[] PuanDagilimi { get; init; } = new int[5];
    }

    public sealed record OneCikanReview(int ReviewId, string KullaniciAdi, short Puan, string? Metin,
        DateTime OlusturmaTarihi, int BegeniSayisi);

    // ---- Uç noktalar ----------------------------------------------------------------------
    public static RouteGroupBuilder MapKatalog(this RouteGroupBuilder api)
    {
        api.MapGet("/kitaplar", AraAsync).WithTags("Katalog");
        api.MapGet("/kitaplar/{id:int}", DetayAsync).WithTags("Katalog");
        api.MapGet("/turler", TurlerAsync).WithTags("Katalog");
        api.MapGet("/yayinevleri", YayinevleriAsync).WithTags("Katalog");
        api.MapGet("/yazarlar", YazarAraAsync).WithTags("Katalog");
        return api;
    }

    /// <summary>
    /// Başlık/ISBN, yazar ve türe göre arama + filtre + sayfalama.
    /// siralama: baslik (varsayılan) · puan · populer · yeni
    /// </summary>
    private static async Task<IResult> AraAsync(Db db, CancellationToken ct,
        string? ara = null, string? yazar = null, int? turId = null, int? yayineviId = null,
        decimal? enAzPuan = null, string? siralama = null, int sayfa = 1, int boyut = 20)
    {
        sayfa = Math.Max(sayfa, 1);
        boyut = Math.Clamp(boyut, 1, EnBuyukSayfa);

        // Sıralama ifadesi kullanıcı girdisinden değil, sabit listeden gelir (SQL enjeksiyonu yok).
        // {0} = tablo takma adı (iç sorguda "a", dış sorguda "s").
        var orderBy = siralama switch
        {
            null or "" or "baslik" => "{0}.baslik, {0}.kitap_id",
            "puan" => "{0}.ortalama_puan DESC NULLS LAST, {0}.kitap_id",
            "populer" => "{0}.okur_sirasi DESC, {0}.kitap_id",
            "yeni" => "{0}.yayin_yili DESC NULLS LAST, {0}.kitap_id",
            _ => null,
        };
        if (orderBy is null)
            return Oturum.Hata(StatusCodes.Status400BadRequest, "Sıralama baslik, puan, populer ya da yeni olmalı.");

        // "En çok okunan" sıralaması filtreye uyan TÜM kitapların okur sayısını ister. Kitap başına ilişkili
        // alt sorgu (20.000 × okuma_durumu taraması) 2 dakika sürüyordu; okur sayıları tek geçişte gruplanır
        // (db/analysis/8-indeksler.md). Diğer sıralamalarda bu gruplama hiç yapılmaz.
        var populer = siralama == "populer";
        var okurKaynagi = populer
            ? "LEFT JOIN (SELECT kitap_id, count(*)::int AS n FROM okuma_durumu GROUP BY kitap_id) o USING (kitap_id)"
            : "";

        // ISBN tireli/boşluklu yazılabilir; karşılaştırma tiresiz yapılır.
        var isbn = Oturum.Bosa(ara)?.Replace("-", "").Replace(" ", "").ToUpperInvariant();

        // 1. adım (sayfa): filtre + sıralama + toplam; yalnızca sıralama anahtarları.
        // 2. adım: yalnızca o sayfadaki (en fazla 100) kitap için yazar, tür ve sayılar.
        await using var conn = await db.OpenAsync(ct);
        var satirlar = (await conn.QueryAsync<KitapSatiri>(
            $"""
            WITH sayfa AS (
                SELECT count(*) OVER () AS toplam, a.*
                  FROM (SELECT k.kitap_id, k.baslik, k.ortalama_puan, k.yayin_yili,
                               {(populer ? "coalesce(o.n, 0)" : "0")} AS okur_sirasi
                          FROM kitap k
                          {okurKaynagi}
                         WHERE (@desen::text IS NULL OR k.baslik ILIKE @desen OR k.isbn = @isbn)
                           AND (@yazarDesen::text IS NULL OR EXISTS (
                                    SELECT 1 FROM kitap_yazar ky JOIN yazar yz USING (yazar_id)
                                     WHERE ky.kitap_id = k.kitap_id AND yz.ad_soyad ILIKE @yazarDesen))
                           AND (@turId::int IS NULL OR EXISTS (
                                    SELECT 1 FROM kitap_tur kt WHERE kt.kitap_id = k.kitap_id AND kt.tur_id = @turId))
                           AND (@yayineviId::int IS NULL OR k.yayinevi_id = @yayineviId)
                           AND (@enAzPuan::numeric IS NULL OR k.ortalama_puan >= @enAzPuan)) a
                 ORDER BY {string.Format(orderBy, "a")}
                 LIMIT @boyut OFFSET @atla
            )
            SELECT s.toplam, k.kitap_id, k.baslik, k.isbn, k.yayin_yili::int AS yayin_yili, k.sayfa_sayisi,
                   ye.ad AS yayinevi, k.ortalama_puan,
                   ARRAY(SELECT yz.ad_soyad FROM kitap_yazar ky JOIN yazar yz USING (yazar_id)
                          WHERE ky.kitap_id = k.kitap_id ORDER BY ky.sira, yz.ad_soyad) AS yazarlar,
                   ARRAY(SELECT t.ad FROM kitap_tur kt JOIN tur t USING (tur_id)
                          WHERE kt.kitap_id = k.kitap_id ORDER BY t.ad) AS turler,
                   (SELECT count(*)::int FROM review r WHERE r.kitap_id = k.kitap_id) AS review_sayisi,
                   (SELECT count(*)::int FROM okuma_durumu od WHERE od.kitap_id = k.kitap_id) AS okur_sayisi
              FROM sayfa s
              JOIN kitap k USING (kitap_id)
              LEFT JOIN yayinevi ye USING (yayinevi_id)
             ORDER BY {string.Format(orderBy, "s")}
            """,
            new
            {
                desen = Oturum.Desen(ara), isbn, yazarDesen = Oturum.Desen(yazar), turId, yayineviId, enAzPuan,
                boyut, atla = (sayfa - 1) * boyut,
            })).ToList();

        var kayitlar = satirlar.Select(s => new KitapOzeti
        {
            KitapId = s.KitapId, Baslik = s.Baslik, Isbn = s.Isbn, YayinYili = s.YayinYili,
            SayfaSayisi = s.SayfaSayisi, Yayinevi = s.Yayinevi, Yazarlar = s.Yazarlar ?? [], Turler = s.Turler ?? [],
            OrtalamaPuan = s.OrtalamaPuan, ReviewSayisi = s.ReviewSayisi, OkurSayisi = s.OkurSayisi,
        }).ToList();

        // Sayfa boşsa (son sayfanın ötesi) toplamı ayrıca sormaya gerek yok: 0 döner, arayüz ilk sayfaya döner.
        return Results.Ok(new Sayfa<KitapOzeti>((int)(satirlar.FirstOrDefault()?.Toplam ?? 0), sayfa, boyut, kayitlar));
    }

    /// <summary>Kitap detayı: bilgiler, yazarlar, türler, ortalama puan, raf sayıları, "şu an okuyanlar", öne çıkan review'lar.</summary>
    private static async Task<IResult> DetayAsync(int id, Db db, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        await using var sonuc = await conn.QueryMultipleAsync(
            """
            SELECT k.kitap_id, k.baslik, k.isbn, k.yayin_yili::int AS yayin_yili, k.sayfa_sayisi, k.dil,
                   k.aciklama, k.ortalama_puan, k.eklenme_tarihi, k.yayinevi_id, ye.ad AS yayinevi
              FROM kitap k LEFT JOIN yayinevi ye USING (yayinevi_id)
             WHERE k.kitap_id = @id;

            SELECT yz.yazar_id, yz.ad_soyad
              FROM kitap_yazar ky JOIN yazar yz USING (yazar_id)
             WHERE ky.kitap_id = @id ORDER BY ky.sira, yz.ad_soyad;

            SELECT t.tur_id AS id, t.ad, 0 AS kitap_sayisi
              FROM kitap_tur kt JOIN tur t USING (tur_id)
             WHERE kt.kitap_id = @id ORDER BY t.ad;

            -- Raf sayıları. "Şu an okuyan" sayısına profili gizli okurlar katılmaz.
            SELECT count(*) FILTER (WHERE od.durum = 'okunuyor' AND NOT o.profil_gizli)::int AS su_an_okuyan,
                   count(*) FILTER (WHERE od.durum = 'TBR')::int        AS okunacak,
                   count(*) FILTER (WHERE od.durum = 'bitirildi')::int  AS bitiren,
                   count(*) FILTER (WHERE od.durum = 'DNF')::int        AS yarim_birakan
              FROM okuma_durumu od JOIN okuyucu o USING (kullanici_id)
             WHERE od.kitap_id = @id;

            SELECT puan::int, count(*)::int FROM review WHERE kitap_id = @id GROUP BY puan;

            -- Şu an okuyanlardan son başlayan birkaçı (yalnızca açık profiller).
            SELECT u.kullanici_adi
              FROM okuma_durumu od
              JOIN okuyucu o   USING (kullanici_id)
              JOIN kullanici u USING (kullanici_id)
             WHERE od.kitap_id = @id AND od.durum = 'okunuyor' AND NOT o.profil_gizli
             ORDER BY od.guncelleme_tarihi DESC
             LIMIT 5;

            -- Öne çıkan review'lar: metni olan, en çok beğenilen 3 review.
            SELECT r.review_id, u.kullanici_adi, r.puan, r.metin, r.olusturma_tarihi,
                   (SELECT count(*)::int FROM review_begeni b WHERE b.review_id = r.review_id) AS begeni_sayisi
              FROM review r JOIN kullanici u USING (kullanici_id)
             WHERE r.kitap_id = @id AND r.metin IS NOT NULL
             ORDER BY begeni_sayisi DESC, r.olusturma_tarihi DESC
             LIMIT 3;
            """, new { id });

        var kitap = await sonuc.ReadSingleOrDefaultAsync<KitapDetayi>();
        if (kitap is null)
            return Oturum.Hata(StatusCodes.Status404NotFound, "Kitap bulunamadı.");

        var yazarlar = (await sonuc.ReadAsync<YazarSecenek>()).ToList();
        var turler = (await sonuc.ReadAsync<Secenek>()).ToList();
        var raf = await sonuc.ReadSingleAsync<KitapIstatistigi>();
        var dagilim = new int[5];
        foreach (var (puan, adet) in await sonuc.ReadAsync<(int, int)>())
            dagilim[puan - 1] = adet;
        var okuyanlar = (await sonuc.ReadAsync<string>()).ToList();
        var reviewlar = (await sonuc.ReadAsync<OneCikanReview>()).ToList();

        return Results.Ok(kitap with
        {
            Yazarlar = yazarlar,
            Turler = turler,
            Istatistik = raf with { PuanDagilimi = dagilim, ReviewSayisi = dagilim.Sum() },
            SuAnOkuyanlar = okuyanlar,
            OneCikanReviewlar = reviewlar,
        });
    }

    // Filtre listeleri: kitap sayısıyla birlikte (arama ekranındaki seçimler ve yönetim için).
    private static async Task<IResult> TurlerAsync(Db db, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        return Results.Ok(await conn.QueryAsync<Secenek>(
            """
            SELECT t.tur_id AS id, t.ad, (SELECT count(*)::int FROM kitap_tur kt WHERE kt.tur_id = t.tur_id) AS kitap_sayisi
              FROM tur t ORDER BY t.ad
            """));
    }

    private static async Task<IResult> YayinevleriAsync(Db db, CancellationToken ct)
    {
        await using var conn = await db.OpenAsync(ct);
        return Results.Ok(await conn.QueryAsync<Secenek>(
            """
            SELECT ye.yayinevi_id AS id, ye.ad,
                   (SELECT count(*)::int FROM kitap k WHERE k.yayinevi_id = ye.yayinevi_id) AS kitap_sayisi
              FROM yayinevi ye ORDER BY ye.ad
            """));
    }

    // Yazar seçimi (kitap formu, yazar filtresi): ada göre ilk 20 eşleşme.
    private static async Task<IResult> YazarAraAsync(Db db, CancellationToken ct, string? ara = null)
    {
        await using var conn = await db.OpenAsync(ct);
        return Results.Ok(await conn.QueryAsync<YazarSecenek>(
            """
            SELECT yazar_id, ad_soyad FROM yazar
             WHERE @desen::text IS NULL OR ad_soyad ILIKE @desen
             ORDER BY ad_soyad, yazar_id
             LIMIT 20
            """, new { desen = Oturum.Desen(ara) }));
    }
}
