using System.Globalization;
using System.Text;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Gebeta.Persistence;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Gebeta.Messaging;

/// <summary>Settings from the <c>Kafka</c> configuration section, used when <c>Messaging:Transport</c> is <c>Kafka</c>.</summary>
public sealed class KafkaOptions
{
    public const string Section = "Kafka";

    /// <summary>Comma-separated <c>host:port</c> of the brokers.</summary>
    public string BootstrapServers { get; set; } = "localhost:9092";

    /// <summary>Starts every topic and consumer group name, so several installations (or a demo) can share a cluster: <c>gebeta</c>, <c>gebeta_demo</c>.</summary>
    public string TopicPrefix { get; set; } = "gebeta";

    /// <summary>
    /// Partitions of each event topic Gebeta creates. 1 keeps every event of a kind in the order it was published, as with RabbitMQ; more lets
    /// several server replicas share a busy topic, and events are then ordered only within a partition.
    /// </summary>
    public int Partitions { get; set; } = 1;

    /// <summary>Copies of each partition: 1 for a single broker, 3 for a production cluster.</summary>
    public short ReplicationFactor { get; set; } = 1;

    /// <summary>How long events stay on their topics after they are read, for replay by a new consumer. Dead letters are kept 30 days longer.</summary>
    public int RetentionDays { get; set; } = 7;

    /// <summary>SASL user and password when the cluster needs them (SASL/SCRAM-SHA-512 over TLS); empty for a plain local broker.</summary>
    public string? Username { get; set; }

    public string? Password { get; set; }
}

/// <summary>The shared producer and admin client, and the names of topics and groups.</summary>
internal sealed partial class KafkaClients(IOptions<KafkaOptions> options, ILogger<KafkaClients> logger) : IDisposable
{
    private readonly HashSet<string> _known = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Lazy<IProducer<string, byte[]>> _producer = new(() => new ProducerBuilder<string, byte[]>(new ProducerConfig(Client(options.Value))
    {
        Acks = Acks.All,              // confirmed only once every in-sync replica has it
        EnableIdempotence = true,     // a retried send is not written twice
        LingerMs = 5,
    }).Build());

    private readonly Lazy<IAdminClient> _admin = new(() => new AdminClientBuilder(new AdminClientConfig(Client(options.Value))).Build());

    public KafkaOptions Options { get; } = options.Value;
    public IProducer<string, byte[]> Producer => _producer.Value;
    public IAdminClient Admin => _admin.Value;

    /// <summary>One topic per event kind: <c>gebeta.payroll.salary-slip-submitted.v1</c>.</summary>
    public string TopicFor(string routingKey) => $"{Options.TopicPrefix}.{routingKey}";

    public string RoutingKeyOf(string topic) => topic.StartsWith(Options.TopicPrefix + ".", StringComparison.Ordinal) ? topic[(Options.TopicPrefix.Length + 1)..] : topic;

    /// <summary>One consumer group per module (<c>gebeta.accounting</c>), like the module's RabbitMQ queue.</summary>
    public string GroupFor(string moduleId) => $"{Options.TopicPrefix}.{moduleId}";

    public string DeadLetterTopicFor(string moduleId) => $"{Options.TopicPrefix}.{moduleId}.dlq";

    public static ClientConfig Client(KafkaOptions o)
    {
        var config = new ClientConfig { BootstrapServers = o.BootstrapServers, ClientId = $"gebeta:{Environment.MachineName}" };
        if (!string.IsNullOrEmpty(o.Username))
        {
            (config.SecurityProtocol, config.SaslMechanism, config.SaslUsername, config.SaslPassword) =
                (SecurityProtocol.SaslSsl, SaslMechanism.ScramSha512, o.Username, o.Password);
        }

        return config;
    }

