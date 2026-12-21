namespace Gebeta.Accounting.Contracts;

/// <summary>Recurring journals and invoices (docs/requirements/competitive-features.md #9).</summary>
public static class RecurringPermissions
{
    /// <summary>See recurring templates and what is due.</summary>
    public const string Read = "accounting.recurring.read";

    /// <summary>Create, change, pause and delete templates, and create the due documents (which also needs the right to create journals or invoices).</summary>
    public const string Create = "accounting.recurring.create";
    public const string Edit = "accounting.recurring.edit";
    public const string Delete = "accounting.recurring.delete";
}

public sealed record RecurringJournalLineDto(string AccountCode, decimal Debit, decimal Credit, string? Description, Guid? CostCenterId);

public sealed record RecurringInvoiceLineDto(string Description, decimal Quantity, decimal Rate, string AccountCode, bool IsService, bool VatApplicable, Guid? ItemId);

/// <param name="Kind">Journal, SalesInvoice or PurchaseInvoice.</param>
/// <param name="Calendar">Ethiopian or Gregorian: which months the schedule counts.</param>
/// <param name="Frequency">Monthly, Quarterly, HalfYearly or Yearly.</param>
/// <param name="Amount">Journals: total debit. Invoices: net of VAT.</param>
/// <param name="DueDates">The dates due up to the date asked for, oldest first.</param>
public sealed record RecurringDocumentDto(Guid Id, Guid CompanyId, string Name, string Kind, string Calendar, string Frequency, int DayOfMonth, DateOnly StartDate,
    DateOnly? EndDate, DateOnly? NextDate, bool IsActive, Guid? PartyId, string? PartyName, bool CustomerWithholds, int DueDays, string? Remark,
    IReadOnlyList<RecurringJournalLineDto> JournalLines, IReadOnlyList<RecurringInvoiceLineDto> InvoiceLines, decimal Amount, DateOnly? LastDate, string? LastNumber,
    int GeneratedCount, IReadOnlyList<DateOnly> DueDates);

/// <summary>A draft made from a template.</summary>
public sealed record RecurringCreatedDto(Guid TemplateId, string Name, DateOnly Date, string Kind, Guid DocumentId, string? Number);

/// <summary>A due date that could not be made (the template stops there until it is fixed).</summary>
public sealed record RecurringFailedDto(Guid TemplateId, string Name, DateOnly Date, string Message);

public sealed record RecurringRunDto(DateOnly AsOf, IReadOnlyList<RecurringCreatedDto> Created, IReadOnlyList<RecurringFailedDto> Failed);
