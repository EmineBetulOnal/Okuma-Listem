using Dapper;
using Npgsql;
using OkumaListem.Shared;

namespace OkumaListem.Catalog;

/// <summary>
/// Uç nokta filtreleri:
///  * <see cref="Filtre"/>: oturum açmış herhangi bir kullanıcı (okuyucu veya yönetici).
///  * <see cref="YoneticiFiltre"/>: yalnızca yönetici. Rol token'dan değil veritabanından okunur
///    (identity ve reading servisleriyle aynı kural): hesap silinmiş ya da rolü değişmişse yetki hemen düşer.
/// İkisi de veritabanı kısıt hatalarını (<see cref="PostgresException"/>) anlamlı HTTP yanıtlarına çevirir.
/// </summary>
public static class Oturum
{
    private const string KullaniciItem = "kullanici_id";

    public static ValueTask<object?> Filtre(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next) =>
        CalistirAsync(ctx, next, yonetici: false);

    public static ValueTask<object?> YoneticiFiltre(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next) =>
        CalistirAsync(ctx, next, yonetici: true);

    private static async ValueTask<object?> CalistirAsync(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next, bool yonetici)
    {
        var http = ctx.HttpContext;
        if (http.User.KullaniciId() is not { } id)
            return Hata(StatusCodes.Status401Unauthorized, "Oturum açılmamış.");

        var db = http.RequestServices.GetRequiredService<Db>();
        await using (var conn = await db.OpenAsync(http.RequestAborted))
        {
            var rol = await conn.QuerySingleOrDefaultAsync<(bool Var, bool Yonetici)>(
                """
                SELECT true, EXISTS (SELECT 1 FROM yonetici y WHERE y.kullanici_id = k.kullanici_id)
                  FROM kullanici k WHERE k.kullanici_id = @id
                """, new { id });
            if (!rol.Var)
                return Hata(StatusCodes.Status401Unauthorized, "Oturum açılmamış.");
            if (yonetici && !rol.Yonetici)
                return Hata(StatusCodes.Status403Forbidden, "Bu işlem için yönetici hesabı gerekir.");
        }
        http.Items[KullaniciItem] = id;

        try
        {
            return await next(ctx);
        }
        catch (PostgresException ex) when (KisitHatasi(ex) is { } sonuc)
        {
            return sonuc;
        }
    }

    /// <summary>İsteği yapan kullanıcının kullanici_id'si (filtre tarafından konur).</summary>
    public static int KullaniciId(this HttpContext http) =>
        http.Items[KullaniciItem] is int id ? id : throw new InvalidOperationException("Oturum filtresi çalışmamış.");

    public static IResult Hata(int durum, string baslik, string? ayrinti = null) =>
        Results.Problem(title: baslik, detail: ayrinti, statusCode: durum);

    public static string? Bosa(string? deger) => string.IsNullOrWhiteSpace(deger) ? null : deger.Trim();

    /// <summary>ILIKE deseni: joker karakterler (% _ \) aranan metinde düz karakter sayılır.</summary>
    public static string? Desen(string? ara) =>
        Bosa(ara) is { } a ? "%" + a.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%" : null;

    // Silme sırasındaki RESTRICT hataları uç noktalarda (bağımlı kayıt sayılarıyla) ayrıca ele alınır;
    // buraya yalnızca ekleme/güncellemedeki hatalar düşer.
    private static IResult? KisitHatasi(PostgresException ex) => ex.SqlState switch
    {
        PostgresErrorCodes.UniqueViolation =>
            Hata(StatusCodes.Status409Conflict, Mesaj(ex.ConstraintName, "Bu kayıt zaten var."), ex.ConstraintName),
        PostgresErrorCodes.ForeignKeyViolation =>
            Hata(StatusCodes.Status400BadRequest, Mesaj(ex.ConstraintName, "Bağlı kayıt bulunamadı."), ex.ConstraintName),
        PostgresErrorCodes.CheckViolation =>
            Hata(StatusCodes.Status400BadRequest, Mesaj(ex.ConstraintName, "Geçersiz değer."), ex.ConstraintName),
        PostgresErrorCodes.NotNullViolation =>
            Hata(StatusCodes.Status400BadRequest, $"Zorunlu alan boş: {ex.ColumnName}.", ex.ColumnName),
        PostgresErrorCodes.StringDataRightTruncation =>
            Hata(StatusCodes.Status400BadRequest, "Bir alan izin verilenden uzun."),
        _ => null,
    };

    private static string Mesaj(string? kisit, string varsayilan) =>
        KisitMesajlari.GetValueOrDefault(kisit ?? "", varsayilan);

    // V101'deki kısıtların kullanıcıya gösterilecek açıklamaları.
    private static readonly Dictionary<string, string> KisitMesajlari = new()
    {
        ["uq_kitap_isbn"] = "Bu ISBN ile kayıtlı başka bir kitap var.",
        ["ux_yayinevi_ad"] = "Bu adla bir yayınevi zaten var.",
        ["ux_tur_ad"] = "Bu adla bir tür zaten var.",
        ["kitap_yazar_pkey"] = "Aynı yazar bir kitaba iki kez eklenemez.",
        ["kitap_tur_pkey"] = "Aynı tür bir kitaba iki kez eklenemez.",
        ["kitap_yayinevi_id_fkey"] = "Seçilen yayınevi bulunamadı.",
        ["kitap_yazar_yazar_id_fkey"] = "Seçilen yazarlardan biri bulunamadı.",
        ["kitap_tur_tur_id_fkey"] = "Seçilen türlerden biri bulunamadı.",
        ["ck_kitap_baslik"] = "Kitap başlığı boş olamaz.",
        ["ck_kitap_isbn"] = "ISBN 10 haneli ya da 978/979 ile başlayan 13 haneli olmalı.",
        ["ck_kitap_yayin_yili"] = "Yayın yılı geçersiz.",
        ["ck_kitap_sayfa_sayisi"] = "Sayfa sayısı pozitif olmalı.",
        ["ck_yazar_ad_soyad"] = "Yazar adı boş olamaz.",
        ["ck_yazar_dogum_yili"] = "Doğum yılı geçersiz.",
        ["ck_yayinevi_ad"] = "Yayınevi adı boş olamaz.",
        ["ck_tur_ad"] = "Tür adı boş olamaz.",
    };
}
