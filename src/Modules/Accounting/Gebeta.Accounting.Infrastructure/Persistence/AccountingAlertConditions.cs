using System.Globalization;
using Gebeta.Accounting.Contracts;
using Gebeta.Accounting.Domain.Invoicing;
using Gebeta.Application;
using Gebeta.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Gebeta.Accounting.Infrastructure.Persistence;

/// <summary>
/// Submitted invoices still owed (outstanding above zero) whose due date passed at least the threshold's number of days ago (docs/requirements/sap-features.md #9).
/// Credit and debit notes are not invoices to collect or pay, so they are left out. The oldest come first, so a cut at the limit keeps the same ones from run to run.
/// </summary>
internal abstract class OverdueInvoicesCondition(AccountingDbContext db, InvoiceKind kind) : IAlertCondition
{
    public abstract string Id { get; }
    public abstract string Name { get; }
    public abstract string Description { get; }

    public string RequiredPermission => InvoicingPermissions.InvoicesRead;

    public AlertThreshold? Threshold { get; } = new("days", 1, 1, 365);

    public async Task<IReadOnlyList<AlertItem>> EvaluateAsync(AlertContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var latestDue = context.Today.AddDays(-context.Threshold);
        var invoices = await db.Set<Invoice>().AsNoTracking()
            .Where(i => i.CompanyId == context.CompanyId && i.Kind == kind && !i.IsReturn && i.DocStatus == DocStatus.Submitted && i.Outstanding > 0m && i.DueDate <= latestDue)
            .OrderBy(i => i.DueDate).ThenBy(i => i.Name).Take(AlertLimits.MaxItems)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return invoices.Select(i =>
        {
            var days = context.Today.DayNumber - i.DueDate.DayNumber;
            var title = string.Create(CultureInfo.InvariantCulture, $"{i.Name}: {i.PartyName}, {days} days overdue");
            var body = string.Create(CultureInfo.InvariantCulture, $"Due {i.DueDate:yyyy-MM-dd}; {i.Outstanding:N2} still outstanding.");
            return new AlertItem(i.Id.ToString("N"), title, body, "Invoice", i.Id);
        }).ToList();
    }
}

internal sealed class OverdueSalesInvoicesCondition(AccountingDbContext db) : OverdueInvoicesCondition(db, InvoiceKind.Sales)
{
    public override string Id => "accounting.overdue-sales-invoices";
    public override string Name => "Overdue sales invoices";
    public override string Description => "Sales invoices that customers have not paid by the due date plus the threshold's days.";
}

internal sealed class OverduePurchaseInvoicesCondition(AccountingDbContext db) : OverdueInvoicesCondition(db, InvoiceKind.Purchase)
{
    public override string Id => "accounting.overdue-purchase-invoices";
    public override string Name => "Overdue purchase invoices";
    public override string Description => "Supplier invoices we have not paid by the due date plus the threshold's days.";
}

/// <summary>
/// Recurring journals and invoices due (docs/requirements/competitive-features.md #9): one item per template and due date, so each month is told once and
/// clears when its draft is made. The threshold reminds that many days ahead, before month close.
/// </summary>
internal sealed class RecurringDueCondition(AccountingDbContext db) : IAlertCondition
{
    public string Id => "accounting.recurring-due";
    public string Name => "Recurring journals and invoices due";
    public string Description => "Rent, accruals and other recurring documents whose date has come (or comes within the threshold's days) and are not made yet.";
    public string RequiredPermission => RecurringPermissions.Read;
    public AlertThreshold? Threshold { get; } = new("days ahead", 0, 0, 30);

    public async Task<IReadOnlyList<AlertItem>> EvaluateAsync(AlertContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var until = context.Today.AddDays(context.Threshold);
        var templates = await db.Set<Gebeta.Accounting.Domain.Recurring.RecurringDocument>().AsNoTracking()
            .Where(t => t.CompanyId == context.CompanyId && t.IsActive && t.NextDate != null && t.NextDate <= until)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return templates
            .SelectMany(t => t.DueDates(until).Select(d => (Template: t, Date: d)))
            .OrderBy(x => x.Date).ThenBy(x => x.Template.Name, StringComparer.Ordinal).Take(AlertLimits.MaxItems)
            .Select(x => new AlertItem(string.Create(CultureInfo.InvariantCulture, $"{x.Template.Id:N}:{x.Date:yyyy-MM-dd}"),
                string.Create(CultureInfo.InvariantCulture, $"{x.Template.Name}: due {x.Date:yyyy-MM-dd} ({Gebeta.Accounting.Domain.Recurring.RecurrenceSchedule.PeriodName(x.Date, x.Template.Calendar)})"),
                x.Template.PartyName is { } party ? $"{x.Template.Kind} for {party}; make it from Recurring documents." : "Journal; make it from Recurring documents.",
                "RecurringDocument", x.Template.Id))
            .ToList();
    }
}
