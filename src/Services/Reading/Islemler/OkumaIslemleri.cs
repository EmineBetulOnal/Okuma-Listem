using System.Data.Common;
using Dapper;
using Npgsql;
using OkumaListem.Shared;
using OkumaListem.Shared.Olaylar;

namespace OkumaListem.Reading.Islemler;

/// <summary>Senaryo sırasında çıkan, kullanıcıya gösterilecek hata (ör. 404 / 409). Transaction geri alınır.</summary>
public sealed class IslemHatasi(int durumKodu, string baslik) : Exception(baslik)
{
    public int DurumKodu { get; } = durumKodu;
}

public sealed record BitirSonucu(decimal? OrtalamaPuan);
public sealed record ReviewSilSonucu(int KitapId, int SilinenBegeni, decimal? OrtalamaPuan);
public sealed record ListeyeEkleSonucu(int Sira, bool RafaEklendi);

/// <summary>
/// Okuma verisini değiştiren tüm işlemler. Her biri tek bir BEGIN … COMMIT içinde çalışır:
/// bir adım başarısız olursa (DB hatası, <see cref="IslemHatasi"/> veya başka bir exception)
/// COMMIT'e ulaşılmaz, transaction dispose edilirken ROLLBACK olur ve veritabanında
/// hiçbir değişiklik kalmaz. Rapordaki üç senaryo (#13) tests/OkumaListem.Reading.Tests'te
/// her adıma hata enjekte edilerek gösterilir.
///
/// Kitap.ortalama_puan, review INSERT/UPDATE/DELETE'inde trigger ile (V202) aynı
/// transaction içinde yeniden hesaplanır; ROLLBACK onu da geri alır.
///
/// Olaylar (#15): her değişiklik, aynı transaction içinde olay kutusuna (V205) yazılır.
/// ROLLBACK olursa olay da oluşmaz; COMMIT olursa OutboxAktarici RabbitMQ'ya yayınlar.
/// </summary>
public sealed class OkumaIslemleri(Db db, IHataNoktasi hata)
{
    // -------------------------------------------------------------------------
    // Raf (Kütüphanem, #12)
    // -------------------------------------------------------------------------

