using Gebeta.Persistence;

namespace Gebeta.Messaging;

/// <summary>The broker that carries integration events. Chosen per installation (docs/messaging.md, "Choosing the transport").</summary>
public enum MessageTransport
{
    /// <summary>The default: light to run on one server, routing, retries and dead letters built in. For small and medium customers.</summary>
    RabbitMq,

    /// <summary>For large customers: many sites and users, high event volumes, events kept for replay by new consumers or a data platform.</summary>
    Kafka,
}

/// <summary>Settings from the <c>Messaging</c> configuration section, whatever the transport.</summary>
public sealed class MessagingOptions
{
    public const string Section = "Messaging";

    public MessageTransport Transport { get; set; } = MessageTransport.RabbitMq;

    /// <summary>When false, events stay in the outboxes and nothing is sent or received (tests, the migration and demo tools).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Attempts per message before it goes to the module's dead letters.</summary>
    public int MaxAttempts { get; set; } = 3;
}

/// <summary>Sends outbox rows to the broker; one per outbox dispatcher. A publish returns once the broker has the message (confirmed), or throws.</summary>
internal interface IEventPublisher : IAsyncDisposable
{
    Task PublishAsync(OutboxMessage message, string? institution, CancellationToken cancellationToken);
}

internal interface IEventPublisherFactory
{
    IEventPublisher Create(string moduleId);
}
