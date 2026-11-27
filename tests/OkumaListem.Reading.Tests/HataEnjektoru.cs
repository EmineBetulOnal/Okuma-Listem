using System.Data.Common;
using Dapper;
using Npgsql;
using OkumaListem.Reading.Islemler;

namespace OkumaListem.Reading.Tests;

/// <summary>
/// Hedef adım tamamlandığı anda aynı transaction içinde gerçek bir veritabanı hatası üretir
/// (SELECT 1/0 → 22012 division_by_zero). Böylece transaction "aborted" duruma düşer ve
/// COMMIT'e ulaşılmaz. Hedef null ise yalnızca geçilen adımları kaydeder.
/// </summary>
public sealed class HataEnjektoru(string? hedef = null) : IHataNoktasi
{
    public List<string> GecilenAdimlar { get; } = [];
    public bool Tetiklendi { get; private set; }

    public async Task AdimAsync(string adim, NpgsqlConnection conn, DbTransaction tx, CancellationToken ct)
    {
        GecilenAdimlar.Add(adim);
        if (adim != hedef) return;

        Tetiklendi = true;
        await conn.ExecuteAsync("SELECT 1/0", transaction: tx);
    }
}
