using Gebeta.SharedKernel;

namespace Gebeta.Sugar.Domain;

/// <summary>Who an allocation goes to: the trading corporation, a regional distributor, a consumer cooperative, an industrial user, or another buyer.</summary>
public enum BuyerChannel
{
    Trading,
    Distributor,
    Cooperative,
    Industrial,
    Other,
}

/// <summary>How a buyer paid before loading: a certified payment order (CPO), a bank transfer, or cash at the factory's cashier.</summary>
public enum SalePaymentMethod
{
    Cpo,
    BankTransfer,
    Cash,
}

/// <summary>A line of an allocation as typed: the buyer, the product, the quantity and the price; the handler fills in the names.</summary>
public sealed record AllocationLineInput(Guid BuyerId, BuyerChannel Channel, string Region, Guid ProductId, Guid? WarehouseId, decimal Qty, decimal Price);

/// <summary>What one buyer may take of one product in the period, at the price set for it (before VAT), from a warehouse when Stock is installed.</summary>
/// <param name="Qty">In the product's unit: bags of 50 kg, or tonnes.</param>
public sealed record AllocationLine(Guid Id, Guid BuyerId, string BuyerName, string? BuyerTin, BuyerChannel Channel, string Region, Guid ProductId, string ProductCode,
    string ProductName, decimal UnitKg, Guid? ItemId, Guid? WarehouseId, decimal Qty, decimal Price)
{
    public decimal Tonnes => Math.Round(Qty * UnitKg / 1000m, 3, MidpointRounding.AwayFromZero);

    public decimal Amount => Rounding.ToCurrency(Qty * Price);
}

/// <summary>
/// The allocation of a period, usually a month: how much each buyer may take, of which product, from where, at the price set. Submitted, it is the
/// ceiling loading orders are taken against; to change it, it is cancelled (while no loading order stands against it) and a corrected one made.
/// </summary>
public sealed class SugarAllocation : DocumentBase
{
    public const int MaxDays = 93;

    private List<AllocationLine> _lines = [];

    private SugarAllocation()
    {
        Title = string.Empty;
    }

    private SugarAllocation(Guid companyId, DateOnly from)
        : base(companyId, from)
    {
        Title = string.Empty;
    }

    public override string DocumentType => "Sugar Allocation";

    /// <summary>The first day of the period is the posting date; this is the last.</summary>
    public DateOnly PeriodTo { get; private set; }

    /// <summary>What the period is called, for example the Ethiopian month.</summary>
    public string Title { get; private set; }

    public string? Remark { get; private set; }

    public IReadOnlyList<AllocationLine> Lines => _lines;

    public decimal Qty => _lines.Sum(l => l.Qty);

    public decimal Tonnes => _lines.Sum(l => l.Tonnes);

    public decimal Amount => _lines.Sum(l => l.Amount);

    public static SugarAllocation Create(Guid companyId, DateOnly from, DateOnly to, string title, IReadOnlyList<AllocationLine> lines, string? remark)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (to < from)
        {
            throw new DomainException("sugar.allocation_period", "The period cannot end before it starts.");
        }

        if (to.DayNumber - from.DayNumber + 1 > MaxDays)
        {
            throw new DomainException("sugar.allocation_period", $"An allocation is for a month or a quarter at most ({MaxDays} days).");
        }

        if (lines.Count == 0)
        {
            throw new DomainException("sugar.allocation_lines", "Give at least one buyer and what they may take.");
        }

        foreach (var line in lines)
        {
            if (line.Qty <= 0m)
            {
                throw new DomainException("sugar.allocation_qty", $"Give the quantity {line.BuyerName} may take of {line.ProductCode}.");
            }

            if (line.Price < 0m)
            {
                throw new DomainException("sugar.allocation_price", $"The price of {line.ProductCode} for {line.BuyerName} cannot be negative.");
            }

            if (string.IsNullOrWhiteSpace(line.Region))
            {
                throw new DomainException("sugar.allocation_region", $"Give the region {line.BuyerName}'s sugar goes to.");
            }
        }

        if (lines.GroupBy(l => (l.BuyerId, l.ProductId, l.WarehouseId, Region: l.Region.Trim().ToUpperInvariant())).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            var first = twice.First();
            throw new DomainException("sugar.allocation_twice", $"{first.BuyerName} is given {first.ProductCode} for {first.Region} twice: put it on one line.");
        }

        return new SugarAllocation(companyId, from)
        {
            PeriodTo = to, Title = Text.Required(title, 80, "sugar.allocation_title", "Give the period a name, for example the month."), Remark = Text.Optional(remark, 300),
            _lines = lines.Select(l => l with
            {
                Id = l.Id == Guid.Empty ? Guid.CreateVersion7() : l.Id, Region = l.Region.Trim(), Qty = Math.Round(l.Qty, 3, MidpointRounding.AwayFromZero),
                Price = Math.Round(l.Price, 4, MidpointRounding.AwayFromZero),
            }).ToList(),
        };
    }

    public bool Covers(DateOnly date) => date >= PostingDate && date <= PeriodTo;

    public AllocationLine? Line(Guid lineId) => _lines.FirstOrDefault(l => l.Id == lineId);
}

