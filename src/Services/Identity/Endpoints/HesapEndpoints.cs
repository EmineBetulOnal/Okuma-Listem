using System.Security.Claims;
using Dapper;
using Npgsql;
using OkumaListem.Shared;
using static OkumaListem.Identity.Dogrulama;

namespace OkumaListem.Identity.Endpoints;

public sealed record KayitIstegi(string? KullaniciAdi, string? Eposta, string? Sifre, string? AdSoyad);
public sealed record GirisIstegi(string? KullaniciAdi, string? Sifre);
public sealed record SifreDegistirIstegi(string? MevcutSifre, string? YeniSifre);
public sealed record ProfilIstegi(string? KullaniciAdi, string? Eposta, string? AdSoyad, string? Biyografi, bool? ProfilGizli);

public sealed record Profil(
    int KullaniciId, string KullaniciAdi, string Eposta, string? AdSoyad, string Rol,
    DateTime KayitTarihi, DateTime? SonGiris, string? Biyografi, bool? ProfilGizli);

/// <summary>Kayıt, giriş ve oturum açmış kullanıcının kendi hesabı (/api/identity/...).</summary>
public static class HesapEndpoints
{
    public static void MapHesapEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/kayit", KayitAsync);
        api.MapPost("/giris", GirisAsync);

