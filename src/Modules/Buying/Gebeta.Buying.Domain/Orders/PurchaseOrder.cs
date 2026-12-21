using Gebeta.SharedKernel;

namespace Gebeta.Buying.Domain.Orders;

/// <summary>A line of a purchase order. <see cref="WarehouseId"/> is where the goods should arrive (a suggestion for the receipt).</summary>
public sealed record PurchaseOrderLine(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Rate, Guid? WarehouseId, PackedQty? Pack = null)
{
    public decimal Amount => Pack?.Net() ?? Rounding.ToCurrency(Qty * Rate);
}

public enum ApprovalStatus
{
    NotRequired,
    Pending,
    Approved,
    Rejected,
}

/// <summary>
/// A company's rule for approving purchase orders: an order of this net amount or more is approved before it is submitted, by someone other than whoever
/// made or sent it (segregation of duties). No threshold: no approval.
/// </summary>
public sealed class PurchaseApprovalPolicy : Entity
{
    private PurchaseApprovalPolicy()
    {
    }

    public Guid CompanyId { get; private set; }
    public decimal? Threshold { get; private set; }

    public static PurchaseApprovalPolicy For(Guid companyId) => new() { CompanyId = companyId };

    public void Change(decimal? threshold)
    {
        if (threshold is < 0)
        {
            throw new DomainException("buying.approval_threshold", "The approval threshold is zero or more; leave it empty for no approval.");
        }

        Threshold = threshold;
    }

    public bool Requires(decimal netTotal) => Threshold is { } t && netTotal >= t;
}

public enum OrderState
{
    Draft,
    ToReceiveAndBill,
    ToReceive,
    ToBill,
    Completed,
    Closed,
    Cancelled,
}

/// <summary>
/// An order to a supplier. Submitting commits it; goods are received in Stock and billed in Accounting with the order
/// number as their reference, and the order shows how far each line has come. Closing stops it short (nothing more expected).
/// </summary>
public sealed class PurchaseOrder : DocumentBase
{
    private List<PurchaseOrderLine> _lines = [];

    private PurchaseOrder()
    {
        SupplierName = string.Empty;
    }

    private PurchaseOrder(Guid companyId, DateOnly orderDate)
        : base(companyId, orderDate)
    {
        SupplierName = string.Empty;
    }

    public override string DocumentType => "Purchase Order";

    public Guid SupplierId { get; private set; }
    public string SupplierName { get; private set; }
    public DateOnly RequiredBy { get; private set; }
    public string? Remark { get; private set; }
    public bool IsClosed { get; private set; }

    /// <summary>The framework agreement this order calls off against, if any.</summary>
    public Guid? AgreementId { get; private set; }

    /// <summary>The material request (purchase requisition) this order buys for, by its number.</summary>
    public string? MaterialRequestNumber { get; private set; }

    /// <summary>The request for quotation whose award made this order.</summary>
    public string? RfqNumber { get; private set; }

    public ApprovalStatus Approval { get; private set; } = ApprovalStatus.NotRequired;
    public string? ApprovalRequestedBy { get; private set; }
    public string? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public string? RejectReason { get; private set; }

    public IReadOnlyList<PurchaseOrderLine> Lines => _lines;
    public decimal NetTotal => _lines.Sum(l => l.Amount);

    public void FromRfq(string number) => RfqNumber = number;

    /// <summary>Asks for approval instead of submitting: the order stays a draft until approved.</summary>
    public void RequestApproval(string by)
    {
        if (DocStatus != DocStatus.Draft || Approval == ApprovalStatus.Pending)
        {
            throw new DomainException("buying.approval_state", "Only a draft order not already waiting is sent for approval.");
        }

        (Approval, ApprovalRequestedBy, RejectReason, ApprovedBy, ApprovedAt) = (ApprovalStatus.Pending, by, null, null, null);
    }

