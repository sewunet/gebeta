using Gebeta.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Gebeta.Persistence;

/// <summary>
/// Base for every module's DbContext: its own schema, outbox and inbox, document number counters,
/// and the <see cref="IUnitOfWork"/> operations the Application layer uses.
/// </summary>
public abstract class ModuleDbContext(DbContextOptions options, TimeProvider? clock) : DbContext(options), IUnitOfWork
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public abstract string Schema { get; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly, t => IsOwnConfiguration(t));
        modelBuilder.AddNamingSeriesCounters();
        modelBuilder.AddOutboxAndInbox();
        modelBuilder.AddChangeHistory();
    }

    /// <summary>Saves, writing the change history of audited records (<see cref="Gebeta.SharedKernel.IAudited"/>) in the same save.</summary>
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        RecordHistory();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RecordHistory();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    private void RecordHistory()
    {
        if (!ChangeTracker.Entries().Any(e => e.Entity is Gebeta.SharedKernel.IAudited))
        {
            return;
        }

        var rows = ChangeHistoryModel.Collect(ChangeTracker, ChangeHistoryModel.UserOf(this), _clock.GetUtcNow());
        if (rows.Count > 0)
        {
            Set<AuditChange>().AddRange(rows);
        }
    }

    /// <summary>Only configurations written for this context (a module may have one context per assembly).</summary>
    protected virtual bool IsOwnConfiguration(Type configurationType) => true;

    public void Publish(object integrationEvent) => this.AddIntegrationEvent(integrationEvent, _clock.GetUtcNow());

    async Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) =>
        await SaveChangesAsync(cancellationToken).ConfigureAwait(false);

    public void ReplaceDraft<TDocument>(TDocument draft, TDocument rebuilt)
        where TDocument : Gebeta.SharedKernel.DocumentBase
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(rebuilt);
        if (draft.DocStatus != Gebeta.SharedKernel.DocStatus.Draft || rebuilt.DocStatus != Gebeta.SharedKernel.DocStatus.Draft)
        {
            throw new Gebeta.SharedKernel.DomainException("document.read_only", $"This {draft.DocumentType} is {draft.DocStatus} and can no longer be changed.");
        }

        var target = Entry(draft);
        var source = Entry(rebuilt);
        // An owned part kept in the document's own row (a guarantor's name and address) is taken over whole; records of its own are not,
        // except those that only come with submitting (a back payment's slip entries), which neither draft has yet.
        var owned = target.Navigations.Where(n => n.Metadata is Microsoft.EntityFrameworkCore.Metadata.INavigation { IsCollection: false, IsOnDependent: false } navigation
            && navigation.ForeignKey.IsOwnership).ToList();
        var empty = target.Navigations.Where(n => n.Metadata.IsCollection && IsEmpty(n.CurrentValue) && IsEmpty(source.Navigation(n.Metadata.Name).CurrentValue)).ToList();
        if (target.Navigations.Count() != owned.Count + empty.Count)
        {
            throw new InvalidOperationException($"{draft.DocumentType} has records of its own; edit it field by field."); // a programming error: copy those too
        }

        var values = source.CurrentValues.Clone();
        foreach (var kept in new[] { nameof(Gebeta.SharedKernel.Entity.Id), nameof(Gebeta.SharedKernel.DocumentBase.Name), nameof(Gebeta.SharedKernel.Entity.CreatedAt),
                     nameof(Gebeta.SharedKernel.Entity.CreatedBy), nameof(Gebeta.SharedKernel.DocumentBase.AmendedFromId) })
        {
            if (target.Metadata.FindProperty(kept) is not null)
            {
                values[kept] = target.CurrentValues[kept];
            }
        }

        target.CurrentValues.SetValues(values);
        foreach (var part in owned)
        {
            part.CurrentValue = source.Navigation(part.Metadata.Name).CurrentValue;
        }
    }

    private static bool IsEmpty(object? collection) => collection is not System.Collections.IEnumerable items || !items.GetEnumerator().MoveNext();

    public void DeleteDraft(Gebeta.SharedKernel.DocumentBase draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.DocStatus != Gebeta.SharedKernel.DocStatus.Draft)
        {
            throw new Gebeta.SharedKernel.DomainException("document.not_draft", $"Only a draft can be deleted; this {draft.DocumentType} is {draft.DocStatus}. Cancel it instead.");
        }

        Remove(draft);
    }

    public async Task<DocumentLink?> AmendmentOfAsync<TDocument>(Guid cancelledId, CancellationToken cancellationToken)
        where TDocument : Gebeta.SharedKernel.DocumentBase =>
        (await Set<TDocument>().AsNoTracking().Where(d => d.AmendedFromId == cancelledId).OrderByDescending(d => d.CreatedAt)
            .Select(d => new { d.Id, d.Name, d.DocStatus }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)) is { } d ? new DocumentLink(d.Id, d.Name, d.DocStatus) : null;

    public async Task<DocumentLink?> DocumentAsync<TDocument>(Guid id, CancellationToken cancellationToken)
        where TDocument : Gebeta.SharedKernel.DocumentBase =>
        (await Set<TDocument>().AsNoTracking().Where(d => d.Id == id).Select(d => new { d.Id, d.Name, d.DocStatus }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false))
            is { } d ? new DocumentLink(d.Id, d.Name, d.DocStatus) : null;

    public async Task<ITransactionScope> BeginTransactionAsync(CancellationToken cancellationToken) =>
        new TransactionScope(await Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false));

    private sealed class TransactionScope(IDbContextTransaction transaction) : ITransactionScope
    {
        public Task CommitAsync(CancellationToken cancellationToken) => transaction.CommitAsync(cancellationToken);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}

/// <summary>A module's <see cref="IDocumentNumbers"/>, using its own DbContext and counter table.</summary>
public abstract class ModuleDocumentNumbers(ModuleDbContext db, DocumentNumbering numbering) : IDocumentNumbers
{
    public Task<string> NextAsync(Guid companyId, string documentType, string defaultPattern, DateOnly date, CancellationToken cancellationToken) =>
        numbering.NextAsync(db, db.Schema, companyId, documentType, defaultPattern, date, cancellationToken);
}
