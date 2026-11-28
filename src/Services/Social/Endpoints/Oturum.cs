using Dapper;
using OkumaListem.Shared;

namespace OkumaListem.Social.Endpoints;

/// <summary>
/// Sosyal uç noktaların ortak filtresi:
///  1. Token'daki kullanici_id ("sub") ile kullanıcıyı bulur. Rol token'dan değil veritabanından
///     okunur (identity / reading ile aynı kural): hesap silinmişse 401, okuyucu değilse 403.
///  2. <see cref="IslemHatasi"/>'nı HTTP yanıtına çevirir.
/// </summary>
public static class Oturum
{
    private const string OkuyucuItem = "okuyucu_id";

    public static async ValueTask<object?> Filtre(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        if (http.User.KullaniciId() is not { } id)
            return Results.Problem(title: "Oturum açılmamış.", statusCode: StatusCodes.Status401Unauthorized);

        var db = http.RequestServices.GetRequiredService<Db>();
        await using (var conn = await db.OpenAsync(http.RequestAborted))
        {
            var (mevcut, okuyucu) = await conn.QuerySingleAsync<(bool, bool)>(
                """
                SELECT EXISTS (SELECT 1 FROM kullanici WHERE kullanici_id = @id),
                       EXISTS (SELECT 1 FROM okuyucu   WHERE kullanici_id = @id)
                """, new { id });
            if (!mevcut)
                return Results.Problem(title: "Hesap bulunamadı; yeniden giriş yapın.", statusCode: StatusCodes.Status401Unauthorized);
            if (!okuyucu)
                return Results.Problem(title: "Bu işlem için okuyucu hesabı gerekir.", statusCode: StatusCodes.Status403Forbidden);
        }

        http.Items[OkuyucuItem] = id;
        try
        {
            return await next(ctx);
        }
        catch (IslemHatasi ex)
        {
            return Results.Problem(title: ex.Message, statusCode: ex.DurumKodu);
        }
    }

    /// <summary>İsteği yapan okuyucunun kullanici_id'si (<see cref="Filtre"/> koyar).</summary>
    public static int OkuyucuId(this HttpContext http) =>
        http.Items[OkuyucuItem] is int id ? id : throw new InvalidOperationException("Oturum filtresi bu uç noktada çalışmamış.");
}
