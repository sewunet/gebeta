# Messaging with RabbitMQ or Kafka

All integration events between modules go through a broker, in every set-up: one container
with all modules, one module alone, or every module in its own container. Module code never
knows which set-up it runs in ([ADR 0007](adr/0007-rabbitmq-and-docker.md)). The broker is
**RabbitMQ** by default; a large customer's installation can use **Kafka** instead, by
configuration only.

## Choosing the transport

`Messaging:Transport` is `RabbitMq` (default) or `Kafka`, set per installation (in Docker,
`GEBETA_MESSAGING` in `deploy/.env`). Every company in one installation shares it. Modules,
the outbox and the inbox are the same either way: only `Gebeta.Messaging` changes what it talks to.

| Customer | Transport | Why |
|---|---|---|
| Small and medium: one server, one or a few sites, up to a few hundred users | **RabbitMq** | About 150 MB of memory; routing, retries and dead letters built in; easy for local IT to run |
| Large: many sites or server replicas, high event volumes (thousands an hour and more), a data platform or reporting store that reads the events, or events kept for replay | **Kafka** | Events stay on their topics for `Kafka:RetentionDays`, so a new module or consumer can read history; scales out by partitions; usually the customer already runs a Kafka cluster |

Kafka needs at least 1–2 GB of memory for one broker and, in production, a cluster of 3 with
`Kafka:ReplicationFactor` 3. Switch an existing installation only when every outbox is empty
(`processed_at` set on every row): the outboxes then carry on with the new broker.

| Setting | Default | Meaning |
|---|---|---|
| `Messaging:Transport` | `RabbitMq` | `RabbitMq` or `Kafka` |
| `Messaging:Enabled` | `true` | `false` keeps events in the outboxes (tests, the migration and demo tools); `RabbitMq:Enabled=false` still works |
| `Messaging:MaxAttempts` | 3 | Attempts before a message goes to the module's dead letters |
| `Kafka:BootstrapServers` | `localhost:9092` | The brokers |
| `Kafka:TopicPrefix` | `gebeta` | Starts every topic and group, so installations can share a cluster |
| `Kafka:Partitions` | 1 | Per event topic; 1 keeps publish order, more spreads a busy topic over server replicas (order only within a partition) |
| `Kafka:ReplicationFactor` | 1 | 3 on a production cluster |
| `Kafka:RetentionDays` | 7 | How long events stay for replay; dead letters 30 days more |
| `Kafka:Username`, `Kafka:Password` | none | SASL/SCRAM-SHA-512 over TLS when the cluster needs it |

### Kafka topology

| RabbitMQ | Kafka |
|---|---|
| Exchange `gebeta.events`, routing key `payroll.salary-slip-submitted.v1` | Topic `gebeta.payroll.salary-slip-submitted.v1`, one per event kind |
| Queue `gebeta.<module>` bound to its events | Consumer group `gebeta.<module>` subscribed to its events' topics |
| Event with no bound queue is dropped | Event stays on its topic until retention ends; a module installed later reads it from the start |
| Dead-letter queue `gebeta.<module>.dlq` | Dead-letter topic `gebeta.<module>.dlq`, the message with `error` and `original-topic` headers |
| Publisher confirms | `acks=all` with an idempotent producer |
| Message properties `MessageId`, `Type`, `AppId` | Headers `message-id`, `type`, `source` |

Gebeta creates its topics itself (brokers usually have automatic creation off). A Kafka consumer
commits a message's offset only after it was handled (or dead-lettered), so a crash delivers it
again and the inbox skips it; a message that keeps failing goes to the dead-letter topic so the
module does not stop at it. Monitor **consumer lag** per group instead of queue depth.

## Implementation

Gebeta's own small messaging layer on the official **RabbitMQ.Client** (7.x), in two building blocks:

| Piece | Where | What it does |
|---|---|---|
| Outbox and inbox tables | `Gebeta.Persistence` (`AddOutboxAndInbox`) | `outbox_message` and `inbox_message` in each module's own schema, created by the module's migrations |
| `IUnitOfWork.Publish(event)` | `Gebeta.Application` | Adds the event to the module's outbox; saved by the same `SaveChangesAsync` as the data |
| Outbox dispatcher | `Gebeta.Messaging` (`AddOutboxDispatcher<TDbContext>`) | Every second, takes pending rows with `FOR UPDATE SKIP LOCKED`, publishes with publisher confirms, marks them sent |
| Consumer | `Gebeta.Messaging` (`AddIntegrationEventConsumer<TEvent, TConsumer, TDbContext>`) | One quorum queue per module, inbox check and consumer in one transaction, retries, then dead letter |

Modules only see `IUnitOfWork.Publish` and `IIntegrationEventConsumer<T>` from `Gebeta.Application`,
so the transport can be changed without touching modules. The outbox dispatcher publishes through
`IEventPublisher` (RabbitMQ or Kafka), and both consumers hand each message to the same
`EventHandling` (inbox, retries), so the reliability rules below hold for both. Wolverine was considered first and
replaced; see [ADR 0007](adr/0007-rabbitmq-and-docker.md).

