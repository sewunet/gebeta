using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Gebeta.Messaging;

/// <summary>
/// Receives events for every installed module: one quorum queue per module (<c>gebeta.&lt;module&gt;</c>)
/// bound only to the events that module subscribes to. Each handler runs in a transaction with the
/// module's inbox, so a repeated delivery is skipped. After <c>MaxAttempts</c> failures the message goes
/// to <c>gebeta.&lt;module&gt;.dlq</c> for an administrator to inspect and replay.
/// </summary>
internal sealed partial class EventConsumerService(
    IEnumerable<EventSubscription> subscriptions,
    EventHandling handling,
    RabbitMqConnection connection,
    Microsoft.Extensions.Options.IOptions<MessagingOptions> messaging,
    TimeProvider clock,
    ILogger<EventConsumerService> logger) : BackgroundService
{
    private readonly List<IChannel> _channels = [];

    public static string QueueFor(string moduleId) => $"gebeta.{moduleId}";

    public static string DeadLetterQueueFor(string moduleId) => $"gebeta.{moduleId}.dlq";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!messaging.Value.Enabled)
        {
            return;
        }

        var byModule = subscriptions.GroupBy(s => s.ModuleId).ToList();
        if (byModule.Count == 0)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var conn = await connection.GetAsync(stoppingToken).ConfigureAwait(false);
                foreach (var module in byModule)
                {
                    await StartModuleConsumerAsync(conn, module.Key, module.ToList(), stoppingToken).ConfigureAwait(false);
                }

                return; // consumers keep running on their channels; automatic recovery reconnects them
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // broker not reachable yet: try again
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogStartFailed(logger, ex);
                await Task.Delay(TimeSpan.FromSeconds(5), clock, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    private async Task StartModuleConsumerAsync(IConnection conn, string moduleId, List<EventSubscription> moduleSubscriptions, CancellationToken cancellationToken)
    {
        var options = connection.Options;
        var channel = await conn.CreateChannelAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        _channels.Add(channel);
        await connection.EnsureTopologyAsync(channel, cancellationToken).ConfigureAwait(false);

        var queue = QueueFor(moduleId);
        await connection.DeclareModuleQueueAsync(channel, moduleId, moduleSubscriptions.Select(s => s.RoutingKey), cancellationToken).ConfigureAwait(false);

        await channel.BasicQosAsync(0, options.PrefetchCount, global: false, cancellationToken).ConfigureAwait(false);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => OnMessageAsync(channel, moduleSubscriptions, delivery, cancellationToken);
        await channel.BasicConsumeAsync(queue, autoAck: false, consumer, cancellationToken).ConfigureAwait(false);
        LogConsuming(logger, moduleId, queue, moduleSubscriptions.Count);
    }

    private async Task OnMessageAsync(IChannel channel, List<EventSubscription> moduleSubscriptions, BasicDeliverEventArgs delivery, CancellationToken cancellationToken)
    {
        var matching = moduleSubscriptions.Where(s => s.RoutingKey == delivery.RoutingKey).ToList();
        if (!Guid.TryParse(delivery.BasicProperties.MessageId, out var messageId) || matching.Count == 0)
        {
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (await handling.HandleWithRetriesAsync(matching, delivery.RoutingKey, messageId, delivery.Body.ToArray(), InstitutionOf(delivery.BasicProperties), messaging.Value.MaxAttempts, cancellationToken).ConfigureAwait(false))
        {
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, cancellationToken).ConfigureAwait(false); // to the dead-letter queue
        }
    }

    /// <summary>RabbitMQ hands text headers over as bytes.</summary>
    private static string? InstitutionOf(IReadOnlyBasicProperties properties) =>
        properties.Headers is { } headers && headers.TryGetValue(EventHandling.InstitutionHeader, out var value)
            ? value switch { byte[] bytes => System.Text.Encoding.UTF8.GetString(bytes), string text => text, _ => null }
            : null;

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        foreach (var channel in _channels)
        {
            await channel.DisposeAsync().ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Module {ModuleId} consuming {Queue} ({Count} subscriptions)")]
    private static partial void LogConsuming(ILogger logger, string moduleId, string queue, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not start event consumers; retrying")]
    private static partial void LogStartFailed(ILogger logger, Exception exception);
}