    /// <summary>
    /// Creates the topics that do not exist yet (Gebeta does not rely on the broker creating them on first use, which production clusters switch
    /// off). Unlike RabbitMQ, an event published before its consumer starts is not lost: a new consumer group reads its topics from the beginning.
    /// </summary>
    public async Task EnsureTopicsAsync(IEnumerable<string> topics, bool deadLetters = false)
    {
        var wanted = topics.Where(t => !_known.Contains(t)).Distinct(StringComparer.Ordinal).ToList();
        if (wanted.Count == 0)
        {
            return;
        }

        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            var days = Options.RetentionDays + (deadLetters ? 30 : 0);
            var specs = wanted.Where(t => !_known.Contains(t)).Select(t => new TopicSpecification
            {
                Name = t,
                NumPartitions = Math.Max(1, Options.Partitions),
                ReplicationFactor = Math.Max((short)1, Options.ReplicationFactor),
                Configs = new Dictionary<string, string> { ["retention.ms"] = TimeSpan.FromDays(days).TotalMilliseconds.ToString(CultureInfo.InvariantCulture) },
            }).ToList();
            if (specs.Count == 0)
            {
                return;
            }

            try
            {
                await Admin.CreateTopicsAsync(specs).ConfigureAwait(false);
                var names = string.Join(", ", specs.Select(s => s.Name));
                LogTopicsCreated(logger, names);
            }
            catch (CreateTopicsException ex) when (ex.Results.All(r => r.Error.Code is ErrorCode.NoError or ErrorCode.TopicAlreadyExists))
            {
                // another replica created them first
            }

            foreach (var s in specs)
            {
                _known.Add(s.Name);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose()
    {
        if (_producer.IsValueCreated)
        {
            _producer.Value.Flush(TimeSpan.FromSeconds(10));
            _producer.Value.Dispose();
        }

        if (_admin.IsValueCreated)
        {
            _admin.Value.Dispose();
        }

        _lock.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Kafka topics created: {Topics}")]
    private static partial void LogTopicsCreated(ILogger logger, string topics);
}

/// <summary>Publishes outbox rows to the event's topic and waits for the broker's acknowledgement (all in-sync replicas).</summary>
internal sealed class KafkaPublisher(string moduleId, KafkaClients kafka) : IEventPublisher
{
    public async Task PublishAsync(OutboxMessage message, string? institution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var topic = kafka.TopicFor(message.RoutingKey);
        await kafka.EnsureTopicsAsync([topic]).ConfigureAwait(false);
        var headers = KafkaHeaders.For(message.Id, message.RoutingKey, moduleId);
        if (institution is not null)
        {
            headers.Add(EventHandling.InstitutionHeader, Encoding.UTF8.GetBytes(institution));
        }

        await kafka.Producer.ProduceAsync(topic, new Message<string, byte[]>
        {
            Key = message.Id.ToString(),
            Value = Encoding.UTF8.GetBytes(message.Payload),
            Timestamp = new Timestamp(message.OccurredAt),
            Headers = headers,
        }, cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask; // the producer is shared
}

internal sealed class KafkaPublisherFactory(KafkaClients kafka) : IEventPublisherFactory
{
    public IEventPublisher Create(string moduleId) => new KafkaPublisher(moduleId, kafka);
}

/// <summary>The same envelope as RabbitMQ's message properties: message id, event type and source module.</summary>
internal static class KafkaHeaders
{
    public const string MessageId = "message-id";
    public const string Type = "type";
    public const string Source = "source";
    public const string Error = "error";
    public const string OriginalTopic = "original-topic";

    public static Headers For(Guid messageId, string routingKey, string source) => new()
    {
        { MessageId, Encoding.UTF8.GetBytes(messageId.ToString()) },
        { Type, Encoding.UTF8.GetBytes(routingKey) },
        { Source, Encoding.UTF8.GetBytes(source) },
    };

    public static string? Get(Headers? headers, string key) =>
        headers is not null && headers.TryGetLastBytes(key, out var bytes) ? Encoding.UTF8.GetString(bytes) : null;
}

/// <summary>
/// Receives events for every installed module from Kafka: one consumer group per module (<c>gebeta.&lt;module&gt;</c>) subscribed to the topics
/// of the events it handles, each message handled through <see cref="EventHandling"/> (inbox, retries) and its offset committed only afterwards,
/// so a crash re-delivers rather than loses. A message still failing goes to <c>gebeta.&lt;module&gt;.dlq</c> with the error, and the module
/// moves on (a poison message must not stop the partition).
/// </summary>
internal sealed partial class KafkaConsumerService(
    IEnumerable<EventSubscription> subscriptions,
    EventHandling handling,
    KafkaClients kafka,
    IOptions<MessagingOptions> messaging,
    TimeProvider clock,
    ILogger<KafkaConsumerService> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!messaging.Value.Enabled)
        {
            return Task.CompletedTask;
        }

        // Consume blocks its thread, so each module gets a long-running thread of its own.
        var loops = subscriptions.GroupBy(s => s.ModuleId).Select(module => Task.Factory.StartNew(
            () => RunModuleAsync(module.Key, module.ToList(), stoppingToken), stoppingToken, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap()).ToList();
        return Task.WhenAll(loops);
    }

    private async Task RunModuleAsync(string moduleId, List<EventSubscription> moduleSubscriptions, CancellationToken stoppingToken)
    {
        var topics = moduleSubscriptions.Select(s => kafka.TopicFor(s.RoutingKey)).Distinct(StringComparer.Ordinal).ToList();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await kafka.EnsureTopicsAsync(topics).ConfigureAwait(false);
                await kafka.EnsureTopicsAsync([kafka.DeadLetterTopicFor(moduleId)], deadLetters: true).ConfigureAwait(false);
                using var consumer = new ConsumerBuilder<string, byte[]>(new ConsumerConfig(KafkaClients.Client(kafka.Options))
                {
                    GroupId = kafka.GroupFor(moduleId),
                    AutoOffsetReset = AutoOffsetReset.Earliest, // a new module reads what was published before it started
                    EnableAutoCommit = false,
                }).Build();
                consumer.Subscribe(topics);
                LogConsuming(logger, moduleId, topics.Count);
                try
                {
                    while (!stoppingToken.IsCancellationRequested)
                    {
                        var result = consumer.Consume(stoppingToken);
                        if (result?.Message is null)
                        {
                            continue;
                        }

                        await HandleAsync(moduleId, moduleSubscriptions, result, stoppingToken).ConfigureAwait(false);
                        consumer.Commit(result);
                    }
                }
                finally
                {
                    consumer.Close(); // leave the group cleanly so its partitions are reassigned at once
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // broker not reachable or the group rebalancing: start again
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogConsumerFailed(logger, ex, moduleId);
                await Task.Delay(TimeSpan.FromSeconds(5), clock, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleAsync(string moduleId, List<EventSubscription> moduleSubscriptions, ConsumeResult<string, byte[]> result, CancellationToken cancellationToken)
    {
        var routingKey = KafkaHeaders.Get(result.Message.Headers, KafkaHeaders.Type) ?? kafka.RoutingKeyOf(result.Topic);
        var matching = moduleSubscriptions.Where(s => s.RoutingKey == routingKey).ToList();
        if (!Guid.TryParse(KafkaHeaders.Get(result.Message.Headers, KafkaHeaders.MessageId), out var messageId) || matching.Count == 0)
        {
            await DeadLetterAsync(moduleId, result, "Not a Gebeta event this module handles (no message id, or an unknown type).", cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!await handling.HandleWithRetriesAsync(matching, routingKey, messageId, result.Message.Value ?? [], KafkaHeaders.Get(result.Message.Headers, EventHandling.InstitutionHeader), messaging.Value.MaxAttempts, cancellationToken).ConfigureAwait(false))
        {
            await DeadLetterAsync(moduleId, result, $"Failed {messaging.Value.MaxAttempts} times; see the server log for message {messageId}.", cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task DeadLetterAsync(string moduleId, ConsumeResult<string, byte[]> result, string error, CancellationToken cancellationToken)
    {
        var headers = new Headers();
        foreach (var h in result.Message.Headers ?? [])
        {
            headers.Add(h.Key, h.GetValueBytes());
        }

        headers.Add(KafkaHeaders.Error, Encoding.UTF8.GetBytes(error));
        headers.Add(KafkaHeaders.OriginalTopic, Encoding.UTF8.GetBytes(result.Topic));
        await kafka.Producer.ProduceAsync(kafka.DeadLetterTopicFor(moduleId),
            new Message<string, byte[]> { Key = result.Message.Key, Value = result.Message.Value, Headers = headers, Timestamp = result.Message.Timestamp },
            cancellationToken).ConfigureAwait(false);
        LogDeadLettered(logger, result.Topic, moduleId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Module {ModuleId} consuming {Count} Kafka topics")]
    private static partial void LogConsuming(ILogger logger, string moduleId, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kafka consumer of module {ModuleId} stopped; restarting")]
    private static partial void LogConsumerFailed(ILogger logger, Exception exception, string moduleId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message from {Topic} sent to the dead letters of module {ModuleId}")]
    private static partial void LogDeadLettered(ILogger logger, string topic, string moduleId);
}

internal sealed class KafkaHealthCheck(KafkaClients kafka, IOptions<MessagingOptions> messaging) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!messaging.Value.Enabled)
        {
            return Task.FromResult(HealthCheckResult.Healthy("Messaging is disabled."));
        }

        try
        {
            var metadata = kafka.Admin.GetMetadata(TimeSpan.FromSeconds(5));
            return Task.FromResult(metadata.Brokers.Count > 0 ? HealthCheckResult.Healthy($"{metadata.Brokers.Count} broker(s)") : HealthCheckResult.Unhealthy("No Kafka broker answered."));
        }
#pragma warning disable CA1031 // a health check reports any failure
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Kafka is not reachable.", ex));
        }
    }
}
