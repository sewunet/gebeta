using Gebeta.Accounting.Domain.Ledger;
using Gebeta.SharedKernel;

namespace Gebeta.Accounting.Domain.Invoicing;

public enum VatClosingStatus
{
    /// <summary>Closed: the month's VAT is settled in the ledger; what is payable is still owed to the Ministry of Revenue.</summary>
    Closed,

    /// <summary>The payable amount was paid to the Ministry of Revenue.</summary>
    Paid,

    Cancelled,
}

/// <summary>
/// A month's VAT as it goes on the return (VAT Proclamation 1341/2024): output VAT on sales less input VAT on purchases (and VAT paid at customs on
/// imports, posted to input VAT), less the credit carried from earlier months. What is left is payable to the Ministry of Revenue by the end of
/// the following month; an excess of input VAT is carried forward as a credit to the next month.
/// </summary>
/// <param name="OutputVat">Output VAT posted in the month (credit notes netted).</param>
/// <param name="InputVat">Input VAT posted in the month (debit notes netted).</param>
/// <param name="CreditBroughtForward">The input VAT balance at the start of the month: the credit left after the previous return.</param>
public sealed record VatFigures(decimal OutputVat, decimal InputVat, decimal CreditBroughtForward)
{
    private decimal Net => OutputVat - InputVat - CreditBroughtForward;

    /// <summary>Owed to the Ministry of Revenue for the month.</summary>
    public decimal Payable => Math.Max(Net, 0m);

    /// <summary>Input VAT credit left over, carried to the next month.</summary>
    public decimal CreditCarriedForward => Math.Max(-Net, 0m);

    /// <summary>
    /// Output VAT set off against input VAT: the closing journal debits VAT payable and credits input VAT by this amount (the other way round when
    /// negative, e.g. a month with more credit notes than sales). Afterwards the month leaves <see cref="Payable"/> on VAT payable and
    /// <see cref="CreditCarriedForward"/> on input VAT.
    /// </summary>
    public decimal Offset => OutputVat - Payable;
}

/// <summary>
/// The VAT closing of one month (an Ethiopian month for companies on the Ethiopian fiscal year). Months close in order; once closed, nothing more
/// can be posted to the VAT accounts in or before that month, so the return filed stays true. Payment to the Ministry of Revenue is recorded on it.
/// </summary>
public sealed class VatClosing : Entity, IAudited
{
    private VatClosing()
    {
        Label = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Label { get; private set; }
    public DateOnly Start { get; private set; }
    public DateOnly End { get; private set; }

    /// <summary>The last day to file and pay: the end of the following month.</summary>
    public DateOnly DueDate { get; private set; }

    public decimal OutputVat { get; private set; }
    public decimal InputVat { get; private set; }
    public decimal CreditBroughtForward { get; private set; }
    public decimal Offset { get; private set; }
    public decimal Payable { get; private set; }
    public decimal CreditCarriedForward { get; private set; }

    /// <summary>Output and input VAT on the month's invoices (the VAT report); a difference from the ledger is VAT posted by journal, e.g. at customs.</summary>
    public decimal InvoiceOutputVat { get; private set; }

    public decimal InvoiceInputVat { get; private set; }
    public VatClosingStatus Status { get; private set; }

    /// <summary>The closing journal; none when nothing was set off.</summary>
    public Guid? JournalId { get; private set; }

    public string? JournalNumber { get; private set; }
    public DateOnly? PaidOn { get; private set; }
    public string? BankAccountCode { get; private set; }

    /// <summary>The Ministry of Revenue receipt or the bank transfer reference.</summary>
    public string? PaymentReference { get; private set; }

    public Guid? PaymentJournalId { get; private set; }
    public string? PaymentJournalNumber { get; private set; }
    public string? CancelReason { get; private set; }

    /// <param name="lastClosedEnd">End of the latest VAT closing not cancelled, if any. Months close in order.</param>
    public static VatClosing Close(Guid companyId, AccountingPeriod period, DateOnly dueDate, VatFigures figures, decimal invoiceOutputVat, decimal invoiceInputVat,
        DateOnly? lastClosedEnd, string? by, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(figures);
        if (lastClosedEnd is { } last && period.End <= last)
        {
            throw new DomainException("accounting.vat_already_closed", $"VAT for {period.Label} is already closed.");
        }

        if (lastClosedEnd is { } previous && period.Start != previous.AddDays(1))
        {
            throw new DomainException("accounting.vat_order", $"VAT months close in order; close the month after {previous:yyyy-MM-dd} first.");
        }

        return new VatClosing
        {
            CompanyId = companyId, Label = period.Label, Start = period.Start, End = period.End, DueDate = dueDate,
            OutputVat = figures.OutputVat, InputVat = figures.InputVat, CreditBroughtForward = figures.CreditBroughtForward, Offset = figures.Offset,
            Payable = figures.Payable, CreditCarriedForward = figures.CreditCarriedForward, InvoiceOutputVat = invoiceOutputVat, InvoiceInputVat = invoiceInputVat,
            Status = VatClosingStatus.Closed, CreatedAt = at, CreatedBy = by,
        };
    }

    public void AttachJournal(Guid journalId, string journalNumber)
    {
        JournalId = journalId;
        JournalNumber = journalNumber;
    }

    /// <summary>Records the payment to the Ministry of Revenue of <see cref="Payable"/>; the caller posts the journal (VAT payable to the bank).</summary>
    public void Pay(DateOnly date, string bankAccountCode, string? reference, string? by, DateTimeOffset at)
    {
        if (Status != VatClosingStatus.Closed)
        {
            throw new DomainException("accounting.vat_not_open", $"VAT for {Label} is {Status.ToString().ToLowerInvariant()}.");
        }

        if (Payable <= 0m)
        {
            throw new DomainException("accounting.vat_nothing_payable", $"Nothing is payable for {Label}; the credit is carried forward.");
        }

        if (date <= End)
        {
            throw new DomainException("accounting.vat_paid_early", $"VAT for {Label} is paid after the month ends ({End:yyyy-MM-dd}).");
        }

        Status = VatClosingStatus.Paid;
        PaidOn = date;
        BankAccountCode = bankAccountCode;
        PaymentReference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        ModifiedAt = at;
        ModifiedBy = by;
    }

    public void AttachPaymentJournal(Guid journalId, string journalNumber)
    {
        PaymentJournalId = journalId;
        PaymentJournalNumber = journalNumber;
    }

    /// <summary>Cancels the closing (the caller reverses its journals), so the month can be corrected and closed again.</summary>
    public void Cancel(string reason, string? by, DateTimeOffset at)
    {
        if (Status == VatClosingStatus.Cancelled)
        {
            throw new DomainException("accounting.vat_cancelled", $"VAT closing for {Label} is already cancelled.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("accounting.vat_cancel_reason", "Give a reason for cancelling the VAT closing.");
        }

        Status = VatClosingStatus.Cancelled;
        CancelReason = reason.Trim();
        ModifiedAt = at;
        ModifiedBy = by;
    }
}

public interface IVatClosingRepository
{
    Task<VatClosing?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The latest closing not cancelled, whose end is the VAT lock date.</summary>
    Task<VatClosing?> LatestActiveAsync(Guid companyId, CancellationToken cancellationToken);

    Task<IReadOnlyList<VatClosing>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(VatClosing closing);
}
