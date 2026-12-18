using Gebeta.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Application;

public sealed record BillLineInput(Guid LineId, decimal Quantity);

/// <summary>What a bill would come to. Without lines: everything not paid yet.</summary>
public sealed record PreviewBillQuery(Guid OrderId, IReadOnlyList<BillLineInput>? Lines, decimal? DiscountPercent, decimal? DiscountAmount) : IQuery<BillDto>;

/// <param name="Id">Made by the screen: paying again with it returns the bill instead of taking the money twice.</param>
public sealed record PayBillCommand(Guid Id, Guid OrderId, IReadOnlyList<BillLineInput>? Lines, decimal? DiscountPercent, decimal? DiscountAmount, string? DiscountReason,
    Buyer? Buyer, IReadOnlyList<PaymentInput>? Payments, string? FiscalReceiptNumber) : ICommand<BillDto>;

public sealed record RefundBillCommand(Guid Id, Guid Key, PaymentMethod Method, decimal Amount, string? TransactionNumber, string Reason) : ICommand<BillDto>;

public sealed record FiscalReceiptCommand(Guid Id, string? Number) : ICommand<BillDto>;

/// <param name="Day">The business day; today's by default.</param>
public sealed record ListBillsQuery(Guid OutletId, DateOnly? Day) : IQuery<IReadOnlyList<BillDto>>;