    /// <summary>Approves and submits the order; the approver is neither who made it nor who sent it for approval.</summary>
    public void Approve(string by, DateTimeOffset at)
    {
        if (Approval != ApprovalStatus.Pending)
        {
            throw new DomainException("buying.approval_state", $"{Name} is not waiting for approval.");
        }

        if (string.Equals(by, CreatedBy, StringComparison.OrdinalIgnoreCase) || string.Equals(by, ApprovalRequestedBy, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("buying.approval_self", "Someone other than whoever made or sent the order approves it.");
        }

        (Approval, ApprovedBy, ApprovedAt) = (ApprovalStatus.Approved, by, at);
        Submit();
    }

    public void Reject(string by, string reason)
    {
        if (Approval != ApprovalStatus.Pending)
        {
            throw new DomainException("buying.approval_state", $"{Name} is not waiting for approval.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("buying.approval_reason", "Say why the order is rejected.");
        }

        (Approval, ApprovedBy, RejectReason) = (ApprovalStatus.Rejected, by, reason.Trim()[..Math.Min(reason.Trim().Length, 500)]);
    }

    public static PurchaseOrder Create(Guid companyId, Guid supplierId, string supplierName, DateOnly orderDate, DateOnly requiredBy, IReadOnlyList<PurchaseOrderLine> lines,
        string? remark, Guid? agreementId = null, string? materialRequestNumber = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0 || lines.Any(l => l.Qty <= 0m || l.Rate < 0m))
        {
            throw new DomainException("buying.order_lines", "A purchase order needs lines with a positive quantity and a rate.");
        }

        if (lines.Select(l => l.ItemId).Distinct().Count() != lines.Count)
        {
            throw new DomainException("buying.order_duplicate", "Each item appears once on an order; put the whole quantity on one line.");
        }

        if (requiredBy < orderDate)
        {
            throw new DomainException("buying.order_date", "The required-by date cannot be before the order date.");
        }

        return new PurchaseOrder(companyId, orderDate)
        {
            SupplierId = supplierId, SupplierName = supplierName, RequiredBy = requiredBy, _lines = lines.ToList(),
            Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim(), AgreementId = agreementId,
            MaterialRequestNumber = string.IsNullOrWhiteSpace(materialRequestNumber) ? null : materialRequestNumber.Trim(),
        };
    }

    public void Close()
    {
        if (DocStatus != DocStatus.Submitted)
        {
            throw new DomainException("buying.order_close", "Only a submitted order can be closed.");
        }

        IsClosed = true;
    }

    public void Reopen()
    {
        if (!IsClosed)
        {
            throw new DomainException("buying.order_reopen", "The order is not closed.");
        }

        IsClosed = false;
    }

    private IReadOnlyCollection<(Guid ItemId, decimal Qty)> Ordered => _lines.Select(l => (l.ItemId, l.Qty)).ToList();

    /// <summary>Where the order stands, given what has been received and billed per item (the shared rules in <see cref="OrderProgress"/>).</summary>
    public OrderState StateFor(IReadOnlyDictionary<Guid, decimal> received, IReadOnlyDictionary<Guid, decimal> billed) =>
        OrderProgress.StateOf(DocStatus, IsClosed, Ordered, received, billed) switch
        {
            OrderProgressState.Draft => OrderState.Draft,
            OrderProgressState.Cancelled => OrderState.Cancelled,
            OrderProgressState.Completed => OrderState.Completed,
            OrderProgressState.Closed => OrderState.Closed,
            OrderProgressState.ToBill => OrderState.ToBill,
            OrderProgressState.ToFulfil => OrderState.ToReceive,
            _ => OrderState.ToReceiveAndBill,
        };

    /// <summary>Share of the ordered quantity covered (each line counted up to its ordered quantity), as a percentage.</summary>
    public decimal PercentOf(IReadOnlyDictionary<Guid, decimal> done) => OrderProgress.PercentOf(Ordered, done);

    protected override void OnCancel()
    {
        IsClosed = false;
    }
}

public interface IPurchaseOrderRepository
{
    Task<PurchaseOrder?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<PurchaseOrder>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    void Add(PurchaseOrder order);

    Task<PurchaseOrder?> FindByNumberAsync(Guid companyId, string number, CancellationToken cancellationToken);

    /// <summary>What submitted orders (closed ones too, cancelled ones not) have called off, per item, for each agreement.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<PurchaseOrder>>> CalledOffAsync(IReadOnlyCollection<Guid> agreementIds, CancellationToken cancellationToken);

    Task<PurchaseApprovalPolicy?> ApprovalPolicyAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(PurchaseApprovalPolicy policy);
}
