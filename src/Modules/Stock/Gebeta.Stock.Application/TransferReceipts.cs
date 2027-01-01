using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Domain.Ledger;

namespace Gebeta.Stock.Application;

public sealed record TransferReceiptCountInput(int LineIndex, decimal ReceivedQty, decimal RejectedQty, RejectionReason? Reason, string? Remark);

/// <param name="RejectsWarehouseId">Where rejected goods that arrived are kept; none writes them off too.</param>
/// <param name="WriteOffAccountCode">The other side of what is written off (default 5100 Stock Adjustment).</param>
public sealed record CreateTransferReceiptCommand(Guid DispatchId, DateOnly Date, IReadOnlyList<TransferReceiptCountInput> Lines, Guid? RejectsWarehouseId,
    string? WriteOffAccountCode, string? Remark, Guid? AmendedFromId = null) : ICommand<TransferReceiptDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateTransferReceiptCommand(Guid Id, CreateTransferReceiptCommand Body) : ICommand<TransferReceiptDto>;

public sealed record DeleteTransferReceiptCommand(Guid Id) : ICommand<TransferReceiptDto>;

public sealed record SubmitTransferReceiptCommand(Guid Id) : ICommand<TransferReceiptDto>;

public sealed record CancelTransferReceiptCommand(Guid Id) : ICommand<TransferReceiptDto>;

public sealed record GetTransferReceiptQuery(Guid Id) : IQuery<TransferReceiptDto>;

public sealed record ListTransferReceiptsQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<TransferReceiptDto>>;

/// <summary>Dispatches still on the road: submitted, with no submitted transfer receipt.</summary>
public sealed record InTransitQuery(Guid CompanyId) : IQuery<IReadOnlyList<StockEntryDto>>;