    /// <summary>Rafa ekle veya durumu değiştir (upsert). Durum değiştiyse reading.status.changed.</summary>
    public async Task RafaKoyAsync(int me, int kitapId, string durum, DateOnly? baslama, DateOnly? bitis,
                                   CancellationToken ct = default)
    {
        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn) await using (tx)
        {
            var eski = await EskiDurumAsync(conn, tx, me, kitapId);

            // Tarih kuralları (ck_okuma_durumu_* kısıtlarıyla uyumlu):
            //  * TBR: iki tarih de boşalır.
            //  * baslama: verilen > mevcut > (okunuyor ise) bugün.
            //  * bitis: yalnızca bitirildi/DNF'de dolu; verilen > (zaten bitmişse) mevcut > bugün.
            await conn.ExecuteAsync(
                """
                INSERT INTO okuma_durumu AS od (kullanici_id, kitap_id, durum, baslama_tarihi, bitis_tarihi)
                VALUES (@me, @kitapId, @durum,
                        CASE WHEN @durum = 'TBR' THEN NULL
                             ELSE COALESCE(@baslama::date, CASE WHEN @durum = 'okunuyor' THEN current_date END) END,
                        CASE WHEN @durum IN ('bitirildi', 'DNF') THEN COALESCE(@bitis::date, current_date) END)
                ON CONFLICT (kullanici_id, kitap_id) DO UPDATE SET
                    durum          = EXCLUDED.durum,
                    baslama_tarihi = CASE WHEN EXCLUDED.durum = 'TBR' THEN NULL
                                          ELSE COALESCE(@baslama::date, od.baslama_tarihi, EXCLUDED.baslama_tarihi) END,
                    bitis_tarihi   = CASE WHEN EXCLUDED.durum IN ('bitirildi', 'DNF')
                                          THEN COALESCE(@bitis::date,
                                                        CASE WHEN od.durum IN ('bitirildi', 'DNF') THEN od.bitis_tarihi END,
                                                        current_date) END
                """, new { me, kitapId, durum, baslama, bitis }, tx);

            if (eski != durum)
                await OlayKutusu.EkleAsync(conn, tx, new OkumaDurumuDegisti(me, kitapId, eski, durum));
            await tx.CommitAsync(ct);
        }
    }

    /// <summary>Raftan çıkar. reading.status.changed (YeniDurum = null).</summary>
    public async Task RaftanCikarAsync(int me, int kitapId, CancellationToken ct = default)
    {
        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn) await using (tx)
        {
            var eski = await conn.ExecuteScalarAsync<string?>(
                           "DELETE FROM okuma_durumu WHERE kullanici_id = @me AND kitap_id = @kitapId RETURNING durum",
                           new { me, kitapId }, tx)
                       ?? throw new IslemHatasi(StatusCodes.Status404NotFound, "Kitap rafında değil.");
            await OlayKutusu.EkleAsync(conn, tx, new OkumaDurumuDegisti(me, kitapId, eski, null));
            await tx.CommitAsync(ct);
        }
    }

    // -------------------------------------------------------------------------
    // Review yaz / düzenle (#12)
    // -------------------------------------------------------------------------

    /// <summary>Review yaz veya düzenle. reading.review.created / reading.review.updated.</summary>
    public async Task ReviewKaydetAsync(int me, int kitapId, short puan, string? metin, CancellationToken ct = default)
    {
        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn) await using (tx)
        {
            await ReviewUpsertAsync(conn, tx, me, kitapId, puan, metin);
            await tx.CommitAsync(ct);
        }
    }

    // -------------------------------------------------------------------------
    // 1. Kitabı bitir ve değerlendir
    //    BEGIN
    //      okuma_durumu → 'bitirildi' (yoksa eklenir)
    //      review INSERT (varsa UPDATE)       ── trigger: kitap.ortalama_puan
    //      olay_kutusu: status.changed + review.created/updated
    //    COMMIT
    // -------------------------------------------------------------------------
    public async Task<BitirSonucu> BitirVeDegerlendirAsync(
        int me, int kitapId, short puan, string? metin, DateOnly? bitisTarihi, CancellationToken ct = default)
    {
        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn) await using (tx)
        {
            if (await conn.ExecuteScalarAsync<int?>(
                    "SELECT 1 FROM kitap WHERE kitap_id = @kitapId", new { kitapId }, tx) is null)
                throw new IslemHatasi(StatusCodes.Status404NotFound, "Kitap bulunamadı.");

            var eskiDurum = await EskiDurumAsync(conn, tx, me, kitapId);

            // Başlama tarihi korunur. Bitiş: verilen > (zaten bitmişse) mevcut > bugün.
            // Bitiş < başlama ise ck_okuma_durumu_tarih_sira hata verir → ROLLBACK.
            await conn.ExecuteAsync(
                """
                INSERT INTO okuma_durumu AS od (kullanici_id, kitap_id, durum, bitis_tarihi)
                VALUES (@me, @kitapId, 'bitirildi', COALESCE(@bitis::date, current_date))
                ON CONFLICT (kullanici_id, kitap_id) DO UPDATE SET
                    durum        = 'bitirildi',
                    bitis_tarihi = COALESCE(@bitis::date,
                                            CASE WHEN od.durum = 'bitirildi' THEN od.bitis_tarihi END,
                                            current_date)
                """, new { me, kitapId, bitis = bitisTarihi }, tx);
            await hata.AdimAsync(Adimlar.Raf, conn, tx, ct);

            await ReviewUpsertAsync(conn, tx, me, kitapId, puan, metin);
            if (eskiDurum != "bitirildi")
                await OlayKutusu.EkleAsync(conn, tx, new OkumaDurumuDegisti(me, kitapId, eskiDurum, "bitirildi"));
            await hata.AdimAsync(Adimlar.Review, conn, tx, ct);

            var ortalama = await OrtalamaAsync(conn, tx, kitapId);
            await hata.AdimAsync(Adimlar.Ortalama, conn, tx, ct);

            await tx.CommitAsync(ct);
            return new BitirSonucu(ortalama);
        }
    }

    // -------------------------------------------------------------------------
    // 2. Review sil (okuyucu kendi review'unu, yönetici herhangi birini)
    //    BEGIN
    //      review satırını kilitle
    //      review_begeni DELETE
    //      review DELETE                      ── trigger: kitap.ortalama_puan
    //      olay_kutusu: review.deleted
    //    COMMIT
    // Beğeniler FK'deki CASCADE'e bırakılmadan açıkça silinir: senaryonun adımları görünür olur.
    // -------------------------------------------------------------------------
    public Task<ReviewSilSonucu> KendiReviewunuSilAsync(int me, int kitapId, CancellationToken ct = default) =>
        ReviewSilAsync(
            """
            SELECT review_id, kullanici_id, kitap_id, puan FROM review
             WHERE kullanici_id = @me AND kitap_id = @kitapId FOR UPDATE
            """,
            new { me, kitapId }, silenYonetici: null, ct);

    public Task<ReviewSilSonucu> ModerasyonlaSilAsync(int reviewId, int? yoneticiId = null, CancellationToken ct = default) =>
        ReviewSilAsync(
            "SELECT review_id, kullanici_id, kitap_id, puan FROM review WHERE review_id = @reviewId FOR UPDATE",
            new { reviewId }, yoneticiId, ct);

    private async Task<ReviewSilSonucu> ReviewSilAsync(string bulSql, object bulParam, int? silenYonetici, CancellationToken ct)
    {
        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn) await using (tx)
        {
            // Kilit: silme sürerken aynı review'a beğeni eklenemez / review düzenlenemez.
            var bulunan = (await conn.QueryAsync<(int ReviewId, int KullaniciId, int KitapId, short Puan)>(
                bulSql, bulParam, tx)).ToList();
            if (bulunan.Count == 0)
                throw new IslemHatasi(StatusCodes.Status404NotFound, "Review bulunamadı.");
            var r = bulunan[0];

            var begeni = await conn.ExecuteAsync(
                "DELETE FROM review_begeni WHERE review_id = @id", new { id = r.ReviewId }, tx);
            await hata.AdimAsync(Adimlar.Begeniler, conn, tx, ct);

            await conn.ExecuteAsync("DELETE FROM review WHERE review_id = @id", new { id = r.ReviewId }, tx);
            await OlayKutusu.EkleAsync(conn, tx, new ReviewSilindi(r.ReviewId, r.KullaniciId, r.KitapId, r.Puan, silenYonetici));
            await hata.AdimAsync(Adimlar.Review, conn, tx, ct);

            var ortalama = await OrtalamaAsync(conn, tx, r.KitapId);
            await hata.AdimAsync(Adimlar.Ortalama, conn, tx, ct);

            await tx.CommitAsync(ct);
            return new ReviewSilSonucu(r.KitapId, begeni, ortalama);
        }
    }

    // -------------------------------------------------------------------------
    // 3. Listeye ekle
    //    BEGIN
    //      okuma_listesi satırını kilitle (sahibi mi?)
    //      liste_kitap: sira >= @sira olanları bir kaydır
    //      liste_kitap INSERT
    //      okuma_durumu: kitap rafta yoksa 'TBR' INSERT (+ olay_kutusu: status.changed)
    //    COMMIT
    // -------------------------------------------------------------------------
    /// <param name="sira">1'den başlar. Verilmezse veya liste uzunluğunu aşarsa sona eklenir.</param>
    public async Task<ListeyeEkleSonucu> ListeyeEkleAsync(
        int me, int listeId, int kitapId, int? sira, CancellationToken ct = default)
    {
        if (sira < 1)
            throw new IslemHatasi(StatusCodes.Status400BadRequest, "Sıra 1 veya daha büyük olmalı.");

        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn) await using (tx)
        {
            // Liste kilidi: aynı anda iki ekleme aynı sırayı alamaz, sıralar karışmaz.
            if (await conn.ExecuteScalarAsync<int?>(
                    "SELECT 1 FROM okuma_listesi WHERE liste_id = @listeId AND kullanici_id = @me FOR UPDATE",
                    new { listeId, me }, tx) is null)
                throw new IslemHatasi(StatusCodes.Status404NotFound, "Liste bulunamadı.");

            var (adet, varMi) = await conn.QuerySingleAsync<(int, bool)>(
                """
                SELECT count(*)::int, COALESCE(bool_or(kitap_id = @kitapId), false)
                  FROM liste_kitap WHERE liste_id = @listeId
                """, new { listeId, kitapId }, tx);
            if (varMi)
                throw new IslemHatasi(StatusCodes.Status409Conflict, "Kitap zaten bu listede.");

            var yeniSira = sira is { } s && s <= adet ? s : adet + 1;

            // uq_liste_kitap_sira DEFERRABLE: kaydırma ara adımda çakışsa da deyim sonunda denetlenir.
            await conn.ExecuteAsync(
                "UPDATE liste_kitap SET sira = sira + 1 WHERE liste_id = @listeId AND sira >= @yeniSira",
                new { listeId, yeniSira }, tx);
            await hata.AdimAsync(Adimlar.Kaydir, conn, tx, ct);

            // Kitap yoksa FK hatası (23503) → ROLLBACK; yukarıdaki kaydırma da geri alınır.
            await conn.ExecuteAsync(
                "INSERT INTO liste_kitap (liste_id, kitap_id, sira) VALUES (@listeId, @kitapId, @yeniSira)",
                new { listeId, kitapId, yeniSira }, tx);
            await hata.AdimAsync(Adimlar.ListeKitap, conn, tx, ct);

            // Kitap zaten raftaysa (hangi durumda olursa olsun) dokunulmaz.
            var rafaEklendi = await conn.ExecuteAsync(
                """
                INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum) VALUES (@me, @kitapId, 'TBR')
                ON CONFLICT (kullanici_id, kitap_id) DO NOTHING
                """, new { me, kitapId }, tx) == 1;
            if (rafaEklendi)
                await OlayKutusu.EkleAsync(conn, tx, new OkumaDurumuDegisti(me, kitapId, null, "TBR"));
            await hata.AdimAsync(Adimlar.Tbr, conn, tx, ct);

            await tx.CommitAsync(ct);
            return new ListeyeEkleSonucu(yeniSira, rafaEklendi);
        }
    }

    // -------------------------------------------------------------------------

    /// <summary>Mevcut raf durumu (satır kilitlenir); rafta değilse null.</summary>
    private static Task<string?> EskiDurumAsync(NpgsqlConnection conn, DbTransaction tx, int me, int kitapId) =>
        conn.ExecuteScalarAsync<string?>(
            "SELECT durum FROM okuma_durumu WHERE kullanici_id = @me AND kitap_id = @kitapId FOR UPDATE",
            new { me, kitapId }, tx);

    /// <summary>Review INSERT / UPDATE + ilgili olay (aynı transaction).</summary>
    private static async Task ReviewUpsertAsync(NpgsqlConnection conn, DbTransaction tx, int me, int kitapId,
                                                short puan, string? metin)
    {
        var eski = (await conn.QueryAsync<(int ReviewId, short Puan)>(
            "SELECT review_id, puan FROM review WHERE kullanici_id = @me AND kitap_id = @kitapId FOR UPDATE",
            new { me, kitapId }, tx)).ToList();

        var reviewId = await conn.ExecuteScalarAsync<int>(
            """
            INSERT INTO review (kullanici_id, kitap_id, puan, metin)
            VALUES (@me, @kitapId, @puan, @metin)
            ON CONFLICT (kullanici_id, kitap_id) DO UPDATE SET puan = EXCLUDED.puan, metin = EXCLUDED.metin
            RETURNING review_id
            """, new { me, kitapId, puan, metin }, tx);

        IOlay olay = eski.Count == 0
            ? new ReviewOlusturuldu(reviewId, me, kitapId, puan)
            : new ReviewGuncellendi(reviewId, me, kitapId, eski[0].Puan, puan);
        await OlayKutusu.EkleAsync(conn, tx, olay);
    }

    private static Task<decimal?> OrtalamaAsync(NpgsqlConnection conn, DbTransaction tx, int kitapId) =>
        conn.ExecuteScalarAsync<decimal?>(
            "SELECT ortalama_puan FROM kitap WHERE kitap_id = @kitapId", new { kitapId }, tx);
}
