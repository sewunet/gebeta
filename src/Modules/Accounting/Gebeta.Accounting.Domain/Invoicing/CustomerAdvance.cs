using Gebeta.SharedKernel;

namespace Gebeta.Accounting.Domain.Invoicing;

/// <summary>Part of an advance set against a customer's invoice: the amount and the VAT in it, reversed from VAT payable because the invoice charges it in full.</summary>
public sealed record AdvanceApplication(Guid InvoiceId, string? InvoiceNumber, DateOnly Date, decimal Amount, decimal VatAmount, Guid JournalId);

/// <summary>
/// Money received from a customer before the invoice (a deposit on an order). For a VAT-registered seller VAT is due when the payment is received, before
/// the goods or the invoice (VAT Proclamation 1341/2024, time of supply; VERIFY): the VAT share of the amount (rate / (100 + rate)) goes to VAT payable at
/// once and the rest is held as a liability to the customer until it is set against their invoices. Setting it against an invoice clears that much of the
/// invoice and takes the advance's VAT share back out of VAT payable, since the invoice charges VAT on the whole sale.
/// </summary>
public sealed class CustomerAdvance : DocumentBase
{
    /// <summary>Customer Advances: what the company holds for customers until invoiced.</summary>
    public const string AdvancesAccount = "2120";

    private List<AdvanceApplication> _applications = [];

    private CustomerAdvance()
    {
        CustomerName = string.Empty;
        BankAccountCode = string.Empty;
    }

    private CustomerAdvance(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        CustomerName = string.Empty;
        BankAccountCode = string.Empty;
    }

    public override string DocumentType => "Customer Advance";

    public Guid CustomerId { get; private set; }
    public string CustomerName { get; private set; }
    public decimal Amount { get; private set; }
    public decimal VatPercent { get; private set; }
    public decimal VatAmount { get; private set; }
    public string BankAccountCode { get; private set; }
    public string? Reference { get; private set; }

    /// <summary>The sales order the advance is for, by number.</summary>
    public string? OrderReference { get; private set; }

    public IReadOnlyList<AdvanceApplication> Applications => _applications;
    public decimal Applied => _applications.Sum(a => a.Amount);
    public decimal Remaining => Amount - Applied;

    public static CustomerAdvance Receive(Guid companyId, Guid customerId, string customerName, DateOnly date, decimal amount, decimal vatPercent, string bankAccountCode,
        string? reference, string? orderReference)
    {
        if (amount <= 0m)
        {
            throw new DomainException("accounting.advance_amount", "An advance is an amount above zero.");
        }

        return new CustomerAdvance(companyId, date)
        {
            CustomerId = customerId, CustomerName = customerName, Amount = Rounding.ToCurrency(amount), VatPercent = vatPercent, VatAmount = VatIn(amount, vatPercent),
            BankAccountCode = bankAccountCode, Reference = Clean(reference, 140), OrderReference = Clean(orderReference, 60),
        };
    }

    /// <summary>The VAT contained in a VAT-inclusive amount.</summary>
    public static decimal VatIn(decimal amount, decimal vatPercent) => vatPercent <= 0m ? 0m : Rounding.ToCurrency(amount * vatPercent / (100m + vatPercent));

    public IReadOnlyList<(string AccountCode, decimal Debit, decimal Credit, string Description)> ReceiptLines()
    {
        var label = $"Advance {Name} · {CustomerName}{(OrderReference is null ? string.Empty : $" · {OrderReference}")}";
        var lines = new List<(string, decimal, decimal, string)> { (BankAccountCode, Amount, 0m, label), (AdvancesAccount, 0m, Amount - VatAmount, label) };
        if (VatAmount > 0m)
        {
            lines.Add((Invoice.OutputVatAccount, 0m, VatAmount, $"{label} · VAT on advance"));
        }

        return lines;
    }

    /// <summary>Checks and works out setting <paramref name="amount"/> of this advance against <paramref name="invoice"/>; the caller posts the journal and records it.</summary>
    public (decimal Vat, IReadOnlyList<(string AccountCode, decimal Debit, decimal Credit, string Description)> Lines) PrepareApplication(Invoice invoice, decimal amount)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        amount = Rounding.ToCurrency(amount);
        if (DocStatus != DocStatus.Submitted)
        {
            throw new DomainException("accounting.advance_state", $"{Name} is not a received advance.");
        }

        if (invoice.Kind != InvoiceKind.Sales || invoice.IsReturn || invoice.DocStatus != DocStatus.Submitted || invoice.PartyId != CustomerId || invoice.CompanyId != CompanyId)
        {
            throw new DomainException("accounting.advance_invoice", $"An advance is set against a submitted sales invoice of {CustomerName}.");
        }

        if (amount <= 0m || amount > Remaining || amount > invoice.Outstanding)
        {
            throw new DomainException("accounting.advance_apply", $"Apply between 0 and the smaller of what is left of the advance ({Remaining}) and what is owed on {invoice.Name} ({invoice.Outstanding}).");
        }

        // The last part takes whatever VAT is left, so the advance's VAT is reversed exactly.
        var vat = amount == Remaining ? VatAmount - _applications.Sum(a => a.VatAmount) : VatIn(amount, VatPercent);
        var label = $"Advance {Name} applied to {invoice.Name} · {CustomerName}";
        var lines = new List<(string, decimal, decimal, string)> { (AdvancesAccount, amount - vat, 0m, label), (Invoice.ReceivableAccount, 0m, amount, label) };
        if (vat > 0m)
        {
            lines.Insert(1, (Invoice.OutputVatAccount, vat, 0m, $"{label} · VAT already charged on the advance"));
        }

        return (vat, lines);
    }

    public void RecordApplication(Invoice invoice, decimal amount, decimal vat, DateOnly date, Guid journalId)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        invoice.ApplyPayment(Rounding.ToCurrency(amount));
        _applications = [.. _applications, new AdvanceApplication(invoice.Id, invoice.Name, date, Rounding.ToCurrency(amount), vat, journalId)];
    }

    /// <summary>Cancels an advance nothing has been set against (the receipt is reversed by the caller).</summary>
    public void Withdraw()
    {
        if (_applications.Count > 0)
        {
            throw new DomainException("accounting.advance_applied", $"{Name} has been set against invoices; it cannot be cancelled.");
        }

        Cancel();
    }

    private static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];
}

public interface ICustomerAdvanceRepository
{
    Task<CustomerAdvance?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<CustomerAdvance>> ListAsync(Guid companyId, Guid? customerId, string? orderReference, CancellationToken cancellationToken);
    Task<IReadOnlyList<CustomerAdvance>> ReceivedBetweenAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    void Add(CustomerAdvance advance);
}
