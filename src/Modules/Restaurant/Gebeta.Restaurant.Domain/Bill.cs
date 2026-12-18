using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Restaurant.Domain;

public enum PaymentMethod
{
    Cash,
    Card,
    Telebirr,
    CbeBirr,
    BankTransfer,

    /// <summary>On the account of a customer, who pays later.</summary>
    Credit,
}

/// <summary>A dish, or some of it, on a bill, with what it costs before any discount.</summary>
public sealed record BillLine(Guid OrderLineId, Guid ItemId, string Name, string? AmharicName, IReadOnlyList<ChosenAddOn> AddOns, decimal Quantity, GuestPrice Price);

/// <param name="TransactionNumber">Of Telebirr, CBE Birr and bank transfers: required, and used once in the company.</param>
/// <param name="Tendered">Cash the guest handed over, to work out the change.</param>
public sealed record PaymentInput(PaymentMethod Method, decimal Amount, string? TransactionNumber, decimal? Tendered);

/// <summary>Who the bill is for, when it goes to a business or on credit.</summary>
public sealed record Buyer(Guid? CustomerId, string? Name, string? Tin);

/// <summary>Money received (or, below zero, given back) for a bill, in a cashier's shift.</summary>
public sealed class BillPayment
{
    private BillPayment() => By = string.Empty;

    internal BillPayment(Guid id, Guid companyId, Guid shiftId, PaymentMethod method, decimal amount, string? transactionNumber, decimal? tendered, string? reason, string by,
        DateTimeOffset at) =>
        (Id, CompanyId, ShiftId, Method, Amount, TransactionNumber, Tendered, Reason, By, At) = (id, companyId, shiftId, method, amount, transactionNumber, tendered, reason, by, at);

    public Guid Id { get; private set; }
    public Guid CompanyId { get; private set; }
    public Guid ShiftId { get; private set; }
    public PaymentMethod Method { get; private set; }
    public decimal Amount { get; private set; }
    public string? TransactionNumber { get; private set; }
    public decimal? Tendered { get; private set; }

    /// <summary>Why money was given back.</summary>
    public string? Reason { get; private set; }
    public string By { get; private set; }
    public DateTimeOffset At { get; private set; }
}

/// <summary>A paid bill: all of an order, or the part one guest pays. It does not replace the receipt of the sales register machine.</summary>
public sealed class Bill : Entity, IAudited
{
    private List<BillLine> _lines = [];
    private List<BillPayment> _payments = [];

