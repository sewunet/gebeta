using Gebeta.Accounting.Domain.Invoicing;
using Gebeta.Accounting.Domain.Ledger;
using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;

namespace Gebeta.Accounting.Application;

/// <summary>
/// A loading order paid and submitted in Sugar (docs/modules/accounting.md): the sales invoice, already paid into the account the buyer's money went to, with the
/// VAT charged and what the buyer withheld as a receivable. It takes the order's id, so the same sale arriving twice changes nothing.
/// </summary>
public sealed class SugarSaleMadeConsumer(IInvoiceRepository invoices, ModuleJournalPoster poster, IAccountingNumbers numbers, TimeProvider clock)
    : IIntegrationEventConsumer<SugarSaleMade>
{
    internal const string PostedBy = "sugar";

    public async Task HandleAsync(SugarSaleMade sale, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sale);
        if (await invoices.GetAsync(sale.SaleId, cancellationToken).ConfigureAwait(false) is not null)
        {
            return;
        }

        var lines = new[] { new InvoiceLine(sale.Description, sale.Qty, sale.Price, sale.SalesAccount, IsService: false, VatApplicable: sale.Vat > 0m, ItemId: sale.ItemId) };
        var paid = sale.Net + sale.Vat - sale.Withheld;
        var invoice = Invoice.CreateFromTill(sale.SaleId, sale.CompanyId, sale.BuyerId, sale.BuyerName, sale.BuyerTin, sale.Date, sale.Date, lines, sale.Vat, 0m, 0m,
            paid > 0m ? [new TillReceipt(sale.DepositAccount, sale.PaymentDescription, paid)] : [], sale.Number, sale.Number, null, sale.Withheld, sale.WithholdingPercent);
        await SugarInvoices.PostAsync(invoice, sale.CompanyId, sale.Date, invoices, poster, numbers, clock, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// A paid loading order cancelled before loading: a credit note for its whole invoice. Nothing is given back here: what the buyer paid stays to their credit on
/// their account until it is paid back to them.
/// </summary>
public sealed class SugarSaleCancelledConsumer(IInvoiceRepository invoices, ModuleJournalPoster poster, IAccountingNumbers numbers, TimeProvider clock)
    : IIntegrationEventConsumer<SugarSaleCancelled>
{
    public async Task HandleAsync(SugarSaleCancelled cancelled, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancelled);
        if (await invoices.GetAsync(cancelled.ReturnId, cancellationToken).ConfigureAwait(false) is not null)
        {
            return;
        }

        // The sale may still be on its way: then this message is tried again after it.
        var original = await invoices.GetAsync(cancelled.SaleId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"The invoice of {cancelled.Number} is not here yet.");
        if (original.DocStatus != DocStatus.Submitted)
        {
            return;
        }

        var note = Invoice.CreateFromTill(cancelled.ReturnId, original.CompanyId, original.PartyId, original.PartyName, original.PartyTin, cancelled.Date, cancelled.Date,
            original.Lines, original.VatAmount, 0m, 0m, [], cancelled.Number, cancelled.Number, (original.Id, original.Name ?? cancelled.Number), original.WithholdingAmount,
            original.WithholdingRatePercent);
        await SugarInvoices.PostAsync(note, original.CompanyId, cancelled.Date, invoices, poster, numbers, clock, cancellationToken).ConfigureAwait(false);
    }
}

internal static class SugarInvoices
{
    public static async Task PostAsync(Invoice invoice, Guid companyId, DateOnly date, IInvoiceRepository invoices, ModuleJournalPoster poster, IAccountingNumbers numbers,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        invoice.AssignName(await numbers.NextAsync(companyId, invoice.DocumentType, invoice.IsReturn ? "CN-.FY.-.#####" : "SINV-.FY.-.#####", date, cancellationToken)
            .ConfigureAwait(false));
        invoice.Submit();
        invoice.CreatedAt = clock.GetUtcNow();
        invoice.CreatedBy = SugarSaleMadeConsumer.PostedBy;
        invoices.Add(invoice);
        await poster.PostAsync(companyId, invoice.Id, invoice.Name!, JournalSource.SalesInvoice, date, $"{invoice.DocumentType} {invoice.Name} · {invoice.PartyName}",
            invoice.JournalLines().Select(l => new ModuleJournalPoster.Line(l.AccountCode, l.Debit, l.Credit, l.Description)).ToList(), SugarSaleMadeConsumer.PostedBy,
            cancellationToken).ConfigureAwait(false);
    }
}
