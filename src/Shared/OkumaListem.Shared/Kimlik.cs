using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace OkumaListem.Shared;

/// <summary>
/// JWT ayarları ("Jwt" bölümü; ortam değişkenleri: Jwt__Anahtar, Jwt__Yayinci, Jwt__Hedef, Jwt__Sure).
/// Token'ı identity servisi üretir; gateway ve tüm servisler aynı ayarlarla doğrular.
/// </summary>
public sealed class JwtAyarlari
{
    public const string Bolum = "Jwt";

    /// <summary>
    /// Yalnızca Development'ta, Jwt:Anahtar verilmemişse kullanılır (lokal `dotnet run` kolaylığı).
    /// Diğer ortamlarda anahtar zorunludur ve gizli tutulur (Kubernetes Secret, #5).
    /// </summary>
    internal const string GelistirmeAnahtari = "okuma-listem-GELISTIRME-anahtari-production-icin-degil-0123456789";

    public string Anahtar { get; set; } = "";
    public string Yayinci { get; set; } = "okuma-listem-identity";
    public string Hedef { get; set; } = "okuma-listem";
    public TimeSpan Sure { get; set; } = TimeSpan.FromHours(8);

    public SymmetricSecurityKey ImzaAnahtari() => new(Encoding.UTF8.GetBytes(Anahtar));

    public static JwtAyarlari Oku(IConfiguration config, IHostEnvironment env)
    {
        var ayarlar = config.GetSection(Bolum).Get<JwtAyarlari>() ?? new JwtAyarlari();
        if (string.IsNullOrWhiteSpace(ayarlar.Anahtar) && env.IsDevelopment())
            ayarlar.Anahtar = GelistirmeAnahtari;

        // HS256 için en az 256 bit anahtar gerekir.
        if (Encoding.UTF8.GetByteCount(ayarlar.Anahtar) < 32)
            throw new InvalidOperationException("Jwt:Anahtar tanımlı değil ya da 32 bayttan kısa.");
        return ayarlar;
    }
}

/// <summary>Token'daki claim adları. "sub" = kullanici_id (reading servisi de buna bakar).</summary>
public static class KimlikClaim
{
    public const string KullaniciId = "sub";
    public const string KullaniciAdi = "unique_name";
    public const string Rol = "rol";
}

public static class KimlikUzantilari
{
    /// <summary>
    /// JWT doğrulamasını ve yetkilendirmeyi ekler. Claim adları dönüştürülmez:
    /// "sub" claim'i HttpContext.User içinde de "sub" adıyla bulunur.
    /// </summary>
    public static IHostApplicationBuilder AddOkumaKimlik(this IHostApplicationBuilder builder)
    {
        var ayarlar = JwtAyarlari.Oku(builder.Configuration, builder.Environment);
        builder.Services.AddSingleton(ayarlar);

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = ayarlar.Yayinci,
                    ValidAudience = ayarlar.Hedef,
                    IssuerSigningKey = ayarlar.ImzaAnahtari(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = KimlikClaim.KullaniciAdi,
                    RoleClaimType = KimlikClaim.Rol,
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });
        builder.Services.AddAuthorization();
        return builder;
    }

    /// <summary>Token'daki kullanici_id; oturum yoksa null.</summary>
    public static int? KullaniciId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirst(KimlikClaim.KullaniciId)?.Value, out var id) ? id : null;
}
