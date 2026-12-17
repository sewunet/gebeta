using System.Globalization;
using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Accounting.Domain.Recurring;

public enum RecurringKind
{
    Journal,
    SalesInvoice,
    PurchaseInvoice,
}

/// <summary>Which months the schedule counts: Ethiopian (the default, as the fiscal year is) or Gregorian.</summary>
public enum RecurrenceCalendar
{
    Ethiopian,
    Gregorian,
}

public enum RecurrenceFrequency
{
    Monthly,
    Quarterly,
    HalfYearly,
    Yearly,
}

/// <summary>A journal line to repeat. <c>{month}</c> in the description becomes the period, e.g. "Hidar 2019".</summary>
public sealed record RecurringJournalLine(string AccountCode, decimal Debit, decimal Credit, string? Description, Guid? CostCenterId);

/// <summary>An invoice line to repeat; VAT and withholding are worked out on each invoice. <c>{month}</c> in the description becomes the period.</summary>
public sealed record RecurringInvoiceLine(string Description, decimal Quantity, decimal Rate, string AccountCode, bool IsService, bool VatApplicable, Guid? ItemId);

/// <summary>
/// The dates a recurring document falls on. Ethiopian months are all 30 days, so any day 1–30 exists in each, and Pagume is never a month of its
/// own (as in the fiscal periods, where it belongs to Nehase): a monthly entry on day 30 of Nehase is followed by day 30 of Meskerem. A Gregorian
/// day the month lacks (31, or 29–30 in February) becomes the month's last day.
/// </summary>
public static class RecurrenceSchedule
{
    public static int MonthsPerStep(RecurrenceFrequency frequency) => frequency switch
    {
        RecurrenceFrequency.Monthly => 1,
        RecurrenceFrequency.Quarterly => 3,
        RecurrenceFrequency.HalfYearly => 6,
        _ => 12,
    };

    public static int MaxDay(RecurrenceCalendar calendar) => calendar == RecurrenceCalendar.Ethiopian ? 30 : 31;

    /// <summary>The first date on or after <paramref name="start"/> that falls on <paramref name="day"/> of a month.</summary>
    public static DateOnly First(DateOnly start, RecurrenceCalendar calendar, int day)
    {
        if (calendar == RecurrenceCalendar.Gregorian)
        {
            var inMonth = OnGregorianDay(start.Year, start.Month, day);
            return inMonth >= start ? inMonth : OnGregorianDay(start.AddMonths(1).Year, start.AddMonths(1).Month, day);
        }

        var e = EthiopianDate.FromGregorian(start);
        var (year, month) = e.Month == 13 ? (e.Year + 1, 1) : (e.Year, e.Month); // Pagume: the schedule starts in Meskerem
        var candidate = new EthiopianDate(year, month, day).ToGregorian();
        return candidate >= start ? candidate : AddEthiopianMonths(year, month, 1, day);
    }

    /// <summary>The date one step (1, 3, 6 or 12 months) after <paramref name="current"/>, on <paramref name="day"/> of that month.</summary>
    public static DateOnly Next(DateOnly current, RecurrenceCalendar calendar, RecurrenceFrequency frequency, int day)
    {
        var step = MonthsPerStep(frequency);
        if (calendar == RecurrenceCalendar.Gregorian)
        {
            var month = new DateOnly(current.Year, current.Month, 1).AddMonths(step);
            return OnGregorianDay(month.Year, month.Month, day);
        }

        var e = EthiopianDate.FromGregorian(current);
        return AddEthiopianMonths(e.Year, Math.Min(e.Month, 12), step, day);
    }

    /// <summary>The period a date belongs to, for <c>{month}</c> in descriptions: "Hidar 2019" (Ethiopian) or "November 2026" (Gregorian).</summary>
    public static string PeriodName(DateOnly date, RecurrenceCalendar calendar)
    {
        if (calendar == RecurrenceCalendar.Gregorian)
        {
            return date.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        }

        var e = EthiopianDate.FromGregorian(date);
        return string.Create(CultureInfo.InvariantCulture, $"{EthiopianMonthNames.English(e.MonthName)} {e.Year}");
    }