/// <summary>How the buyer paid, recorded and checked before the order is submitted.</summary>
/// <param name="DepositAccount">The bank (or cash) account the money went into.</param>
/// <param name="Withheld">Income tax the buyer withheld (a withholding agent, 3% of the price before VAT), against its receipt.</param>
public sealed record SalePayment(SalePaymentMethod Method, string? Reference, string? Bank, DateOnly? PaidOn, decimal Amount, string? DepositAccount, decimal Withheld,
    string? WithholdingReceipt);

/// <summary>
/// An order to load sugar for a buyer, against their allocation. It is paid before it is submitted: what the buyer paid, with what they withheld, must
/// come to the order exactly. Submitted, Accounting (when installed) makes the sales invoice, already paid. It is loaded truck by truck on gate passes, never
/// beyond the quantity; while nothing is loaded it can be cancelled, and the money is then owed back to the buyer.
/// </summary>
public sealed class LoadingOrder : DocumentBase
{
    private LoadingOrder()
    {
        AllocationNumber = BuyerName = Region = ProductCode = ProductName = string.Empty;
        Payment = new SalePayment(SalePaymentMethod.Cpo, null, null, null, 0m, null, 0m, null);
    }

    private LoadingOrder(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        AllocationNumber = BuyerName = Region = ProductCode = ProductName = string.Empty;
        Payment = new SalePayment(SalePaymentMethod.Cpo, null, null, null, 0m, null, 0m, null);
    }

    public override string DocumentType => "Loading Order";

