using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting.Internal;
using OkumaListem.Shared.Olaylar;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace OkumaListem.Reading.Tests;

/// <summary>
/// Olay hattı testleri için RabbitMQ (#15).
/// * Varsayılan: Testcontainers ile geçici rabbitmq:3.13-management-alpine container'ı.
/// * OKUMA_TEST_RABBITMQ (amqp://…) verilirse o sunucu kullanılır.
/// </summary>
public sealed class RabbitFixture : IAsyncLifetime
{
    private RabbitMqContainer? _container;

    public string Adres { get; private set; } = "";
    public RabbitBaglantisi Baglanti { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var adres = Environment.GetEnvironmentVariable("OKUMA_TEST_RABBITMQ");
        if (string.IsNullOrWhiteSpace(adres))
        {
            _container = new RabbitMqBuilder("rabbitmq:3.13-management-alpine").Build();
            await _container.StartAsync();
            adres = _container.GetConnectionString();
        }
        Adres = adres;

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{RabbitBaglantisi.ConnectionStringName}"] = adres,
            })
            .Build();
        Baglanti = new RabbitBaglantisi(config, new HostingEnvironment { ApplicationName = "okuma-testleri" });
    }

    public async ValueTask DisposeAsync()
    {
        await Baglanti.DisposeAsync();
        if (_container is not null) await _container.DisposeAsync();
    }

    public async Task<IChannel> KanalAsync() =>
        await (await Baglanti.AlAsync()).CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true));
}
