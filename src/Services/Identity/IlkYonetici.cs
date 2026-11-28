using Dapper;
using Npgsql;
using OkumaListem.Shared;

namespace OkumaListem.Identity;

/// <summary>
/// Kayıt ekranı yalnızca okuyucu hesabı açar; yönetici hesabı bu sınıfla oluşturulur.
/// "IlkYonetici" ayarları (IlkYonetici__KullaniciAdi, IlkYonetici__Eposta, IlkYonetici__Sifre) verilmişse
/// ve bu kullanıcı adıyla bir hesap yoksa, servis başlarken bir yönetici hesabı açılır.
/// Hesap zaten varsa hiçbir şey değiştirilmez (şifre sıfırlanmaz).
/// </summary>
public sealed class IlkYonetici(Db db, IConfiguration config, ILogger<IlkYonetici> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var bolum = config.GetSection("IlkYonetici");
        var ad = bolum["KullaniciAdi"];
        var sifre = bolum["Sifre"];
        if (string.IsNullOrWhiteSpace(ad) || string.IsNullOrEmpty(sifre))
            return;
        var eposta = bolum["Eposta"] is { Length: > 0 } e ? e : $"{ad}@okumalistem.local";

        if ((Dogrulama.KullaniciAdi(ad) ?? Dogrulama.Eposta(eposta) ?? Dogrulama.Sifre(sifre)) is { } hata)
        {
            log.LogError("IlkYonetici ayarları geçersiz: {Hata}", hata);
            return;
        }

        // Veritabanı henüz hazır değilse birkaç kez dener (lokal çalıştırmada DB sonradan açılabilir).
        for (var deneme = 1; deneme <= 5 && !ct.IsCancellationRequested; deneme++)
        {
            try
            {
                await OlusturAsync(ad, eposta, sifre, ct);
                return;
            }
            catch (NpgsqlException ex) when (deneme < 5)
            {
                log.LogWarning("İlk yönetici oluşturulamadı (deneme {Deneme}): {Hata}", deneme, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3 * deneme), ct);
            }
        }
    }

    // kullanici + yonetici tek transaction'da (V001 tam katılım kuralı).
    private async Task OlusturAsync(string ad, string eposta, string sifre, CancellationToken ct)
    {
        var (conn, tx) = await db.BeginAsync(ct);
        await using (conn)
        await using (tx)
        {
            var id = await conn.ExecuteScalarAsync<int?>(
                """
                INSERT INTO kullanici (kullanici_adi, eposta, sifre_hash)
                VALUES (@ad, @eposta, @ozet)
                ON CONFLICT DO NOTHING
                RETURNING kullanici_id
                """,
                new { ad, eposta, ozet = Sifre.Ozetle(sifre) }, tx);

            if (id is null)
            {
                log.LogInformation("İlk yönetici '{Ad}' (veya e-postası) zaten var; değiştirilmedi.", ad);
                return;
            }

            await conn.ExecuteAsync("INSERT INTO yonetici (kullanici_id) VALUES (@id)", new { id }, tx);
            await tx.CommitAsync(ct);
            log.LogInformation("İlk yönetici hesabı oluşturuldu: {Ad}", ad);
        }
    }
}