    public Guid AllocationId { get; private set; }
    public string AllocationNumber { get; private set; }
    public Guid AllocationLineId { get; private set; }
    public Guid BuyerId { get; private set; }
    public string BuyerName { get; private set; }
    public string? BuyerTin { get; private set; }
    public BuyerChannel Channel { get; private set; }
    public string Region { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductCode { get; private set; }
    public string ProductName { get; private set; }
    public decimal UnitKg { get; private set; }
    public Guid? ItemId { get; private set; }
    public Guid? WarehouseId { get; private set; }
    public decimal Qty { get; private set; }

    /// <summary>The price of one unit before VAT, as allocated.</summary>
    public decimal Price { get; private set; }

    /// <summary>The company's VAT rate on the day: 0 when it is not VAT-registered.</summary>
    public decimal VatPercent { get; private set; }

    /// <summary>The withholding rate the buyer applied, for the invoice; 0 when nothing was withheld.</summary>
    public decimal WithholdingPercent { get; private set; }

    public SalePayment Payment { get; private set; }

    public string? TruckPlate { get; private set; }
    public string? Driver { get; private set; }
    public string? Remark { get; private set; }

    /// <summary>Loaded on submitted gate passes.</summary>
    public decimal Loaded { get; private set; }

    /// <summary>The credit note Accounting makes when the order is cancelled: what the buyer paid is then owed back to them.</summary>
    public Guid? CreditNoteId { get; private set; }

    public decimal Net => Rounding.ToCurrency(Qty * Price);

    public decimal Vat => Rounding.ToCurrency(Net * VatPercent / 100m);

    public decimal Total => Net + Vat;

    /// <summary>What the buyer pays in money: the total less what they withheld.</summary>
    public decimal Payable => Total - Payment.Withheld;

    public decimal Remaining => Qty - Loaded;

    public decimal Tonnes => Math.Round(Qty * UnitKg / 1000m, 3, MidpointRounding.AwayFromZero);

    public bool IsPaid => Payment.Amount > 0m && Payment.Amount == Payable && Payment.PaidOn is not null && !string.IsNullOrWhiteSpace(Payment.Reference)
        && !string.IsNullOrWhiteSpace(Payment.DepositAccount);

    /// <param name="available">What is left of the allocation line, not counting this order.</param>
    public static LoadingOrder Create(SugarAllocation allocation, Guid lineId, DateOnly date, decimal qty, decimal available, decimal vatPercent, SalePayment payment,
        string? truckPlate, string? driver, string? remark)
    {
        ArgumentNullException.ThrowIfNull(allocation);
        ArgumentNullException.ThrowIfNull(payment);
        if (allocation.DocStatus != DocStatus.Submitted)
        {
            throw new DomainException("sugar.order_allocation", $"{allocation.Name ?? "The allocation"} is not submitted: loading orders are taken against a submitted allocation.");
        }

        var line = allocation.Line(lineId) ?? throw new DomainException("sugar.order_line", $"That line is not on {allocation.Name}.");
        if (!allocation.Covers(date))
        {
            throw new DomainException("sugar.order_date",
                $"{allocation.Name} is for {allocation.PostingDate:yyyy-MM-dd} to {allocation.PeriodTo:yyyy-MM-dd}: an order is taken within its period.");
        }

        if (qty <= 0m)
        {
            throw new DomainException("sugar.order_qty", "Give the quantity to load.");
        }

        qty = Math.Round(qty, 3, MidpointRounding.AwayFromZero);
        EnsureWithin(qty, available, line);
        if (vatPercent is < 0m or > 100m)
        {
            throw new DomainException("sugar.order_vat", "A VAT rate is from 0 to 100 percent.");
        }

        var order = new LoadingOrder(allocation.CompanyId, date)
        {
            AllocationId = allocation.Id, AllocationNumber = allocation.Name ?? string.Empty, AllocationLineId = line.Id, BuyerId = line.BuyerId, BuyerName = line.BuyerName,
            BuyerTin = line.BuyerTin, Channel = line.Channel, Region = line.Region, ProductId = line.ProductId, ProductCode = line.ProductCode, ProductName = line.ProductName,
            UnitKg = line.UnitKg, ItemId = line.ItemId, WarehouseId = line.WarehouseId, Qty = qty, Price = line.Price, VatPercent = vatPercent,
            TruckPlate = Text.Optional(truckPlate, 20)?.ToUpperInvariant(), Driver = Text.Optional(driver, 140), Remark = Text.Optional(remark, 300),
        };
        order.Payment = Read(payment, order.Net);
        order.WithholdingPercent = order.Net > 0m && order.Payment.Withheld > 0m ? Math.Round(order.Payment.Withheld / order.Net * 100m, 2, MidpointRounding.AwayFromZero) : 0m;
        return order;
    }

    /// <summary>The order cannot take more than what is left of the allocation line.</summary>
    public static void EnsureWithin(decimal qty, decimal available, AllocationLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (qty > available)
        {
            throw new DomainException("sugar.order_balance",
                $"{line.BuyerName} has {Math.Max(available, 0m):0.###} of {line.ProductCode} left on the allocation for {line.Region}: the order cannot be for {qty:0.###}.");
        }
    }

    private static SalePayment Read(SalePayment payment, decimal net)
    {
        if (payment.Amount < 0m || payment.Withheld < 0m)
        {
            throw new DomainException("sugar.order_payment", "A payment or an amount withheld cannot be negative.");
        }

        if (payment.Withheld > net)
        {
            throw new DomainException("sugar.order_withheld", "The buyer cannot withhold more than the price before VAT.");
        }

        if (payment.Withheld > 0m && string.IsNullOrWhiteSpace(payment.WithholdingReceipt))
        {
            throw new DomainException("sugar.order_withholding_receipt", "Give the number of the buyer's withholding receipt.");
        }

        return payment with
        {
            Reference = Text.Optional(payment.Reference, 60), Bank = Text.Optional(payment.Bank, 80), Amount = Rounding.ToCurrency(payment.Amount),
            DepositAccount = Text.Optional(payment.DepositAccount, 20), Withheld = Rounding.ToCurrency(payment.Withheld),
            WithholdingReceipt = Text.Optional(payment.WithholdingReceipt, 60),
        };
    }

    /// <summary>Before submitting: the money is in, and it comes to the order exactly.</summary>
    public void EnsurePaid()
    {
        if (Payment.PaidOn is null || string.IsNullOrWhiteSpace(Payment.Reference))
        {
            throw new DomainException("sugar.order_unpaid", $"Record the buyer's payment ({MethodName(Payment.Method)} number and date) before the order is submitted.");
        }

        if (string.IsNullOrWhiteSpace(Payment.DepositAccount))
        {
            throw new DomainException("sugar.order_deposit", "Give the account the money went into.");
        }

        if (Payment.Amount != Payable)
        {
            throw new DomainException("sugar.order_amount",
                $"The order comes to {Payable:N2} birr{(Payment.Withheld > 0m ? $" after {Payment.Withheld:N2} withheld" : string.Empty)}, but {Payment.Amount:N2} was paid.");
        }

        if (Payment.PaidOn > PostingDate)
        {
            throw new DomainException("sugar.order_paid_on", "The payment is dated after the order: the buyer pays first.");
        }
    }

    public void RecordLoading(decimal qty)
    {
        if (DocStatus != DocStatus.Submitted)
        {
            throw new DomainException("sugar.order_not_submitted", $"{Name ?? "The order"} is not submitted: only a paid, submitted order is loaded.");
        }

        if (qty <= 0m || qty > Remaining)
        {
            throw new DomainException("sugar.order_overloaded", $"{Name} has {Remaining:0.###} left to load: a truck cannot take {qty:0.###}.");
        }

        Loaded += qty;
    }

    public void UndoLoading(decimal qty) => Loaded = Math.Max(0m, Loaded - qty);

    public void EnsureNothingLoaded()
    {
        if (Loaded > 0m)
        {
            throw new DomainException("sugar.order_loaded", $"{Loaded:0.###} of {Name} is loaded: cancel its gate passes first.");
        }
    }

    /// <summary>Cancels a paid order that nothing was loaded on; the money is owed back to the buyer through the credit note.</summary>
    public void CancelSale(Guid creditNoteId)
    {
        EnsureNothingLoaded();
        Cancel();
        CreditNoteId = creditNoteId;
    }

    public static string MethodName(SalePaymentMethod method) => method switch
    {
        SalePaymentMethod.Cpo => "CPO",
        SalePaymentMethod.BankTransfer => "transfer",
        _ => "receipt",
    };
}

/// <summary>
/// A truck leaving the factory with sugar of a loading order: the plate, the driver and what was loaded and checked at the gate. Submitted, the bags leave the
/// warehouse in Stock (when installed), at their cost, to cost of sales. A loading order is loaded on as many gate passes as trucks.
/// </summary>
public sealed class GatePass : DocumentBase
{
    private GatePass()
    {
        LoadingOrderNumber = BuyerName = ProductCode = ProductName = TruckPlate = Driver = string.Empty;
    }

