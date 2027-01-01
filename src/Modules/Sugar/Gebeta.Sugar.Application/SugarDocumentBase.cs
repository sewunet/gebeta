using Gebeta.Application;
using Gebeta.SharedKernel;

namespace Gebeta.Sugar.Application;

/// <summary>What every Sugar document handler does the same way: reach a document, number it, amend, replace or delete a draft.</summary>
public abstract class SugarDocumentHandlerBase(
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISugarNumbers numbers,
    ISugarUnitOfWork unitOfWork,
    TimeProvider clock)
{
    protected ICompanyAccess Access => access;
    protected ISugarUnitOfWork UnitOfWork => unitOfWork;
    protected ISugarNumbers Numbers => numbers;
    protected ICurrentUser CurrentUser => currentUser;
    protected TimeProvider Clock => clock;
    protected async Task<T?> AccessibleAsync<T>(Guid id, Func<Guid, CancellationToken, Task<T?>> load, CancellationToken cancellationToken)
        where T : DocumentBase
    {
        var document = await load(id, cancellationToken).ConfigureAwait(false);
        return document is not null && await access.CanAccessAsync(document.CompanyId, cancellationToken).ConfigureAwait(false) ? document : null;
    }

    protected static Error? EditRefusal(DocumentBase draft, Guid companyId) =>
        draft.DocStatus != DocStatus.Draft
            ? Error.Validation($"{draft.Name} is {draft.DocStatus.ToString().ToLowerInvariant()}: only a draft is edited. Cancel it and amend it instead.")
            : draft.CompanyId != companyId ? Error.Validation("A record stays with its company.") : null;

    /// <summary>Marks a new document as the correction of a cancelled one of the same kind, which may be replaced once.</summary>
    protected async Task<Error?> AmendAsync<T>(T record, Guid? amendedFromId, Func<Guid, CancellationToken, Task<T?>> load, CancellationToken cancellationToken)
        where T : DocumentBase
    {
        if (amendedFromId is not { } amends)
        {
            return null;
        }

        var cancelled = await AccessibleAsync(amends, load, cancellationToken).ConfigureAwait(false);
        if (cancelled is null || cancelled.CompanyId != record.CompanyId)
        {
            return Error.NotFound(record.DocumentType, amends);
        }

        if (await unitOfWork.AmendmentOfAsync<T>(amends, cancellationToken).ConfigureAwait(false) is { } already)
        {
            return Error.Validation($"{cancelled.Name} is already replaced by {already.Number}; amend that one instead.");
        }

        try
        {
            record.MarkAsAmendmentOf(cancelled);
            return null;
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    protected async Task SaveNewAsync(DocumentBase document, string pattern, Action add, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        document.AssignName(await numbers.NextAsync(document.CompanyId, document.DocumentType, pattern, document.PostingDate, cancellationToken).ConfigureAwait(false));
        document.CreatedAt = clock.GetUtcNow();
        document.CreatedBy = currentUser.Username;
        add();
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    protected async Task<Error?> ReplaceAsync<T>(T draft, T rebuilt, CancellationToken cancellationToken)
        where T : DocumentBase
    {
        try
        {
            unitOfWork.ReplaceDraft(draft, rebuilt);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(draft);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    protected async Task<Error?> DeleteAsync(DocumentBase draft, CancellationToken cancellationToken)
    {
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

    protected void Touch(Entity entity)
    {
        entity.ModifiedAt = clock.GetUtcNow();
        entity.ModifiedBy = currentUser.Username;
    }
}
