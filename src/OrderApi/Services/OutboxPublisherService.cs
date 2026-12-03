using Microsoft.EntityFrameworkCore;
using Order.Contracts;
using Order.Messaging;
using OrderApi.Data;

namespace OrderApi.Services;

/// <summary>
/// Publishes committed outbox rows and marks them only after RabbitMQ confirms.
/// A crash between publish and mark can redeliver, so consumers are idempotent.
/// </summary>
public sealed class OutboxPublisherService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RabbitMqPublisher _publisher;
    private readonly IConfiguration _configuration;
    private readonly ILogger<OutboxPublisherService> _logger;

    public OutboxPublisherService(
        IServiceScopeFactory scopeFactory,
        RabbitMqPublisher publisher,
        IConfiguration configuration,
        ILogger<OutboxPublisherService> logger)
    {
        _scopeFactory = scopeFactory;
        _publisher = publisher;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var sourceService = _configuration["OutboxPublisher:SourceService"] ?? "OrderApi";

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var message = await db.OutboxMessages
                    .Where(item => item.SourceService == sourceService && item.PublishedAt == null)
                    .OrderBy(item => item.Id)
                    .FirstOrDefaultAsync(stoppingToken);

                if (message is null)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(400), stoppingToken);
                    continue;
                }

                var queue = message.EventName switch
                {
                    OrderEventNames.OrderCreated => OrderQueues.OrdersCreated,
                    OrderEventNames.OrderStatusChanged => OrderQueues.OrderStatusChanged,
                    _ => throw new InvalidOperationException(
                        $"Outbox event '{message.EventName}' has no queue mapping.")
                };

                await _publisher.PublishAsync(
                    queue,
                    message.MessageId.ToString("N"),
                    message.Payload,
                    stoppingToken);

                message.PublishedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(stoppingToken);
                _logger.LogInformation(
                    "Published outbox event {EventName} ({MessageId}) to {Queue}",
                    message.EventName,
                    message.MessageId,
                    queue);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception,
                    "Outbox publisher could not reach RabbitMQ or store a confirmation; retrying.");
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
        }
    }
}
