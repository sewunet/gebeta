using Gebeta.Buying.Domain.Orders;
using Gebeta.SharedKernel;

namespace Gebeta.Buying.Domain.Imports;

/// <summary>
/// A cost of an import under a letter of credit. Most are part of the goods' cost and wait in Goods in Transit until the landed cost moves them into stock;
/// import VAT and the withholding collected at customs are taxes the company gets back, and the LC margin is a deposit with the bank.
/// </summary>
public enum LcCostKind
{
    /// <summary>Sea or air freight to the port of entry: part of the CIF value.</summary>
    Freight,

    /// <summary>Marine or transit insurance: part of the CIF value.</summary>
    Insurance,

    CustomsDuty,
    ExciseTax,
    Surtax,
    ClearingAndForwarding,

    /// <summary>The bank's LC opening, amendment and settlement charges.</summary>
    BankCharges,

    /// <summary>Transport from the port (Djibouti) or dry port to the warehouse.</summary>
    InlandTransport,

    Other,

    /// <summary>VAT paid at customs: input VAT, claimed back in the VAT return (not a cost).</summary>
    ImportVat,

    /// <summary>The 3% withholding collected at customs: a tax credit against income tax (not a cost).</summary>
    CustomsWithholding,

    /// <summary>The margin the bank holds against the LC (a deposit, not a cost).</summary>
    Margin,
}

/// <summary>One cost paid for the import: the journal debits the kind's account and credits the account it was paid from.</summary>
public sealed record LcCost(Guid Id, DateOnly Date, LcCostKind Kind, string? Description, decimal Amount, string PaidFromAccountCode, string? Reference);

public enum LcStatus
{
    Open,

    /// <summary>The goods are received and the costs are in their stock value (a landed cost on the receipt).</summary>
    Closed,

    Cancelled,
}

/// <summary>
/// An import letter of credit (replaces <c>lc_master</c> and <c>cif_value_accounts</c>): the bank's LC number, the supplier and the one purchase order it pays,
/// the amount in the LC's currency and in birr (the FOB value), and the import costs as they are paid. The CIF value (FOB, freight and insurance) is the
/// base customs works duty out on; the landed cost adds every cost that is part of the goods. Closing the LC on the goods received puts those costs into the
/// stock value.
/// </summary>
public sealed class LetterOfCredit : Entity, IAudited
{
    /// <summary>Import costs wait here until the landed cost moves them into stock.</summary>
    public const string GoodsInTransitAccount = "1360";

    public const string MarginAccount = "1365";
    public const string InputVatAccount = "1250";
    public const string WithholdingReceivableAccount = "1260";

    private List<LcCost> _costs = [];

    private LetterOfCredit()
    {
        Number = string.Empty;
        SupplierName = string.Empty;
        Bank = string.Empty;
        Currency = string.Empty;
        OrderNumber = string.Empty;
    }

    public Guid CompanyId { get; private set; }

    /// <summary>The number the bank gave the LC.</summary>
    public string Number { get; private set; }

    public Guid SupplierId { get; private set; }
    public string SupplierName { get; private set; }
    public string Bank { get; private set; }
    public DateOnly OpeningDate { get; private set; }
    public DateOnly? ExpiryDate { get; private set; }

    /// <summary>The LC's currency (USD, EUR, CNY…) and amount in it.</summary>
    public string Currency { get; private set; }

    public decimal ForeignAmount { get; private set; }

    /// <summary>Birr for one unit of the currency (the bank's rate when the LC was opened).</summary>
    public decimal ExchangeRate { get; private set; }

    public Guid OrderId { get; private set; }
    public string OrderNumber { get; private set; }
    public LcStatus Status { get; private set; }
    public IReadOnlyList<LcCost> Costs => _costs;

    /// <summary>The receipt the costs went onto when the LC was closed, and the source id of that landed cost.</summary>
    public Guid? ReceiptId { get; private set; }

    public Guid? LandedCostSourceId { get; private set; }
    public DateOnly? ClosedOn { get; private set; }

    public decimal FobValue => Rounding.ToCurrency(ForeignAmount * ExchangeRate);
    public decimal CifValue => FobValue + Sum(LcCostKind.Freight, LcCostKind.Insurance);
    public decimal LandedCosts => _costs.Where(c => IsLanded(c.Kind)).Sum(c => c.Amount);
    public decimal LandedValue => FobValue + LandedCosts;
    public decimal RecoverableTaxes => Sum(LcCostKind.ImportVat, LcCostKind.CustomsWithholding);
    public decimal MarginDeposited => Sum(LcCostKind.Margin);

    /// <summary>Whether the kind is part of the goods' cost (moved into stock by the landed cost).</summary>
    public static bool IsLanded(LcCostKind kind) => kind is not (LcCostKind.ImportVat or LcCostKind.CustomsWithholding or LcCostKind.Margin);

    /// <summary>The account a cost of the kind is debited to.</summary>
    public static string AccountOf(LcCostKind kind) => kind switch
    {
        LcCostKind.ImportVat => InputVatAccount,
        LcCostKind.CustomsWithholding => WithholdingReceivableAccount,
        LcCostKind.Margin => MarginAccount,
        _ => GoodsInTransitAccount,
    };

