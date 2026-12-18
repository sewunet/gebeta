using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Domain;

/// <summary>What a guest pays for a dish: the price before charges, the service charge, VAT or turnover tax, and the total.</summary>
/// <remarks>The tax is worked out on the price with the service charge, as both are paid for the meal (VERIFY with a tax adviser, docs/ethiopia.md).</remarks>
/// <param name="Net">Before service charge and tax, the packaging included.</param>
public sealed record GuestPrice(decimal Net, decimal ServiceCharge, decimal Tax, decimal Total, decimal Packaging = 0m)
{
    public static GuestPrice Sum(IEnumerable<GuestPrice> parts) =>
        parts.Aggregate(new GuestPrice(0m, 0m, 0m, 0m), (a, b) => new(a.Net + b.Net, a.ServiceCharge + b.ServiceCharge, a.Tax + b.Tax, a.Total + b.Total, a.Packaging + b.Packaging));

    /// <param name="includesCharges">The menu price is already what the guest pays; otherwise service charge and tax come on top.</param>
    public static GuestPrice For(decimal menuPrice, bool includesCharges, decimal serviceChargePercent, decimal taxPercent)
    {
        var service = serviceChargePercent / 100m;
        var tax = taxPercent / 100m;
        if (includesCharges)
        {
            var total = Rounding.ToCurrency(menuPrice);
            var beforeTax = Rounding.ToCurrency(total / (1m + tax));
            var net = Rounding.ToCurrency(beforeTax / (1m + service));
            return new(net, beforeTax - net, total - beforeTax, total); // the parts always add up to the price on the menu
        }

        var price = Rounding.ToCurrency(menuPrice);
        var charge = Rounding.ToCurrency(price * service);
        var taxAmount = Rounding.ToCurrency((price + charge) * tax);
        return new(price, charge, taxAmount, price + charge + taxAmount);
    }
}
