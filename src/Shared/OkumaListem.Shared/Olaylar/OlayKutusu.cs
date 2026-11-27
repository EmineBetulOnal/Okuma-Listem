using System.Data.Common;
using System.Text.Json;
using Dapper;
using Npgsql;

namespace OkumaListem.Shared.Olaylar;

/// <summary>
/// Olayı transactional outbox'a (olay_kutusu, V205) yazar. Veriyi değiştiren transaction'ın
/// içinde çağrılmalıdır: COMMIT olursa olay kesin yayınlanır, ROLLBACK olursa hiç oluşmaz.
/// RabbitMQ'ya yayını <see cref="OutboxAktarici"/> yapar.
/// </summary>
public static class OlayKutusu
{
    public static async Task<Guid> EkleAsync(NpgsqlConnection conn, DbTransaction tx, IOlay olay)
    {
        var id = Guid.CreateVersion7(); // zaman sıralı: indeks dostu, sıralama okunur
        await conn.ExecuteAsync(
            "INSERT INTO olay_kutusu (olay_id, tur, veri) VALUES (@id, @tur, @veri::jsonb)",
            new { id, tur = olay.Tur, veri = JsonSerializer.Serialize(olay, olay.GetType(), OlayJson.Secenekler) },
            tx);
        return id;
    }
}
