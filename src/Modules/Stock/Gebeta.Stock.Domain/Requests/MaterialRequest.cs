using Gebeta.SharedKernel;

namespace Gebeta.Stock.Domain.Requests;

/// <summary>What a material request asks for.</summary>
public enum MaterialRequestType
{
    /// <summary>Buy the items (a purchase requisition), received into <see cref="MaterialRequest.WarehouseId"/>; fulfilled by purchase orders.</summary>
    Purchase,

    /// <summary>Issue the items from the store <see cref="MaterialRequest.WarehouseId"/> to the department (a store requisition); fulfilled by stock issues.</summary>
    Issue,

    /// <summary>Move the items from <see cref="MaterialRequest.SourceWarehouseId"/> to <see cref="MaterialRequest.WarehouseId"/>; fulfilled by stock transfers.</summary>
    Transfer,
}

public enum ApprovalStatus
{
    Pending,
    Approved,
    Rejected,
}

public sealed record MaterialRequestLine(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty);

/// <summary>
/// A material request (docs/modules/stock.md): a department asks for items to be issued from the store, moved between warehouses, or bought.
/// Submitting sends it for approval; only an approved request can be fulfilled, by stock entries (issue, transfer) or purchase orders
/// (purchase) that name it. What is left can be stopped when it is no longer needed.
/// </summary>
public sealed class MaterialRequest : DocumentBase
{
    private List<MaterialRequestLine> _lines = [];

    private MaterialRequest()
    {
        Department = string.Empty;
    }

    private MaterialRequest(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        Department = string.Empty;
    }

    public override string DocumentType => "Material Request";

    public MaterialRequestType Type { get; private set; }

    /// <summary>The department asking (e.g. Production, Maintenance).</summary>
    public string Department { get; private set; }

    public DateOnly RequiredBy { get; private set; }

    /// <summary>The store issued from (issue), or the warehouse the items go to (purchase, transfer).</summary>
    public Guid WarehouseId { get; private set; }

    /// <summary>The warehouse a transfer takes the items from.</summary>
    public Guid? SourceWarehouseId { get; private set; }

    public string? Remark { get; private set; }
    public ApprovalStatus Approval { get; private set; }
    public string? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public string? RejectReason { get; private set; }

    /// <summary>The rest is no longer needed: nothing more is issued, moved or ordered against it.</summary>
    public bool IsStopped { get; private set; }

    public string? StopReason { get; private set; }
    public IReadOnlyList<MaterialRequestLine> Lines => _lines;

    /// <summary>Submitted, approved and not stopped: stock entries or purchase orders may be made against it.</summary>
    public bool IsOpen => DocStatus == DocStatus.Submitted && Approval == ApprovalStatus.Approved && !IsStopped;

    public static MaterialRequest Create(Guid companyId, MaterialRequestType type, DateOnly date, DateOnly? requiredBy, string department, Guid warehouseId,
        Guid? sourceWarehouseId, IReadOnlyList<MaterialRequestLine> lines, string? remark)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (string.IsNullOrWhiteSpace(department))
        {
            throw new DomainException("stock.request_department", "Say which department is asking.");
        }

        if (lines.Count == 0 || lines.Any(l => l.Qty <= 0m || decimal.Round(l.Qty, 3) != l.Qty))
        {
            throw new DomainException("stock.request_lines", "A material request needs lines with a positive quantity (at most three decimals).");
        }

        if (lines.Select(l => l.ItemId).Distinct().Count() != lines.Count)
        {
            throw new DomainException("stock.request_duplicate", "Each item appears once on a request; put the whole quantity on one line.");
        }

        if (type == MaterialRequestType.Transfer ? sourceWarehouseId is null || sourceWarehouseId == warehouseId : sourceWarehouseId is not null)
        {
            throw new DomainException("stock.request_warehouse", type == MaterialRequestType.Transfer
                ? "A transfer request needs a source warehouse other than the target."
                : "Only a transfer request has a source warehouse.");
        }

        var needed = requiredBy ?? date;
        if (needed < date)
        {
            throw new DomainException("stock.request_date", "The required-by date cannot be before the request date.");
        }

        return new MaterialRequest(companyId, date)
        {
            Type = type, Department = department.Trim(), RequiredBy = needed, WarehouseId = warehouseId, SourceWarehouseId = sourceWarehouseId,
            _lines = lines.ToList(), Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim(), Approval = ApprovalStatus.Pending,
        };
    }

    public void Approve(string? by, DateTimeOffset at)
    {
        EnsureAwaitingApproval();
        Approval = ApprovalStatus.Approved;
        ApprovedBy = by;
        ApprovedAt = at;
    }

    public void Reject(string reason, string? by, DateTimeOffset at)
    {
        EnsureAwaitingApproval();
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("stock.request_reject_reason", "Give a reason for rejecting the request.");
        }

        Approval = ApprovalStatus.Rejected;
        RejectReason = reason.Trim();
        ApprovedBy = by;
        ApprovedAt = at;
    }

    public void Stop(string? reason)
    {
        if (!IsOpen)
        {
            throw new DomainException("stock.request_not_open", $"{Name} is not an approved open request.");
        }

        IsStopped = true;
        StopReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    private void EnsureAwaitingApproval()
    {
        if (DocStatus != DocStatus.Submitted || Approval != ApprovalStatus.Pending)
        {
            throw new DomainException("stock.request_not_pending", $"{Name} is not waiting for approval.");
        }
    }

    /// <summary>
    /// Checks a stock entry against the request: the entry's purpose matches the request, its items are on it, and with
    /// <paramref name="fulfilledBefore"/> (what other submitted entries already moved) it does not move more than requested.
    /// </summary>
    /// <returns>Why the entry does not fit, or null.</returns>
    public string? CheckFulfilment(IReadOnlyList<(Guid ItemId, string ItemCode, decimal Qty)> entryLines, IReadOnlyDictionary<Guid, decimal>? fulfilledBefore)
    {
        ArgumentNullException.ThrowIfNull(entryLines);
        if (!IsOpen)
        {
            return IsStopped ? $"{Name} is stopped." : $"{Name} is not approved.";
        }

        foreach (var group in entryLines.GroupBy(l => l.ItemId))
        {
            var line = _lines.FirstOrDefault(l => l.ItemId == group.Key);
            if (line is null)
            {
                return $"{group.First().ItemCode} is not on {Name}.";
            }

            if (fulfilledBefore is not null)
            {
                var left = line.Qty - fulfilledBefore.GetValueOrDefault(group.Key);
                if (group.Sum(l => l.Qty) > left)
                {
                    return $"{line.ItemCode}: {Name} asks for {line.Qty:0.###} {line.Uom}; {Math.Max(left, 0m):0.###} is left to {(Type == MaterialRequestType.Issue ? "issue" : "move")}.";
                }
            }
        }

        return null;
    }
}

public interface IMaterialRequestRepository
{
    Task<MaterialRequest?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Loads the request locking its row until the transaction ends, so two stock entries against it are checked one after the other.</summary>
    Task<MaterialRequest?> LockAsync(Guid id, CancellationToken cancellationToken);

    Task<MaterialRequest?> FindAsync(Guid companyId, string number, CancellationToken cancellationToken);
    Task<IReadOnlyList<MaterialRequest>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Per request and item, what submitted stock entries naming the request moved, leaving out <paramref name="exceptEntryId"/>.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, decimal>>> FulfilledByEntriesAsync(IReadOnlyCollection<Guid> requestIds, Guid? exceptEntryId,
        CancellationToken cancellationToken);

    void Add(MaterialRequest request);
}
