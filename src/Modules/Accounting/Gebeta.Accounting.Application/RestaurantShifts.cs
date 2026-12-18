using Gebeta.Accounting.Domain.Invoicing;
using Gebeta.Accounting.Domain.Ledger;
using Gebeta.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.SharedKernel;

namespace Gebeta.Accounting.Application;

/// <summary>
/// A cashier shift closed in Restaurant (docs/modules/accounting.md): one sales invoice for all walk-in guests, one for each customer or buyer with a TIN, a
/// credit note for money given back for an earlier shift's bill, and a journal for what was missing or too much in the drawer. Being invoices, they are
/// in the VAT and turnover tax reports, and what is on credit is on the customer's statement. The same shift arriving twice changes nothing.
/// </summary>
public sealed class RestaurantShiftClosedConsumer(
    IInvoiceRepository invoices,
    ModuleJournalPoster poster,
    IAccountingNumbers numbers,
    TimeProvider clock) : IIntegrationEventConsumer<RestaurantShiftClosed>
{
    private const string PostedBy = "restaurant";

    public async Task HandleAsync(RestaurantShiftClosed shift, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shift);
        foreach (var sale in shift.Sales)
        {
            if (await invoices.GetAsync(sale.Id, cancellationToken).ConfigureAwait(false) is null)
            {
                await PostAsync(shift, sale, cancellationToken).ConfigureAwait(false);
            }
        }

        if (shift.CashDifference != 0m)
        {
            var (amount, isShort) = (Math.Abs(shift.CashDifference), shift.CashDifference < 0m);
            var remark = $"Cash {(isShort ? "missing from" : "too much in")} the drawer of {shift.Cashier}, shift {shift.Number}, {shift.Outlet}";
            await poster.PostAsync(shift.CompanyId, shift.CloseId, shift.Number, JournalSource.Restaurant, shift.BusinessDay, remark,
                isShort ? [new(shift.ShortAccount, amount, 0m, null), new(shift.CashAccount, 0m, amount, null)]
                    : [new(shift.CashAccount, amount, 0m, null), new(shift.OverAccount, 0m, amount, null)],
                PostedBy, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task PostAsync(RestaurantShiftClosed shift, RestaurantSale sale, CancellationToken cancellationToken)
    {
        var lines = new[] { ("Food and drinks", sale.Net, shift.SalesAccount), ("Packaging", sale.Packaging, shift.SalesAccount), ("Service charge", sale.ServiceCharge, shift.ServiceChargeAccount) }
            .Where(l => l.Item2 != 0m || l.Item1 == "Food and drinks")
            .Select(l => new InvoiceLine($"{l.Item1} · {shift.Outlet} · {sale.Reference}", 1m, l.Item2, l.Item3, IsService: true)).ToList();
        var isTurnoverTax = sale.TaxName == "TOT";
        var invoice = Invoice.CreateFromTill(sale.Id, shift.CompanyId, sale.CustomerId ?? Guid.Empty, sale.BuyerName ?? $"Walk-in guests · {shift.Outlet}", sale.BuyerTin,
            shift.BusinessDay, sale.AgainstId is null && sale.CustomerId is not null ? shift.BusinessDay.AddDays(30) : shift.BusinessDay, lines, isTurnoverTax ? 0m : sale.Tax,
            isTurnoverTax ? sale.Tax : 0m, sale.TaxPercent, sale.Receipts.Select(r => new TillReceipt(r.AccountCode, r.Method, r.Amount)).ToList(), shift.Number, sale.Reference,
            sale.AgainstId is { } id ? (id, sale.AgainstNumber ?? sale.Reference) : null);
        if (invoice.IsReturn && invoice.Owed > 0m)
        {
            // Taken off the customer's account. The earlier shift may still be on its way: then this message is tried again after it.
            var locked = await invoices.LockAsync([sale.AgainstId!.Value], cancellationToken).ConfigureAwait(false);
            var original = locked.Count > 0 ? locked[0] : throw new InvalidOperationException($"The invoice of {sale.AgainstNumber} is not here yet.");
            if (original.DocStatus == DocStatus.Submitted && original.Outstanding > 0m)
            {
                original.ApplyPayment(Math.Min(original.Outstanding, invoice.Owed)); // what the customer has paid meanwhile stays to their credit in 1200
                original.ModifiedAt = clock.GetUtcNow();
            }
        }

        invoice.AssignName(await numbers.NextAsync(shift.CompanyId, invoice.DocumentType, invoice.IsReturn ? "CN-.FY.-.#####" : "SINV-.FY.-.#####", shift.BusinessDay, cancellationToken)
            .ConfigureAwait(false));
        invoice.Submit();
        invoice.CreatedAt = clock.GetUtcNow();
        invoice.CreatedBy = PostedBy;
        invoices.Add(invoice);
        await poster.PostAsync(shift.CompanyId, invoice.Id, invoice.Name!, JournalSource.SalesInvoice, shift.BusinessDay, $"{invoice.DocumentType} {invoice.Name} · {invoice.PartyName}",
            invoice.JournalLines().Select(l => new ModuleJournalPoster.Line(l.AccountCode, l.Debit, l.Credit, l.Description)).ToList(), PostedBy, cancellationToken).ConfigureAwait(false);
    }
}
