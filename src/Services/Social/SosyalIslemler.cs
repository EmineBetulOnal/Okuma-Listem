using Dapper;
using OkumaListem.Shared;
using OkumaListem.Shared.Olaylar;

namespace OkumaListem.Social;

/// <summary>Kullanıcıya gösterilecek hata (400 / 404). Transaction geri alınır.</summary>
public sealed class IslemHatasi(int durumKodu, string baslik) : Exception(baslik)
{
    public int DurumKodu { get; } = durumKodu;
}

/// <summary>
/// Sosyal veriyi değiştiren işlemler: takip, ilgi türleri, yıllık okuma hedefi.
///
/// Takip ve ilgi değişiklikleri olay üretir (#15). Olay, veriyi değiştiren transaction'ın
/// içinde olay kutusuna yazılır: COMMIT olursa kesin yayınlanır, ROLLBACK olursa hiç oluşmaz.
/// Değişiklik yoksa (zaten takip ediliyor, zaten ilgi türü) olay yazılmaz; böylece aynı isteğin
/// tekrarı öneri yenilemesini gereksiz yere tetiklemez.
/// </summary>
public sealed class SosyalIslemler(Db db)
{
    // -------------------------------------------------------------------------
    // Takip
    // -------------------------------------------------------------------------

    /// <summary>Takip et. Yeni takipse true ve social.follow.changed (Takip = true).</summary>
    public async Task<bool> TakipEtAsync(int me, int hedefId, CancellationToken ct = default)
    {
        if (me == hedefId)
            throw new IslemHatasi(StatusCodes.Status400BadRequest, "Kendinizi takip edemezsiniz.");

        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn) await using (tx)
        {
            // Yalnızca okuyucular takip edilebilir (takip.takip_edilen_id → okuyucu FK'si).
            var okuyucu = await conn.ExecuteScalarAsync<bool>(
                "SELECT EXISTS (SELECT 1 FROM okuyucu WHERE kullanici_id = @hedefId)", new { hedefId }, tx);
            if (!okuyucu)
                throw new IslemHatasi(StatusCodes.Status404NotFound, "Kullanıcı bulunamadı.");

            var eklenen = await conn.ExecuteAsync(
                """
                INSERT INTO takip (takip_eden_id, takip_edilen_id) VALUES (@me, @hedefId)
                ON CONFLICT DO NOTHING
                """, new { me, hedefId }, tx);

            if (eklenen > 0)
                await OlayKutusu.EkleAsync(conn, tx, new TakipDegisti(me, hedefId, Takip: true));
            await tx.CommitAsync(ct);
            return eklenen > 0;
        }
    }

    /// <summary>Takibi bırak. Takip varsa true ve social.follow.changed (Takip = false).</summary>
    public async Task<bool> TakibiBirakAsync(int me, int hedefId, CancellationToken ct = default)
    {
        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn) await using (tx)
        {
            var silinen = await conn.ExecuteAsync(
                "DELETE FROM takip WHERE takip_eden_id = @me AND takip_edilen_id = @hedefId",
                new { me, hedefId }, tx);

            if (silinen > 0)
                await OlayKutusu.EkleAsync(conn, tx, new TakipDegisti(me, hedefId, Takip: false));
            await tx.CommitAsync(ct);
            return silinen > 0;
        }
    }

    // -------------------------------------------------------------------------
    // İlgi türleri
    // -------------------------------------------------------------------------

    /// <summary>İlgi türü ekle. Yeni eklendiyse true ve social.interest.changed (öneriyi yeniler).</summary>
    public async Task<bool> IlgiEkleAsync(int me, int turId, CancellationToken ct = default)
    {
        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn) await using (tx)
        {
            var tur = await conn.ExecuteScalarAsync<bool>(
                "SELECT EXISTS (SELECT 1 FROM tur WHERE tur_id = @turId)", new { turId }, tx);
            if (!tur)
                throw new IslemHatasi(StatusCodes.Status404NotFound, "Tür bulunamadı.");

            var eklenen = await conn.ExecuteAsync(
                """
                INSERT INTO kullanici_ilgi (kullanici_id, tur_id) VALUES (@me, @turId)
                ON CONFLICT DO NOTHING
                """, new { me, turId }, tx);

            if (eklenen > 0)
                await OlayKutusu.EkleAsync(conn, tx, new IlgiDegisti(me, turId, Eklendi: true));
            await tx.CommitAsync(ct);
            return eklenen > 0;
        }
    }

    /// <summary>İlgi türünü çıkar. Varsa true ve social.interest.changed (Eklendi = false).</summary>
    public async Task<bool> IlgiCikarAsync(int me, int turId, CancellationToken ct = default)
    {
        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn) await using (tx)
        {
            var silinen = await conn.ExecuteAsync(
                "DELETE FROM kullanici_ilgi WHERE kullanici_id = @me AND tur_id = @turId", new { me, turId }, tx);

            if (silinen > 0)
                await OlayKutusu.EkleAsync(conn, tx, new IlgiDegisti(me, turId, Eklendi: false));
            await tx.CommitAsync(ct);
            return silinen > 0;
        }
    }

    // -------------------------------------------------------------------------
    // Yıllık okuma hedefi (okuma_hedefi, V001). İlerleme saklanmaz; istatistikte hesaplanır.
    // -------------------------------------------------------------------------

    public async Task HedefKoyAsync(int me, int yil, int? hedefKitap, int? hedefSayfa, CancellationToken ct = default)
    {
        // Kurallar ck_okuma_hedefi_* kısıtlarıyla aynı; burada anlaşılır mesaj için önceden bakılır.
        if (yil is < 2000 or > 2100)
            throw new IslemHatasi(StatusCodes.Status400BadRequest, "Yıl 2000 ile 2100 arasında olmalı.");
        if (hedefKitap is null && hedefSayfa is null)
            throw new IslemHatasi(StatusCodes.Status400BadRequest, "Kitap ya da sayfa hedefinden en az biri girilmeli.");
        if (hedefKitap <= 0 || hedefSayfa <= 0)
            throw new IslemHatasi(StatusCodes.Status400BadRequest, "Hedef pozitif bir sayı olmalı.");

        await using var conn = await db.OpenAsync(ct);
        await conn.ExecuteAsync(
            """
            INSERT INTO okuma_hedefi (kullanici_id, yil, hedef_kitap, hedef_sayfa)
            VALUES (@me, @yil, @hedefKitap, @hedefSayfa)
            ON CONFLICT (kullanici_id, yil) DO UPDATE
               SET hedef_kitap = EXCLUDED.hedef_kitap, hedef_sayfa = EXCLUDED.hedef_sayfa
            """, new { me, yil = (short)yil, hedefKitap, hedefSayfa });
    }

    public async Task<bool> HedefSilAsync(int me, int yil, CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        return await conn.ExecuteAsync(
            "DELETE FROM okuma_hedefi WHERE kullanici_id = @me AND yil = @yil", new { me, yil = (short)yil }) > 0;
    }
}
