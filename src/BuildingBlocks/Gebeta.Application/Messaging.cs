using Gebeta.SharedKernel;

namespace Gebeta.Application;

/// <summary>A request that changes state. One handler per command (docs/conventions.md).</summary>
public interface ICommand<TResponse>;

/// <summary>A request that only reads.</summary>
public interface IQuery<TResponse>;

public interface ICommandHandler<in TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
    Task<Result<TResponse>> Handle(TCommand command, CancellationToken cancellationToken);
}

public interface IQueryHandler<in TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
    Task<Result<TResponse>> Handle(TQuery query, CancellationToken cancellationToken);
}

/// <summary>Saves everything a handler changed in one transaction (one per module).</summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Queues an integration event (a record from a <c>Gebeta.&lt;Module&gt;.Contracts</c> namespace). It is
    /// stored in the module's outbox by the next <see cref="SaveChangesAsync"/>, in the same transaction,
    /// and then sent to RabbitMQ.
    /// </summary>
    void Publish(object integrationEvent);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Starts a database transaction for work that must be atomic beyond one save, such as taking a
    /// gap-free document number and saving the document.
    /// </summary>
    Task<ITransactionScope> BeginTransactionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Edits a draft: <paramref name="rebuilt"/> is the document made again from the edited form, through the same checks as a new one; its values replace the
    /// draft's, which keeps its id (attachments, links), number, author and what it amends. The next save writes the change history field by field.
    /// </summary>
    void ReplaceDraft<TDocument>(TDocument draft, TDocument rebuilt)
        where TDocument : Gebeta.SharedKernel.DocumentBase;

    /// <summary>Deletes a draft that was never submitted (it posted nothing). Its number is not given again.</summary>
    void DeleteDraft(Gebeta.SharedKernel.DocumentBase draft);

    /// <summary>The document of this kind that amends (replaces) the cancelled one, if any: the latest.</summary>
    Task<DocumentLink?> AmendmentOfAsync<TDocument>(Guid cancelledId, CancellationToken cancellationToken)
        where TDocument : Gebeta.SharedKernel.DocumentBase;

    /// <summary>The number of a document of this kind, for a link to it.</summary>
    Task<DocumentLink?> DocumentAsync<TDocument>(Guid id, CancellationToken cancellationToken)
        where TDocument : Gebeta.SharedKernel.DocumentBase;
}

/// <summary>Another document to link to: a cancelled one this replaces, or the one that replaced it.</summary>
public sealed record DocumentLink(Guid Id, string? Number, Gebeta.SharedKernel.DocStatus Status);

/// <summary>An open transaction; disposing it without <see cref="CommitAsync"/> rolls it back.</summary>
public interface ITransactionScope : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Gap-free document numbers for one module (each module registers its own, e.g. IPayrollNumbers),
/// taken inside the transaction that saves the document. The pattern comes from the company's naming
/// series for <paramref name="documentType"/>, or <paramref name="defaultPattern"/>.
/// </summary>
public interface IDocumentNumbers
{
    Task<string> NextAsync(Guid companyId, string documentType, string defaultPattern, DateOnly date, CancellationToken cancellationToken);
}

/// <summary>Handles an integration event from another module (or the same one). Must be idempotent.</summary>
public interface IIntegrationEventConsumer<in TEvent>
    where TEvent : class
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}
