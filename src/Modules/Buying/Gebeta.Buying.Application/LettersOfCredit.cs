using Gebeta.Application;
using Gebeta.Buying.Contracts;
using Gebeta.Buying.Domain.Imports;
using Gebeta.Buying.Domain.Orders;
using Gebeta.SharedKernel;

namespace Gebeta.Buying.Application;

public sealed record OpenLetterOfCreditCommand(string Number, Guid OrderId, string Bank, DateOnly OpeningDate, DateOnly? ExpiryDate, string Currency, decimal ForeignAmount,
    decimal ExchangeRate) : ICommand<LetterOfCreditDto>;

public sealed record ListLettersOfCreditQuery(Guid CompanyId) : IQuery<IReadOnlyList<LetterOfCreditDto>>;

public sealed record GetLetterOfCreditQuery(Guid Id) : IQuery<LetterOfCreditDto>;

public sealed record AddLcCostCommand(Guid Id, DateOnly Date, LcCostKind Kind, string? Description, decimal Amount, string PaidFromAccountCode, string? Reference)
    : ICommand<LetterOfCreditDto>;

public sealed record RemoveLcCostCommand(Guid Id, Guid CostId) : ICommand<LetterOfCreditDto>;

/// <param name="ReceiptId">The submitted goods receipt of the LC's order the costs go onto.</param>
public sealed record CloseLetterOfCreditCommand(Guid Id, Guid ReceiptId, DateOnly Date) : ICommand<LetterOfCreditDto>;

public sealed record CancelLetterOfCreditCommand(Guid Id) : ICommand<LetterOfCreditDto>;

