using Gebeta.Application;
using Gebeta.Selling.Contracts;
using Gebeta.Selling.Domain.Orders;
using Gebeta.Selling.Domain.Quotations;
using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Selling.Application;

/// <summary>Sales analysis for a period: orders by customer, item and Ethiopian month, fulfilment, and how quotations convert.</summary>
public sealed record SalesAnalysisQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<SalesAnalysisDto>;

public sealed class SalesAnalysisHandler(ISalesOrderRepository orders, ISalesQuotationRepository quotations, IOrderFulfilment fulfilment, ICompanyAccess access)
    : IQueryHandler<SalesAnalysisQuery, SalesAnalysisDto>
{
    public async Task<Result<SalesAnalysisDto>> Handle(SalesAnalysisQuery query, CancellationToken cancellationToken)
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

        var live = (await orders.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false))
            .Where(o => o.DocStatus == DocStatus.Submitted && o.Name is not null).ToList();
        var names = live.Select(o => o.Name!).ToList();
        var delivered = await fulfilment.DeliveredAsync(query.CompanyId, names, cancellationToken).ConfigureAwait(false);
        var billed = await fulfilment.BilledAsync(query.CompanyId, names, cancellationToken).ConfigureAwait(false);
        decimal ValueOf(SalesOrder o, IReadOnlyDictionary<string, IReadOnlyList<OrderedItemQty>> done) =>
            o.Lines.Sum(l => Rounding.ToCurrency(Math.Min(l.Qty, Math.Max(0m, done.GetValueOrDefault(o.Name!)?.Where(q => q.ItemId == l.ItemId).Sum(q => q.Qty) ?? 0m)) * l.Rate));

        var lines = live.SelectMany(o => o.Lines.Select(l => (Order: o, Line: l))).ToList();
        var net = live.Sum(o => o.NetTotal);
        var byCustomer = live.GroupBy(o => (o.CustomerId, o.CustomerName)).Select(g => new AnalysisRowDto(g.Key.CustomerId, g.Key.CustomerName, null, g.Count(), 0m, g.Sum(o => o.NetTotal)))
            .OrderByDescending(r => r.Amount).Take(20).ToList();
        var byItem = lines.GroupBy(x => (x.Line.ItemId, x.Line.ItemCode, x.Line.ItemName)).Select(g => new AnalysisRowDto(g.Key.ItemId, g.Key.ItemName, g.Key.ItemCode,
            g.Select(x => x.Order.Id).Distinct().Count(), g.Sum(x => x.Line.Qty), g.Sum(x => x.Line.Amount))).OrderByDescending(r => r.Amount).Take(20).ToList();
        var byMonth = live.GroupBy(o => { var e = EthiopianDate.FromGregorian(o.PostingDate); return (e.Year, e.Month); }).OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
            .Select(g => new MonthRowDto(g.Key.Year, g.Key.Month, g.Count(), g.Sum(o => o.NetTotal))).ToList();
        var discount = lines.Where(x => x.Line.DiscountPercent > 0m).Sum(x => Rounding.ToCurrency(x.Line.Qty * x.Line.ListRate) - x.Line.Amount);

        var quotes = await quotations.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        var sent = quotes.Where(q => q.State is QuotationState.Sent or QuotationState.Accepted or QuotationState.Lost).ToList();
        var won = sent.Count(q => q.State == QuotationState.Accepted);
        var lost = sent.Count(q => q.State == QuotationState.Lost);
        var lostReasons = sent.Where(q => q.State == QuotationState.Lost && q.LostReason is not null).GroupBy(q => q.LostReason!).OrderByDescending(g => g.Count())
            .Take(5).Select(g => new ReasonCountDto(g.Key, g.Count())).ToList();
        var deliveredValue = live.Sum(o => ValueOf(o, delivered));
        var billedValue = live.Sum(o => ValueOf(o, billed));
        return new SalesAnalysisDto(query.From, query.To, live.Count, net, live.Count == 0 ? 0m : Rounding.ToCurrency(net / live.Count), deliveredValue, billedValue,
            live.Where(o => !o.IsClosed).Sum(o => o.NetTotal) - live.Where(o => !o.IsClosed).Sum(o => ValueOf(o, delivered)), discount,
            sent.Count, won, lost, sent.Where(q => q.State == QuotationState.Accepted).Sum(q => q.NetTotal), lostReasons, byCustomer, byItem, byMonth);
    }
}
