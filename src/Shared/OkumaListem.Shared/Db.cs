using System.Data.Common;
using Npgsql;

namespace OkumaListem.Shared;

/// <summary>
/// Ortak PostgreSQL veritabanına bağlantı açar. Bağlantı dizesi
/// "ConnectionStrings:OkumaListem" (ortam değişkeni: ConnectionStrings__OkumaListem) ayarından okunur.
/// Kullanım: await using var conn = await db.OpenAsync(ct); // Dapper ile sorgula
/// </summary>
public sealed class Db(NpgsqlDataSource dataSource)
{
    public async Task<NpgsqlConnection> OpenAsync(CancellationToken ct = default)
        => await dataSource.OpenConnectionAsync(ct);

    /// <summary>Transaction senaryoları için: bağlantı + BEGIN.</summary>
    public async Task<(NpgsqlConnection Conn, DbTransaction Tx)> BeginAsync(CancellationToken ct = default)
    {
        var conn = await dataSource.OpenConnectionAsync(ct);
        var tx = await conn.BeginTransactionAsync(ct);
        return (conn, tx);
    }
}
