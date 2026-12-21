namespace Gebeta.SharedKernel;

/// <summary>Another unit an item is bought or sold in, and how much of the stock unit one of it holds: a carton of 24 pcs, a quintal of 100 kg.</summary>
public sealed record ItemUnit(string Name, decimal Size);

/// <summary>
/// How a document line was written when not in the stock unit: 10 cartons at 1,200 a carton. The line itself keeps quantity and rate in the stock unit, so
/// stock, orders and matching never convert; this keeps what the buyer and seller agreed, with the unit's size that day, whatever the item says later.
/// </summary>
/// <param name="Rate">The price of one of the unit, before any discount of the line; zero where the line has no price.</param>
public sealed record PackedQty(string Uom, decimal Size, decimal Qty, decimal Rate)
{
    /// <summary>Decimals kept of a rate brought to the stock unit (100 a carton of 24 is 4.1666666667 a piece); the amount is always worked out from the unit itself.</summary>
    public const int RateDecimals = 10;

    public decimal Gross => Rounding.ToCurrency(Qty * Rate);

    public decimal Net(decimal discountPercent = 0m) => Rounding.ToCurrency(Qty * NetRate(discountPercent));

    public decimal NetRate(decimal discountPercent) => discountPercent == 0m ? Rate : Math.Round(Rate * (1m - discountPercent / 100m), 4, MidpointRounding.AwayFromZero);

    /// <summary>A price of this unit as a price of one stock unit.</summary>
    public decimal PerStockUnit(decimal rate) => Math.Round(rate / Size, RateDecimals, MidpointRounding.AwayFromZero);
}

/// <summary>A quantity and rate as typed, brought to the stock unit; <paramref name="Pack"/> keeps how it was typed (null when typed in the stock unit).</summary>
public sealed record WrittenQty(decimal Qty, decimal Rate, PackedQty? Pack)
{
    public static Result<WrittenQty> From(PackedQty pack, string itemCode)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var qty = pack.Qty * pack.Size;
        return decimal.Round(qty, 3) != qty
            ? Error.Validation($"{itemCode}: {pack.Qty:0.######} {pack.Uom} is {qty:0.#########} in the stock unit, which is kept to three decimals; change the quantity or the unit.")
            : new WrittenQty(qty, pack.PerStockUnit(pack.Rate), pack);
    }
}
