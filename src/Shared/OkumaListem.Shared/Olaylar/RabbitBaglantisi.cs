using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;

namespace OkumaListem.Shared.Olaylar;

/// <summary>
/// Uygulama başına tek RabbitMQ bağlantısı (bağlantı pahalıdır, kanallar ucuzdur).
/// Adres: ConnectionStrings:RabbitMq (ör. amqp://okuma:okuma@rabbitmq:5672).
/// İlk kullanımda açılır; kopan bağlantıyı istemci kütüphanesi kendisi yeniden kurar
/// (automatic recovery). İlk bağlantı kurulamazsa çağıran bir süre sonra yeniden dener.
/// </summary>
public sealed class RabbitBaglantisi(IConfiguration config, IHostEnvironment env) : IAsyncDisposable
{
    public const string ConnectionStringName = "RabbitMq";

    private readonly SemaphoreSlim _kilit = new(1, 1);
    private IConnection? _baglanti;

    public async Task<IConnection> AlAsync(CancellationToken ct = default)
    {
        if (_baglanti is { IsOpen: true }) return _baglanti;

        await _kilit.WaitAsync(ct);
        try
        {
            if (_baglanti is { IsOpen: true }) return _baglanti;
            if (_baglanti is not null) await _baglanti.DisposeAsync();

            var adres = config.GetConnectionString(ConnectionStringName)
                        ?? throw new InvalidOperationException($"ConnectionStrings:{ConnectionStringName} tanımlı değil.");
            var factory = new ConnectionFactory
            {
                Uri = new Uri(adres),
                ClientProvidedName = env.ApplicationName, // RabbitMQ panelinde bağlantının adı
                AutomaticRecoveryEnabled = true,
            };
            _baglanti = await factory.CreateConnectionAsync(ct);
            return _baglanti;
        }
        finally
        {
            _kilit.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_baglanti is not null) await _baglanti.DisposeAsync();
        _kilit.Dispose();
    }
}
