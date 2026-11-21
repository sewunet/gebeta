using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Gebeta.Messaging;

/// <summary>Settings from the <c>RabbitMq</c> configuration section.</summary>
public sealed class RabbitMqOptions
{
    public const string Section = "RabbitMq";

    /// <summary>When false, events stay in the outboxes and nothing is sent or received (used by some tests).</summary>
    public bool Enabled { get; set; } = true;

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string VirtualHost { get; set; } = "gebeta";
    public string Username { get; set; } = "gebeta";
    public string Password { get; set; } = string.Empty;
    public string Exchange { get; set; } = "gebeta.events";
    public string DeadLetterExchange { get; set; } = "gebeta.dlx";
    public ushort PrefetchCount { get; set; } = 10;

    /// <summary>Attempts per message before it goes to the module's dead-letter queue.</summary>
    public int MaxAttempts { get; set; } = 3;
}

/// <summary>One shared connection per process; channels are created per use.</summary>
public sealed class RabbitMqConnection(IOptions<RabbitMqOptions> options, IEnumerable<EventSubscription> subscriptions) : IAsyncDisposable
{
    private readonly List<EventSubscription> _subscriptions = subscriptions.ToList();

    private readonly SemaphoreSlim _lock = new(1, 1);
    private IConnection? _connection;
    private bool _topologyDeclared;

    public RabbitMqOptions Options { get; } = options.Value;

    public bool IsOpen => _connection?.IsOpen == true;

    public async Task<IConnection> GetAsync(CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true } open)
        {
            return open;
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_connection is { IsOpen: true } again)
            {
                return again;
            }

            var factory = new ConnectionFactory
            {
                HostName = Options.Host,
                Port = Options.Port,
                VirtualHost = Options.VirtualHost,
                UserName = Options.Username,
                Password = Options.Password,
                ClientProvidedName = $"gebeta:{Environment.MachineName}",
                AutomaticRecoveryEnabled = true,
            };
            _connection = await factory.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
            _topologyDeclared = false;
            return _connection;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Declares the events exchange (topic), the dead-letter exchange (direct), and every installed module's queue with its bindings. The outbox
    /// dispatchers call this before they publish: on a new broker (a new installation, or a new virtual host) an event published before its
    /// consumer's queue exists is unroutable and RabbitMQ drops it, so the queues must exist first, whichever background service starts first.
    /// </summary>
    public async Task EnsureTopologyAsync(IChannel channel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(channel);
        if (_topologyDeclared)
        {
            return;
        }

        await channel.ExchangeDeclareAsync(Options.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken).ConfigureAwait(false);
        await channel.ExchangeDeclareAsync(Options.DeadLetterExchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: cancellationToken).ConfigureAwait(false);
        foreach (var module in _subscriptions.GroupBy(s => s.ModuleId))
        {
            await DeclareModuleQueueAsync(channel, module.Key, module.Select(s => s.RoutingKey), cancellationToken).ConfigureAwait(false);
        }

        _topologyDeclared = true;
    }

    /// <summary>A module's quorum queue (<c>gebeta.&lt;module&gt;</c>) bound to the events it subscribes to, and its dead-letter queue.</summary>
    internal async Task DeclareModuleQueueAsync(IChannel channel, string moduleId, IEnumerable<string> routingKeys, CancellationToken cancellationToken)
    {
        var quorum = new Dictionary<string, object?> { ["x-queue-type"] = "quorum" };
        var deadLetterQueue = EventConsumerService.DeadLetterQueueFor(moduleId);
        await channel.QueueDeclareAsync(deadLetterQueue, durable: true, exclusive: false, autoDelete: false, arguments: quorum, cancellationToken: cancellationToken).ConfigureAwait(false);
        await channel.QueueBindAsync(deadLetterQueue, Options.DeadLetterExchange, moduleId, cancellationToken: cancellationToken).ConfigureAwait(false);

        var queue = EventConsumerService.QueueFor(moduleId);
        var arguments = new Dictionary<string, object?>
        {
            ["x-queue-type"] = "quorum",
            ["x-dead-letter-exchange"] = Options.DeadLetterExchange,
            ["x-dead-letter-routing-key"] = moduleId,
        };
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, arguments: arguments, cancellationToken: cancellationToken).ConfigureAwait(false);
        foreach (var routingKey in routingKeys.Distinct(StringComparer.Ordinal))
        {
            await channel.QueueBindAsync(queue, Options.Exchange, routingKey, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
        }

        _lock.Dispose();
    }
}

internal sealed class RabbitMqHealthCheck(RabbitMqConnection connection) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!connection.Options.Enabled)
        {
            return HealthCheckResult.Healthy("Messaging is disabled.");
        }

        try
        {
            await connection.GetAsync(cancellationToken).ConfigureAwait(false);
            return HealthCheckResult.Healthy();
        }
#pragma warning disable CA1031 // a health check reports any failure
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return HealthCheckResult.Unhealthy("RabbitMQ is not reachable.", ex);
        }
    }
}
