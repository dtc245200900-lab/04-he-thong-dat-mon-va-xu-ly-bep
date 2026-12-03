using System.Text;
using Order.Contracts;
using RabbitMQ.Client;

namespace Order.Messaging;

/// <summary>
/// A single long-lived connection and serialized publisher channel per process.
/// Publisher confirms keep an outbox row pending until RabbitMQ acknowledges it.
/// </summary>
public sealed class RabbitMqPublisher : IAsyncDisposable
{
    private readonly RabbitMqOptions _options;
    private readonly string _clientName;
    private readonly SemaphoreSlim _channelGate = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    public RabbitMqPublisher(RabbitMqOptions options, string clientName)
    {
        _options = options;
        _clientName = clientName;
    }

    public async Task PublishAsync(
        string queueName,
        string messageId,
        string jsonPayload,
        CancellationToken cancellationToken = default)
    {
        await _channelGate.WaitAsync(cancellationToken);
        try
        {
            await EnsureChannelAsync(queueName);

            var properties = new BasicProperties
            {
                ContentType = "application/json",
                Persistent = true,
                MessageId = messageId
            };

            await _channel!.BasicPublishAsync(
                exchange: string.Empty,
                routingKey: queueName,
                mandatory: true,
                basicProperties: properties,
                body: Encoding.UTF8.GetBytes(jsonPayload),
                cancellationToken: cancellationToken);
        }
        finally
        {
            _channelGate.Release();
        }
    }

    private async Task EnsureChannelAsync(string queueName)
    {
        if (_connection is not { IsOpen: true })
        {
            if (_channel is not null)
            {
                await _channel.DisposeAsync();
                _channel = null;
            }

            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }

            var factory = new ConnectionFactory
            {
                HostName = _options.HostName,
                Port = _options.Port,
                UserName = _options.UserName,
                Password = _options.Password,
                VirtualHost = _options.VirtualHost,
                AutomaticRecoveryEnabled = true,
                ClientProvidedName = _clientName
            };

            _connection = await factory.CreateConnectionAsync();
        }

        if (_channel is not { IsOpen: true })
        {
            if (_channel is not null)
            {
                await _channel.DisposeAsync();
            }

            var channelOptions = new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true);
            _channel = await _connection!.CreateChannelAsync(channelOptions);
        }

        await _channel!.QueueDeclareAsync(
            queue: queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null);
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _channelGate.Dispose();
    }
}
