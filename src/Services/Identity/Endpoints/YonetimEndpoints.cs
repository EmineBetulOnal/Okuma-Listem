using System.Security.Claims;
using Dapper;
using OkumaListem.Shared;
using static OkumaListem.Identity.Dogrulama;

namespace OkumaListem.Identity.Endpoints;

public sealed record KullaniciOzeti(
    int KullaniciId, string KullaniciAdi, string Eposta, string? AdSoyad, string Rol,
    DateTime KayitTarihi, DateTime? SonGiris);

internal sealed record KullaniciSatiri(
    long Toplam, int KullaniciId, string KullaniciAdi, string Eposta, string? AdSoyad, string Rol,
    DateTime KayitTarihi, DateTime? SonGiris);

public sealed record KullaniciSayfasi(int Toplam, int Sayfa, int Boyut, IReadOnlyList<KullaniciOzeti> Kayitlar);

/// <summary>Yönetici: kullanıcı arama ve silme (/api/identity/yonetim/...).</summary>
public static class YonetimEndpoints
{
    public static void MapYonetimEndpoints(this RouteGroupBuilder api)
    {
        var yonetim = api.MapGroup("/yonetim/kullanicilar")
            .RequireAuthorization()
            .AddEndpointFilter(YoneticiFiltre);

        yonetim.MapGet("/", AraAsync);
        yonetim.MapDelete("/{id:int}", SilAsync);
    }

    // Rol token'dan değil veritabanından okunur (reading servisiyle aynı kural):
    // token verildikten sonra hesap silinmiş ya da rolü değişmişse yetki hemen düşer.
    private static async ValueTask<object?> YoneticiFiltre(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        if (http.User.KullaniciId() is not { } id)
            return Results.Unauthorized();

        var db = http.RequestServices.GetRequiredService<Db>();
        await using var conn = await db.OpenAsync(http.RequestAborted);
        var yonetici = await conn.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM yonetici WHERE kullanici_id = @id)", new { id });

        return yonetici
            ? await next(ctx)
            : Hata(StatusCodes.Status403Forbidden, "Bu işlem için yönetici hesabı gerekir.");
    }

    // Kullanıcı adı, e-posta veya ad soyadda arar (büyük/küçük harf duyarsız); rol ile süzülebilir.
    private static async Task<IResult> AraAsync(Db db, CancellationToken ct,
        string? ara = null, string? rol = null, int sayfa = 1, int boyut = 20)
    {
        if (rol is not (null or "" or "okuyucu" or "yonetici"))
            return Hata(StatusCodes.Status400BadRequest, "Rol 'okuyucu' ya da 'yonetici' olmalı.");
        sayfa = Math.Max(sayfa, 1);
        boyut = Math.Clamp(boyut, 1, 100);

        // ILIKE joker karakterleri (% _ \) aranan metinde düz karakter olarak ele alınır.
        var desen = Bosa(ara) is { } a
            ? "%" + a.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%"
            : null;

        await using var conn = await db.OpenAsync(ct);
        var satirlar = (await conn.QueryAsync<KullaniciSatiri>(
            """
            SELECT count(*) OVER () AS toplam,
                   k.kullanici_id, k.kullanici_adi, k.eposta, k.ad_soyad,
                   CASE WHEN y.kullanici_id IS NOT NULL THEN 'yonetici' ELSE 'okuyucu' END AS rol,
                   k.kayit_tarihi, k.son_giris
              FROM kullanici k
              LEFT JOIN yonetici y ON y.kullanici_id = k.kullanici_id
             WHERE (@desen::text IS NULL
                    OR k.kullanici_adi ILIKE @desen OR k.eposta ILIKE @desen OR k.ad_soyad ILIKE @desen)
               AND (@rol::text IS NULL
                    OR (@rol = 'yonetici') = (y.kullanici_id IS NOT NULL))
             ORDER BY lower(k.kullanici_adi)
             LIMIT @boyut OFFSET @atla
            """,
            new { desen, rol = Bosa(rol), boyut, atla = (sayfa - 1) * boyut })).ToList();

        var toplam = satirlar.Count > 0 ? (int)satirlar[0].Toplam : 0;
        var kayitlar = satirlar
            .Select(s => new KullaniciOzeti(s.KullaniciId, s.KullaniciAdi, s.Eposta, s.AdSoyad, s.Rol, s.KayitTarihi, s.SonGiris))
            .ToList();
        return Results.Ok(new KullaniciSayfasi(toplam, sayfa, boyut, kayitlar));
    }

    // Silme: kullanici satırı silinir; okuyucu ve ona bağlı tüm satırlar (takip, ilgi, hedef,
    // okuma kayıtları...) FK'lerdeki ON DELETE CASCADE ile birlikte silinir.
    // Yönetici hesapları bu ekrandan silinemez (son yöneticinin kaza ile silinmesini önler).
    private static async Task<IResult> SilAsync(int id, ClaimsPrincipal user, Db db, CancellationToken ct)
    {
        if (user.KullaniciId() == id)
            return Hata(StatusCodes.Status400BadRequest, "Kendi hesabınızı silemezsiniz.");

        await using var conn = await db.OpenAsync(ct);
        var silinen = await conn.QuerySingleOrDefaultAsync<int?>(
            """
            DELETE FROM kullanici k
             WHERE k.kullanici_id = @id
               AND NOT EXISTS (SELECT 1 FROM yonetici y WHERE y.kullanici_id = k.kullanici_id)
            RETURNING k.kullanici_id
            """,
            new { id });
        if (silinen is not null)
            return Results.NoContent();

        var mevcut = await conn.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM kullanici WHERE kullanici_id = @id)", new { id });
        return mevcut
            ? Hata(StatusCodes.Status403Forbidden, "Yönetici hesapları silinemez.")
            : Hata(StatusCodes.Status404NotFound, "Kullanıcı bulunamadı.");
    }
}
