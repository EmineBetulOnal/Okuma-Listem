using RabbitMQ.Client;

namespace OkumaListem.Shared.Olaylar;

/// <summary>
/// RabbitMQ topolojisi (#15). Tanımlar idempotenttir: hem yayıncı (OutboxAktarici) hem worker
/// başlarken çağırır. Böylece worker hiç çalışmamış olsa bile öneri kuyruğu vardır ve
/// yayınlanan olaylar kaybolmaz, kuyrukta bekler.
///
///   okuma.events (topic) ──reading.status.changed────┐
///                        ──reading.review.*──────────┼──► oneri.yenile ──(worker)──► Oneri_MV
///                        ──social.interest.changed───┘         │  hata
///                                                              ▼
///                          oneri.yenile.retry.N (bekletme) ──► oneri.yenile   (worker, N ≤ deneme)
///                          oneri.yenile.dlq  (deneme bitti / bozuk mesaj; elle incelenir)
///
/// social.follow.changed öneriyi etkilemez; şimdilik ona bağlı kuyruk yoktur (topic exchange
/// eşleşmeyen mesajı düşürür). Sosyal akış gibi bir tüketici gelince kendi kuyruğunu bağlar.
/// </summary>
public static class Topoloji
{
    public const string Exchange = "okuma.events";

    public const string OneriKuyrugu = "oneri.yenile";
    public const string OneriDlq = "oneri.yenile.dlq";
    public static string OneriRetryKuyrugu(int deneme) => $"oneri.yenile.retry.{deneme}";

    /// <summary>Öneri kuyruğunun dinlediği routing key'ler.</summary>
    public static readonly string[] OneriBaglantilari =
    [
        OlayTurleri.OkumaDurumuDegisti,
        "reading.review.*",
        OlayTurleri.IlgiDegisti,
    ];

    public static async Task ExchangeKurAsync(IChannel ch, CancellationToken ct = default) =>
        await ch.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);

    /// <summary>Exchange + öneri kuyruğu + bağlantılar + DLQ.</summary>
    public static async Task OneriKuyruguKurAsync(IChannel ch, CancellationToken ct = default)
    {
        await ExchangeKurAsync(ch, ct);
        await ch.QueueDeclareAsync(OneriDlq, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        // Tüketici mesajı reddederse (nack, requeue: false) doğrudan DLQ'ya düşer.
        await ch.QueueDeclareAsync(OneriKuyrugu, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = OneriDlq,
            }, cancellationToken: ct);
        foreach (var anahtar in OneriBaglantilari)
            await ch.QueueBindAsync(OneriKuyrugu, Exchange, anahtar, cancellationToken: ct);
    }

    /// <summary>
    /// N. deneme için bekletme kuyruğu: tüketicisi yoktur. Mesaj kendi expiration süresi dolunca
    /// default exchange üzerinden öneri kuyruğuna geri döner. Her deneme sırasının ayrı kuyruğu
    /// olduğu için aynı kuyruktaki mesajların süresi aynıdır; öndeki mesaj arkadakini bekletmez.
    /// </summary>
    public static async Task OneriRetryKuyruguKurAsync(IChannel ch, int deneme, CancellationToken ct = default) =>
        await ch.QueueDeclareAsync(OneriRetryKuyrugu(deneme), durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = OneriKuyrugu,
            }, cancellationToken: ct);
}
