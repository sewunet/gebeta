using Gebeta.Application;
using Gebeta.Buying.Contracts;
using Gebeta.Buying.Domain.Orders;
using Gebeta.Buying.Domain.Quotations;
using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Buying.Application;

/// <summary>Purchase analysis for a period: orders by supplier, item and Ethiopian month, receiving, approvals, and what quotations saved.</summary>
public sealed record PurchaseAnalysisQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<PurchaseAnalysisDto>;

public sealed class PurchaseAnalysisHandler(IPurchaseOrderRepository orders, IRfqRepository rfqs, IOrderFulfilment fulfilment, ICompanyAccess access, TimeProvider clock)
    : IQueryHandler<PurchaseAnalysisQuery, PurchaseAnalysisDto>
{
    public async Task<Result<PurchaseAnalysisDto>> Handle(PurchaseAnalysisQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.To < query.From || query.To.DayNumber - query.From.DayNumber > 800)
        {
            return Error.Validation("Choose a period of up to two years.");
        }

        var all = await orders.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        var live = all.Where(o => o.DocStatus == DocStatus.Submitted && o.Name is not null).ToList();
        var received = await fulfilment.ReceivedAsync(query.CompanyId, live.Select(o => o.Name!).ToList(), cancellationToken).ConfigureAwait(false);
        decimal ReceivedValue(PurchaseOrder o) =>
            o.Lines.Sum(l => Rounding.ToCurrency(Math.Min(l.Qty, Math.Max(0m, received.GetValueOrDefault(o.Name!)?.Where(q => q.ItemId == l.ItemId).Sum(q => q.Qty) ?? 0m)) * l.Rate));
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);
        var late = live.Where(o => !o.IsClosed && o.RequiredBy < today && ReceivedValue(o) < o.NetTotal).ToList();

        var lines = live.SelectMany(o => o.Lines.Select(l => (Order: o, Line: l))).ToList();
        var net = live.Sum(o => o.NetTotal);
        var bySupplier = live.GroupBy(o => (o.SupplierId, o.SupplierName)).Select(g => new SupplierRowDto(g.Key.SupplierId, g.Key.SupplierName, g.Count(), g.Sum(o => o.NetTotal),
            g.Count(o => !o.IsClosed && o.RequiredBy < today && ReceivedValue(o) < o.NetTotal))).OrderByDescending(r => r.Amount).Take(20).ToList();
        var byItem = lines.GroupBy(x => (x.Line.ItemId, x.Line.ItemCode, x.Line.ItemName)).Select(g => new PurchaseItemRowDto(g.Key.ItemId, g.Key.ItemCode, g.Key.ItemName,
            g.Select(x => x.Order.Id).Distinct().Count(), g.Sum(x => x.Line.Qty), g.Sum(x => x.Line.Amount), g.Min(x => x.Line.Rate), g.Max(x => x.Line.Rate)))
            .OrderByDescending(r => r.Amount).Take(20).ToList();
        var byMonth = live.GroupBy(o => { var e = EthiopianDate.FromGregorian(o.PostingDate); return (e.Year, e.Month); }).OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
            .Select(g => new PurchaseMonthDto(g.Key.Year, g.Key.Month, g.Count(), g.Sum(o => o.NetTotal))).ToList();

        // What awarding on quotations saved against the average valid price quoted for each awarded line.
        var awarded = (await rfqs.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .Where(r => r.State == RfqState.Awarded && r.PostingDate >= query.From && r.PostingDate <= query.To).ToList();
        var savings = awarded.Sum(r => r.Awards.Sum(a =>
        {
            var qty = r.Lines.First(l => l.ItemId == a.ItemId).Qty;
            var prices = r.Quotations.Where(q => q.RateFor(a.ItemId) is not null).Select(q => q.RateFor(a.ItemId)!.Value).ToList();
            return prices.Count == 0 ? 0m : Rounding.ToCurrency((prices.Average() - a.Rate) * qty);
        }));
        var single = awarded.Sum(r => r.Awards.Count(a => r.Quotations.Count(q => q.RateFor(a.ItemId) is not null) < RequestForQuotation.QuotationsExpected));
        return new PurchaseAnalysisDto(query.From, query.To, live.Count, net, live.Sum(ReceivedValue), late.Count, late.Sum(o => o.NetTotal - ReceivedValue(o)),
            all.Count(o => o.Approval == ApprovalStatus.Pending), live.Count(o => o.Approval == ApprovalStatus.Approved), live.Count(o => o.RfqNumber is not null),
            live.Count(o => o.AgreementId is not null), awarded.Count, savings, single, bySupplier, byItem, byMonth);
    }
}