    public static LetterOfCredit Open(string number, PurchaseOrder order, string bank, DateOnly openingDate, DateOnly? expiryDate, string currency, decimal foreignAmount,
        decimal exchangeRate)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (string.IsNullOrWhiteSpace(number) || number.Trim().Length > 60)
        {
            throw new DomainException("buying.lc_number", "Give the LC number the bank issued (at most 60 characters).");
        }

        if (order.DocStatus != DocStatus.Submitted || order.IsClosed)
        {
            throw new DomainException("buying.lc_order", $"{order.Name} is not an open submitted purchase order.");
        }

        if (string.IsNullOrWhiteSpace(bank) || bank.Trim().Length > 140)
        {
            throw new DomainException("buying.lc_bank", "Name the bank that opened the LC.");
        }

        var cur = (currency ?? string.Empty).Trim().ToUpperInvariant();
        if (cur.Length != 3 || !cur.All(char.IsAsciiLetterUpper))
        {
            throw new DomainException("buying.lc_currency", "The currency is a three-letter code such as USD.");
        }

        if (foreignAmount <= 0m || decimal.Round(foreignAmount, 2) != foreignAmount || exchangeRate <= 0m || decimal.Round(exchangeRate, 4) != exchangeRate)
        {
            throw new DomainException("buying.lc_amount", "The LC amount (two decimals) and the exchange rate (four decimals) must be positive.");
        }

        if (expiryDate is { } expiry && expiry < openingDate)
        {
            throw new DomainException("buying.lc_expiry", "The LC cannot expire before it is opened.");
        }

        return new LetterOfCredit
        {
            CompanyId = order.CompanyId, Number = number.Trim(), SupplierId = order.SupplierId, SupplierName = order.SupplierName, Bank = bank.Trim(),
            OpeningDate = openingDate, ExpiryDate = expiryDate, Currency = cur, ForeignAmount = foreignAmount, ExchangeRate = exchangeRate,
            OrderId = order.Id, OrderNumber = order.Name ?? string.Empty, Status = LcStatus.Open,
        };
    }

    /// <summary>Records a cost paid for the import; the caller posts its journal (<see cref="AccountOf"/> against <see cref="LcCost.PaidFromAccountCode"/>).</summary>
    public LcCost AddCost(DateOnly date, LcCostKind kind, string? description, decimal amount, string paidFromAccountCode, string? reference)
    {
        EnsureOpen();
        if (amount <= 0m || Rounding.ToCurrency(amount) != amount)
        {
            throw new DomainException("buying.lc_cost", "A cost is a positive amount in birr and cents.");
        }

        if (string.IsNullOrWhiteSpace(paidFromAccountCode))
        {
            throw new DomainException("buying.lc_cost", "Choose the cash or bank account it was paid from.");
        }

        if (date < OpeningDate)
        {
            throw new DomainException("buying.lc_cost", "A cost cannot be paid before the LC was opened.");
        }

        var cost = new LcCost(Guid.CreateVersion7(), date, kind, Trim(description, 200), amount, paidFromAccountCode.Trim(), Trim(reference, 60));
        _costs = [.. _costs, cost];
        return cost;
    }

    /// <summary>A cost entered by mistake, while the LC is open; the caller reverses its journal.</summary>
    public LcCost RemoveCost(Guid costId)
    {
        EnsureOpen();
        var cost = _costs.FirstOrDefault(c => c.Id == costId) ?? throw new DomainException("buying.lc_cost", "That cost is not on this LC.");
        _costs = _costs.Where(c => c.Id != costId).ToList();
        return cost;
    }

    /// <summary>
    /// Closes the LC on the goods received (<paramref name="receiptId"/>): the caller asks Stock to add the landed costs to that receipt, crediting Goods in
    /// Transit. Without landed costs nothing is sent.
    /// </summary>
    public void Close(Guid receiptId, DateOnly date)
    {
        EnsureOpen();
        if (date < OpeningDate)
        {
            throw new DomainException("buying.lc_close", "The LC cannot be closed before it was opened.");
        }

        (Status, ReceiptId, ClosedOn, LandedCostSourceId) = (LcStatus.Closed, receiptId, date, LandedCosts > 0m ? Guid.CreateVersion7() : null);
    }

    /// <summary>An LC opened by mistake, with no costs on it.</summary>
    public void Cancel()
    {
        EnsureOpen();
        if (_costs.Count > 0)
        {
            throw new DomainException("buying.lc_cancel", $"LC {Number} has costs; remove them first.");
        }

        Status = LcStatus.Cancelled;
    }

    private decimal Sum(params LcCostKind[] kinds) => _costs.Where(c => kinds.Contains(c.Kind)).Sum(c => c.Amount);

    private void EnsureOpen()
    {
        if (Status != LcStatus.Open)
        {
            throw new DomainException("buying.lc_closed", $"LC {Number} is {Status.ToString().ToLowerInvariant()}.");
        }
    }

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var v = value.Trim();
        return v.Length <= max ? v : throw new DomainException("buying.lc_length", $"At most {max} characters.");
    }
}

public interface ILetterOfCreditRepository
{
    Task<LetterOfCredit?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<LetterOfCredit>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    Task<bool> NumberExistsAsync(Guid companyId, string number, CancellationToken cancellationToken);

    /// <summary>An LC of the order that is not cancelled (one LC pays one order).</summary>
    Task<LetterOfCredit?> ForOrderAsync(Guid orderId, CancellationToken cancellationToken);

    void Add(LetterOfCredit lc);
}
