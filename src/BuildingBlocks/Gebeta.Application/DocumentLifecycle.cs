using Gebeta.SharedKernel;

namespace Gebeta.Application;

/// <summary>
/// The document life cycle every module follows (docs/conventions.md, "Document life cycle"): a draft is edited (it keeps its number) or
/// deleted, a submitted document is cancelled, and a cancelled one is amended into a new draft with the next number that shows what it
/// replaces. These are the steps all modules share; each module keeps its own loading, building and access checks.
/// </summary>
public static class DocumentLifecycle
{
    /// <summary>Why <paramref name="draft"/> cannot be edited into a document of <paramref name="companyId"/>, or null when it can.</summary>
    public static Error? EditRefusal(DocumentBase draft, Guid companyId)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft.DocStatus != DocStatus.Draft
            ? Error.Validation($"{draft.Name} is {draft.DocStatus.ToString().ToLowerInvariant()}: only a draft is edited. Cancel it and amend it instead.")
            : draft.CompanyId != companyId ? Error.Validation($"A {draft.DocumentType} stays with its company.") : null;
    }

    /// <summary>
    /// Marks a new, unsaved document as the amendment of a cancelled one of the same kind. <paramref name="loadAccessible"/> loads a document
    /// the user may open (null otherwise). A cancelled document is replaced once; a second amendment goes from the replacement.
    /// </summary>
    public static async Task<Error?> AmendAsync<T>(IUnitOfWork unitOfWork, T document, Guid? amendedFromId, Func<Guid, CancellationToken, Task<T?>> loadAccessible,
        CancellationToken cancellationToken)
        where T : DocumentBase
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(loadAccessible);
        if (amendedFromId is not { } amends)
        {
            return null;
        }

        var cancelled = await loadAccessible(amends, cancellationToken).ConfigureAwait(false);
        if (cancelled is null || cancelled.CompanyId != document.CompanyId)
        {
            return Error.NotFound(document.DocumentType, amends);
        }

        if (await unitOfWork.AmendmentOfAsync<T>(amends, cancellationToken).ConfigureAwait(false) is { } already)
        {
            return Error.Validation($"{cancelled.Name} is already replaced by {already.Number}; amend that one instead.");
        }

        try
        {
            document.MarkAsAmendmentOf(cancelled);
            return null;
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    /// <summary>Gives the draft the values of <paramref name="rebuilt"/> (made from the edited form through the same checks as a new one) and saves.</summary>
    public static async Task<Error?> ReplaceAsync<T>(IUnitOfWork unitOfWork, T draft, T rebuilt, DateTimeOffset now, string? username, CancellationToken cancellationToken)
        where T : DocumentBase
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(draft);
        try
        {
            unitOfWork.ReplaceDraft(draft, rebuilt);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        draft.ModifiedAt = now;
        draft.ModifiedBy = username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>Deletes a draft that was never submitted, and saves. Its number is not given again.</summary>
    public static async Task<Error?> DeleteAsync(IUnitOfWork unitOfWork, DocumentBase draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        try
        {
            unitOfWork.DeleteDraft(draft);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>The cancelled document <paramref name="document"/> replaces, and the one that replaced it once it is cancelled.</summary>
    public static async Task<(DocumentLink? AmendedFrom, DocumentLink? AmendedBy)> LinksAsync<T>(IUnitOfWork unitOfWork, T document, CancellationToken cancellationToken)
        where T : DocumentBase
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(document);
        var from = document.AmendedFromId is { } f ? await unitOfWork.DocumentAsync<T>(f, cancellationToken).ConfigureAwait(false) : null;
        var by = document.DocStatus == DocStatus.Cancelled ? await unitOfWork.AmendmentOfAsync<T>(document.Id, cancellationToken).ConfigureAwait(false) : null;
        return (from, by);
    }

    /// <summary>The links of every document in a list that has any: those that amend another, and the cancelled ones.</summary>
    public static async Task<IReadOnlyDictionary<Guid, (DocumentLink? AmendedFrom, DocumentLink? AmendedBy)>> LinksAsync<T>(IUnitOfWork unitOfWork, IEnumerable<T> documents,
        CancellationToken cancellationToken)
        where T : DocumentBase
    {
        ArgumentNullException.ThrowIfNull(documents);
        var links = new Dictionary<Guid, (DocumentLink?, DocumentLink?)>();
        foreach (var document in documents.Where(d => d.AmendedFromId is not null || d.DocStatus == DocStatus.Cancelled))
        {
            links[document.Id] = await LinksAsync(unitOfWork, document, cancellationToken).ConfigureAwait(false);
        }

        return links;
    }
}
