using Gebeta.Application;
using Gebeta.Stock.Application;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Domain.Ledger;
using Gebeta.Sugar.Contracts;

namespace Gebeta.Stock.Infrastructure.Persistence;

/// <summary>
/// A sugar estate and mill (docs/modules/sugar.md). Materials used on the fields are a submitted issue from the warehouse to the account the estate charges
/// growing cane to, with the job card's number as the reference. What the mill makes is a submitted receipt at standard cost, crediting production, with the mill
/// report's number. Cancelling the job card or the report cancels the entry.
/// </summary>
internal sealed class StockForSugar(
    ICommandHandler<CreateStockEntryCommand, StockEntryDto> create,
    ICommandHandler<SubmitStockEntryCommand, StockEntryDto> submit,
    ICommandHandler<CancelStockEntryCommand, StockEntryDto> cancel,
    IStockRepository stock,
    IStockUnitOfWork unitOfWork) : ISugarStock
{
    public bool Available => true;

    public async Task<(SugarStockMovement? Movement, string? Problem)> IssueAsync(Guid companyId, string reference, DateOnly date, string accountCode,
        IReadOnlyList<SugarStockLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var draft = await create.Handle(new CreateStockEntryCommand(companyId, StockEntryPurpose.Issue, date,
                lines.Select(l => new StockEntryLineInput(l.ItemId, l.Qty, null, l.WarehouseId, null)).ToList(), accountCode, $"Used on {reference}", null, reference),
            cancellationToken).ConfigureAwait(false);
        return draft.IsFailure ? (null, draft.Error!.Message) : await PostAsync(draft.Value.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<(SugarStockMovement? Movement, string? Problem)> ReceiveAsync(Guid companyId, string reference, DateOnly date, string accountCode,
        IReadOnlyList<SugarReceiptLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var draft = await create.Handle(new CreateStockEntryCommand(companyId, StockEntryPurpose.Receipt, date,
                lines.Select(l => new StockEntryLineInput(l.ItemId, l.Qty, l.Rate, null, l.WarehouseId)).ToList(), accountCode, $"Made in the mill, {reference}", null, reference),
            cancellationToken).ConfigureAwait(false);
        return draft.IsFailure ? (null, draft.Error!.Message) : await PostAsync(draft.Value.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> CancelAsync(Guid entryId, CancellationToken cancellationToken)
    {
        var cancelled = await cancel.Handle(new CancelStockEntryCommand(entryId), cancellationToken).ConfigureAwait(false);
        return cancelled.IsFailure ? cancelled.Error!.Message : null;
    }

    /// <summary>Submits a draft entry, or removes it when Stock refuses, so nothing half-made is left behind.</summary>
    private async Task<(SugarStockMovement? Movement, string? Problem)> PostAsync(Guid draftId, CancellationToken cancellationToken)
    {
        var posted = await submit.Handle(new SubmitStockEntryCommand(draftId), cancellationToken).ConfigureAwait(false);
        if (posted.IsFailure)
        {
            if (await stock.GetEntryAsync(draftId, cancellationToken).ConfigureAwait(false) is { } entry)
            {
                stock.RemoveDraft(entry);
                await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            return (null, posted.Error!.Message);
        }

        var rates = posted.Value.Lines.GroupBy(l => l.ItemId)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Qty) == 0m ? 0m : Math.Round(g.Sum(l => l.Value) / g.Sum(l => l.Qty), 4, MidpointRounding.AwayFromZero));
        return (new SugarStockMovement(posted.Value.Id, posted.Value.Number!, posted.Value.Lines.Sum(l => l.Value), rates), null);
    }
}
