using Gebeta.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Gebeta.Messaging;

public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// The broker chosen by <c>Messaging:Transport</c> (<c>RabbitMq</c>, the default, or <c>Kafka</c>): its connection, the event consumers and a
    /// health check. Called once by the host. Modules never see the difference: they publish through their outbox and handle events with
    /// <see cref="IIntegrationEventConsumer{TEvent}"/> either way.
    /// </summary>
    public static IServiceCollection AddGebetaMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(MessagingOptions.Section);
        var transport = section.Get<MessagingOptions>()?.Transport ?? MessageTransport.RabbitMq;
        services.Configure<MessagingOptions>(section);
        services.PostConfigure<MessagingOptions>(o =>
        {
            // Existing configurations switch messaging off with RabbitMq:Enabled=false.
            if (string.Equals(configuration[$"{RabbitMqOptions.Section}:Enabled"], "false", StringComparison.OrdinalIgnoreCase))
            {
                o.Enabled = false;
            }
        });
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<EventHandling>();
        switch (transport)
        {
            case MessageTransport.Kafka:
                services.Configure<KafkaOptions>(configuration.GetSection(KafkaOptions.Section));
                services.TryAddSingleton<KafkaClients>();
                services.TryAddSingleton<IEventPublisherFactory, KafkaPublisherFactory>();
                services.AddHostedService<KafkaConsumerService>();
                services.AddHealthChecks().AddCheck<KafkaHealthCheck>("kafka");
                break;
            default:
                services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.Section));
                services.TryAddSingleton<RabbitMqConnection>();
                services.TryAddSingleton<IEventPublisherFactory, RabbitMqPublisherFactory>();
                services.AddHostedService<EventConsumerService>();
                services.AddHealthChecks().AddCheck<RabbitMqHealthCheck>("rabbitmq");
                break;
        }

        return services;
    }

    /// <summary>Sends the outbox of the module whose DbContext is <typeparamref name="TDbContext"/> (schema <paramref name="schema"/>).</summary>
    public static IServiceCollection AddOutboxDispatcher<TDbContext>(this IServiceCollection services, string moduleId, string schema)
        where TDbContext : DbContext
    {
        services.AddSingleton<IHostedService>(sp => new OutboxDispatcher<TDbContext>(
            moduleId,
            schema,
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IEventPublisherFactory>(),
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<MessagingOptions>>().Value.Enabled,
            sp.GetRequiredService<TimeProvider>(),
            sp.GetService<IInstitutions>(),
            sp.GetRequiredService<ILogger<OutboxDispatcher<TDbContext>>>()));
        return services;
    }

    /// <summary>
    /// Subscribes module <paramref name="moduleId"/> to <typeparamref name="TEvent"/>. The handler runs in a
    /// transaction with the module's inbox (<typeparamref name="TDbContext"/>). If the publishing module is not
    /// installed the subscription simply never receives anything.
    /// </summary>
    public static IServiceCollection AddIntegrationEventConsumer<TEvent, THandler, TDbContext>(this IServiceCollection services, string moduleId)
        where TEvent : class
        where THandler : class, IIntegrationEventConsumer<TEvent>
        where TDbContext : DbContext
    {
        services.AddScoped<THandler>();
        services.AddSingleton(new EventSubscription(moduleId, typeof(TEvent), typeof(THandler), typeof(TDbContext),
            (sp, integrationEvent, ct) => sp.GetRequiredService<THandler>().HandleAsync((TEvent)integrationEvent, ct)));
        return services;
    }
}
