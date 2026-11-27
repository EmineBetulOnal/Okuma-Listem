using System.Security.Claims;
using Dapper;
using Npgsql;
using OkumaListem.Reading.Islemler;
using OkumaListem.Shared;

namespace OkumaListem.Reading.Endpoints;

/// <summary>
/// Uç noktaların ortak filtreleri:
///  1. İsteği yapan kullanıcının kullanici_id'sini bulur ve rolünü denetler
///     (<see cref="Filtre"/>: okuyucu, <see cref="YoneticiFiltre"/>: yönetici); bulamazsa 401, rol tutmazsa 403.
///  2. Veritabanı kısıt hatalarını (PostgresException) ve <see cref="IslemHatasi"/>'nı anlamlı HTTP yanıtlarına çevirir.
/// Uç noktalar kimliği <see cref="OturumUzantilari.OkuyucuId"/> / <see cref="OturumUzantilari.YoneticiId"/> ile okur.
/// </summary>
public static class Oturum
{
    private const string OkuyucuItem = "okuyucu_id";
    private const string YoneticiItem = "yonetici_id";

    private enum Rol { Okuyucu, Yonetici }

    public static ValueTask<object?> Filtre(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next) =>
        CalistirAsync(ctx, next, Rol.Okuyucu);

    public static ValueTask<object?> YoneticiFiltre(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next) =>
        CalistirAsync(ctx, next, Rol.Yonetici);

    private static async ValueTask<object?> CalistirAsync(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next, Rol rol)
    {
        var http = ctx.HttpContext;
        var kullanici = await KullaniciBulAsync(http);
        if (kullanici is null)
            return Results.Problem(title: "Oturum açılmamış.", statusCode: StatusCodes.Status401Unauthorized);

        var (id, yonetici) = kullanici.Value;
        if (rol == Rol.Yonetici && !yonetici)
            return Results.Problem(title: "Bu işlem için yönetici hesabı gerekir.", statusCode: StatusCodes.Status403Forbidden);
        if (rol == Rol.Okuyucu && yonetici)
            return Results.Problem(title: "Bu işlem için okuyucu hesabı gerekir.", statusCode: StatusCodes.Status403Forbidden);
        http.Items[rol == Rol.Yonetici ? YoneticiItem : OkuyucuItem] = id;

        try
        {
            return await next(ctx);
        }
        catch (IslemHatasi ex)
        {
            return Results.Problem(title: ex.Message, statusCode: ex.DurumKodu);
        }
        catch (PostgresException ex) when (KisitHatasi(ex) is { } sonuc)
        {
            return sonuc;
        }
    }

    internal static int Item(HttpContext http, bool yonetici) =>
        http.Items[yonetici ? YoneticiItem : OkuyucuItem] is int id
            ? id
            : throw new InvalidOperationException("Oturum filtresi bu uç noktada çalışmamış.");

    // JWT (#3): gateway tarafından doğrulanan token'ın "sub" claim'i = kullanici_id.
    // Geliştirme: #3 gelene kadar geçici giriş ekranındaki kullanıcı adı
    // "X-Kullanici-Adi" başlığıyla gelir ve kullanici tablosunda aranır. Production'da kapalıdır.
    // Her iki durumda da rol veritabanından okunur (ayrık özelleşme: okuyucu XOR yonetici, #2).
    private static async Task<(int Id, bool Yonetici)?> KullaniciBulAsync(HttpContext http)
    {
        const string Select =
            """
            SELECT k.kullanici_id,
                   EXISTS (SELECT 1 FROM yonetici y WHERE y.kullanici_id = k.kullanici_id) AS yonetici,
                   EXISTS (SELECT 1 FROM okuyucu  o WHERE o.kullanici_id = k.kullanici_id) AS okuyucu
              FROM kullanici k
            """;

        var sub = http.User.FindFirstValue("sub") ?? http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        string sql;
        object param;
        if (int.TryParse(sub, out var id))
        {
            (sql, param) = (Select + " WHERE k.kullanici_id = @id", new { id });
        }
        else
        {
            var env = http.RequestServices.GetRequiredService<IHostEnvironment>();
            var ad = http.Request.Headers["X-Kullanici-Adi"].ToString();
            if (!env.IsDevelopment() || string.IsNullOrWhiteSpace(ad))
                return null;
            (sql, param) = (Select + " WHERE lower(k.kullanici_adi) = lower(@ad)", new { ad });
        }

        var db = http.RequestServices.GetRequiredService<Db>();
        await using var conn = await db.OpenAsync(http.RequestAborted);
        var satir = (await conn.QueryAsync<(int Id, bool Yonetici, bool Okuyucu)>(sql, param)).ToList();
        if (satir.Count == 0 || (!satir[0].Yonetici && !satir[0].Okuyucu))
            return null;
        return (satir[0].Id, satir[0].Yonetici);
    }

    private static IResult? KisitHatasi(PostgresException ex) => ex.SqlState switch
    {
        PostgresErrorCodes.ForeignKeyViolation =>
            Results.Problem(title: "Kitap bulunamadı.", statusCode: StatusCodes.Status404NotFound),
        PostgresErrorCodes.UniqueViolation =>
            Results.Problem(title: "Bu kayıt zaten var.", detail: ex.ConstraintName,
                            statusCode: StatusCodes.Status409Conflict),
        PostgresErrorCodes.CheckViolation =>
            Results.Problem(title: KisitMesajlari.GetValueOrDefault(ex.ConstraintName ?? "", "Geçersiz değer."),
                            detail: ex.ConstraintName, statusCode: StatusCodes.Status400BadRequest),
        _ => null,
    };

    // V201'deki CHECK kısıtlarının kullanıcıya gösterilecek açıklamaları.
    private static readonly Dictionary<string, string> KisitMesajlari = new()
    {
        ["ck_okuma_durumu_tarih_sira"] = "Bitiş tarihi başlama tarihinden önce olamaz.",
        ["ck_okuma_durumu_bitis"] = "Bitiş tarihi yalnızca bitirilen veya yarım bırakılan kitaplarda girilebilir.",
        ["ck_okuma_durumu_durum"] = "Geçersiz raf durumu.",
        ["ck_review_puan"] = "Puan 1 ile 5 arasında olmalı.",
        ["ck_okuma_listesi_ad"] = "Liste adı boş olamaz.",
        ["ck_liste_kitap_sira"] = "Sıra numarası pozitif olmalı.",
    };
}

public static class OturumUzantilari
{
    /// <summary>İsteği yapan okuyucunun kullanici_id'si (Oturum.Filtre tarafından konur).</summary>
    public static int OkuyucuId(this HttpContext http) => Oturum.Item(http, yonetici: false);

    /// <summary>İsteği yapan yöneticinin kullanici_id'si (Oturum.YoneticiFiltre tarafından konur).</summary>
    public static int YoneticiId(this HttpContext http) => Oturum.Item(http, yonetici: true);
}
