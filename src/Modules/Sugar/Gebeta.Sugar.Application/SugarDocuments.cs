using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

public sealed record LabourInput(string Description, int Workers, decimal Quantity, LabourBasis Basis, decimal Rate);

/// <param name="Rate">The cost of one unit; with Stock and a warehouse it is the stock valuation, taken on submit.</param>
/// <param name="WarehouseId">Issued from this warehouse when Stock is installed.</param>
public sealed record MaterialInput(Guid ItemId, decimal Qty, decimal? Rate, Guid? WarehouseId);

/// <param name="AmendedFromId">A cancelled job card this one corrects: it gets the next number and shows what it replaces.</param>
public sealed record CreateJobCardCommand(Guid CompanyId, Guid FieldId, Guid OperationId, DateOnly Date, decimal Quantity, Guid? MachineId, decimal? MeterStart,
    decimal? MeterEnd, decimal FuelLitres, IReadOnlyList<LabourInput>? Labour, IReadOnlyList<MaterialInput>? Materials, string? Supervisor, string? Remark,
    Guid? AmendedFromId = null, bool ChargeToGrower = true, Guid? ImplementId = null) : ICommand<FieldJobCardDto>;

public sealed record UpdateJobCardCommand(Guid Id, CreateJobCardCommand Body) : ICommand<FieldJobCardDto>;

public sealed record DeleteJobCardCommand(Guid Id) : ICommand<FieldJobCardDto>;

public sealed record SubmitJobCardCommand(Guid Id) : ICommand<FieldJobCardDto>;

public sealed record CancelJobCardCommand(Guid Id) : ICommand<FieldJobCardDto>;

public sealed record GetJobCardQuery(Guid Id) : IQuery<FieldJobCardDto>;

public sealed record ListJobCardsQuery(Guid CompanyId, DateOnly? From, DateOnly? To, Guid? FieldId) : IQuery<IReadOnlyList<FieldJobCardDto>>;

/// <param name="WeighedAt">When the load was weighed, with its offset (East Africa Time is +03:00).</param>
/// <param name="TruckPlate">A hired truck's plate, when no estate machine hauled the load.</param>
public sealed record CreateTicketCommand(Guid CompanyId, Guid FieldId, DateTimeOffset WeighedAt, HarvestMethod Method, DateTimeOffset? BurntAt, Guid? HaulageMachineId,
    string? TruckPlate, string? Trailer, string? Driver, decimal GrossKg, decimal TareKg, string? Remark, Guid? AmendedFromId = null, bool FactoryCut = false,
    bool FactoryHauled = false, decimal? Pol = null) : ICommand<WeighbridgeTicketDto>;

/// <summary>The laboratory's pol for a load, until the grower is paid for it; none to clear it.</summary>
public sealed record RecordPolCommand(Guid Id, decimal? Pol) : ICommand<WeighbridgeTicketDto>;

public sealed record UpdateTicketCommand(Guid Id, CreateTicketCommand Body) : ICommand<WeighbridgeTicketDto>;

public sealed record DeleteTicketCommand(Guid Id) : ICommand<WeighbridgeTicketDto>;

public sealed record SubmitTicketCommand(Guid Id) : ICommand<WeighbridgeTicketDto>;

public sealed record CancelTicketCommand(Guid Id) : ICommand<WeighbridgeTicketDto>;

public sealed record GetTicketQuery(Guid Id) : IQuery<WeighbridgeTicketDto>;

public sealed record ListTicketsQuery(Guid CompanyId, DateOnly? From, DateOnly? To, Guid? FieldId) : IQuery<IReadOnlyList<WeighbridgeTicketDto>>;

