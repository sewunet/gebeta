using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Domain.Ledger;
using Gebeta.Stock.Domain.Requests;

namespace Gebeta.Stock.Application;

public sealed record MaterialRequestLineInput(Guid ItemId, decimal Qty);

/// <param name="WarehouseId">The store issued from (issue), or where the items go (purchase, transfer).</param>
/// <param name="SourceWarehouseId">Transfers only: where the items are taken from.</param>
public sealed record CreateMaterialRequestCommand(Guid CompanyId, MaterialRequestType Type, DateOnly Date, DateOnly? RequiredBy, string Department, Guid WarehouseId,
    Guid? SourceWarehouseId, IReadOnlyList<MaterialRequestLineInput> Lines, string? Remark, Guid? AmendedFromId = null) : ICommand<MaterialRequestDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateMaterialRequestCommand(Guid Id, CreateMaterialRequestCommand Body) : ICommand<MaterialRequestDto>;

public sealed record DeleteMaterialRequestCommand(Guid Id) : ICommand<MaterialRequestDto>;

public enum MaterialRequestAction
{
    Submit,
    Approve,
    Reject,
    Stop,
    Cancel,
}

/// <param name="Reason">Rejecting needs one; stopping may give one.</param>
public sealed record MaterialRequestActionCommand(Guid Id, MaterialRequestAction Action, string? Reason = null) : ICommand<MaterialRequestDto>;

public sealed record GetMaterialRequestQuery(Guid Id) : IQuery<MaterialRequestDto>;

/// <param name="OpenOnly">Only approved requests with something left to fulfil (the store's and buyer's work list).</param>
public sealed record ListMaterialRequestsQuery(Guid CompanyId, DateOnly From, DateOnly To, bool OpenOnly = false) : IQuery<IReadOnlyList<MaterialRequestDto>>;

/// <summary>A purchase order raised against a material request (from Buying, when installed).</summary>
public sealed record RequestPurchaseOrder(Guid OrderId, string? Number, DateOnly Date, string RequestNumber, IReadOnlyList<(Guid ItemId, decimal Qty)> Lines);

public interface IRequestPurchaseOrders
{
    Task<IReadOnlyList<RequestPurchaseOrder>> ForRequestsAsync(Guid companyId, IReadOnlyCollection<string> requestNumbers, CancellationToken cancellationToken);
}

