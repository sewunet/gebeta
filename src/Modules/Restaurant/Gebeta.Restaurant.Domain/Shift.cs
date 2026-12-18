using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Domain;

/// <summary>A cashier's turn at an outlet, with the change they start with. Orders are taken while a shift is open.</summary>
public sealed class Shift : Entity, IAudited
{
    private Shift() => (Number, Cashier) = (string.Empty, string.Empty);

    public Guid CompanyId { get; private set; }
    public Guid OutletId { get; private set; }
    public string Number { get; private set; }

    /// <summary>The username of the cashier: each has one open shift at an outlet.</summary>
    public string Cashier { get; private set; }

    public DateOnly BusinessDay { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }

    /// <summary>The change in the drawer at the start, in birr.</summary>
    public decimal OpeningFloat { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>The cash counted in the drawer at the end.</summary>
    public decimal? CountedCash { get; private set; }

    /// <summary>The cash that should have been there: the change at the start, with the cash taken less what was given back.</summary>
    public decimal? ExpectedCash { get; private set; }

    /// <summary>Above zero: too much in the drawer; below: missing.</summary>
    public decimal? Difference => CountedCash - ExpectedCash;

    public string? Remark { get; private set; }

    public bool IsOpen => ClosedAt is null;

    public static Shift Open(Outlet outlet, string cashier, DateOnly businessDay, decimal openingFloat, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(outlet);
        if (!outlet.IsActive)
        {
            throw new DomainException("restaurant.outlet_inactive", "This outlet is not in use.");
        }

        return new Shift { CompanyId = outlet.CompanyId, OutletId = outlet.Id, Cashier = cashier, BusinessDay = businessDay, OpeningFloat = Cash(openingFloat), OpenedAt = at };
    }

    public void AssignNumber(string number) => Number = number;

    /// <param name="cashTaken">Cash received less cash given back during the shift.</param>
    public void Close(decimal countedCash, decimal cashTaken, string? remark, DateTimeOffset at)
    {
        if (!IsOpen)
        {
            throw new DomainException("restaurant.shift_closed", "This shift is closed already.");
        }

        (CountedCash, ExpectedCash, Remark, ClosedAt) = (Cash(countedCash), OpeningFloat + cashTaken, Outlet.Optional(remark, 300), at);
    }

    private static decimal Cash(decimal amount) => amount is < 0 or > 100_000_000 || decimal.Round(amount, 2) != amount
        ? throw new DomainException("restaurant.cash", "Give the cash in birr, zero or more, to the santim.")
        : amount;
}
