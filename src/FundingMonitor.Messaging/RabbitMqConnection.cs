using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace FundingMonitor.Messaging;

public sealed class RabbitMqConnection : IAsyncDisposable
{
    private readonly SemaphoreSlim _connectionLock = new(1, 1);
    private readonly ConnectionFactory _factory;
    private IConnection? _connection;

    public RabbitMqConnection(IOptions<RabbitMqOptions> options)
    {
        var value = options.Value;
        _factory = new ConnectionFactory
        {
            HostName = value.Host,
            Port = value.Port,
            VirtualHost = value.VirtualHost,
            UserName = value.Username,
            Password = value.Password,
            // Recovery is ours: workers recreate their channel and consumer on shutdown, the publisher
            // recreates its channel, and GetAsync replaces a closed connection. The client's own
            // recovery would race with that over the same connection.
            AutomaticRecoveryEnabled = false,
            TopologyRecoveryEnabled = false,
            ClientProvidedName = "funding-monitor"
        };
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
            await _connection.DisposeAsync();

        _connectionLock.Dispose();
    }

    public async Task<IConnection> GetAsync(CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true })
            return _connection;

        await _connectionLock.WaitAsync(cancellationToken);
        try
        {
            if (_connection is not { IsOpen: true })
            {
                if (_connection is not null)
                    await _connection.DisposeAsync();

                _connection = await _factory.CreateConnectionAsync(cancellationToken);
            }

            return _connection;
        }
        finally
        {
            _connectionLock.Release();
        }
    }
}