/// <summary>
/// Material requests (docs/modules/stock.md, "Material requests"): written and submitted by a department, approved or rejected by someone with
/// <see cref="StockPermissions.RequestsApprove"/>, then fulfilled by stock issues or transfers naming the request (never more than asked) or by
/// purchase orders naming it. What has been fulfilled is worked out from those documents, so cancelling one gives the quantity back.
/// </summary>
public sealed class MaterialRequestHandler(
    IMaterialRequestRepository requests,
    IStockRepository stock,
    IItemDirectory items,
    IRequestPurchaseOrders purchaseOrders,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IStockNumbers numbers,
    IStockUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateMaterialRequestCommand, MaterialRequestDto>,
      ICommandHandler<UpdateMaterialRequestCommand, MaterialRequestDto>,
      ICommandHandler<DeleteMaterialRequestCommand, MaterialRequestDto>,
      ICommandHandler<MaterialRequestActionCommand, MaterialRequestDto>,
      IQueryHandler<GetMaterialRequestQuery, MaterialRequestDto>,
      IQueryHandler<ListMaterialRequestsQuery, IReadOnlyList<MaterialRequestDto>>
{
    /// <summary>MRQ, not MR: maintenance requests (Manufacturing) already number MR-.</summary>
    public const string DefaultPattern = "MRQ-.FY.-.#####";

    public async Task<Result<MaterialRequestDto>> Handle(CreateMaterialRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var request = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, request, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        request.AssignName(await numbers.NextAsync(command.CompanyId, request.DocumentType, DefaultPattern, command.Date, cancellationToken).ConfigureAwait(false));
        request.CreatedAt = clock.GetUtcNow();
        request.CreatedBy = currentUser.Username;
        requests.Add(request);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MaterialRequestDto>> Handle(UpdateMaterialRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Material request", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (await DocumentLifecycle.ReplaceAsync(unitOfWork, draft, built.Value, clock.GetUtcNow(), currentUser.Username, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MaterialRequestDto>> Handle(DeleteMaterialRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Material request", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The request the form describes, checked, not yet numbered or saved.</summary>
    private async Task<Result<MaterialRequest>> BuildAsync(CreateMaterialRequestCommand command, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var warehouses = (await stock.ListWarehousesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        if (!warehouses.ContainsKey(command.WarehouseId) || command.SourceWarehouseId is { } source && !warehouses.ContainsKey(source))
        {
            return Error.Validation("Choose warehouses of this company.");
        }

        var catalogue = (await items.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var lines = new List<MaterialRequestLine>();
        foreach (var l in command.Lines ?? [])
        {
            if (!catalogue.TryGetValue(l.ItemId, out var item) || !item.IsActive)
            {
                return Error.Validation("Every line needs an active item of this company.");
            }

            if (!item.IsStockItem && command.Type != MaterialRequestType.Purchase)
            {
                return Error.Validation($"{item.Code} is not a stock item; only a purchase request can ask for it.");
            }

            lines.Add(new MaterialRequestLine(item.Id, item.Code, item.Name, item.Uom, l.Qty));
        }

        MaterialRequest request;
        try
        {
            request = MaterialRequest.Create(command.CompanyId, command.Type, command.Date, command.RequiredBy, command.Department, command.WarehouseId,
                command.SourceWarehouseId, lines, command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return request;
    }

    public async Task<Result<MaterialRequestDto>> Handle(MaterialRequestActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (request is null)
        {
            return Error.NotFound("Material request", command.Id);
        }

        var now = clock.GetUtcNow();
        try
        {
            switch (command.Action)
            {
                case MaterialRequestAction.Submit:
                    request.Submit();
                    break;
                case MaterialRequestAction.Approve:
                    request.Approve(currentUser.Username, now);
                    break;
                case MaterialRequestAction.Reject:
                    request.Reject(command.Reason ?? string.Empty, currentUser.Username, now);
                    break;
                case MaterialRequestAction.Stop:
                    request.Stop(command.Reason);
                    break;
                case MaterialRequestAction.Cancel:
                    var dto = (await ToDtosAsync(request.CompanyId, [request], cancellationToken).ConfigureAwait(false))[0];
                    if (dto.Fulfilments.Count > 0)
                    {
                        return Error.Validation($"{request.Name} is already partly fulfilled ({string.Join(", ", dto.Fulfilments.Select(f => f.Number))}); stop it instead.");
                    }

                    request.Cancel();
                    break;
                default:
                    return Error.Validation("Unknown action.");
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        request.ModifiedAt = now;
        request.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await ToDtosAsync(request.CompanyId, [request], cancellationToken).ConfigureAwait(false))[0];
    }

    public async Task<Result<MaterialRequestDto>> Handle(GetMaterialRequestQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var request = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return request is null
            ? Error.NotFound("Material request", query.Id)
            : (await ToDtosAsync(request.CompanyId, [request], cancellationToken).ConfigureAwait(false))[0];
    }

    public async Task<Result<IReadOnlyList<MaterialRequestDto>>> Handle(ListMaterialRequestsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await requests.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        var dtos = await ToDtosAsync(query.CompanyId, query.OpenOnly ? list.Where(r => r.IsOpen).ToList() : list, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MaterialRequestDto>>(query.OpenOnly ? dtos.Where(d => d.State is "ToFulfil" or "PartlyFulfilled").ToList() : dtos);
    }

    private async Task<MaterialRequest?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var request = await requests.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return request is not null && await access.CanAccessAsync(request.CompanyId, cancellationToken).ConfigureAwait(false) ? request : null;
    }

    private async Task<MaterialRequestDto> ToDtoAsync(MaterialRequest request, CancellationToken cancellationToken) =>
        (await ToDtosAsync(request.CompanyId, [request], cancellationToken).ConfigureAwait(false))[0];

    private async Task<IReadOnlyList<MaterialRequestDto>> ToDtosAsync(Guid companyId, IReadOnlyList<MaterialRequest> list, CancellationToken cancellationToken)
    {
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        var warehouses = (await stock.ListWarehousesAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);
        var stockSide = list.Where(r => r.Type != MaterialRequestType.Purchase && r.DocStatus != DocStatus.Draft).Select(r => r.Id).ToList();
        var byEntries = stockSide.Count == 0
            ? new Dictionary<Guid, IReadOnlyDictionary<Guid, decimal>>()
            : await requests.FulfilledByEntriesAsync(stockSide, null, cancellationToken).ConfigureAwait(false);
        var entries = stockSide.Count == 0 ? [] : await stock.EntriesForRequestsAsync(stockSide, cancellationToken).ConfigureAwait(false);
        var purchaseNumbers = list.Where(r => r.Type == MaterialRequestType.Purchase && r.Name is not null && r.DocStatus != DocStatus.Draft).Select(r => r.Name!).ToList();
        var orders = purchaseNumbers.Count == 0 ? [] : await purchaseOrders.ForRequestsAsync(companyId, purchaseNumbers, cancellationToken).ConfigureAwait(false);

        return list.Select(r =>
        {
            IReadOnlyDictionary<Guid, decimal> fulfilled;
            List<MaterialRequestFulfilmentDto> documents;
            if (r.Type == MaterialRequestType.Purchase)
            {
                var mine = orders.Where(o => o.RequestNumber == r.Name).ToList();
                fulfilled = mine.SelectMany(o => o.Lines).GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => g.Sum(l => l.Qty));
                documents = mine.Select(o => new MaterialRequestFulfilmentDto(o.OrderId, o.Number, "PurchaseOrder", o.Date)).ToList();
            }
            else
            {
                fulfilled = byEntries.GetValueOrDefault(r.Id) ?? new Dictionary<Guid, decimal>();
                documents = entries.Where(e => e.MaterialRequestId == r.Id).Select(e => new MaterialRequestFulfilmentDto(e.Id, e.Name, $"Stock{e.Purpose}", e.PostingDate)).ToList();
            }

            var lines = r.Lines.Select(l =>
            {
                var done = fulfilled.GetValueOrDefault(l.ItemId);
                return new MaterialRequestLineDto(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.Qty, done, Math.Max(l.Qty - done, 0m));
            }).ToList();
            var asked = lines.Sum(l => l.Qty);
            var percent = asked == 0m ? 0m : Math.Round(100m * lines.Sum(l => Math.Min(l.FulfilledQty, l.Qty)) / asked, 1);
            return new MaterialRequestDto(r.Id, r.Name, r.CompanyId, r.Type.ToString(), r.PostingDate, r.RequiredBy, r.Department, r.WarehouseId,
                warehouses.GetValueOrDefault(r.WarehouseId)?.Code, r.SourceWarehouseId, r.SourceWarehouseId is { } s ? warehouses.GetValueOrDefault(s)?.Code : null, r.Remark,
                r.DocStatus.ToString(), r.Approval.ToString(), r.ApprovedBy, r.ApprovedAt, r.RejectReason, r.IsStopped, r.StopReason, StateOf(r, lines), lines, percent,
                r.CreatedBy, documents, r.AmendedFromId, links.GetValueOrDefault(r.Id).AmendedFrom?.Number, links.GetValueOrDefault(r.Id).AmendedBy?.Id,
                links.GetValueOrDefault(r.Id).AmendedBy?.Number);
        }).ToList();
    }

    private static string StateOf(MaterialRequest r, IReadOnlyList<MaterialRequestLineDto> lines) => r.DocStatus switch
    {
        DocStatus.Draft => "Draft",
        DocStatus.Cancelled => "Cancelled",
        _ when r.Approval == ApprovalStatus.Pending => "AwaitingApproval",
        _ when r.Approval == ApprovalStatus.Rejected => "Rejected",
        _ when lines.All(l => l.RemainingQty == 0m) => "Fulfilled",
        _ when r.IsStopped => "Stopped",
        _ when lines.Any(l => l.FulfilledQty > 0m) => "PartlyFulfilled",
        _ => "ToFulfil",
    };
}
