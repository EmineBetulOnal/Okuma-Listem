using System.Security.Claims;
using Dapper;
using Npgsql;
using OkumaListem.Shared;

namespace OkumaListem.Reading.Endpoints;

/// <summary>
/// Okuyucu uç noktalarının ortak filtresi:
///  1. İsteği yapan okuyucunun kullanici_id'sini bulur; bulamazsa 401 döner.
///  2. Veritabanı kısıt hatalarını (PostgresException) anlamlı HTTP yanıtlarına çevirir.
/// Uç noktalar kimliği <see cref="OturumUzantilari.OkuyucuId"/> ile okur.
/// </summary>
public static class Oturum
{
    private const string AnahtarItem = "okuyucu_id";

    public static async ValueTask<object?> Filtre(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        var id = await OkuyucuBulAsync(http);
        if (id is null)
            return Results.Problem(title: "Oturum açılmamış veya hesap bir okuyucu hesabı değil.",
                                   statusCode: StatusCodes.Status401Unauthorized);
        http.Items[AnahtarItem] = id.Value;

        try
        {
            return await next(ctx);
        }
        catch (PostgresException ex) when (KisitHatasi(ex) is { } sonuc)
        {
            return sonuc;
        }
    }

    internal static int OkuyucuIdItem(HttpContext http) =>
        http.Items[AnahtarItem] is int id
            ? id
            : throw new InvalidOperationException("Oturum filtresi bu uç noktada çalışmamış.");

    // JWT (#3): gateway tarafından doğrulanan token'ın "sub" claim'i = kullanici_id.
    // Geliştirme: #3 gelene kadar geçici giriş ekranındaki kullanıcı adı
    // "X-Kullanici-Adi" başlığıyla gelir ve okuyucu tablosunda aranır. Production'da kapalıdır.
    private static async Task<int?> OkuyucuBulAsync(HttpContext http)
    {
        var sub = http.User.FindFirstValue("sub") ?? http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (int.TryParse(sub, out var id))
            return id;

        var env = http.RequestServices.GetRequiredService<IHostEnvironment>();
        var ad = http.Request.Headers["X-Kullanici-Adi"].ToString();
        if (!env.IsDevelopment() || string.IsNullOrWhiteSpace(ad))
            return null;

        var db = http.RequestServices.GetRequiredService<Db>();
        await using var conn = await db.OpenAsync(http.RequestAborted);
        return await conn.ExecuteScalarAsync<int?>(
            """
            SELECT o.kullanici_id
              FROM kullanici k JOIN okuyucu o USING (kullanici_id)
             WHERE lower(k.kullanici_adi) = lower(@ad)
            """, new { ad });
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
    /// <summary>İsteği yapan okuyucunun kullanici_id'si (Oturum filtresi tarafından konur).</summary>
    public static int OkuyucuId(this HttpContext http) => Oturum.OkuyucuIdItem(http);
}
