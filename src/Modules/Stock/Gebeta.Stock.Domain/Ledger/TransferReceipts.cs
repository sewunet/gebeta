using Gebeta.SharedKernel;

namespace Gebeta.Stock.Domain.Ledger;

/// <summary>Why goods sent were not taken into the destination store.</summary>
public enum RejectionReason
{
    /// <summary>Arrived broken or spoilt.</summary>
    Damaged,

    /// <summary>Never arrived: lost or stolen on the road. Always written off (or claimed from the transporter).</summary>
    Missing,

    /// <summary>Something other than what the dispatch says arrived.</summary>
    WrongItem,

    Other,
}

/// <param name="LineIndex">The dispatch line this answers.</param>
/// <param name="WarehouseId">Where the received goods go: the destination the dispatch named.</param>
public sealed record TransferReceiptLine(int LineIndex, Guid ItemId, string ItemCode, string ItemName, string Uom, Guid TransitWarehouseId, Guid WarehouseId,
    decimal SentQty, decimal ReceivedQty, decimal RejectedQty, RejectionReason? Reason, string? Remark);

/// <summary>What the receiving store counted for one dispatch line.</summary>
public sealed record TransferReceiptCount(int LineIndex, decimal ReceivedQty, decimal RejectedQty, RejectionReason? Reason, string? Remark);

/// <summary>
/// The receiving store's answer to a dispatch (a transfer into a transit warehouse): for every line what arrived and what was rejected and
/// why; received and rejected together must equal what was sent. Submitting moves the received goods from transit into the destination,
/// rejected goods that are physically there (damaged, wrong item, other) into the rejects warehouse when one is named, and writes off the
/// rest (always what never arrived) against the write-off account.
/// </summary>
public sealed class TransferReceipt : DocumentBase
{
    private List<TransferReceiptLine> _lines = [];

    private TransferReceipt()
    {
        DispatchNumber = string.Empty;
        WriteOffAccountCode = StockEntry.DefaultCounterAccount;
    }

    private TransferReceipt(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        DispatchNumber = string.Empty;
        WriteOffAccountCode = StockEntry.DefaultCounterAccount;
    }

    public override string DocumentType => "Transfer Receipt";

    public Guid DispatchId { get; private set; }
    public string DispatchNumber { get; private set; }

    /// <summary>Where rejected goods that did arrive are kept (none: they are written off too).</summary>
    public Guid? RejectsWarehouseId { get; private set; }

    /// <summary>The other side of what is written off (default 5100 Stock Adjustment; a receivable from the transporter for a claim).</summary>
    public string WriteOffAccountCode { get; private set; }

    public string? Remark { get; private set; }

    /// <summary>The transfer out of transit this receipt made, and the write-off issue, once submitted.</summary>
    public Guid? TransferEntryId { get; private set; }

    public Guid? WriteOffEntryId { get; private set; }

    public IReadOnlyList<TransferReceiptLine> Lines => _lines;
    public decimal TotalRejected => _lines.Sum(l => l.RejectedQty);

    public static TransferReceipt Create(StockEntry dispatch, DateOnly date, IReadOnlyList<TransferReceiptCount> counts, Guid? rejectsWarehouseId,
        string? writeOffAccountCode, string? remark, IReadOnlySet<Guid> transitWarehouses)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        ArgumentNullException.ThrowIfNull(counts);
        ArgumentNullException.ThrowIfNull(transitWarehouses);
        if (!dispatch.ViaTransit || dispatch.DocStatus != DocStatus.Submitted)
        {
            throw new DomainException("transfer_receipt.dispatch", $"{dispatch.Name} is not a submitted dispatch through a transit warehouse.");
        }

        if (date < dispatch.PostingDate)
        {
            throw new DomainException("transfer_receipt.date", $"Goods cannot be received before they were dispatched ({dispatch.PostingDate:yyyy-MM-dd}).");
        }

        if (rejectsWarehouseId is { } rejects && transitWarehouses.Contains(rejects))
        {
            throw new DomainException("transfer_receipt.rejects", "Rejected goods are kept in a store, not a transit warehouse.");
        }

        var byLine = counts.GroupBy(c => c.LineIndex).ToDictionary(g => g.Key, g => g.Count() == 1
            ? g.Single()
            : throw new DomainException("transfer_receipt.lines", "Count each dispatch line once."));
        if (byLine.Keys.Any(i => i < 0 || i >= dispatch.Lines.Count))
        {
            throw new DomainException("transfer_receipt.lines", "A count names a line that is not on the dispatch.");
        }

