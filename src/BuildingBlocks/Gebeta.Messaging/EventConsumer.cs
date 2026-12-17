using Gebeta.Persistence;

namespace Gebeta.Messaging;

/// <summary>A module's subscription: which event, which handler, and which DbContext holds its inbox.</summary>
public sealed class EventSubscription
{
    internal EventSubscription(string moduleId, Type eventType, Type handlerType, Type dbContextType,
        Func<IServiceProvider, object, CancellationToken, Task> invoke)
    {
        ModuleId = moduleId;
        EventType = eventType;
        HandlerType = handlerType;
        DbContextType = dbContextType;
        RoutingKey = EventNaming.RoutingKeyFor(eventType);
        Invoke = invoke;
    }

    public string ModuleId { get; }
    public string RoutingKey { get; }
    public Type EventType { get; }
    public Type HandlerType { get; }
    public Type DbContextType { get; }
    internal Func<IServiceProvider, object, CancellationToken, Task> Invoke { get; }
}
