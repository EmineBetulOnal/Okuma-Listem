using Dapper;
using Npgsql;
using OkumaListem.Shared.Olaylar;

namespace OkumaListem.Worker;

public sealed record YenilemeSonucu(DateTime YenilenmeTarihi, int SureMs);

/// <summary>Oneri_MV'yi yeniler. Testlerde hata çıkaran / sayan sahte sürümü kullanılır.</summary>
public interface IOneriYenileyici
{
    Task<YenilemeSonucu> YenileAsync(CancellationToken ct);
}

/// <summary>fn_oneri_mv_yenile() (V204, kilit: V206) çağırır.</summary>
public sealed class OneriMvYenileyici(NpgsqlDataSource dataSource) : IOneriYenileyici
{
    public async Task<YenilemeSonucu> YenileAsync(CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        var (tarih, sure) = await conn.QuerySingleAsync<(DateTime, int)>(
            new CommandDefinition("SELECT yenilenme_tarihi, sure_ms FROM fn_oneri_mv_yenile()",
                                  commandTimeout: 600, cancellationToken: ct));
        return new YenilemeSonucu(tarih, sure);
    }
}

/// <summary>
/// Bir olay öneri sonucunu değiştirebilir mi? (Skor tanımı: V203.) Değiştiremeyenler için
/// pahalı yenileme yapılmaz, mesaj yalnızca onaylanır.
/// </summary>
public static class OneriEtkisi
{
    public static bool Etkiler(IOlay olay) => olay switch
    {
        // Raftaki kitaplar önerilmez: yalnızca rafa ekleme / raftan çıkarma sonucu değiştirir.
        // Raf içinde durum değişikliği (TBR → okunuyor) değiştirmez.
        OkumaDurumuDegisti d => (d.EskiDurum is null) != (d.YeniDurum is null),
        // Yeni / silinen review hem "beğenilen kitap" kümesini hem okurun kendi review'larını değiştirir.
        ReviewOlusturuldu or ReviewSilindi => true,
        // Skor yalnızca puan >= 4 eşiğine bakar: 4 → 5 değiştirmez, 3 → 4 değiştirir.
        ReviewGuncellendi g => (g.EskiPuan >= 4) != (g.YeniPuan >= 4),
        // Benzerlik ortak ilgi türü şartına bağlı.
        IlgiDegisti => true,
        _ => false,
    };
}