/// <summary>
/// Import letters of credit (docs/modules/buying.md): costs posted as they are paid (<see cref="BuyingJournalRequested"/>) and, on closing, moved into the
/// goods' stock value by a landed cost in Stock (<see cref="ImportLandedCostRequested"/>).
/// </summary>
public sealed class LetterOfCreditHandler(
    ILetterOfCreditRepository lcs,
    IPurchaseOrderRepository orders,
    ICompanyDirectory companies,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IBuyingUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<OpenLetterOfCreditCommand, LetterOfCreditDto>,
      IQueryHandler<ListLettersOfCreditQuery, IReadOnlyList<LetterOfCreditDto>>,
      IQueryHandler<GetLetterOfCreditQuery, LetterOfCreditDto>,
      ICommandHandler<AddLcCostCommand, LetterOfCreditDto>,
      ICommandHandler<RemoveLcCostCommand, LetterOfCreditDto>,
      ICommandHandler<CloseLetterOfCreditCommand, LetterOfCreditDto>,
      ICommandHandler<CancelLetterOfCreditCommand, LetterOfCreditDto>
{
    public async Task<Result<LetterOfCreditDto>> Handle(OpenLetterOfCreditCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var order = await orders.GetAsync(command.OrderId, cancellationToken).ConfigureAwait(false);
        if (order is null || !await access.CanAccessAsync(order.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Purchase order", command.OrderId);
        }

        // Letters of credit are for companies that import goods themselves (the company's Importer setting).
        if (await companies.GetAsync(order.CompanyId, cancellationToken).ConfigureAwait(false) is not { IsImporter: true })
        {
            return Error.Validation("This company is not set up as an importer: turn on Importer on the company to open letters of credit.");
        }

        if (await lcs.ForOrderAsync(order.Id, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            return Error.Conflict($"{order.Name} is already paid by LC {existing.Number}.");
        }

        if (await lcs.NumberExistsAsync(order.CompanyId, command.Number?.Trim() ?? string.Empty, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"LC {command.Number} already exists.");
        }

        LetterOfCredit lc;
        try
        {
            lc = LetterOfCredit.Open(command.Number ?? string.Empty, order, command.Bank, command.OpeningDate, command.ExpiryDate, command.Currency, command.ForeignAmount,
                command.ExchangeRate);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        lc.CreatedAt = clock.GetUtcNow();
        lc.CreatedBy = currentUser.Username;
        lcs.Add(lc);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(lc);
    }

    public async Task<Result<IReadOnlyList<LetterOfCreditDto>>> Handle(ListLettersOfCreditQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)
            ? (await lcs.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList()
            : Error.NotFound("Company", query.CompanyId);
    }

    public async Task<Result<LetterOfCreditDto>> Handle(GetLetterOfCreditQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false) is { } lc ? ToDto(lc) : Error.NotFound("Letter of credit", query.Id);
    }

    public async Task<Result<LetterOfCreditDto>> Handle(AddLcCostCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, lc =>
        {
            var cost = lc.AddCost(command.Date, command.Kind, command.Description, command.Amount, command.PaidFromAccountCode, command.Reference);
            unitOfWork.Publish(new BuyingJournalRequested(cost.Id, $"LC {lc.Number}", lc.CompanyId, cost.Date,
                $"LC {lc.Number} ({lc.OrderNumber}, {lc.SupplierName}): {Describe(cost)}",
                [new BuyingJournalLine(LetterOfCredit.AccountOf(cost.Kind), cost.Amount, 0m), new BuyingJournalLine(cost.PaidFromAccountCode, 0m, cost.Amount)],
                clock.GetUtcNow()));
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LetterOfCreditDto>> Handle(RemoveLcCostCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, lc =>
        {
            var cost = lc.RemoveCost(command.CostId);
            unitOfWork.Publish(new BuyingJournalCancelled(cost.Id, clock.GetUtcNow()));
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LetterOfCreditDto>> Handle(CloseLetterOfCreditCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, lc =>
        {
            lc.Close(command.ReceiptId, command.Date);
            if (lc.LandedCostSourceId is { } sourceId)
            {
                var charges = lc.Costs.Where(c => LetterOfCredit.IsLanded(c.Kind)).GroupBy(c => c.Kind)
                    .Select(g => new ImportLandedCharge($"{Label(g.Key)} (LC {lc.Number})", g.Sum(c => c.Amount), LetterOfCredit.GoodsInTransitAccount)).ToList();
                unitOfWork.Publish(new ImportLandedCostRequested(sourceId, lc.Number, lc.CompanyId, command.ReceiptId, lc.OrderNumber, command.Date, charges, clock.GetUtcNow()));
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LetterOfCreditDto>> Handle(CancelLetterOfCreditCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ChangeAsync(command.Id, lc => lc.Cancel(), cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<LetterOfCreditDto>> ChangeAsync(Guid id, Action<LetterOfCredit> change, CancellationToken cancellationToken)
    {
        var lc = await AccessibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (lc is null)
        {
            return Error.NotFound("Letter of credit", id);
        }

        try
        {
            change(lc);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        lc.ModifiedAt = clock.GetUtcNow();
        lc.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(lc);
    }

    private async Task<LetterOfCredit?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var lc = await lcs.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return lc is not null && await access.CanAccessAsync(lc.CompanyId, cancellationToken).ConfigureAwait(false) ? lc : null;
    }

    private static string Label(LcCostKind kind) => kind switch
    {
        LcCostKind.CustomsDuty => "Customs duty",
        LcCostKind.ExciseTax => "Excise tax",
        LcCostKind.ClearingAndForwarding => "Clearing and forwarding",
        LcCostKind.BankCharges => "LC bank charges",
        LcCostKind.InlandTransport => "Inland transport",
        LcCostKind.ImportVat => "Import VAT",
        LcCostKind.CustomsWithholding => "Withholding at customs",
        LcCostKind.Margin => "LC margin",
        _ => kind.ToString(),
    };

    private static string Describe(LcCost cost) => cost.Description is { } d ? $"{Label(cost.Kind)}, {d}" : Label(cost.Kind);

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private LetterOfCreditDto ToDto(LetterOfCredit lc) => new(lc.Id, lc.CompanyId, lc.Number, lc.SupplierId, lc.SupplierName, lc.Bank, lc.OpeningDate, lc.ExpiryDate,
        lc.Currency, lc.ForeignAmount, lc.ExchangeRate, lc.OrderId, lc.OrderNumber, lc.Status.ToString(), lc.FobValue, lc.CifValue, lc.LandedCosts, lc.LandedValue,
        lc.RecoverableTaxes, lc.MarginDeposited,
        lc.Costs.Select(c => new LcCostDto(c.Id, c.Date, c.Kind.ToString(), c.Description, c.Amount, LetterOfCredit.AccountOf(c.Kind), c.PaidFromAccountCode, c.Reference,
            LetterOfCredit.IsLanded(c.Kind))).ToList(),
        lc.ReceiptId, lc.ClosedOn, lc.Status == LcStatus.Open && lc.ExpiryDate is { } expiry && Today() > expiry);
}
