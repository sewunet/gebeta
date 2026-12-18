using Gebeta.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Application;

public sealed record OpenShiftCommand(Guid OutletId, decimal OpeningFloat) : ICommand<ShiftDto>;

public sealed record CloseShiftCommand(Guid Id, decimal CountedCash, string? Remark) : ICommand<ShiftDto>;

public sealed record ListShiftsQuery(Guid OutletId) : IQuery<IReadOnlyList<ShiftDto>>;

/// <summary>Cashier shifts: opened with the change in the drawer, closed with the cash counted.</summary>
public sealed class ShiftsHandler(
    IRestaurantRepository restaurant,
    IRestaurantNumbers numbers,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IPermissionChecker permissions,
    IRestaurantUnitOfWork unitOfWork,
    ILedger ledger,
    TimeProvider clock)
    : ICommandHandler<OpenShiftCommand, ShiftDto>, ICommandHandler<CloseShiftCommand, ShiftDto>, IQueryHandler<ListShiftsQuery, IReadOnlyList<ShiftDto>>
{
    public async Task<Result<ShiftDto>> Handle(OpenShiftCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await restaurant.LockOutletAsync(command.OutletId, cancellationToken).ConfigureAwait(false);
        var outlet = await restaurant.GetOutletAsync(command.OutletId, cancellationToken).ConfigureAwait(false);
        if (outlet is null || !await access.CanAccessAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Outlet", command.OutletId);
        }

        var cashier = currentUser.Username ?? "unknown";
        if ((await restaurant.ListOpenShiftsAsync(outlet.Id, cancellationToken).ConfigureAwait(false)).FirstOrDefault(s => s.Cashier == cashier) is { } open)
        {
            return Error.Conflict($"Your shift {open.Number} is still open here; close it first.");
        }

        Shift shift;
        var day = outlet.BusinessDay(RestaurantClock.Local(clock));
        try
        {
            shift = Shift.Open(outlet, cashier, day, command.OpeningFloat, clock.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        shift.AssignNumber(await numbers.NextAsync(outlet.CompanyId, "Restaurant Shift", "SHF-.FY.-.#####", day, cancellationToken).ConfigureAwait(false));
        shift.CreatedAt = clock.GetUtcNow();
        shift.CreatedBy = cashier;
        restaurant.Add(shift);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(shift, [], false, []);
    }

    public async Task<Result<ShiftDto>> Handle(CloseShiftCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await restaurant.OutletOfShiftAsync(command.Id, cancellationToken).ConfigureAwait(false) is not { } outletId)
        {
            return Error.NotFound("Shift", command.Id);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await restaurant.LockOutletAsync(outletId, cancellationToken).ConfigureAwait(false);
        var shift = await restaurant.GetShiftAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (shift is null || !await access.CanAccessAsync(shift.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Shift", command.Id);
        }

        if (shift.Cashier != currentUser.Username && !await permissions.HasPermissionAsync(RestaurantPermissions.ShiftsManage, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict("This is another cashier's shift.");
        }

        // The last cashier does not leave guests behind who have not paid; with another shift open, the work is handed over.
        if (shift.IsOpen && (await restaurant.ListOpenShiftsAsync(outletId, cancellationToken).ConfigureAwait(false)).All(s => s.Id == shift.Id)
            && (await restaurant.ListOpenOrdersAsync(outletId, cancellationToken).ConfigureAwait(false)) is { Count: > 0 } orders)
        {
            return Error.Conflict($"{orders.Count} orders are still open ({string.Join(", ", orders.Take(3).Select(o => o.Number))}). Finish them, or let the next cashier open their shift first.");
        }

        IReadOnlyList<(Guid, PaymentMethod, decimal)> closing;
        try
        {
            var money = await restaurant.MoneyOfShiftsAsync([shift.Id], cancellationToken).ConfigureAwait(false);
            shift.Close(command.CountedCash, money.Where(m => m.Method == PaymentMethod.Cash).Sum(m => m.Amount), command.Remark, clock.GetUtcNow());
            var outlet = (await restaurant.GetOutletAsync(outletId, cancellationToken).ConfigureAwait(false))!;
            var sales = ShiftSale.Of(shift, await restaurant.ListBillsOfShiftAsync(shift.Id, cancellationToken).ConfigureAwait(false));
            if (sales.Count > 0 || shift.Difference != 0m)
            {
                unitOfWork.Publish(new RestaurantShiftClosed(shift.Id, Guid.CreateVersion7(), shift.Number, shift.CompanyId, outlet.Name, shift.Cashier, shift.BusinessDay,
                    outlet.Accounts.Sales, outlet.Accounts.ServiceCharge, outlet.Accounts.Cash, outlet.Accounts.Shortage, outlet.Accounts.Surplus,
                    sales.Select(s => new RestaurantSale(s.Id, s.Reference, s.AgainstId, s.AgainstNumber, s.CustomerId, s.BuyerName, s.BuyerTin, s.Parts.Net, s.Parts.Packaging,
                        s.Parts.ServiceCharge, s.Parts.Tax, s.TaxName, s.TaxPercent,
                        s.Received.Select(r => new RestaurantReceipt(outlet.Accounts.Of(r.Method), r.Method.ToString(), r.Amount)).ToList())).ToList(),
                    shift.Difference ?? 0m, clock.GetUtcNow()));
            }

            closing = money;
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        shift.ModifiedAt = clock.GetUtcNow();
        shift.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(shift, closing, true, []);
    }

    public async Task<Result<IReadOnlyList<ShiftDto>>> Handle(ListShiftsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var outlet = await restaurant.GetOutletAsync(query.OutletId, cancellationToken).ConfigureAwait(false);
        if (outlet is null || !await access.CanAccessAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Outlet", query.OutletId);
        }

        // Without the permission a cashier sees their own shifts only, not what others counted.
        var all = await permissions.HasPermissionAsync(RestaurantPermissions.ShiftsManage, cancellationToken).ConfigureAwait(false);
        var shifts = (await restaurant.ListShiftsAsync(outlet.Id, 100, cancellationToken).ConfigureAwait(false)).Where(s => all || s.Cashier == currentUser.Username).ToList();
        var money = (await restaurant.MoneyOfShiftsAsync(shifts.Select(s => s.Id).ToList(), cancellationToken).ConfigureAwait(false)).ToLookup(m => m.ShiftId);
        var invoices = await ledger.InvoicesAsync(outlet.CompanyId, shifts.Where(s => !s.IsOpen).Select(s => s.Number).ToList(), cancellationToken).ConfigureAwait(false);
        return shifts.Select(s => ToDto(s, money[s.Id], all || !s.IsOpen, invoices.GetValueOrDefault(s.Number) ?? [])).ToList();
    }

    /// <param name="open">Whether the figures are shown: not to a cashier before they have counted.</param>
    private static ShiftDto ToDto(Shift s, IEnumerable<(Guid, PaymentMethod Method, decimal Amount)> money, bool open, IReadOnlyList<string> invoices)
    {
        var shown = open ? money.OrderBy(m => m.Method).Select(m => new ShiftMoneyDto(m.Method.ToString(), m.Amount)).ToList() : [];
        var expected = s.ExpectedCash ?? (open && s.IsOpen ? s.OpeningFloat + shown.Where(m => m.Method == nameof(PaymentMethod.Cash)).Sum(m => m.Amount) : null);
        return new(s.Id, s.OutletId, s.Number, s.Cashier, s.BusinessDay, s.OpenedAt, s.OpeningFloat, s.IsOpen, s.ClosedAt, s.CountedCash, s.Remark, shown, expected, s.Difference, invoices);
    }
}

internal static class RestaurantClock
{
    private static readonly TimeZoneInfo Addis = TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa");

    public static DateTime Local(TimeProvider clock) => Local(clock.GetUtcNow());

    public static DateTime Local(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Addis).DateTime;
}
