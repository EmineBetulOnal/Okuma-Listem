namespace OkumaListem.Worker;

/// <summary>
/// RabbitMQ tüketicisi için yer tutucu. Gerçek tüketim (#15 rabbitmq-worker):
/// okuma.events exchange'inden olayları alıp Oneri_MV yenileme vb. işleri yapacak.
/// </summary>
public sealed class EventConsumer(ILogger<EventConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Worker başladı (iskelet, henüz kuyruk dinlemiyor).");
        while (!stoppingToken.IsCancellationRequested)
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
    }
}