    private static DateOnly AddEthiopianMonths(int year, int month, int months, int day)
    {
        var index = (month - 1) + months; // months 1–12 only; Pagume is skipped
        return new EthiopianDate(year + index / 12, index % 12 + 1, day).ToGregorian();
    }

    private static DateOnly OnGregorianDay(int year, int month, int day) => new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
}

/// <summary>
/// A journal or invoice entered again every month (or quarter, half-year or year) until an end date: rent, accruals, insurance released from
/// prepaid, service contracts (docs/requirements/competitive-features.md #9). The due ones are created as drafts from a list, so nothing is posted
/// without someone looking at it.
/// </summary>
public sealed class RecurringDocument : Entity, IAudited
{
    public const int MaxCatchUp = 12;

    private List<RecurringJournalLine> _journalLines = [];
    private List<RecurringInvoiceLine> _invoiceLines = [];

    private RecurringDocument()
    {
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public RecurringKind Kind { get; private set; }
    public RecurrenceCalendar Calendar { get; private set; }
    public RecurrenceFrequency Frequency { get; private set; }
    public int DayOfMonth { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly? EndDate { get; private set; }

    /// <summary>The next date a document is due; null once the schedule has passed its end date.</summary>
    public DateOnly? NextDate { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>Invoices: the customer or supplier, and its name when the template was saved.</summary>
    public Guid? PartyId { get; private set; }

    public string? PartyName { get; private set; }
    public bool CustomerWithholds { get; private set; }

    /// <summary>Invoices: days from the invoice date to the due date.</summary>
    public int DueDays { get; private set; }

    /// <summary>Journals: the remark on each entry (<c>{month}</c> becomes the period).</summary>
    public string? Remark { get; private set; }

    public IReadOnlyList<RecurringJournalLine> JournalLines => _journalLines;
    public IReadOnlyList<RecurringInvoiceLine> InvoiceLines => _invoiceLines;
    public DateOnly? LastDate { get; private set; }
    public string? LastNumber { get; private set; }
    public int GeneratedCount { get; private set; }

    public bool IsInvoice => Kind != RecurringKind.Journal;

    public static RecurringDocument Create(Guid companyId, string name, RecurringKind kind, RecurrenceCalendar calendar, RecurrenceFrequency frequency, int dayOfMonth,
        DateOnly startDate, DateOnly? endDate, Guid? partyId, string? partyName, bool customerWithholds, int dueDays, string? remark,
        IReadOnlyList<RecurringJournalLine>? journalLines, IReadOnlyList<RecurringInvoiceLine>? invoiceLines)
    {
        var document = new RecurringDocument { CompanyId = companyId, Kind = kind, IsActive = true };
        document.Define(name, calendar, frequency, dayOfMonth, startDate, endDate, partyId, partyName, customerWithholds, dueDays, remark, journalLines, invoiceLines);
        return document;
    }

    /// <summary>Changes what is repeated and when. The schedule restarts from the start date, after the last document already made.</summary>
    public void Define(string name, RecurrenceCalendar calendar, RecurrenceFrequency frequency, int dayOfMonth, DateOnly startDate, DateOnly? endDate,
        Guid? partyId, string? partyName, bool customerWithholds, int dueDays, string? remark,
        IReadOnlyList<RecurringJournalLine>? journalLines, IReadOnlyList<RecurringInvoiceLine>? invoiceLines)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            throw new DomainException("accounting.recurring_name", "A name is required (at most 140 characters).");
        }

        if (dayOfMonth < 1 || dayOfMonth > RecurrenceSchedule.MaxDay(calendar))
        {
            throw new DomainException("accounting.recurring_day",
                calendar == RecurrenceCalendar.Ethiopian ? "The day must be 1 to 30 (an Ethiopian month has 30 days)." : "The day must be 1 to 31.");
        }

        if (endDate is { } end && end < startDate)
        {
            throw new DomainException("accounting.recurring_end", "The end date cannot be before the start date.");
        }

        if (dueDays is < 0 or > 365)
        {
            throw new DomainException("accounting.recurring_due", "Days to the due date must be 0 to 365.");
        }

        var journal = (journalLines ?? []).ToList();
        var invoice = (invoiceLines ?? []).ToList();
        if (Kind == RecurringKind.Journal)
        {
            if (journal.Count < 2 || journal.Any(l => l.Debit < 0m || l.Credit < 0m || (l.Debit == 0m) == (l.Credit == 0m)))
            {
                throw new DomainException("accounting.recurring_lines", "A journal needs at least two lines, each with either a debit or a credit.");
            }

            if (journal.Sum(l => l.Debit) != journal.Sum(l => l.Credit))
            {
                throw new DomainException("accounting.recurring_balance", "The journal's debits and credits must be equal.");
            }

            if (string.IsNullOrWhiteSpace(remark))
            {
                throw new DomainException("accounting.recurring_remark", "A journal needs a remark.");
            }

            invoice = [];
            (partyId, partyName, customerWithholds) = (null, null, false);
        }
        else
        {
            if (partyId is null)
            {
                throw new DomainException("accounting.recurring_party", Kind == RecurringKind.SalesInvoice ? "Choose the customer." : "Choose the supplier.");
            }

            if (invoice.Count == 0 || invoice.Any(l => string.IsNullOrWhiteSpace(l.Description) || l.Quantity <= 0m || l.Rate < 0m))
            {
                throw new DomainException("accounting.recurring_lines", "An invoice needs at least one line with a description, a quantity and a rate.");
            }

            journal = [];
            if (Kind == RecurringKind.PurchaseInvoice)
            {
                customerWithholds = false;
            }
        }

        Name = name.Trim();
        Calendar = calendar;
        Frequency = frequency;
        DayOfMonth = dayOfMonth;
        StartDate = startDate;
        EndDate = endDate;
        PartyId = partyId;
        PartyName = partyName;
        CustomerWithholds = customerWithholds;
        DueDays = dueDays;
        Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim();
        _journalLines = journal;
        _invoiceLines = invoice;
        var first = RecurrenceSchedule.First(startDate, calendar, dayOfMonth);
        while (LastDate is { } last && first <= last)
        {
            first = RecurrenceSchedule.Next(first, calendar, frequency, dayOfMonth);
        }

        NextDate = endDate is { } stop && first > stop ? null : first;
    }

    public void SetActive(bool active) => IsActive = active;

    /// <summary>The dates due up to <paramref name="asOf"/>, oldest first: a month missed is made too, up to <see cref="MaxCatchUp"/> at once.</summary>
    public IReadOnlyList<DateOnly> DueDates(DateOnly asOf)
    {
        var dates = new List<DateOnly>();
        if (!IsActive)
        {
            return dates;
        }

        for (var d = NextDate; d is { } date && date <= asOf && (EndDate is null || date <= EndDate) && dates.Count < MaxCatchUp;
             d = RecurrenceSchedule.Next(date, Calendar, Frequency, DayOfMonth))
        {
            dates.Add(date);
        }

        return dates;
    }

    /// <summary>A document was made for <paramref name="date"/>: the schedule moves to the next date (or ends).</summary>
    public void MarkGenerated(DateOnly date, string? number)
    {
        if (NextDate != date)
        {
            throw new DomainException("accounting.recurring_order", $"{Name} is next due on {NextDate}, not {date}.");
        }

        LastDate = date;
        LastNumber = number;
        GeneratedCount++;
        var next = RecurrenceSchedule.Next(date, Calendar, Frequency, DayOfMonth);
        NextDate = EndDate is { } end && next > end ? null : next;
    }

    /// <summary>A description or remark with <c>{month}</c> replaced by the period of <paramref name="date"/>.</summary>
    public string Fill(string text, DateOnly date) =>
        (text ?? string.Empty).Replace("{month}", RecurrenceSchedule.PeriodName(date, Calendar), StringComparison.OrdinalIgnoreCase);
}

public interface IRecurringDocumentRepository
{
    Task<RecurringDocument?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<RecurringDocument>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(RecurringDocument document);
    void Remove(RecurringDocument document);
}
