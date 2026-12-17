using System.Text.Json;
using Gebeta.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gebeta.Messaging;

/// <summary>
/// What every transport does with a message it receives for a module, so RabbitMQ and Kafka behave alike: each matching handler runs in a
/// transaction with the module's inbox (a repeated delivery is skipped), with up to <see cref="MessagingOptions.MaxAttempts"/> attempts and a short
/// back-off. The transport then acknowledges the message, or sends it to the module's dead letters.
/// </summary>
internal sealed partial class EventHandling(IServiceScopeFactory scopes, TimeProvider clock, ILogger<EventHandling> logger)
{
    /// <summary>True when every matching handler succeeded (or had already handled it); false when the message must go to the dead letters.</summary>
    public async Task<bool> HandleWithRetriesAsync(IReadOnlyList<EventSubscription> matching, string routingKey, Guid messageId, ReadOnlyMemory<byte> body, int maxAttempts,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                foreach (var subscription in matching)
                {
                    await HandleAsync(subscription, messageId, body, cancellationToken).ConfigureAwait(false);
                }

                return true;
            }
#pragma warning disable CA1031 // handler failures are retried, then dead-lettered
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                LogHandlerFailed(logger, ex, routingKey, messageId, attempt);
                if (attempt >= maxAttempts)
                {
                    return false;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), clock, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleAsync(EventSubscription subscription, Guid messageId, ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = (DbContext)scope.ServiceProvider.GetRequiredService(subscription.DbContextType);
        var handlerName = subscription.HandlerType.FullName ?? subscription.HandlerType.Name;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var alreadyHandled = await db.Set<InboxMessage>()
            .AnyAsync(m => m.MessageId == messageId && m.Handler == handlerName, cancellationToken).ConfigureAwait(false);
        if (alreadyHandled)
        {
            return;
        }

        var integrationEvent = JsonSerializer.Deserialize(body.Span, subscription.EventType, MessagingModel.Json)
            ?? throw new InvalidOperationException($"Message {messageId} has an empty body.");
        await subscription.Invoke(scope.ServiceProvider, integrationEvent, cancellationToken).ConfigureAwait(false);

        db.Set<InboxMessage>().Add(new InboxMessage { MessageId = messageId, Handler = handlerName, ProcessedAt = clock.GetUtcNow() });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Handling {RoutingKey} message {MessageId} failed (attempt {Attempt})")]
    private static partial void LogHandlerFailed(ILogger logger, Exception exception, string routingKey, Guid messageId, int attempt);
}
