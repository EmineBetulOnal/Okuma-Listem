using System.Data.Common;
using Dapper;
using Npgsql;
using OkumaListem.Shared;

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
/// Rapordaki üç transaction senaryosu (#13). Her biri tek bir BEGIN … COMMIT içinde çalışır:
/// bir adım başarısız olursa (DB hatası, <see cref="IslemHatasi"/> veya başka bir exception)
/// COMMIT'e ulaşılmaz, transaction dispose edilirken ROLLBACK olur ve veritabanında
/// hiçbir değişiklik kalmaz. Bu davranış tests/OkumaListem.Reading.Tests'te her adıma
/// hata enjekte edilerek gösterilir.
///
/// Kitap.ortalama_puan, review INSERT/UPDATE/DELETE'inde trigger ile (V202) aynı
/// transaction içinde yeniden hesaplanır; ROLLBACK onu da geri alır.
/// </summary>
public sealed class OkumaIslemleri(Db db, IHataNoktasi hata)
{
    // -------------------------------------------------------------------------
    // 1. Kitabı bitir ve değerlendir
    //    BEGIN
    //      okuma_durumu → 'bitirildi' (yoksa eklenir)
    //      review INSERT (varsa UPDATE)       ── trigger: kitap.ortalama_puan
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

            await conn.ExecuteAsync(
                """
                INSERT INTO review (kullanici_id, kitap_id, puan, metin)
                VALUES (@me, @kitapId, @puan, @metin)
                ON CONFLICT (kullanici_id, kitap_id) DO UPDATE SET puan = EXCLUDED.puan, metin = EXCLUDED.metin
                """, new { me, kitapId, puan, metin }, tx);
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
    //    COMMIT
    // Beğeniler FK'deki CASCADE'e bırakılmadan açıkça silinir: senaryonun adımları görünür olur.
    // -------------------------------------------------------------------------
    public Task<ReviewSilSonucu> KendiReviewunuSilAsync(int me, int kitapId, CancellationToken ct = default) =>
        ReviewSilAsync(
            "SELECT review_id, kitap_id FROM review WHERE kullanici_id = @me AND kitap_id = @kitapId FOR UPDATE",
            new { me, kitapId }, ct);

    public Task<ReviewSilSonucu> ModerasyonlaSilAsync(int reviewId, CancellationToken ct = default) =>
        ReviewSilAsync(
            "SELECT review_id, kitap_id FROM review WHERE review_id = @reviewId FOR UPDATE",
            new { reviewId }, ct);

    private async Task<ReviewSilSonucu> ReviewSilAsync(string bulSql, object bulParam, CancellationToken ct)
    {
        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn) await using (tx)
        {
            // Kilit: silme sürerken aynı review'a beğeni eklenemez / review düzenlenemez.
            var bulunan = (await conn.QueryAsync<(int ReviewId, int KitapId)>(bulSql, bulParam, tx)).ToList();
            if (bulunan.Count == 0)
                throw new IslemHatasi(StatusCodes.Status404NotFound, "Review bulunamadı.");
            var r = bulunan[0];

            var begeni = await conn.ExecuteAsync(
                "DELETE FROM review_begeni WHERE review_id = @id", new { id = r.ReviewId }, tx);
            await hata.AdimAsync(Adimlar.Begeniler, conn, tx, ct);

            await conn.ExecuteAsync("DELETE FROM review WHERE review_id = @id", new { id = r.ReviewId }, tx);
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
    //      okuma_durumu: kitap rafta yoksa 'TBR' INSERT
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
            await hata.AdimAsync(Adimlar.Tbr, conn, tx, ct);

            await tx.CommitAsync(ct);
            return new ListeyeEkleSonucu(yeniSira, rafaEklendi);
        }
    }

    private static Task<decimal?> OrtalamaAsync(NpgsqlConnection conn, DbTransaction tx, int kitapId) =>
        conn.ExecuteScalarAsync<decimal?>(
            "SELECT ortalama_puan FROM kitap WHERE kitap_id = @kitapId", new { kitapId }, tx);
}
