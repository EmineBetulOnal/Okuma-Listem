using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OkumaListem.Shared;

namespace OkumaListem.Identity;

public enum Rol { Okuyucu, Yonetici }

public static class RolAdi
{
    public static string Ad(this Rol rol) => rol == Rol.Yonetici ? "yonetici" : "okuyucu";
}

/// <summary>Giriş/kayıt yanıtı: frontend token'ı saklar, rolüne göre menüyü seçer.</summary>
public sealed record GirisYaniti(string Token, DateTime GecerlilikSonu, int KullaniciId, string KullaniciAdi, string Rol);

/// <summary>HS256 imzalı JWT üretir. Claim'ler: sub (kullanici_id), unique_name, rol.</summary>
public sealed class TokenUretici(JwtAyarlari ayarlar, TimeProvider saat)
{
    private readonly JsonWebTokenHandler _handler = new();

    public GirisYaniti Uret(int kullaniciId, string kullaniciAdi, Rol rol)
    {
        var simdi = saat.GetUtcNow().UtcDateTime;
        var son = simdi + ayarlar.Sure;
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = ayarlar.Yayinci,
            Audience = ayarlar.Hedef,
            IssuedAt = simdi,
            NotBefore = simdi,
            Expires = son,
            Subject = new ClaimsIdentity(
            [
                new Claim(KimlikClaim.KullaniciId, kullaniciId.ToString()),
                new Claim(KimlikClaim.KullaniciAdi, kullaniciAdi),
                new Claim(KimlikClaim.Rol, rol.Ad()),
            ]),
            SigningCredentials = new SigningCredentials(ayarlar.ImzaAnahtari(), SecurityAlgorithms.HmacSha256),
        });
        return new GirisYaniti(token, son, kullaniciId, kullaniciAdi, rol.Ad());
    }
}