/// <summary>
/// Transfer receipts (docs/modules/stock.md, "Transfers through transit"): the receiving store counts a dispatch. Submitting posts, in one
/// transaction, a transfer out of transit (received goods to their destination, kept rejects to the rejects warehouse) and an issue writing off
/// the rest; cancelling the receipt cancels both, putting the goods back in transit.
/// </summary>
public sealed class TransferReceiptHandler(
    IStockRepository stock,
    StockHandler entries,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IStockNumbers numbers,
    IStockUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateTransferReceiptCommand, TransferReceiptDto>,
      ICommandHandler<UpdateTransferReceiptCommand, TransferReceiptDto>,
      ICommandHandler<DeleteTransferReceiptCommand, TransferReceiptDto>,
      ICommandHandler<SubmitTransferReceiptCommand, TransferReceiptDto>,
      ICommandHandler<CancelTransferReceiptCommand, TransferReceiptDto>,
      IQueryHandler<GetTransferReceiptQuery, TransferReceiptDto>,
      IQueryHandler<ListTransferReceiptsQuery, IReadOnlyList<TransferReceiptDto>>,
      IQueryHandler<InTransitQuery, IReadOnlyList<StockEntryDto>>
{
    public const string DefaultPattern = "TRR-.FY.-.#####";

    public async Task<Result<TransferReceiptDto>> Handle(CreateTransferReceiptCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var receipt = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, receipt, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        receipt.AssignName(await numbers.NextAsync(receipt.CompanyId, receipt.DocumentType, DefaultPattern, receipt.PostingDate, cancellationToken).ConfigureAwait(false));
        receipt.CreatedAt = clock.GetUtcNow();
        receipt.CreatedBy = currentUser.Username;
        stock.Add(receipt);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(receipt, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TransferReceiptDto>> Handle(UpdateTransferReceiptCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Transfer receipt", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, draft.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (built.Value.CompanyId != draft.CompanyId)
        {
            return Error.Validation($"A {draft.DocumentType} stays with its company.");
        }

        if (await DocumentLifecycle.ReplaceAsync(unitOfWork, draft, built.Value, clock.GetUtcNow(), currentUser.Username, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TransferReceiptDto>> Handle(DeleteTransferReceiptCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Transfer receipt", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The count the form describes against its dispatch, checked, not yet numbered or saved.</summary>
    private async Task<Result<TransferReceipt>> BuildAsync(CreateTransferReceiptCommand command, CancellationToken cancellationToken)
    {
        var dispatch = await stock.GetEntryAsync(command.DispatchId, cancellationToken).ConfigureAwait(false);
        if (dispatch is null || !await access.CanAccessAsync(dispatch.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Stock entry", command.DispatchId);
        }

        var warehouses = await WarehousesAsync(dispatch.CompanyId, cancellationToken).ConfigureAwait(false);
        if (command.RejectsWarehouseId is { } rejects && !warehouses.ContainsKey(rejects))
        {
            return Error.Validation("Choose a rejects warehouse of this company.");
        }

        if (await stock.HasLiveTransferReceiptAsync(dispatch.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Validation($"{dispatch.Name} has already been received.");
        }

        TransferReceipt receipt;
        try
        {
            receipt = TransferReceipt.Create(dispatch, command.Date,
                (command.Lines ?? []).Select(l => new TransferReceiptCount(l.LineIndex, l.ReceivedQty, l.RejectedQty, l.Reason, l.Remark)).ToList(),
                command.RejectsWarehouseId, command.WriteOffAccountCode, command.Remark, Transit(warehouses));
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return receipt;
    }

    public async Task<Result<TransferReceiptDto>> Handle(SubmitTransferReceiptCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var receipt = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (receipt is null)
        {
            return Error.NotFound("Transfer receipt", command.Id);
        }

        if (receipt.DocStatus != DocStatus.Draft)
        {
            return Error.Validation($"{receipt.Name} is {receipt.DocStatus}; only a draft is submitted.");
        }

        var warehouses = await WarehousesAsync(receipt.CompanyId, cancellationToken).ConfigureAwait(false);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await stock.LockDispatchAsync(receipt.DispatchId, cancellationToken).ConfigureAwait(false);
        var dispatch = await stock.GetEntryAsync(receipt.DispatchId, cancellationToken).ConfigureAwait(false);
        if (dispatch is not { DocStatus: DocStatus.Submitted })
        {
            return Error.Validation($"{receipt.DispatchNumber} is no longer a submitted dispatch.");
        }

        if (await stock.HasLiveTransferReceiptAsync(receipt.DispatchId, cancellationToken).ConfigureAwait(false))
        {
            return Error.Validation($"{receipt.DispatchNumber} has already been received.");
        }

        var (transfers, writeOffs) = receipt.Movements();
        var remark = $"Transfer receipt {receipt.Name} of {receipt.DispatchNumber}";
        StockEntry? transfer = null, writeOff = null;
        try
        {
            if (transfers.Count > 0)
            {
                transfer = StockEntry.Create(receipt.CompanyId, StockEntryPurpose.Transfer, receipt.PostingDate, transfers, null, remark, reference: receipt.Name);
            }

            if (writeOffs.Count > 0)
            {
                writeOff = StockEntry.Create(receipt.CompanyId, StockEntryPurpose.Issue, receipt.PostingDate, writeOffs, receipt.WriteOffAccountCode,
                    $"{remark}: rejected and written off", reference: receipt.Name);
                writeOff.MarkWriteOff(); // lost or damaged on the road: expired batches may go too
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        foreach (var entry in new[] { transfer, writeOff }.OfType<StockEntry>())
        {
            entry.MadeBy(receipt.Id);
            entry.AssignName(await numbers.NextAsync(receipt.CompanyId, entry.DocumentType, StockHandler.DefaultPattern, entry.PostingDate, cancellationToken).ConfigureAwait(false));
            entry.CreatedAt = clock.GetUtcNow();
            entry.CreatedBy = currentUser.Username;
            stock.Add(entry);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var posted = await entries.SubmitInTransactionAsync(entry, cancellationToken).ConfigureAwait(false);
            if (posted.IsFailure)
            {
                return posted.Error!; // rolled back with the transaction
            }
        }

        try
        {
            receipt.Submit(transfer?.Id, writeOff?.Id);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        receipt.ModifiedAt = clock.GetUtcNow();
        receipt.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(receipt, warehouses, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TransferReceiptDto>> Handle(CancelTransferReceiptCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var receipt = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (receipt is null)
        {
            return Error.NotFound("Transfer receipt", command.Id);
        }

        var warehouses = await WarehousesAsync(receipt.CompanyId, cancellationToken).ConfigureAwait(false);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            receipt.Cancel();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        // The write-off first, then the transfer: the goods go back into transit as they came out.
        foreach (var id in new[] { receipt.WriteOffEntryId, receipt.TransferEntryId }.OfType<Guid>())
        {
            var entry = await stock.GetEntryAsync(id, cancellationToken).ConfigureAwait(false);
            if (entry is not { DocStatus: DocStatus.Submitted })
            {
                continue;
            }

            var undone = await entries.CancelInTransactionAsync(entry, cancellationToken).ConfigureAwait(false);
            if (undone.IsFailure)
            {
                return undone.Error!;
            }
        }

        receipt.ModifiedAt = clock.GetUtcNow();
        receipt.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(receipt, warehouses, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TransferReceiptDto>> Handle(GetTransferReceiptQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var receipt = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return receipt is null
            ? Error.NotFound("Transfer receipt", query.Id)
            : await ToDtoAsync(receipt, await WarehousesAsync(receipt.CompanyId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<TransferReceiptDto>>> Handle(ListTransferReceiptsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var warehouses = await WarehousesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var list = new List<TransferReceiptDto>();
        foreach (var r in await stock.ListTransferReceiptsAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false))
        {
            list.Add(await ToDtoAsync(r, warehouses, cancellationToken).ConfigureAwait(false));
        }

        return list;
    }

    public async Task<Result<IReadOnlyList<StockEntryDto>>> Handle(InTransitQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var warehouses = await WarehousesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<StockEntryDto>>((await stock.InTransitAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .Select(e => StockHandler.ToDto(e, warehouses)).ToList());
    }

    private static HashSet<Guid> Transit(IReadOnlyDictionary<Guid, Warehouse> warehouses) => warehouses.Values.Where(w => w.IsTransit).Select(w => w.Id).ToHashSet();

    private async Task<Dictionary<Guid, Warehouse>> WarehousesAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await stock.ListWarehousesAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);

    private async Task<TransferReceipt?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var receipt = await stock.GetTransferReceiptAsync(id, cancellationToken).ConfigureAwait(false);
        return receipt is not null && await access.CanAccessAsync(receipt.CompanyId, cancellationToken).ConfigureAwait(false) ? receipt : null;
    }

    private async Task<TransferReceiptDto> ToDtoAsync(TransferReceipt r, CancellationToken cancellationToken) =>
        await ToDtoAsync(r, await WarehousesAsync(r.CompanyId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    private async Task<TransferReceiptDto> ToDtoAsync(TransferReceipt r, IReadOnlyDictionary<Guid, Warehouse> warehouses, CancellationToken cancellationToken)
    {
        var (from, by) = await DocumentLifecycle.LinksAsync(unitOfWork, r, cancellationToken).ConfigureAwait(false);
        var made = await stock.GetEntriesAsync(new[] { r.TransferEntryId, r.WriteOffEntryId }.OfType<Guid>(), cancellationToken).ConfigureAwait(false);
        string? Number(Guid? id) => id is { } x ? made.FirstOrDefault(e => e.Id == x)?.Name : null;
        string? Code(Guid? id) => id is { } x ? warehouses.GetValueOrDefault(x)?.Code : null;
        return new TransferReceiptDto(r.Id, r.Name, r.CompanyId, r.PostingDate, r.DispatchId, r.DispatchNumber, r.DocStatus.ToString(), r.RejectsWarehouseId,
            Code(r.RejectsWarehouseId), r.WriteOffAccountCode, r.Remark,
            r.Lines.Select(l => new TransferReceiptLineDto(l.LineIndex, l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.TransitWarehouseId, Code(l.TransitWarehouseId),
                l.WarehouseId, Code(l.WarehouseId), l.SentQty, l.ReceivedQty, l.RejectedQty, l.Reason?.ToString(), l.Remark, l.RejectedQty > 0m && r.Kept(l))).ToList(),
            r.TotalRejected, r.TransferEntryId, Number(r.TransferEntryId), r.WriteOffEntryId, Number(r.WriteOffEntryId), r.CreatedBy, r.AmendedFromId, from?.Number, by?.Id, by?.Number);
    }
}
