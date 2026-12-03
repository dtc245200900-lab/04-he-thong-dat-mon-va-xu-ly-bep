using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Order.Contracts;
using Order.Messaging;
using OrderApi.Data;
using OrderApi.Models;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace KitchenWorker;

public sealed class KitchenOrderConsumer : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<KitchenOrderConsumer> _logger;

    public KitchenOrderConsumer(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<KitchenOrderConsumer> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Kitchen worker lost its RabbitMQ connection; retrying shortly.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        var options = ReadRabbitOptions();
        var factory = new ConnectionFactory
        {
            HostName = options.HostName,
            Port = options.Port,
            UserName = options.UserName,
            Password = options.Password,
            VirtualHost = options.VirtualHost,
            AutomaticRecoveryEnabled = true,
            ClientProvidedName = "restaurant-ordering:kitchen-consumer"
        };

        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.QueueDeclareAsync(
            queue: OrderQueues.OrdersCreated,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            // RabbitMQ.Client 7 only guarantees this memory while the callback is active.
            var body = delivery.Body.ToArray();
            OrderCreatedMessage? message;

            try
            {
                message = JsonSerializer.Deserialize<OrderCreatedMessage>(body);
            }
            catch (JsonException exception)
            {
                _logger.LogError(exception, "Discarding malformed order-created message.");
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
                return;
            }

            if (message is null || message.OrderId <= 0)
            {
                _logger.LogError("Discarding order-created message with no valid order ID.");
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
                return;
            }

            try
            {
                await ProcessOrderAsync(message, stoppingToken);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
                _logger.LogInformation("Finished kitchen processing for order {OrderId}.", message.OrderId);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Could not process order {OrderId}; requeueing it.", message.OrderId);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true);
            }
        };

        await channel.BasicConsumeAsync(
            queue: OrderQueues.OrdersCreated,
            autoAck: false,
            consumer: consumer);

        _logger.LogInformation("Kitchen worker is consuming {Queue} sequentially.", OrderQueues.OrdersCreated);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }

    private async Task ProcessOrderAsync(OrderCreatedMessage message, CancellationToken cancellationToken)
    {
        var preparing = await TryTransitionAsync(message.OrderId, OrderStatuses.Pending, OrderStatuses.Preparing, cancellationToken);
        if (!preparing)
        {
            // A worker may have stopped after persisting Preparing but before finishing the delay.
            // Resume that order on redelivery. Terminal or cancelled orders are acknowledged as done.
            var currentStatus = await GetOrderStatusAsync(message.OrderId, cancellationToken);
            if (!string.Equals(currentStatus, OrderStatuses.Preparing, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        var delaySeconds = Math.Clamp(_configuration.GetValue("Kitchen:PreparingSeconds", 2), 0, 60);
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cancellationToken);

        await TryTransitionAsync(message.OrderId, OrderStatuses.Preparing, OrderStatuses.Ready, cancellationToken);
    }

    private async Task<string?> GetOrderStatusAsync(int orderId, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Orders
            .Where(order => order.Id == orderId)
            .Select(order => order.Status)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<bool> TryTransitionAsync(
        int orderId,
        string expectedStatus,
        string newStatus,
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders
            .Include(item => item.OrderDetails)
            .FirstOrDefaultAsync(item => item.Id == orderId, cancellationToken);

        if (order is null || !string.Equals(order.Status, expectedStatus, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var oldStatus = order.Status;
        order.Status = newStatus;
        var changedAt = DateTime.UtcNow;
        db.OutboxMessages.Add(new OrderOutboxMessage
        {
            MessageId = Guid.NewGuid(),
            SourceService = "KitchenWorker",
            EventName = OrderEventNames.OrderStatusChanged,
            Payload = JsonSerializer.Serialize(new OrderStatusChangedMessage(
                order.Id,
                order.CustomerName,
                oldStatus,
                newStatus,
                $"Don hang #{order.Id} da chuyen tu {oldStatus} sang {newStatus}.",
                new DateTimeOffset(DateTime.SpecifyKind(changedAt, DateTimeKind.Utc)))),
            CreatedAt = changedAt
        });

        await db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Order {OrderId}: {OldStatus} -> {NewStatus}.", orderId, oldStatus, newStatus);
        return true;
    }

    private RabbitMqOptions ReadRabbitOptions()
    {
        var options = new RabbitMqOptions();
        _configuration.GetSection("RabbitMq").Bind(options);
        return options;
    }
}