/// <summary>
/// Field job cards and weighbridge tickets (docs/modules/sugar.md): drafts edited or deleted, submitted (the cost or the cane goes to the field's crop, materials are
/// issued from Stock), cancelled (taken off again) and amended with the next number.
/// </summary>
public sealed class SugarDocumentsHandler(
    ISugarRepository sugar,
    ISugarEstateRepository estate,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISugarNumbers numbers,
    ISugarUnitOfWork unitOfWork,
    IItemDirectory items,
    ISugarStockAccess stock,
    TimeProvider clock)
    : SugarDocumentHandlerBase(access, currentUser, numbers, unitOfWork, clock),
      ICommandHandler<CreateJobCardCommand, FieldJobCardDto>,
      ICommandHandler<UpdateJobCardCommand, FieldJobCardDto>,
      ICommandHandler<DeleteJobCardCommand, FieldJobCardDto>,
      ICommandHandler<SubmitJobCardCommand, FieldJobCardDto>,
      ICommandHandler<CancelJobCardCommand, FieldJobCardDto>,
      IQueryHandler<GetJobCardQuery, FieldJobCardDto>,
      IQueryHandler<ListJobCardsQuery, IReadOnlyList<FieldJobCardDto>>,
      ICommandHandler<CreateTicketCommand, WeighbridgeTicketDto>,
      ICommandHandler<UpdateTicketCommand, WeighbridgeTicketDto>,
      ICommandHandler<DeleteTicketCommand, WeighbridgeTicketDto>,
      ICommandHandler<SubmitTicketCommand, WeighbridgeTicketDto>,
      ICommandHandler<CancelTicketCommand, WeighbridgeTicketDto>,
      IQueryHandler<GetTicketQuery, WeighbridgeTicketDto>,
      IQueryHandler<ListTicketsQuery, IReadOnlyList<WeighbridgeTicketDto>>,
      ICommandHandler<RecordPolCommand, WeighbridgeTicketDto>
{
    public const string JobCardPattern = "FJC-.FY.-.#####";
    public const string TicketPattern = "WBT-.FY.-.#####";

    // ---------------------------------------------------------------- job cards

    public async Task<Result<FieldJobCardDto>> Handle(CreateJobCardCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildCardAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var card = built.Value;
        if (await AmendAsync(card, command.AmendedFromId, sugar.GetJobCardAsync, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await SaveNewAsync(card, JobCardPattern, () => sugar.Add(card), cancellationToken).ConfigureAwait(false);
        return await CardDtoAsync(card, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<FieldJobCardDto>> Handle(UpdateJobCardCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetJobCardAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Field job card", command.Id);
        }

        if (EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildCardAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        return await ReplaceAsync(draft, built.Value, cancellationToken).ConfigureAwait(false) is { } failed
            ? failed
            : await CardDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<FieldJobCardDto>> Handle(DeleteJobCardCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetJobCardAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Field job card", command.Id);
        }

        var shown = await CardDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DeleteAsync(draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>Checks the machine's hours against its other cards, issues the materials from Stock, and adds the cost to the crop.</summary>
    public async Task<Result<FieldJobCardDto>> Handle(SubmitJobCardCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var card = await AccessibleAsync(command.Id, sugar.GetJobCardAsync, cancellationToken).ConfigureAwait(false);
        if (card is null)
        {
            return Error.NotFound("Field job card", command.Id);
        }

        var field = (await sugar.GetFieldAsync(card.FieldId, cancellationToken).ConfigureAwait(false))!;
        try
        {
            if (card.DocStatus != DocStatus.Draft)
            {
                throw new DomainException("document.not_draft", $"{card.Name} is {card.DocStatus.ToString().ToLowerInvariant()}: only a draft is submitted.");
            }

            if (card.MachineId is { } machineId)
            {
                card.CheckMeterAgainst(await sugar.SubmittedCardsOfMachineAsync(machineId, cancellationToken).ConfigureAwait(false));
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        SugarStockMovement? issued = null;
        if (card.IssuesStock && stock.Available)
        {
            var settings = await sugar.GetSettingsAsync(card.CompanyId, cancellationToken).ConfigureAwait(false);
            var lines = card.Materials.Where(m => m.WarehouseId is not null).Select(m => new SugarStockLine(m.ItemId, m.Qty, m.WarehouseId!.Value)).ToList();
            var (movement, problem) = await stock.IssueAsync(card.CompanyId, card.Name!, card.PostingDate, settings?.MaterialsAccountCode ?? SugarAccounts.GrowingCane,
                lines, cancellationToken).ConfigureAwait(false);
            if (movement is null)
            {
                return Error.Validation($"Stock did not issue the materials: {problem}");
            }

            issued = movement;
            card.RecordIssue(movement.EntryId, movement.Number, movement.Rates);
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            card.Submit();
            if (card.CropId is { } cropId)
            {
                field.Crop(cropId).AddCost(card.MachineCost, card.FuelCost, card.LabourCost, card.MaterialCost);
            }

            Touch(card);
            await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            if (issued is not null)
            {
                await stock.CancelAsync(issued.EntryId, cancellationToken).ConfigureAwait(false); // nothing stays issued for a card that was not submitted
            }

            return Error.Validation(ex.Message);
        }

        return await CardDtoAsync(card, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Takes the cost off the crop again, and puts the materials back in Stock.</summary>
    public async Task<Result<FieldJobCardDto>> Handle(CancelJobCardCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var card = await AccessibleAsync(command.Id, sugar.GetJobCardAsync, cancellationToken).ConfigureAwait(false);
        if (card is null)
        {
            return Error.NotFound("Field job card", command.Id);
        }

        if (card.PaymentRunId is not null)
        {
            return Error.Validation($"{card.Name} was charged to the grower in a cane payment run: cancel that run first.");
        }

        var field = (await sugar.GetFieldAsync(card.FieldId, cancellationToken).ConfigureAwait(false))!;
        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            card.Cancel();
            if (card.CropId is { } cropId)
            {
                field.Crop(cropId).AddCost(card.MachineCost, card.FuelCost, card.LabourCost, card.MaterialCost, -1);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (card.StockEntryId is { } entryId && await stock.CancelAsync(entryId, cancellationToken).ConfigureAwait(false) is { } problem)
        {
            return Error.Validation($"Stock did not take back the materials of {card.StockEntryNumber}: {problem}");
        }

        Touch(card);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await CardDtoAsync(card, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<FieldJobCardDto>> Handle(GetJobCardQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var card = await AccessibleAsync(query.Id, sugar.GetJobCardAsync, cancellationToken).ConfigureAwait(false);
        return card is null ? Error.NotFound("Field job card", query.Id) : await CardDtoAsync(card, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<FieldJobCardDto>>> Handle(ListJobCardsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var labels = await CropLabelsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var cards = await sugar.JobCardsAsync(query.CompanyId, query.From, query.To, query.FieldId, cancellationToken).ConfigureAwait(false);
        return cards.Select(c => SugarMapping.ToDto(c, c.CropId is { } id ? labels.GetValueOrDefault(id) : null, null, null)).ToList();
    }

    private async Task<Result<FieldJobCard>> BuildCardAsync(CreateJobCardCommand c, CancellationToken cancellationToken)
    {
        if (!await Access.CanAccessAsync(c.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", c.CompanyId);
        }

        var field = await sugar.GetFieldAsync(c.FieldId, cancellationToken).ConfigureAwait(false);
        if (field is null || field.CompanyId != c.CompanyId)
        {
            return Error.Validation("Choose a field of this company.");
        }

        var operation = await sugar.GetOperationAsync(c.OperationId, cancellationToken).ConfigureAwait(false);
        if (operation is null || operation.CompanyId != c.CompanyId)
        {
            return Error.Validation("Choose a field operation of this company.");
        }

        Machine? machine = null;
        if (c.MachineId is { } machineId)
        {
            machine = await sugar.GetMachineAsync(machineId, cancellationToken).ConfigureAwait(false);
            if (machine is null || machine.CompanyId != c.CompanyId)
            {
                return Error.Validation("Choose a machine of this company.");
            }
        }

        Machine? implement = null;
        if (c.ImplementId is { } implementId)
        {
            implement = await sugar.GetMachineAsync(implementId, cancellationToken).ConfigureAwait(false);
            if (implement is null || implement.CompanyId != c.CompanyId)
            {
                return Error.Validation("Choose an implement of this company.");
            }
        }

        // The machine's rate on this operation (with its implement, else on its own), when the estate keeps one: the hour costs that instead of the machine's rate.
        var rate = machine is null
            ? null
            : MachineRate.For(await estate.MachineRatesAsync(c.CompanyId, cancellationToken).ConfigureAwait(false), machine.Id, operation.Id, implement?.Id);

        var materials = new List<MaterialLine>();
        foreach (var m in c.Materials ?? [])
        {
            var item = await items.GetAsync(m.ItemId, cancellationToken).ConfigureAwait(false);
            if (item is null || item.CompanyId != c.CompanyId || !item.IsActive)
            {
                return Error.Validation("Choose items of this company that are in use.");
            }

            // Without Stock there is no warehouse to issue from: the quantity and the rate typed are kept.
            var warehouse = stock.Available && item.IsStockItem ? m.WarehouseId : null;
            materials.Add(new MaterialLine(item.Id, item.Code, item.Name, item.Uom, m.Qty, m.Rate ?? 0m, warehouse));
        }

        var settings = await sugar.GetSettingsAsync(c.CompanyId, cancellationToken).ConfigureAwait(false);
        try
        {
            return FieldJobCard.Create(new JobCardDetails(field, operation, c.Date, c.Quantity, machine, c.MeterStart, c.MeterEnd, c.FuelLitres,
                settings?.FuelPricePerLitre ?? 0m, (c.Labour ?? []).Select(l => new LabourLine(l.Description, l.Workers, l.Quantity, l.Basis, l.Rate)).ToList(),
                materials, c.Supervisor, c.Remark, c.ChargeToGrower, rate, implement));
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    private async Task<FieldJobCardDto> CardDtoAsync(FieldJobCard card, CancellationToken cancellationToken)
    {
        var field = await sugar.GetFieldAsync(card.FieldId, cancellationToken).ConfigureAwait(false);
        var crop = card.CropId is { } id ? field?.Crops.FirstOrDefault(c => c.Id == id) : null;
        var from = card.AmendedFromId is { } a ? await UnitOfWork.DocumentAsync<FieldJobCard>(a, cancellationToken).ConfigureAwait(false) : null;
        var by = card.DocStatus == DocStatus.Cancelled ? await UnitOfWork.AmendmentOfAsync<FieldJobCard>(card.Id, cancellationToken).ConfigureAwait(false) : null;
        return SugarMapping.ToDto(card, crop is null ? null : SugarMapping.LabelOf(crop), from, by);
    }

    // ---------------------------------------------------------------- weighbridge

    public async Task<Result<WeighbridgeTicketDto>> Handle(CreateTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildTicketAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var ticket = built.Value;
        if (await AmendAsync(ticket, command.AmendedFromId, sugar.GetTicketAsync, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await SaveNewAsync(ticket, TicketPattern, () => sugar.Add(ticket), cancellationToken).ConfigureAwait(false);
        return await TicketDtoAsync(ticket, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WeighbridgeTicketDto>> Handle(UpdateTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetTicketAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Weighbridge ticket", command.Id);
        }

        if (EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildTicketAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        return await ReplaceAsync(draft, built.Value, cancellationToken).ConfigureAwait(false) is { } failed
            ? failed
            : await TicketDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WeighbridgeTicketDto>> Handle(DeleteTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetTicketAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Weighbridge ticket", command.Id);
        }

        var shown = await TicketDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DeleteAsync(draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>Adds the load to the crop; the first load starts its harvest.</summary>
    public async Task<Result<WeighbridgeTicketDto>> Handle(SubmitTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var ticket = await AccessibleAsync(command.Id, sugar.GetTicketAsync, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return Error.NotFound("Weighbridge ticket", command.Id);
        }

        var field = (await sugar.GetFieldAsync(ticket.FieldId, cancellationToken).ConfigureAwait(false))!;
        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ticket.Submit();
            field.Crop(ticket.CropId).AddLoad(ticket.NetTonnes, ticket.PostingDate);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(ticket);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await TicketDtoAsync(ticket, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Takes the load off the crop. The last load of a finished harvest stays until the harvest is taken back.</summary>
    public async Task<Result<WeighbridgeTicketDto>> Handle(CancelTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var ticket = await AccessibleAsync(command.Id, sugar.GetTicketAsync, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return Error.NotFound("Weighbridge ticket", command.Id);
        }

        if (ticket.PaymentRunId is not null)
        {
            return Error.Validation($"The grower was paid for {ticket.Name} in a cane payment run: cancel that run first.");
        }

        var field = (await sugar.GetFieldAsync(ticket.FieldId, cancellationToken).ConfigureAwait(false))!;
        var crop = field.Crop(ticket.CropId);
        var others = (await sugar.SubmittedTicketsOfCropAsync(crop.Id, cancellationToken).ConfigureAwait(false)).Where(t => t.Id != ticket.Id).ToList();
        if (crop.Status == CropStatus.Harvested && others.Count == 0 && ticket.DocStatus == DocStatus.Submitted)
        {
            return Error.Validation($"{ticket.Name} is the only load of the harvested {crop.Label} of field {field.Number}: take back the harvest first.");
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ticket.Cancel();
            crop.RemoveLoad(ticket.NetTonnes, () => others.Count == 0 ? null : others.Min(t => t.PostingDate));
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(ticket);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await TicketDtoAsync(ticket, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<WeighbridgeTicketDto>> Handle(GetTicketQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var ticket = await AccessibleAsync(query.Id, sugar.GetTicketAsync, cancellationToken).ConfigureAwait(false);
        return ticket is null ? Error.NotFound("Weighbridge ticket", query.Id) : await TicketDtoAsync(ticket, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<WeighbridgeTicketDto>>> Handle(ListTicketsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var labels = await CropLabelsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var tickets = await sugar.TicketsAsync(query.CompanyId, query.From, query.To, query.FieldId, cancellationToken).ConfigureAwait(false);
        return tickets.Select(t => SugarMapping.ToDto(t, labels.GetValueOrDefault(t.CropId), null, null)).ToList();
    }

    private async Task<Result<WeighbridgeTicket>> BuildTicketAsync(CreateTicketCommand c, CancellationToken cancellationToken)
    {
        if (!await Access.CanAccessAsync(c.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", c.CompanyId);
        }

        var field = await sugar.GetFieldAsync(c.FieldId, cancellationToken).ConfigureAwait(false);
        if (field is null || field.CompanyId != c.CompanyId)
        {
            return Error.Validation("Choose a field of this company.");
        }

        Machine? machine = null;
        if (c.HaulageMachineId is { } machineId)
        {
            machine = await sugar.GetMachineAsync(machineId, cancellationToken).ConfigureAwait(false);
            if (machine is null || machine.CompanyId != c.CompanyId)
            {
                return Error.Validation("Choose a machine of this company.");
            }
        }

        var settings = await sugar.GetSettingsAsync(c.CompanyId, cancellationToken).ConfigureAwait(false);
        try
        {
            var ticket = WeighbridgeTicket.Create(new TicketDetails(field, c.WeighedAt, c.Method, c.BurntAt, machine, c.TruckPlate, c.Trailer, c.Driver, c.GrossKg, c.TareKg,
                settings?.StaleAfterHours ?? SugarSettings.DefaultStaleAfterHours, c.Remark, c.FactoryCut, c.FactoryHauled));
            ticket.RecordPol(c.Pol);
            return ticket;
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    public async Task<Result<WeighbridgeTicketDto>> Handle(RecordPolCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var ticket = await AccessibleAsync(command.Id, sugar.GetTicketAsync, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            return Error.NotFound("Weighbridge ticket", command.Id);
        }

        try
        {
            ticket.RecordPol(command.Pol);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(ticket);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await TicketDtoAsync(ticket, cancellationToken).ConfigureAwait(false);
    }

    private async Task<WeighbridgeTicketDto> TicketDtoAsync(WeighbridgeTicket ticket, CancellationToken cancellationToken)
    {
        var field = await sugar.GetFieldAsync(ticket.FieldId, cancellationToken).ConfigureAwait(false);
        var crop = field?.Crops.FirstOrDefault(c => c.Id == ticket.CropId);
        var from = ticket.AmendedFromId is { } a ? await UnitOfWork.DocumentAsync<WeighbridgeTicket>(a, cancellationToken).ConfigureAwait(false) : null;
        var by = ticket.DocStatus == DocStatus.Cancelled ? await UnitOfWork.AmendmentOfAsync<WeighbridgeTicket>(ticket.Id, cancellationToken).ConfigureAwait(false) : null;
        return SugarMapping.ToDto(ticket, crop is null ? null : SugarMapping.LabelOf(crop), from, by);
    }

    // ---------------------------------------------------------------- shared

    private async Task<Dictionary<Guid, string>> CropLabelsAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await sugar.FieldsAsync(companyId, cancellationToken).ConfigureAwait(false)).SelectMany(f => f.Crops).ToDictionary(c => c.Id, SugarMapping.LabelOf);
}