    private GatePass(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        LoadingOrderNumber = BuyerName = ProductCode = ProductName = TruckPlate = Driver = string.Empty;
    }

    public override string DocumentType => "Gate Pass";

    public Guid LoadingOrderId { get; private set; }
    public string LoadingOrderNumber { get; private set; }
    public Guid BuyerId { get; private set; }
    public string BuyerName { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductCode { get; private set; }
    public string ProductName { get; private set; }
    public decimal UnitKg { get; private set; }
    public Guid? ItemId { get; private set; }
    public Guid? WarehouseId { get; private set; }
    public decimal Qty { get; private set; }
    public string TruckPlate { get; private set; }
    public string? Trailer { get; private set; }
    public string Driver { get; private set; }
    public string? DriverLicence { get; private set; }

    /// <summary>Who counted the bags at the gate.</summary>
    public string? CheckedBy { get; private set; }

    public string? Remark { get; private set; }
    public Guid? StockEntryId { get; private set; }
    public string? StockEntryNumber { get; private set; }

    public decimal Tonnes => Math.Round(Qty * UnitKg / 1000m, 3, MidpointRounding.AwayFromZero);

    /// <summary>Goes out through Stock: the product is an item kept in a warehouse.</summary>
    public bool IssuesStock => ItemId is not null && WarehouseId is not null;

    public static GatePass Create(LoadingOrder order, DateOnly date, decimal qty, string truckPlate, string? trailer, string driver, string? driverLicence, string? checkedBy,
        string? remark)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (order.DocStatus != DocStatus.Submitted)
        {
            throw new DomainException("sugar.pass_order", $"{order.Name ?? "The order"} is not submitted: a truck is loaded only for a paid, submitted order.");
        }

        if (date < order.PostingDate)
        {
            throw new DomainException("sugar.pass_date", $"{order.Name} is of {order.PostingDate:yyyy-MM-dd}: a truck cannot leave before it.");
        }

        qty = Math.Round(qty, 3, MidpointRounding.AwayFromZero);
        if (qty <= 0m)
        {
            throw new DomainException("sugar.pass_qty", "Give what was loaded on the truck.");
        }

        if (qty > order.Remaining)
        {
            throw new DomainException("sugar.order_overloaded", $"{order.Name} has {order.Remaining:0.###} left to load: a truck cannot take {qty:0.###}.");
        }

        return new GatePass(order.CompanyId, date)
        {
            LoadingOrderId = order.Id, LoadingOrderNumber = order.Name ?? string.Empty, BuyerId = order.BuyerId, BuyerName = order.BuyerName, ProductId = order.ProductId,
            ProductCode = order.ProductCode, ProductName = order.ProductName, UnitKg = order.UnitKg, ItemId = order.ItemId, WarehouseId = order.WarehouseId, Qty = qty,
            TruckPlate = Text.Required(truckPlate, 20, "sugar.pass_truck", "Give the truck's plate number.").ToUpperInvariant(), Trailer = Text.Optional(trailer, 20)?.ToUpperInvariant(),
            Driver = Text.Required(driver, 140, "sugar.pass_driver", "Give the driver's name."), DriverLicence = Text.Optional(driverLicence, 40),
            CheckedBy = Text.Optional(checkedBy, 140), Remark = Text.Optional(remark, 300),
        };
    }

    public void RecordIssue(Guid entryId, string number)
    {
        StockEntryId = entryId;
        StockEntryNumber = number;
    }
}
