using Gebeta.Application;
using Gebeta.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Gebeta.Messaging;

/// <summary>
/// Sends one module's outbox, of every active institution in turn, to the configured broker (RabbitMQ or Kafka): picks pending rows with <c>FOR UPDATE SKIP LOCKED</c> (so
/// several API replicas never send the same row twice), publishes each and waits for the broker to confirm it, and marks
/// them sent in the same transaction. A failed publish keeps the row for the next round, and the rows after it, keeping order.
/// </summary>
internal sealed partial class OutboxDispatcher<TDbContext>(
    string moduleId,
    string schema,
    IServiceScopeFactory scopes,
    IEventPublisherFactory publishers,
    bool enabled,
    TimeProvider clock,
    IInstitutions? institutions,
    ILogger<OutboxDispatcher<TDbContext>> logger) : BackgroundService
    where TDbContext : DbContext
{
    private const int BatchSize = 50;
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ErrorDelay = TimeSpan.FromSeconds(5);

    private IEventPublisher? _publisher;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!enabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var sent = await DispatchBatchAsync(stoppingToken).ConfigureAwait(false);
                if (sent < BatchSize)
                {
                    await Task.Delay(IdleDelay, clock, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
#pragma warning disable CA1031 // keep dispatching after transient failures (database or broker down)
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogDispatchFailed(logger, ex, moduleId);
                await Task.Delay(ErrorDelay, clock, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// One round over the institutions. Returns the largest batch sent, so the next round follows at once while any of them has more.
    /// An institution whose database is down is logged and left for the next round; the others go on.
    /// </summary>
    internal async Task<int> DispatchBatchAsync(CancellationToken cancellationToken)
    {
        if (institutions is not { IsMultiple: true })
        {
            return await DispatchBatchAsync(null, cancellationToken).ConfigureAwait(false);
        }

        var most = 0;
        foreach (var institution in institutions.Active)
        {
            try
            {
                most = Math.Max(most, await DispatchBatchAsync(institution, cancellationToken).ConfigureAwait(false));
            }
#pragma warning disable CA1031 // one institution failing must not stop the others
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                LogInstitutionFailed(logger, ex, moduleId, institution.Key);
            }
        }

        return most;
    }

    private async Task<int> DispatchBatchAsync(Institution? institution, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        if (institution is not null)
        {
            scope.ServiceProvider.GetRequiredService<ICurrentInstitution>().Use(institution);
        }

        var db = scope.ServiceProvider.GetRequiredService<TDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

#pragma warning disable EF1002 // schema comes from module code, not user input
        var batch = await db.Set<OutboxMessage>()
            .FromSqlRaw($"""SELECT * FROM "{schema}".{MessagingModel.OutboxTable} WHERE processed_at IS NULL ORDER BY occurred_at LIMIT {BatchSize} FOR UPDATE SKIP LOCKED""")
            .ToListAsync(cancellationToken).ConfigureAwait(false);
#pragma warning restore EF1002
        if (batch.Count == 0)
        {
            return 0;
        }

        _publisher ??= publishers.Create(moduleId);
        var sent = 0;
        foreach (var message in batch)
        {
            try
            {
                await _publisher.PublishAsync(message, institution?.Key, cancellationToken).ConfigureAwait(false);
                message.ProcessedAt = clock.GetUtcNow();
                sent++;
            }
#pragma warning disable CA1031 // record the failure on the row and retry later, keeping order
            catch (Exception ex)
#pragma warning restore CA1031
            {
                message.Attempts++;
                message.LastError = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
                LogPublishFailed(logger, ex, message.Id, message.RoutingKey);
                break;
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return sent;
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        if (_publisher is not null)
        {
            await _publisher.DisposeAsync().ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox dispatch for module {ModuleId} failed; retrying")]
    private static partial void LogDispatchFailed(ILogger logger, Exception exception, string moduleId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox dispatch for module {ModuleId} of institution {Institution} failed; retrying")]
    private static partial void LogInstitutionFailed(ILogger logger, Exception exception, string moduleId, string institution);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing outbox message {MessageId} ({RoutingKey}) failed")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, Guid messageId, string routingKey);
}