        var lines = new List<TransferReceiptLine>();
        for (var i = 0; i < dispatch.Lines.Count; i++)
        {
            var sent = dispatch.Lines[i];
            if (!byLine.TryGetValue(i, out var c))
            {
                throw new DomainException("transfer_receipt.lines", $"{sent.ItemCode}: say how much of the {sent.Qty:0.###} {sent.Uom} sent arrived.");
            }

            if (c.ReceivedQty < 0m || c.RejectedQty < 0m || decimal.Round(c.ReceivedQty, 3) != c.ReceivedQty || decimal.Round(c.RejectedQty, 3) != c.RejectedQty)
            {
                throw new DomainException("transfer_receipt.qty", $"{sent.ItemCode}: quantities cannot be negative and have at most three decimals.");
            }

            if (c.ReceivedQty + c.RejectedQty != sent.Qty)
            {
                throw new DomainException("transfer_receipt.mismatch",
                    $"{sent.ItemCode}: {sent.Qty:0.###} {sent.Uom} were sent, but received {c.ReceivedQty:0.###} and rejected {c.RejectedQty:0.###} make {c.ReceivedQty + c.RejectedQty:0.###}.");
            }

            if (c.RejectedQty > 0m && c.Reason is null)
            {
                throw new DomainException("transfer_receipt.reason", $"{sent.ItemCode}: say why {c.RejectedQty:0.###} {sent.Uom} were rejected.");
            }

            if (rejectsWarehouseId is { } r && (r == sent.FinalWarehouseId || r == sent.SourceWarehouseId))
            {
                throw new DomainException("transfer_receipt.rejects", "The rejects warehouse is neither where the goods came from nor where they are going.");
            }

            lines.Add(new TransferReceiptLine(i, sent.ItemId, sent.ItemCode, sent.ItemName, sent.Uom, sent.TargetWarehouseId!.Value, sent.FinalWarehouseId!.Value,
                sent.Qty, c.ReceivedQty, c.RejectedQty, c.RejectedQty > 0m ? c.Reason : null, string.IsNullOrWhiteSpace(c.Remark) ? null : c.Remark.Trim()));
        }

        return new TransferReceipt(dispatch.CompanyId, date)
        {
            DispatchId = dispatch.Id, DispatchNumber = dispatch.Name ?? string.Empty, RejectsWarehouseId = rejectsWarehouseId, _lines = lines,
            WriteOffAccountCode = string.IsNullOrWhiteSpace(writeOffAccountCode) ? StockEntry.DefaultCounterAccount : writeOffAccountCode.Trim(),
            Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim(),
        };
    }

    /// <summary>Whether rejected goods of this line go to the rejects warehouse (they arrived) rather than being written off.</summary>
    public bool Kept(TransferReceiptLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return RejectsWarehouseId is not null && line.Reason is not RejectionReason.Missing;
    }

    /// <summary>The stock movements submitting makes: transfers out of transit (received, and kept rejects), and issues written off.</summary>
    public (IReadOnlyList<StockEntryLine> Transfers, IReadOnlyList<StockEntryLine> WriteOffs) Movements()
    {
        var transfers = new List<StockEntryLine>();
        var writeOffs = new List<StockEntryLine>();
        foreach (var l in _lines)
        {
            if (l.ReceivedQty > 0m)
            {
                transfers.Add(new StockEntryLine(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.ReceivedQty, null, l.TransitWarehouseId, l.WarehouseId));
            }

            if (l.RejectedQty > 0m && Kept(l))
            {
                transfers.Add(new StockEntryLine(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.RejectedQty, null, l.TransitWarehouseId, RejectsWarehouseId));
            }
            else if (l.RejectedQty > 0m)
            {
                writeOffs.Add(new StockEntryLine(l.ItemId, l.ItemCode, l.ItemName, l.Uom, l.RejectedQty, null, l.TransitWarehouseId, null));
            }
        }

        return (transfers, writeOffs);
    }

    /// <summary>Submits, recording the stock entries made.</summary>
    public void Submit(Guid? transferEntryId, Guid? writeOffEntryId)
    {
        EnsureDraft();
        (TransferEntryId, WriteOffEntryId) = (transferEntryId, writeOffEntryId);
        Submit();
    }
}
