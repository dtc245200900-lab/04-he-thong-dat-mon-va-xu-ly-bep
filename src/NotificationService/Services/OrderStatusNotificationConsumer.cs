using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using NotificationService.Hubs;
using Order.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace NotificationService.Services;

public sealed class OrderStatusNotificationConsumer : BackgroundService
{
    private readonly IHubContext<OrderHub> _hubContext;
    private readonly IConfiguration _configuration;
    private readonly ILogger<OrderStatusNotificationConsumer> _logger;

    public OrderStatusNotificationConsumer(
        IHubContext<OrderHub> hubContext,
        IConfiguration configuration,
        ILogger<OrderStatusNotificationConsumer> logger)
    {
        _hubContext = hubContext;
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
                _logger.LogError(exception, "Notification service lost its RabbitMQ connection; retrying shortly.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = _configuration["RabbitMq:HostName"] ?? "localhost",
            Port = _configuration.GetValue("RabbitMq:Port", 5672),
            UserName = _configuration["RabbitMq:UserName"] ?? "orderapp",
            Password = _configuration["RabbitMq:Password"] ?? "orderapp-dev-password",
            VirtualHost = _configuration["RabbitMq:VirtualHost"] ?? "/",
            AutomaticRecoveryEnabled = true,
            ClientProvidedName = "restaurant-ordering:notification-consumer"
        };

        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.QueueDeclareAsync(
            queue: OrderQueues.OrderStatusChanged,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            var body = delivery.Body.ToArray();
            OrderStatusChangedMessage? message;
            try
            {
                message = JsonSerializer.Deserialize<OrderStatusChangedMessage>(body);
            }
            catch (JsonException exception)
            {
                _logger.LogError(exception, "Discarding malformed order-status message.");
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
                return;
            }

            if (message is null || message.OrderId <= 0)
            {
                _logger.LogError("Discarding order-status message with no valid order ID.");
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
                return;
            }

            try
            {
                await _hubContext.Clients
                    .Group(OrderGroups.ForOrder(message.OrderId))
                    .SendAsync(OrderEventNames.OrderStatusChanged, message, stoppingToken);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
                _logger.LogInformation("Pushed status {Status} for order {OrderId}.", message.NewStatus, message.OrderId);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Could not notify clients for order {OrderId}; requeueing.", message.OrderId);
                await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true);
            }
        };

        await channel.BasicConsumeAsync(
            queue: OrderQueues.OrderStatusChanged,
            autoAck: false,
            consumer: consumer);

        _logger.LogInformation("Notification service is consuming {Queue}.", OrderQueues.OrderStatusChanged);
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
