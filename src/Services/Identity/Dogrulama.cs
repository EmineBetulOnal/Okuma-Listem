using System.Text;
using System.Text.RegularExpressions;
using Npgsql;

namespace OkumaListem.Identity;

/// <summary>
/// Girdi kontrolleri ve hata yanıtları. Kurallar V001'deki CHECK kısıtlarıyla aynıdır;
/// burada önceden kontrol edilir ki kullanıcı anlaşılır bir mesaj görsün.
/// </summary>
public static partial class Dogrulama
{
    [GeneratedRegex("^[A-Za-z0-9_.]{3,30}$")]
    private static partial Regex KullaniciAdiBicimi();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EpostaBicimi();

    public const int SifreEnAz = 8;
    public const int SifreEnCokBayt = 72; // BCrypt 72 bayttan sonrasını dikkate almaz.

    public static string? KullaniciAdi(string? deger) =>
        deger is not null && KullaniciAdiBicimi().IsMatch(deger)
            ? null
            : "Kullanıcı adı 3–30 karakter olmalı; yalnızca harf, rakam, nokta ve alt çizgi içerebilir.";

    public static string? Eposta(string? deger) =>
        deger is not null && deger.Length <= 254 && EpostaBicimi().IsMatch(deger)
            ? null
            : "Geçerli bir e-posta adresi girin.";

    public static string? Sifre(string? deger) =>
        deger is null || deger.Length < SifreEnAz
            ? $"Şifre en az {SifreEnAz} karakter olmalı."
            : Encoding.UTF8.GetByteCount(deger) > SifreEnCokBayt
                ? $"Şifre en fazla {SifreEnCokBayt} bayt olabilir."
                : null;

    public static string? EnCok(string? deger, int uzunluk, string alan) =>
        deger is not null && deger.Length > uzunluk ? $"{alan} en fazla {uzunluk} karakter olabilir." : null;

    /// <summary>Boş metni NULL'a çevirir (isteğe bağlı alanlar).</summary>
    public static string? Bosa(string? deger) => string.IsNullOrWhiteSpace(deger) ? null : deger.Trim();

    public static IResult Hata(int durum, string baslik) => Results.Problem(title: baslik, statusCode: durum);

    public static IResult? IlkHata(params string?[] hatalar) =>
        hatalar.FirstOrDefault(h => h is not null) is { } h ? Hata(StatusCodes.Status400BadRequest, h) : null;

    /// <summary>Benzersizlik ihlalini (V001'deki ux_kullanici_* indeksleri) 409 yanıtına çevirir.</summary>
    public static IResult? Cakisma(PostgresException ex) =>
        ex.SqlState != PostgresErrorCodes.UniqueViolation ? null : ex.ConstraintName switch
        {
            "ux_kullanici_kullanici_adi" => Hata(StatusCodes.Status409Conflict, "Bu kullanıcı adı alınmış."),
            "ux_kullanici_eposta" => Hata(StatusCodes.Status409Conflict, "Bu e-posta adresiyle kayıtlı bir hesap var."),
            _ => Hata(StatusCodes.Status409Conflict, "Bu kayıt zaten var."),
        };
}

/// <summary>Şifre özeti: BCrypt (V001: kullanici.sifre_hash).</summary>
public static class Sifre
{
    private const int IsFaktoru = 11;

    // Kullanıcı bulunamadığında da bir doğrulama yapılır; böylece yanıt süresinden
    // "bu kullanıcı adı var mı" bilgisi sızmaz.
    private static readonly Lazy<string> SahteOzet = new(() => BCrypt.Net.BCrypt.HashPassword("sahte-sifre", IsFaktoru));

    public static string Ozetle(string sifre) => BCrypt.Net.BCrypt.HashPassword(sifre, IsFaktoru);

    public static bool Dogrula(string sifre, string? ozet)
    {
        if (ozet is not null)
            return BCrypt.Net.BCrypt.Verify(sifre, ozet);

        BCrypt.Net.BCrypt.Verify(sifre, SahteOzet.Value);
        return false;
    }
}
