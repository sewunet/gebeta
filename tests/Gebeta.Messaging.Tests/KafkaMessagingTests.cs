using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Gebeta.Persistence;
using Gebeta.Sample.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;

namespace Gebeta.Messaging.Tests;

/// <summary>
/// The same behaviour as <see cref="MessagingTests"/> with <c>Messaging:Transport=Kafka</c>, end to end against a real Kafka broker and PostgreSQL:
/// outbox → event topic → the module's consumer group with inbox; a repeated message is handled once; a failing one goes to the module's dead-letter
/// topic; and events stay on their topic, so a consumer group that starts later can still read them (replay).
/// </summary>
public sealed class KafkaMessagingTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.3").Build();
    private readonly KafkaContainer _kafka = new KafkaBuilder("confluentinc/cp-kafka:7.9.0").Build();
    private IHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(Ct), _kafka.StartAsync(Ct));
        _host = BuildHost();
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<SampleDbContext>().Database.EnsureCreatedAsync(Ct);
        }

        await _host.StartAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync(CancellationToken.None);
        _host.Dispose();
        await Task.WhenAll(_postgres.DisposeAsync().AsTask(), _kafka.DisposeAsync().AsTask());
    }

    private IHost BuildHost()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Messaging:Transport"] = "Kafka",
            ["Kafka:BootstrapServers"] = _kafka.GetBootstrapAddress(),
        });
        builder.Services.AddDbContext<SampleDbContext>(o => o.UseNpgsql(_postgres.GetConnectionString()));
        builder.Services.AddGebetaMessaging(builder.Configuration);
        builder.Services.AddOutboxDispatcher<SampleDbContext>("sample", SampleDbContext.Schema);
        builder.Services.AddIntegrationEventConsumer<ThingHappened, RecordThing, SampleDbContext>("sample");
        builder.Services.AddIntegrationEventConsumer<ThingBroke, AlwaysFails, SampleDbContext>("sample");
        return builder.Build();
    }

    [Fact]
    public async Task An_event_saved_in_the_outbox_reaches_the_subscribed_module()
    {
        var thingId = Guid.CreateVersion7();
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SampleDbContext>();
            db.AddIntegrationEvent(new ThingHappened(thingId, "Raw sugar batch 42"), DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(Ct);
        }

        await WaitUntilAsync(async db => await db.Received.CountAsync(r => r.ThingId == thingId, Ct) == 1);
        await using var check = _host.Services.CreateAsyncScope();
        Assert.Equal("Raw sugar batch 42", (await check.ServiceProvider.GetRequiredService<SampleDbContext>().Received.SingleAsync(r => r.ThingId == thingId, Ct)).Name);
    }

    [Fact]
    public async Task A_repeated_message_is_handled_only_once()
    {
        var thingId = Guid.CreateVersion7();
        var messageId = Guid.CreateVersion7();
        await ProduceRawAsync("gebeta.sample.thing-happened.v1", "sample.thing-happened.v1", messageId, new ThingHappened(thingId, "Duplicate"));
        await ProduceRawAsync("gebeta.sample.thing-happened.v1", "sample.thing-happened.v1", messageId, new ThingHappened(thingId, "Duplicate"));

        await WaitUntilAsync(async db => await db.Received.AnyAsync(r => r.ThingId == thingId, Ct));
        await Task.Delay(3000, Ct); // let the second copy be read
        await using var scope = _host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SampleDbContext>();
        Assert.Equal(1, await db.Received.CountAsync(r => r.ThingId == thingId, Ct));
        Assert.Equal(1, await db.Set<InboxMessage>().CountAsync(m => m.MessageId == messageId, Ct));
    }

    [Fact]
    public async Task A_message_that_keeps_failing_goes_to_the_dead_letter_topic_and_the_module_moves_on()
    {
        var broken = Guid.CreateVersion7();
        await ProduceRawAsync("gebeta.sample.thing-broke.v1", "sample.thing-broke.v1", broken, new ThingBroke(Guid.CreateVersion7()));

        using var consumer = new ConsumerBuilder<string, byte[]>(new ConsumerConfig
        {
            BootstrapServers = _kafka.GetBootstrapAddress(), GroupId = "test-dlq-reader", AutoOffsetReset = AutoOffsetReset.Earliest,
        }).Build();
        consumer.Subscribe("gebeta.sample.dlq");
        ConsumeResult<string, byte[]>? dead = null;
        for (var i = 0; i < 60 && dead is null; i++)
        {
            dead = consumer.Consume(TimeSpan.FromSeconds(1));
        }

        Assert.NotNull(dead);
        Assert.Equal(broken.ToString(), Header(dead!, "message-id"));
        Assert.Equal("gebeta.sample.thing-broke.v1", Header(dead!, "original-topic"));
        Assert.NotNull(Header(dead!, "error"));
    }

    [Fact]
    public async Task Events_already_handled_can_be_replayed_by_a_new_consumer_group()
    {
        var thingId = Guid.CreateVersion7();
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SampleDbContext>();
            db.AddIntegrationEvent(new ThingHappened(thingId, "Before the consumer"), DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(Ct);
        }

        // Once the module has handled it, a group starting later (a new module, a data platform) still reads it from the topic.
        using var late = new ConsumerBuilder<string, byte[]>(new ConsumerConfig
        {
            BootstrapServers = _kafka.GetBootstrapAddress(), GroupId = "gebeta.late-module", AutoOffsetReset = AutoOffsetReset.Earliest,
        }).Build();
        await WaitUntilAsync(async db => await db.Received.AnyAsync(r => r.ThingId == thingId, Ct));
        late.Subscribe("gebeta.sample.thing-happened.v1");
        var seen = false;
        for (var i = 0; i < 60 && !seen; i++)
        {
            var r = late.Consume(TimeSpan.FromSeconds(1));
            seen = r is not null && Encoding.UTF8.GetString(r.Message.Value).Contains(thingId.ToString(), StringComparison.Ordinal);
        }

        Assert.True(seen);
    }

    private static string? Header(ConsumeResult<string, byte[]> r, string key) =>
        r.Message.Headers.TryGetLastBytes(key, out var b) ? Encoding.UTF8.GetString(b) : null;

    private async Task ProduceRawAsync(string topic, string type, Guid messageId, object body)
    {
        using var producer = new ProducerBuilder<string, byte[]>(new ProducerConfig { BootstrapServers = _kafka.GetBootstrapAddress() }).Build();
        await producer.ProduceAsync(topic, new Message<string, byte[]>
        {
            Key = messageId.ToString(),
            Value = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(body, body.GetType(), MessagingModel.Json)),
            Headers = new Headers { { "message-id", Encoding.UTF8.GetBytes(messageId.ToString()) }, { "type", Encoding.UTF8.GetBytes(type) } },
        }, Ct);
    }

    private async Task WaitUntilAsync(Func<SampleDbContext, Task<bool>> condition)
    {
        for (var i = 0; i < 240; i++)
        {
            await using var scope = _host.Services.CreateAsyncScope();
            if (await condition(scope.ServiceProvider.GetRequiredService<SampleDbContext>()))
            {
                return;
            }

            await Task.Delay(250, Ct);
        }

        throw new TimeoutException("The event was not handled in time.");
    }
}