    private Bill()
    {
        Number = string.Empty;
        TaxName = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public Guid OutletId { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid ShiftId { get; private set; }
    public string Number { get; private set; }
    public DateOnly BusinessDay { get; private set; }
    public IReadOnlyList<BillLine> Lines => _lines;
    public IReadOnlyList<BillPayment> Payments => _payments;

    /// <summary>Taken off what the guest pays, with the service charge and tax in it.</summary>
    public decimal Discount { get; private set; }
    public string? DiscountReason { get; private set; }

    /// <summary>After the discount. <see cref="Net"/> includes <see cref="Packaging"/>.</summary>
    public decimal Net { get; private set; }
    public decimal Packaging { get; private set; }
    public decimal ServiceCharge { get; private set; }
    public decimal Tax { get; private set; }
    public decimal Total { get; private set; }
    public string TaxName { get; private set; }
    public decimal TaxPercent { get; private set; }

    public Guid? CustomerId { get; private set; }
    public string? BuyerName { get; private set; }
    public string? BuyerTin { get; private set; }

    /// <summary>The number on the receipt of the sales register machine, typed in by the cashier.</summary>
    public string? FiscalReceiptNumber { get; private set; }

    public decimal Refunded => -_payments.Where(p => p.Amount < 0m).Sum(p => p.Amount);

    /// <summary>Sold to a customer or a buyer with a TIN, who gets an invoice of their own in the books; the others are in one per shift.</summary>
    public bool HasOwnInvoice => CustomerId is not null || BuyerTin is not null;

    /// <summary>What <paramref name="amount"/> of the total consists of; all of it is exactly the bill.</summary>
    public SaleParts Parts(decimal amount)
    {
        decimal Share(decimal part) => Total == 0m ? 0m : Rounding.ToCurrency(part * amount / Total);
        var (packaging, service, tax) = (Share(Packaging), Share(ServiceCharge), Share(Tax));
        return new SaleParts(amount - packaging - service - tax, packaging, service, tax);
    }

    /// <summary>Each refund with what it takes back; together they are never more than the bill.</summary>
    public IReadOnlyList<(BillPayment Payment, SaleParts Parts)> RefundParts()
    {
        var (result, before) = (new List<(BillPayment, SaleParts)>(), 0m);
        foreach (var refund in _payments.Where(p => p.Amount < 0m).OrderBy(p => p.At).ThenBy(p => p.Id))
        {
            var after = before - refund.Amount;
            result.Add((refund, Parts(after) - Parts(before)));
            before = after;
        }

        return result;
    }

    /// <summary>The bill for some of an order, not saved or paid yet. Percent and amount of discount exclude each other.</summary>
    public static Bill Draft(Guid id, GuestOrder order, IReadOnlyList<(Guid LineId, decimal Quantity)> lines, decimal? discountPercent, decimal? discountAmount, string? reason)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (id == Guid.Empty)
        {
            throw new DomainException("restaurant.bill_key", "The bill needs a key from the screen that takes the payment.");
        }

        var bill = new Bill
        {
            Id = id, CompanyId = order.CompanyId, OutletId = order.OutletId, OrderId = order.Id, TaxName = order.Charges.TaxName, TaxPercent = order.Charges.TaxPercent,
            _lines = order.Billable(lines).Select(x => new BillLine(x.Line.Id, x.Line.ItemId, x.Line.Name, x.Line.AmharicName, x.Line.AddOns, x.Quantity, order.Charges.For(x.Line, x.Quantity))).ToList(),
        };
        var full = GuestPrice.Sum(bill._lines.Select(l => l.Price));
        if (discountPercent is < 0 or > 100 || discountAmount < 0 || discountAmount > full.Total || (discountPercent > 0 && discountAmount > 0))
        {
            throw new DomainException("restaurant.discount", "The discount is a percentage up to 100, or an amount up to the total.");
        }

        bill.Discount = Rounding.ToCurrency(discountAmount is > 0 ? discountAmount.Value : full.Total * (discountPercent ?? 0m) / 100m);
        if (bill.Discount > 0m)
        {
            bill.DiscountReason = Outlet.Optional(reason, 200);
        }

        // The discount lowers every part alike, so the tax is on what is really paid, and the parts still add up.
        var share = full.Total == 0m ? 1m : (full.Total - bill.Discount) / full.Total;
        bill.Total = full.Total - bill.Discount;
        bill.Tax = Rounding.ToCurrency(full.Tax * share);
        bill.ServiceCharge = Rounding.ToCurrency(full.ServiceCharge * share);
        bill.Net = bill.Total - bill.Tax - bill.ServiceCharge;
        bill.Packaging = Math.Min(bill.Net, Rounding.ToCurrency(full.Packaging * share));
        return bill;
    }

    public void Pay(string number, DateOnly businessDay, Guid shiftId, Buyer? buyer, IReadOnlyList<PaymentInput> payments, string? fiscalReceiptNumber, string by, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(payments);
        if (Discount > 0m && DiscountReason is null)
        {
            throw new DomainException("restaurant.discount_reason", "Say why there is a discount.");
        }

        (CustomerId, BuyerName) = (buyer?.CustomerId, Outlet.Optional(buyer?.Name, 140));
        if (!string.IsNullOrWhiteSpace(buyer?.Tin))
        {
            var tin = TaxpayerIdentificationNumber.Create(buyer.Tin);
            BuyerTin = tin.IsSuccess ? tin.Value.Value : throw new DomainException("restaurant.tin", tin.Error!.Message);
            if (BuyerName is null)
            {
                throw new DomainException("restaurant.buyer", "Give the buyer's name with the TIN.");
            }
        }

        if (payments.Count > 50 || payments.Any(p => p.Amount <= 0m || Rounding.ToCurrency(p.Amount) != p.Amount) || payments.Sum(p => p.Amount) != Total)
        {
            throw new DomainException("restaurant.payment", $"The payments must add up to {Total:N2} birr, each above zero.");
        }

        foreach (var p in payments)
        {
            var transaction = Transaction(p.TransactionNumber);
            if (transaction is null && p.Method is (PaymentMethod.Telebirr or PaymentMethod.CbeBirr or PaymentMethod.BankTransfer))
            {
                throw new DomainException("restaurant.transaction", $"Give the transaction number of the {Name(p.Method)} payment.");
            }

            if (p.Method == PaymentMethod.Credit && CustomerId is null)
            {
                throw new DomainException("restaurant.credit", "Choose the customer who pays later.");
            }

            if (p.Tendered is { } given && (p.Method != PaymentMethod.Cash || given < p.Amount || given > 100_000_000m))
            {
                throw new DomainException("restaurant.tendered", "The cash received is at least the amount to pay.");
            }

            _payments.Add(new BillPayment(Guid.CreateVersion7(), CompanyId, shiftId, p.Method, p.Amount, transaction, p.Tendered, null, by, at));
        }

        if (_payments.Where(p => p.TransactionNumber is not null).GroupBy(p => (p.Method, p.TransactionNumber)).Any(g => g.Count() > 1))
        {
            throw new DomainException("restaurant.transaction_twice", "The same transaction number is there twice.");
        }

        (Number, BusinessDay, ShiftId) = (number, businessDay, shiftId);
        SetFiscalReceipt(fiscalReceiptNumber);
    }

    public void SetFiscalReceipt(string? number) => FiscalReceiptNumber = Outlet.Optional(number, 40);

    /// <summary>Gives money back, all or part of it. Doing it again with the same key changes nothing.</summary>
    public void Refund(Guid key, Guid shiftId, PaymentMethod method, decimal amount, string? transactionNumber, string reason, string by, DateTimeOffset at)
    {
        if (_payments.Any(p => p.Id == key))
        {
            return;
        }

        var why = Outlet.Text(reason, 200, "Say why the money is given back (at most 200 characters).");
        if (key == Guid.Empty || amount <= 0m || Rounding.ToCurrency(amount) != amount || amount > Total - Refunded)
        {
            throw new DomainException("restaurant.refund", $"Give back more than zero and at most {Total - Refunded:N2} birr.");
        }

        // What was put on credit was never received: it is taken off the account first, and only the rest is paid out.
        var credit = _payments.Where(p => p.Method == PaymentMethod.Credit).Sum(p => p.Amount);
        if (method == PaymentMethod.Credit ? amount > credit : amount > Total - Refunded - credit)
        {
            throw new DomainException("restaurant.refund_credit", $"{credit:N2} birr of this bill is on credit; take that much off the customer's account, and pay back only what was received.");
        }

        _payments.Add(new BillPayment(key, CompanyId, shiftId, method, -amount, Transaction(transactionNumber), null, why, by, at));
    }

    public static string? Transaction(string? number) => Outlet.Optional(number, 60)?.ToUpperInvariant();

    private static string Name(PaymentMethod method) => method switch { PaymentMethod.CbeBirr => "CBE Birr", PaymentMethod.BankTransfer => "bank transfer", _ => method.ToString() };
}

/// <summary>A bill with what its order knows, for the reports.</summary>
/// <param name="Waiter">Who served the order, or who took it when it has no waiter.</param>
public sealed record SoldBill(Bill Bill, ServiceType Service, string Waiter, int Guests, DateTimeOffset OpenedAt, string? GuestName, string? Phone);
