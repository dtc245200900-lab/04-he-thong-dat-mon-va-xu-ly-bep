using System.Text.Json;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.EntityFrameworkCore;
using Order.Contracts;
using Order.Messaging;
using OrderApi.Data;
using OrderApi.Models;
using OrderApi.GraphQL;
using OrderEntity = OrderApi.Models.Order;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RestaurantOrdering.Kitchen.Grpc;

namespace KitchenWorker;

public sealed class KitchenOrderConsumer : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly KitchenEstimator.KitchenEstimatorClient _kitchenClient;
    private readonly ILogger<KitchenOrderConsumer> _logger;

    public KitchenOrderConsumer(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        KitchenEstimator.KitchenEstimatorClient kitchenClient,
        ILogger<KitchenOrderConsumer> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _kitchenClient = kitchenClient;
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
            var body = delivery.Body.ToArray();
            OrderCreatedMessage? message;
            try
            {
                message = JsonSerializer.Deserialize<OrderCreatedMessage>(body);
            }
            catch (JsonException exception)
            {
                _logger.LogError(exception, "Rejecting malformed order-created message without requeue.");
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            if (message is null || message.OrderId <= 0)
            {
                _logger.LogError("Rejecting order-created message with no valid order ID.");
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            try
            {
                await ProcessOrderAsync(message, stoppingToken);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
                _logger.LogInformation("Finished kitchen processing for order {OrderId}.", message.OrderId);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Closing the channel requeues this unacknowledged delivery for the next worker.
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Could not process order {OrderId}; requeueing it after a short delay.", message.OrderId);
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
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
        var order = await GetOrderAsync(message.OrderId, cancellationToken);
        if (order is null || order.Status is OrderStatuses.Ready or OrderStatuses.Cancelled)
        {
            return;
        }

        if (order.Status is OrderStatuses.Processing or OrderStatuses.Pending)
        {
            if (order.EstimatedPreparationMinutes is null)
            {
                var estimate = await EstimatePreparationAsync(order, message, cancellationToken);
                await SaveEstimateAsync(order.Id, estimate, cancellationToken);
            }

            var expectedStatus = order.Status;
            var movedToPreparing = await TryTransitionAsync(
                order.Id,
                expectedStatus,
                OrderStatuses.Preparing,
                cancellationToken);
            if (!movedToPreparing)
            {
                order = await GetOrderAsync(message.OrderId, cancellationToken);
                if (order?.Status != OrderStatuses.Preparing)
                {
                    return;
                }
            }
        }
        else if (order.Status != OrderStatuses.Preparing)
        {
            return;
        }

        var delaySeconds = Math.Clamp(_configuration.GetValue("Kitchen:PreparingSeconds", 2), 0, 60);
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cancellationToken);
        await TryTransitionAsync(message.OrderId, OrderStatuses.Preparing, OrderStatuses.Ready, cancellationToken);
    }

    private async Task<OrderEntity?> GetOrderAsync(int orderId, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Orders
            .Include(order => order.OrderDetails)
            .FirstOrDefaultAsync(order => order.Id == orderId, cancellationToken);
    }

    private async Task<EstimatePreparationReply> EstimatePreparationAsync(
        OrderEntity order,
        OrderCreatedMessage message,
        CancellationToken cancellationToken)
    {
        var items = message.Items;
        if (items is null || items.Count == 0)
        {
            items = order.OrderDetails
                .Select(detail => new OrderPreparationItem(
                    RestaurantMenu.Items.FirstOrDefault(menu => menu.Id == detail.MenuItemId)?.Category ?? "Khac",
                    detail.Quantity))
                .ToList();
        }

        var request = new EstimatePreparationRequest();
        request.Items.AddRange(items.Select(item => new OrderLine
        {
            Category = item.Category,
            Quantity = item.Quantity
        }));
        var deadlineSeconds = Math.Clamp(_configuration.GetValue("KitchenGrpc:DeadlineSeconds", 2), 1, 60);
        return await _kitchenClient.EstimatePreparationAsync(
            request,
            deadline: DateTime.UtcNow.AddSeconds(deadlineSeconds),
            cancellationToken: cancellationToken);
    }

    private async Task SaveEstimateAsync(
        int orderId,
        EstimatePreparationReply estimate,
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders.FirstOrDefaultAsync(item => item.Id == orderId, cancellationToken);
        if (order is null || order.Status is OrderStatuses.Cancelled or OrderStatuses.Ready)
        {
            return;
        }

        order.EstimatedPreparationMinutes = estimate.EstimatedPreparationMinutes;
        order.KitchenNote = estimate.KitchenNote;
        order.KitchenService = estimate.KitchenService;
        await db.SaveChangesAsync(cancellationToken);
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