## Topology

```
                      exchange: gebeta.events  (topic, durable)
  publishers ──►      routing key: <module>.<event>.v<version>
                         │      e.g. payroll.salary-slip-submitted.v1
         ┌───────────────┼──────────────────────┬──────────────────────┐
         ▼               ▼                      ▼                      ▼
  queue gebeta.accounting  queue gebeta.payroll  queue gebeta.hr  queue gebeta.cash   (quorum queues)
   binds: *.journal-requested.v1  hr.attendance-finalized.v1  ...      ...
          *.journal-reversal-requested.v1  hr.employee-separated.v1
          ...                      accounting.journal-posted.v1
         │
         └─ failed after retries ─► exchange gebeta.dlx ─► queue gebeta.<module>.dlq
```

- **One queue per module** (`gebeta.<module>`). A module binds only the events it subscribes to,
  and only when it is installed. If no module is bound to an event, RabbitMQ drops it; this is
  what lets a module run alone.
- **Quorum queues** for durability and safe failover in a RabbitMQ cluster.
- **Ordering**: events for the same document carry the same `partitionKey` (document id).
  Handlers do not rely on global order; they check versions and timestamps (for example a
  `JournalPosted` for a slip that is already cancelled is ignored and logged).
- **Commands** (one sender, one receiver, an answer expected) are not used between modules.
  Modules use capabilities for questions and events for facts.

## Message envelope

CloudEvents-style headers, JSON body:

| Header | Example |
|---|---|
| `id` | `0193f1c2-...` (UUID v7, unique per message) |
| `type` | `payroll.salary-slip-submitted.v1` |
| `source` | `payroll` |
| `time` | `2026-11-25T09:14:03Z` |
| `company` | company id |
| `partitionKey` | document id |
| `correlationId` | id of the user request that started the flow |
| `causationId` | id of the message that caused this one |
| `tenant` | key of the institution, when the installation serves several ([institutions.md](institutions.md)); without a known one the message goes to the dead letters |

Money values in the body are strings ([ADR 0003](adr/0003-exact-decimal-money.md)).

## Reliability rules

1. **Outbox**: an event is stored in the module's `outbox` table in the same transaction as the
   change, then sent. A crash after commit never loses it; a rollback never sends it.
2. **Inbox**: each module stores handled message ids; a repeated message is acknowledged and
   skipped. Every handler is idempotent anyway.
3. **Retry**: up to 3 attempts with a short back-off (`Messaging:MaxAttempts`), then the dead-letter
   queue (or topic, with Kafka). Delayed retries (10 s, 1 min, 10 min, 1 h) are planned.
4. **Dead letters** show on an admin page per module, with the error, and can be replayed after a
   fix.
5. **Versioning**: adding a field keeps the version; removing or renaming one publishes a new
   `.v2` event alongside `.v1` until every subscriber has moved.
6. **Poison messages** (cannot be read at all) go straight to the dead-letter queue.

## Event catalogue (first version)

| Event | Publisher | Typical subscribers |
|---|---|---|
| `core.company-created.v1`, `core.employee-changed.v1`, `core.item-changed.v1` | Core | all |
| `hr.employee-hired.v1`, `hr.employee-changed.v1`, `hr.employee-separated.v1` | HR | Payroll, Cash |
| `hr.attendance-finalized.v1`, `hr.leave-approved.v1` | HR | Payroll |
| `payroll.salary-slip-submitted.v1`, `payroll.payroll-posted.v1`, `payroll.back-payment-submitted.v1` | Payroll | HR (self-service), reports |
| `*.journal-requested.v1`, `*.journal-reversal-requested.v1` | Payroll, Cash, Stock, Manufacturing, HR, Assets, Fleet, Savings and Loans (with the member's branch on each line) | Accounting or ERPNext connector |
| `accounting.journal-posted.v1`, `accounting.journal-rejected.v1`, `accounting.period-closed.v1` | Accounting | the module that requested the journal |
| `cash.cash-movement-posted.v1`, `cash.petty-cash-funded.v1` | Cash | Accounting (via journal), reports |
| `stock.stock-moved.v1`, `stock.reposting-completed.v1` | Stock | Manufacturing, reports |
| `manufacturing.work-order-completed.v1`, `manufacturing.job-time-logged.v1` | Manufacturing | Payroll (piece rate), Stock |

Each module doc lists its own events; the `*.Contracts` packages are the source of truth.

## Monitoring

- RabbitMQ management UI (port 15672) and Prometheus metrics (port 15692) → Grafana. With Kafka: the
  health check `kafka` and consumer lag per group `gebeta.<module>` (e.g. through a Kafka exporter).
- Alerts: queue depth growing for more than 10 minutes, any message in a dead-letter queue,
  consumer count of a module queue = 0 while the module is installed.