        var ben = api.MapGroup("/ben").RequireAuthorization();
        ben.MapGet("/", ProfilAsync);
        ben.MapPut("/", ProfilGuncelleAsync);
        ben.MapPut("/sifre", SifreDegistirAsync);
    }

    // Kayıt: kullanici + okuyucu satırları TEK transaction'da eklenir. V001'deki tam katılım
    // trigger'ı (DEFERRABLE INITIALLY DEFERRED) COMMIT anında her kullanıcının bir alt sınıfı
    // olduğunu kontrol eder; okuyucu satırı eklenmeden COMMIT edilirse transaction geri alınır.
    private static async Task<IResult> KayitAsync(KayitIstegi istek, Db db, TokenUretici tokenlar, CancellationToken ct)
    {
        var adSoyad = Bosa(istek.AdSoyad);
        if (IlkHata(KullaniciAdi(istek.KullaniciAdi), Eposta(istek.Eposta), Sifre(istek.Sifre),
                    EnCok(adSoyad, 100, "Ad soyad")) is { } hata)
            return hata;

        var ozet = Identity.Sifre.Ozetle(istek.Sifre!);
        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn)
        await using (tx)
        {
            try
            {
                var id = await conn.ExecuteScalarAsync<int>(
                    """
                    INSERT INTO kullanici (kullanici_adi, eposta, sifre_hash, ad_soyad, son_giris)
                    VALUES (@KullaniciAdi, @Eposta, @ozet, @adSoyad, now())
                    RETURNING kullanici_id
                    """,
                    new { istek.KullaniciAdi, istek.Eposta, ozet, adSoyad }, tx);

                await conn.ExecuteAsync("INSERT INTO okuyucu (kullanici_id) VALUES (@id)", new { id }, tx);
                await tx.CommitAsync(ct);

                return Results.Created("/api/identity/ben", tokenlar.Uret(id, istek.KullaniciAdi!, Rol.Okuyucu));
            }
            catch (PostgresException ex) when (Cakisma(ex) is { } cakisma)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return cakisma;
            }
        }
    }

    private static async Task<IResult> GirisAsync(GirisIstegi istek, Db db, TokenUretici tokenlar, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(istek.KullaniciAdi) || string.IsNullOrEmpty(istek.Sifre))
            return Hata(StatusCodes.Status400BadRequest, "Kullanıcı adı (veya e-posta) ve şifre gerekli.");

        await using var conn = await db.OpenAsync(ct);

        // Kullanıcı adı '@' içeremediği için (V001 CHECK) bir girdi en fazla bir satırla eşleşir.
        var k = await conn.QuerySingleOrDefaultAsync<(int Id, string KullaniciAdi, string SifreHash, bool Yonetici)?>(
            """
            SELECT k.kullanici_id, k.kullanici_adi, k.sifre_hash,
                   EXISTS (SELECT 1 FROM yonetici y WHERE y.kullanici_id = k.kullanici_id) AS yonetici
              FROM kullanici k
             WHERE lower(k.kullanici_adi) = lower(@g) OR lower(k.eposta) = lower(@g)
            """,
            new { g = istek.KullaniciAdi.Trim() });

        if (!Identity.Sifre.Dogrula(istek.Sifre, k?.SifreHash) || k is not { } kullanici)
            return Hata(StatusCodes.Status401Unauthorized, "Kullanıcı adı veya şifre hatalı.");

        await conn.ExecuteAsync("UPDATE kullanici SET son_giris = now() WHERE kullanici_id = @Id", new { kullanici.Id });
        return Results.Ok(tokenlar.Uret(kullanici.Id, kullanici.KullaniciAdi, kullanici.Yonetici ? Rol.Yonetici : Rol.Okuyucu));
    }

    private static async Task<IResult> ProfilAsync(ClaimsPrincipal user, Db db, CancellationToken ct)
    {
        if (user.KullaniciId() is not { } id)
            return Results.Unauthorized();
        await using var conn = await db.OpenAsync(ct);
        return await ProfilOkuAsync(conn, id) is { } profil ? Results.Ok(profil) : OturumGecersiz();
    }

    // Profil düzenleme: kullanici (ortak alanlar) ve okuyucu (biyografi, gizlilik) aynı transaction'da güncellenir.
    private static async Task<IResult> ProfilGuncelleAsync(ProfilIstegi istek, ClaimsPrincipal user, Db db, CancellationToken ct)
    {
        if (user.KullaniciId() is not { } id)
            return Results.Unauthorized();

        var adSoyad = Bosa(istek.AdSoyad);
        var biyografi = Bosa(istek.Biyografi);
        if (IlkHata(KullaniciAdi(istek.KullaniciAdi), Eposta(istek.Eposta),
                    EnCok(adSoyad, 100, "Ad soyad"), EnCok(biyografi, 1000, "Biyografi")) is { } hata)
            return hata;

        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn)
        await using (tx)
        {
            try
            {
                var guncellenen = await conn.ExecuteAsync(
                    """
                    UPDATE kullanici
                       SET kullanici_adi = @KullaniciAdi, eposta = @Eposta, ad_soyad = @adSoyad
                     WHERE kullanici_id = @id
                    """,
                    new { istek.KullaniciAdi, istek.Eposta, adSoyad, id }, tx);
                if (guncellenen == 0)
                    return OturumGecersiz();

                // Yönetici hesabında okuyucu satırı yoktur; bu UPDATE 0 satır etkiler.
                await conn.ExecuteAsync(
                    """
                    UPDATE okuyucu
                       SET biyografi = @biyografi, profil_gizli = coalesce(@ProfilGizli, profil_gizli)
                     WHERE kullanici_id = @id
                    """,
                    new { biyografi, istek.ProfilGizli, id }, tx);

                var profil = await ProfilOkuAsync(conn, id, tx);
                await tx.CommitAsync(ct);
                return Results.Ok(profil);
            }
            catch (PostgresException ex) when (Cakisma(ex) is { } cakisma)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return cakisma;
            }
        }
    }

    private static async Task<IResult> SifreDegistirAsync(SifreDegistirIstegi istek, ClaimsPrincipal user, Db db, CancellationToken ct)
    {
        if (user.KullaniciId() is not { } id)
            return Results.Unauthorized();
        if (string.IsNullOrEmpty(istek.MevcutSifre))
            return Hata(StatusCodes.Status400BadRequest, "Mevcut şifrenizi girin.");
        if (IlkHata(Sifre(istek.YeniSifre)) is { } hata)
            return hata;

        await using var conn = await db.OpenAsync(ct);
        var ozet = await conn.QuerySingleOrDefaultAsync<string>(
            "SELECT sifre_hash FROM kullanici WHERE kullanici_id = @id", new { id });
        if (ozet is null)
            return OturumGecersiz();
        if (!Identity.Sifre.Dogrula(istek.MevcutSifre, ozet))
            return Hata(StatusCodes.Status400BadRequest, "Mevcut şifre yanlış.");

        await conn.ExecuteAsync("UPDATE kullanici SET sifre_hash = @yeni WHERE kullanici_id = @id",
            new { yeni = Identity.Sifre.Ozetle(istek.YeniSifre!), id });
        return Results.NoContent();
    }

    /// <summary>Token geçerli ama hesap silinmiş: frontend oturumu kapatır.</summary>
    private static IResult OturumGecersiz() => Hata(StatusCodes.Status401Unauthorized, "Hesap bulunamadı; yeniden giriş yapın.");

    private static Task<Profil?> ProfilOkuAsync(NpgsqlConnection conn, int id, System.Data.Common.DbTransaction? tx = null) =>
        conn.QuerySingleOrDefaultAsync<Profil?>(
            """
            SELECT k.kullanici_id, k.kullanici_adi, k.eposta, k.ad_soyad,
                   CASE WHEN y.kullanici_id IS NOT NULL THEN 'yonetici' ELSE 'okuyucu' END AS rol,
                   k.kayit_tarihi, k.son_giris, o.biyografi, o.profil_gizli
              FROM kullanici k
              LEFT JOIN okuyucu  o ON o.kullanici_id = k.kullanici_id
              LEFT JOIN yonetici y ON y.kullanici_id = k.kullanici_id
             WHERE k.kullanici_id = @id
            """,
            new { id }, tx);
}