/// <summary>Bills: payment for an order or part of it, refunds, and the number of the fiscal receipt.</summary>
public sealed class BillsHandler(
    IRestaurantRepository restaurant,
    IRestaurantNumbers numbers,
    IPartyDirectory parties,
    ICustomerCredit credit,
    IngredientUse ingredients,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IPermissionChecker permissions,
    IRestaurantUnitOfWork unitOfWork,
    TimeProvider clock)
    : IQueryHandler<PreviewBillQuery, BillDto>,
      ICommandHandler<PayBillCommand, BillDto>,
      ICommandHandler<RefundBillCommand, BillDto>,
      ICommandHandler<FiscalReceiptCommand, BillDto>,
      IQueryHandler<ListBillsQuery, IReadOnlyList<BillDto>>
{
    private string By => currentUser.Username ?? "unknown";

    public async Task<Result<BillDto>> Handle(PreviewBillQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await restaurant.GetOrderAsync(query.OrderId, cancellationToken).ConfigureAwait(false) is not { } order
            || !await access.CanAccessAsync(order.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Order", query.OrderId);
        }

        try
        {
            return ToDto(Bill.Draft(Guid.CreateVersion7(), order, Chosen(query.Lines), query.DiscountPercent, query.DiscountAmount, null));
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    public async Task<Result<BillDto>> Handle(PayBillCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await restaurant.OutletOfOrderAsync(command.OrderId, cancellationToken).ConfigureAwait(false) is not { } outletId)
        {
            return Error.NotFound("Order", command.OrderId);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await restaurant.LockOutletAsync(outletId, cancellationToken).ConfigureAwait(false);
        var outlet = await restaurant.GetOutletAsync(outletId, cancellationToken).ConfigureAwait(false);
        var order = await restaurant.GetOrderAsync(command.OrderId, cancellationToken).ConfigureAwait(false);
        if (outlet is null || order is null || !await access.CanAccessAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Order", command.OrderId);
        }

        if (await restaurant.GetBillAsync(command.Id, cancellationToken).ConfigureAwait(false) is { } paid)
        {
            return paid.OrderId == order.Id ? ToDto(paid) : Error.Conflict("This bill key is taken.");
        }

        if (await MyShiftAsync(outlet, cancellationToken).ConfigureAwait(false) is not { } shift)
        {
            return Error.Conflict($"Open your own shift at {outlet.Name} first: the money goes into your drawer.");
        }

        if ((command.DiscountPercent > 0m || command.DiscountAmount > 0m) && !await permissions.HasPermissionAsync(RestaurantPermissions.BillsDiscount, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict("You may not give a discount; ask a manager.");
        }

        var buyer = command.Buyer;
        if (buyer?.CustomerId is { } customerId)
        {
            if (await parties.GetAsync(customerId, cancellationToken).ConfigureAwait(false) is not { } customer || customer.CompanyId != outlet.CompanyId || customer.Type == "Supplier")
            {
                return Error.Validation("Choose a customer of this company.");
            }

            buyer = new Buyer(customer.Id, customer.Name, customer.Tin);
            var onCredit = (command.Payments ?? []).Where(p => p.Method == PaymentMethod.Credit).Sum(p => p.Amount);
            if (onCredit > 0m && await credit.EnsureWithinLimitAsync(outlet.CompanyId, customer.Id, onCredit, null, cancellationToken).ConfigureAwait(false) is { IsFailure: true } over)
            {
                return over.Error!;
            }
        }

        // In a fixed order, so that two cashiers never wait for each other.
        foreach (var p in (command.Payments ?? []).OrderBy(p => p.Method).ThenBy(p => Bill.Transaction(p.TransactionNumber), StringComparer.Ordinal))
        {
            if (Bill.Transaction(p.TransactionNumber) is { } number
                && await restaurant.BillOfTransactionAsync(outlet.CompanyId, p.Method, number, cancellationToken).ConfigureAwait(false) is { } other)
            {
                return Error.Conflict($"Transaction {number} already paid bill {other}. Check it on your own phone or bank statement, not on the guest's screen.");
            }
        }

        try
        {
            var bill = Bill.Draft(command.Id, order, Chosen(command.Lines), command.DiscountPercent, command.DiscountAmount, command.DiscountReason);
            var day = outlet.BusinessDay(RestaurantClock.Local(clock));
            bill.Pay(await numbers.NextAsync(outlet.CompanyId, "Restaurant Bill", "BIL-.FY.-.######", day, cancellationToken).ConfigureAwait(false), day, shift.Id, buyer,
                command.Payments ?? [], command.FiscalReceiptNumber, By, clock.GetUtcNow());
            order.Settle(bill);
            bill.CreatedAt = clock.GetUtcNow();
            bill.CreatedBy = By;
            order.ModifiedAt = clock.GetUtcNow();
            order.ModifiedBy = By;
            restaurant.Add(bill);
            var ordered = order.Lines.ToDictionary(l => l.Id);
            await ingredients.PublishAsync(outlet, order, bill.Id, bill.Number, false, bill.Lines.Select(l => (ordered[l.OrderLineId], l.Quantity)).ToList(), cancellationToken).ConfigureAwait(false);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return ToDto(bill);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    public Task<Result<BillDto>> Handle(RefundBillCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, async (bill, outlet) =>
        {
            if (await MyShiftAsync(outlet, cancellationToken).ConfigureAwait(false) is not { } shift)
            {
                return Error.Conflict($"Open your own shift at {outlet.Name} first: the money comes out of your drawer.");
            }

            if (command.Method == PaymentMethod.Credit && bill.ShiftId != shift.Id
                && (await restaurant.ListOpenShiftsAsync(outlet.Id, cancellationToken).ConfigureAwait(false)).FirstOrDefault(s => s.Id == bill.ShiftId) is { } selling)
            {
                return Error.Conflict($"{bill.Number} is in the open shift of {selling.Cashier}: take it off the customer's account there, or after that shift is closed.");
            }

            bill.Refund(command.Key, shift.Id, command.Method, command.Amount, command.TransactionNumber, command.Reason, By, clock.GetUtcNow());
            return null;
        }, cancellationToken);
    }

    public Task<Result<BillDto>> Handle(FiscalReceiptCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, (bill, _) =>
        {
            bill.SetFiscalReceipt(command.Number);
            return Task.FromResult<Error?>(null);
        }, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<BillDto>>> Handle(ListBillsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var outlet = await restaurant.GetOutletAsync(query.OutletId, cancellationToken).ConfigureAwait(false);
        if (outlet is null || !await access.CanAccessAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Outlet", query.OutletId);
        }

        return (await restaurant.ListBillsAsync(outlet.Id, query.Day ?? outlet.BusinessDay(RestaurantClock.Local(clock)), cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    private async Task<Result<BillDto>> ChangeAsync(Guid id, Func<Bill, Outlet, Task<Error?>> change, CancellationToken cancellationToken)
    {
        if (await restaurant.OutletOfBillAsync(id, cancellationToken).ConfigureAwait(false) is not { } outletId)
        {
            return Error.NotFound("Bill", id);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await restaurant.LockOutletAsync(outletId, cancellationToken).ConfigureAwait(false);
        var outlet = await restaurant.GetOutletAsync(outletId, cancellationToken).ConfigureAwait(false);
        var bill = await restaurant.GetBillAsync(id, cancellationToken).ConfigureAwait(false);
        if (outlet is null || bill is null || !await access.CanAccessAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Bill", id);
        }

        try
        {
            if (await change(bill, outlet).ConfigureAwait(false) is { } error)
            {
                return error;
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        bill.ModifiedAt = clock.GetUtcNow();
        bill.ModifiedBy = By;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(bill);
    }

    private async Task<Shift?> MyShiftAsync(Outlet outlet, CancellationToken cancellationToken) =>
        (await restaurant.ListOpenShiftsAsync(outlet.Id, cancellationToken).ConfigureAwait(false)).FirstOrDefault(s => s.Cashier == currentUser.Username);

    private static List<(Guid, decimal)> Chosen(IReadOnlyList<BillLineInput>? lines) => (lines ?? []).Select(l => (l.LineId, l.Quantity)).ToList();

    private static BillDto ToDto(Bill b) => new(b.Id, b.OutletId, b.OrderId, b.Number, b.BusinessDay, b.CreatedAt, b.CreatedBy,
        b.Lines.Select(l => new BillLineDto(l.OrderLineId, l.Name, l.AmharicName, l.AddOns.Select(a => new AddOnDto(a.Name, a.AmharicName, a.Price)).ToList(), l.Quantity, l.Price.Total)).ToList(),
        b.Discount, b.DiscountReason, b.Net, b.Packaging, b.ServiceCharge, b.TaxName, b.TaxPercent, b.Tax, b.Total, b.Refunded, b.CustomerId, b.BuyerName, b.BuyerTin,
        b.FiscalReceiptNumber, b.Payments.OrderBy(p => p.At).Select(p => new BillPaymentDto(p.Id, p.Method.ToString(), p.Amount, p.TransactionNumber, p.Tendered,
            p.Tendered is { } given ? given - p.Amount : null, p.Reason, p.By, p.At)).ToList());
}
