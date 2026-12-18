using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Domain;

/// <summary>The accounts an outlet's sales go to when Accounting is installed (docs/modules/restaurant.md). A drawer or a wallet can have its own account.</summary>
/// <param name="Shortage">What is missing from a drawer; <paramref name="Surplus"/> what is too much.</param>
/// <param name="Ingredients">The cost of what was sold; <paramref name="Waste"/> that of cooked dishes that were cancelled.</param>
public sealed record OutletAccounts(string Sales = "4100", string ServiceCharge = "4100", string Cash = "1110", string Card = "1120", string Telebirr = "1120",
    string CbeBirr = "1120", string Bank = "1120", string Shortage = "6900", string Surplus = "4200", string Ingredients = "5000", string Waste = "5100")
{
    public IReadOnlyList<string> All => [Sales, ServiceCharge, Cash, Card, Telebirr, CbeBirr, Bank, Shortage, Surplus, Ingredients, Waste];

    public string Of(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => Cash,
        PaymentMethod.Card => Card,
        PaymentMethod.Telebirr => Telebirr,
        PaymentMethod.CbeBirr => CbeBirr,
        PaymentMethod.BankTransfer => Bank,
        _ => throw new DomainException("restaurant.credit_account", "Credit is owed by the customer; no money comes in."),
    };

    /// <summary>The codes trimmed; none may be empty.</summary>
    public OutletAccounts Checked()
    {
        static string Code(string? code) => Outlet.Text(code, 20, "Give every account its code.");
        return new(Code(Sales), Code(ServiceCharge), Code(Cash), Code(Card), Code(Telebirr), Code(CbeBirr), Code(Bank), Code(Shortage), Code(Surplus), Code(Ingredients), Code(Waste));
    }
}

/// <summary>What some of a bill's total consists of.</summary>
public sealed record SaleParts(decimal Net, decimal Packaging, decimal ServiceCharge, decimal Tax)
{
    public static readonly SaleParts None = new(0m, 0m, 0m, 0m);
    public decimal Total => Net + Packaging + ServiceCharge + Tax;
    public static SaleParts operator +(SaleParts a, SaleParts b) => new(a.Net + b.Net, a.Packaging + b.Packaging, a.ServiceCharge + b.ServiceCharge, a.Tax + b.Tax);
    public static SaleParts operator -(SaleParts a, SaleParts b) => new(a.Net - b.Net, a.Packaging - b.Packaging, a.ServiceCharge - b.ServiceCharge, a.Tax - b.Tax);
}

/// <summary>Money received in a way of paying; below zero when more was given back.</summary>
public sealed record Received(PaymentMethod Method, decimal Amount);

/// <summary>
/// One sales document of a closed shift: everything walk-in guests bought, the bill of a customer or of a buyer with a TIN, or money given back in this
/// shift for a bill of an earlier one (<paramref name="AgainstId"/>).
/// </summary>
/// <param name="Id">The shift, the bill or the refund, so that it is the same document however often it is sent.</param>
public sealed record ShiftSale(Guid Id, string Reference, Guid? AgainstId, string? AgainstNumber, Guid? CustomerId, string? BuyerName, string? BuyerTin, SaleParts Parts,
    string TaxName, decimal TaxPercent, IReadOnlyList<Received> Received)
{
    /// <param name="bills">The shift's bills, and the bills it gave money back for.</param>
    public static IReadOnlyList<ShiftSale> Of(Shift shift, IReadOnlyList<Bill> bills)
    {
        ArgumentNullException.ThrowIfNull(shift);
        ArgumentNullException.ThrowIfNull(bills);
        var walkIn = new List<(Bill Bill, SaleParts Parts, List<BillPayment> Payments)>();
        var result = new List<ShiftSale>();
        foreach (var bill in bills.OrderBy(b => b.CreatedAt).ThenBy(b => b.Number, StringComparer.Ordinal))
        {
            var refunds = bill.RefundParts().Where(r => r.Payment.ShiftId == shift.Id).ToList();
            if (bill.ShiftId != shift.Id)
            {
                // Sold in an earlier shift, whose documents may be posted: a credit note of its own.
                result.AddRange(refunds.Select(r => new ShiftSale(r.Payment.Id, bill.Number, bill.HasOwnInvoice ? bill.Id : bill.ShiftId, bill.Number, bill.CustomerId, bill.BuyerName,
                    bill.BuyerTin, r.Parts, bill.TaxName, bill.TaxPercent, Money([r.Payment]).Select(m => m with { Amount = -m.Amount }).ToList())));
                continue;
            }

            // Given back in the same shift: simply less was sold.
            var sold = refunds.Aggregate(bill.Parts(bill.Total), (left, r) => left - r.Parts);
            var payments = bill.Payments.Where(p => p.ShiftId == shift.Id).ToList();
            if (!bill.HasOwnInvoice)
            {
                walkIn.Add((bill, sold, payments));
            }
            else if (sold.Total != 0m || Money(payments).Count > 0)
            {
                result.Add(new ShiftSale(bill.Id, bill.Number, null, null, bill.CustomerId, bill.BuyerName, bill.BuyerTin, sold, bill.TaxName, bill.TaxPercent, Money(payments)));
            }
        }

        var first = true;
        foreach (var group in walkIn.GroupBy(x => (x.Bill.TaxName, x.Bill.TaxPercent))) // two only if the company's tax changed during the shift
        {
            var sale = new ShiftSale(first ? shift.Id : group.First().Bill.Id, shift.Number, null, null, null, null, null, group.Aggregate(SaleParts.None, (sum, x) => sum + x.Parts),
                group.Key.TaxName, group.Key.TaxPercent, Money(group.SelectMany(x => x.Payments)));
            first = false;
            if (sale.Parts.Total != 0m || sale.Received.Count > 0)
            {
                result.Insert(0, sale);
            }
        }

        return result;
    }

    /// <summary>What came in per way of paying; credit is not money.</summary>
    private static List<Received> Money(IEnumerable<BillPayment> payments) => payments.Where(p => p.Method != PaymentMethod.Credit).GroupBy(p => p.Method).OrderBy(g => g.Key)
        .Select(g => new Received(g.Key, g.Sum(p => p.Amount))).Where(m => m.Amount != 0m).ToList();
}
