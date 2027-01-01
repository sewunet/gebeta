using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

public sealed record EstateSetupQuery(Guid CompanyId) : IQuery<EstateSetupDto>;

public sealed record ProcedureLineInputDto(Guid OperationId, decimal QtyPerHa, decimal? CostPerUnit, int StartDay, int Days);

public sealed record SaveProcedureCommand(Guid? Id, Guid CompanyId, string Code, string Name, ProcedureCrop ForCrop, string? Remark,
    IReadOnlyList<ProcedureLineInputDto> Lines, bool IsActive = true) : ICommand<OperationProcedureDto>;

public sealed record SaveMachineRateCommand(Guid? Id, Guid CompanyId, Guid MachineId, Guid OperationId, Guid? ImplementId, decimal MachinePart, decimal ConsumablePart,
    decimal MaintenancePart, decimal? HaPerHour, decimal? FuelLitresPerHour, bool IsActive = true) : ICommand<MachineRateDto>;

public sealed record SaveCanalCommand(Guid? Id, Guid CompanyId, string Code, string Name, CanalLevel Level, Guid? ParentId, CanalBank Bank, decimal? LengthKm,
    decimal? CommandAreaHa, bool IsActive = true) : ICommand<CanalDto>;

public sealed record SaveStationCommand(Guid? Id, Guid CompanyId, string Code, string Name, Guid? FieldId, decimal? Latitude, decimal? Longitude, bool IsActive = true)
    : ICommand<WeatherStationDto>;

public sealed record CropPlanQuery(Guid FieldId, Guid CropId) : IQuery<CropPlanDto>;

public sealed record PlantationReportQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<PlantationReportDto>;

/// <summary>
/// The estate step's setup (operation procedures, machine rates, canals, weather stations), each crop's plan against its job cards, and the plantation card
/// (docs/modules/sugar.md, section 5).
/// </summary>
public sealed class SugarPlanningHandler(
    ISugarRepository sugar,
    ISugarEstateRepository estate,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISugarUnitOfWork unitOfWork,
    TimeProvider clock)
    : IQueryHandler<EstateSetupQuery, EstateSetupDto>,
      ICommandHandler<SaveProcedureCommand, OperationProcedureDto>,
      ICommandHandler<SaveMachineRateCommand, MachineRateDto>,
      ICommandHandler<SaveCanalCommand, CanalDto>,
      ICommandHandler<SaveStationCommand, WeatherStationDto>,
      IQueryHandler<CropPlanQuery, CropPlanDto>,
      IQueryHandler<PlantationReportQuery, PlantationReportDto>
{
    /// <summary>A report covers at most a year and a half: a plant cane crop with its land preparation.</summary>
    public const int MaxReportDays = 550;

    private DateOnly Today => EstateMapping.Today(clock);

    public async Task<Result<EstateSetupDto>> Handle(EstateSetupQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var c = query.CompanyId;
        var fields = await sugar.FieldsAsync(c, cancellationToken).ConfigureAwait(false);
        var procedures = await estate.ProceduresAsync(c, cancellationToken).ConfigureAwait(false);
        return new EstateSetupDto(
            procedures.Select(p => EstateMapping.ToDto(p, fields)).ToList(),
            (await estate.MachineRatesAsync(c, cancellationToken).ConfigureAwait(false)).Select(EstateMapping.ToDto).ToList(),
            (await estate.CanalsAsync(c, cancellationToken).ConfigureAwait(false)).Select(x => EstateMapping.ToDto(x, fields)).ToList(),
            (await estate.StationsAsync(c, cancellationToken).ConfigureAwait(false)).Select(x => EstateMapping.ToDto(x, fields)).ToList());
    }

    public async Task<Result<OperationProcedureDto>> Handle(SaveProcedureCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await LoadAsync(command.Id, command.CompanyId, estate.GetProcedureAsync, p => p.CompanyId, "Operation procedure", cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var lines = new List<ProcedureLineInput>();
        foreach (var l in command.Lines ?? [])
        {
            var operation = await sugar.GetOperationAsync(l.OperationId, cancellationToken).ConfigureAwait(false);
            if (operation is null || operation.CompanyId != command.CompanyId)
            {
                return Error.Validation("Choose operations of this company.");
            }

            lines.Add(new ProcedureLineInput(operation, l.QtyPerHa, l.CostPerUnit, l.StartDay, l.Days));
        }

        var procedure = loaded.Value;
        try
        {
            if (procedure is null)
            {
                procedure = OperationProcedure.Create(command.CompanyId, command.Code, command.Name, command.ForCrop, command.Remark, lines);
            }
            else
            {
                procedure.Update(command.Code, command.Name, command.ForCrop, command.Remark, lines, command.IsActive);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await estate.CodeTakenAsync<OperationProcedure>(command.CompanyId, procedure.Code, procedure.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"There is already a procedure {procedure.Code}.");
        }

        await SaveAsync(procedure, command.Id is null, estate.Add, cancellationToken).ConfigureAwait(false);
        return EstateMapping.ToDto(procedure, await sugar.FieldsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<MachineRateDto>> Handle(SaveMachineRateCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await LoadAsync(command.Id, command.CompanyId, estate.GetMachineRateAsync, r => r.CompanyId, "Machine rate", cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var machine = await sugar.GetMachineAsync(command.MachineId, cancellationToken).ConfigureAwait(false);
        var operation = await sugar.GetOperationAsync(command.OperationId, cancellationToken).ConfigureAwait(false);
        var implement = command.ImplementId is { } i ? await sugar.GetMachineAsync(i, cancellationToken).ConfigureAwait(false) : null;
        if (machine is null || operation is null || (command.ImplementId is not null && implement is null))
        {
            return Error.Validation("Choose a machine, an operation and the implement, if any, of this company.");
        }

        var rate = loaded.Value;
        try
        {
            if (rate is null)
            {
                if (machine.CompanyId != command.CompanyId)
                {
                    return Error.Validation("Choose a machine of this company.");
                }

                rate = MachineRate.Create(machine, operation, implement, command.MachinePart, command.ConsumablePart, command.MaintenancePart, command.HaPerHour,
                    command.FuelLitresPerHour);
            }
            else
            {
                rate.Update(machine, operation, implement, command.MachinePart, command.ConsumablePart, command.MaintenancePart, command.HaPerHour,
                    command.FuelLitresPerHour, command.IsActive);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var others = await estate.MachineRatesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        if (others.Any(o => o.Id != rate.Id && o.MachineId == rate.MachineId && o.OperationId == rate.OperationId && o.ImplementId == rate.ImplementId))
        {
            return Error.Conflict($"{rate.MachineCode} already has a rate on {rate.OperationCode}{(rate.ImplementCode is { } code ? $" with {code}" : "")}: change that one.");
        }

        await SaveAsync(rate, command.Id is null, estate.Add, cancellationToken).ConfigureAwait(false);
        return EstateMapping.ToDto(rate);
    }

    public async Task<Result<CanalDto>> Handle(SaveCanalCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await LoadAsync(command.Id, command.CompanyId, estate.GetCanalAsync, c => c.CompanyId, "Canal", cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        Canal? parent = null;
        if (command.ParentId is { } parentId)
        {
            parent = await estate.GetCanalAsync(parentId, cancellationToken).ConfigureAwait(false);
            if (parent is null || parent.CompanyId != command.CompanyId)
            {
                return Error.Validation("Choose a canal of this company that feeds it.");
            }
        }

        var canal = loaded.Value;
        try
        {
            if (canal is null)
            {
                canal = Canal.Create(command.CompanyId, command.Code, command.Name, command.Level, parent, command.Bank, command.LengthKm, command.CommandAreaHa);
            }
            else
            {
                canal.Update(command.Code, command.Name, command.Level, parent, command.Bank, command.LengthKm, command.CommandAreaHa, command.IsActive);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        // A canal below it may not become its feeder: the levels already keep the network a tree, but a lower canal could feed a higher one once its level changes.
        var all = await estate.CanalsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        if (all.FirstOrDefault(o => o.ParentId == canal.Id && o.Level <= canal.Level) is { } child)
        {
            return Error.Validation($"{child.Code} is fed by this canal and is a {child.Level} canal: this one stays above it.");
        }

        if (await estate.CodeTakenAsync<Canal>(command.CompanyId, canal.Code, canal.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"There is already a canal {canal.Code}.");
        }

        await SaveAsync(canal, command.Id is null, estate.Add, cancellationToken).ConfigureAwait(false);
        return EstateMapping.ToDto(canal, await sugar.FieldsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<WeatherStationDto>> Handle(SaveStationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await LoadAsync(command.Id, command.CompanyId, estate.GetStationAsync, s => s.CompanyId, "Weather station", cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        if (command.FieldId is { } fieldId)
        {
            var near = await sugar.GetFieldAsync(fieldId, cancellationToken).ConfigureAwait(false);
            if (near is null || near.CompanyId != command.CompanyId)
            {
                return Error.Validation("Choose a field of this company.");
            }
        }

        var station = loaded.Value;
        try
        {
            if (station is null)
            {
                station = WeatherStation.Create(command.CompanyId, command.Code, command.Name, command.FieldId, command.Latitude, command.Longitude);
            }
            else
            {
                station.Update(command.Code, command.Name, command.FieldId, command.Latitude, command.Longitude, command.IsActive);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await estate.CodeTakenAsync<WeatherStation>(command.CompanyId, station.Code, station.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"There is already a station {station.Code}.");
        }

        await SaveAsync(station, command.Id is null, estate.Add, cancellationToken).ConfigureAwait(false);
        return EstateMapping.ToDto(station, await sugar.FieldsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<CropPlanDto>> Handle(CropPlanQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var field = await sugar.GetFieldAsync(query.FieldId, cancellationToken).ConfigureAwait(false);
        if (field is null || !await access.CanAccessAsync(field.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Field", query.FieldId);
        }

        var crop = field.Crops.FirstOrDefault(c => c.Id == query.CropId);
        if (crop is null)
        {
            return Error.NotFound("Crop", query.CropId);
        }

        var settings = await sugar.GetSettingsAsync(field.CompanyId, cancellationToken).ConfigureAwait(false) ?? SugarSettings.For(field.CompanyId);
        var cards = CropPlanning.CardsOf(field, crop, await sugar.JobCardsAsync(field.CompanyId, null, null, field.Id, cancellationToken).ConfigureAwait(false));
        var (rows, unplanned) = CropPlanning.Progress(crop.Plan, cards, Today);
        var stages = Enum.GetValues<OperationStage>().Select(stage =>
            {
                var of = rows.Where(r => r.Planned.Stage == stage).ToList();
                var extra = unplanned.Where(u => u.Stage == stage).ToList();
                return new StagePlanDto(stage.ToString(), of.Sum(r => r.Planned.Cost), of.Sum(r => r.ActualCost) + extra.Sum(u => u.Cost), of.Count,
                    of.Count(r => r.Status == PlanStatus.Done), of.Count(r => r.Status == PlanStatus.Late));
            })
            .Where(s => s.Operations > 0 || s.ActualCost > 0m).ToList();
        return new CropPlanDto(field.Id, field.Number, crop.Id, SugarMapping.LabelOf(crop), crop.AreaHa, crop.StartedOn, crop.ProcedureId, crop.ProcedureCode,
            rows.Select(EstateMapping.ToDto).ToList(),
            unplanned.Select(u => new UnplannedWorkDto(u.OperationId, u.OperationCode, u.OperationName, u.Stage.ToString(), u.Unit.ToString(), u.Qty, u.Cost)).ToList(),
            stages, crop.PlannedCost, cards.Sum(c => c.TotalCost), CropPlanning.PlannedHarvest(crop, settings.PlantCaneMonths, settings.RatoonMonths));
    }

    /// <summary>
    /// Each week: the hectares and cost planned (a planned operation spread evenly over its days) against the hectares and cost of the job cards that week; each
    /// stage of the crops growing or harvested in the period; and the operations whose days are past and which are not done.
    /// </summary>
    public async Task<Result<PlantationReportDto>> Handle(PlantationReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.To < query.From || query.To.DayNumber - query.From.DayNumber > MaxReportDays)
        {
            return Error.Validation($"Give a period of at most {MaxReportDays} days, the end after the start.");
        }

        var today = Today;
        var fields = await sugar.FieldsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var cards = (await sugar.JobCardsAsync(query.CompanyId, null, null, null, cancellationToken).ConfigureAwait(false))
            .Where(c => c.DocStatus == DocStatus.Submitted).ToList();
        var byField = cards.ToLookup(c => c.FieldId);

        // The crops of the period: on the field at some time in it.
        var crops = fields.SelectMany(f => f.Crops.Where(c => c.StartedOn <= query.To.AddDays(365) && (c.EndedOn is not { } end || end >= query.From))
            .Select(c => (Field: f, Crop: c))).ToList();
        var weeks = new SortedDictionary<DateOnly, (decimal PlannedHa, decimal DoneHa, decimal PlannedCost, decimal ActualCost)>();
        for (var w = EstateMapping.WeekOf(query.From); w <= query.To; w = w.AddDays(7))
        {
            weeks[w] = default;
        }

        var stages = new Dictionary<OperationStage, (decimal Planned, decimal Actual, int Ops, int Done, int Late)>();
        var late = new List<LateOperationDto>();
        var plannedCards = new HashSet<FieldJobCard>(ReferenceEqualityComparer.Instance);
        foreach (var (field, crop) in crops)
        {
            foreach (var p in crop.Plan)
            {
                var days = p.To.DayNumber - p.From.DayNumber + 1;
                for (var d = p.From; d <= p.To; d = d.AddDays(1))
                {
                    if (d < query.From || d > query.To)
                    {
                        continue;
                    }

                    var w = EstateMapping.WeekOf(d);
                    var x = weeks[w];
                    weeks[w] = (x.PlannedHa + (p.Unit == WorkUnit.Hectare ? p.Qty / days : 0m), x.DoneHa, x.PlannedCost + p.Cost / days, x.ActualCost);
                }
            }

            var cropCards = CropPlanning.CardsOf(field, crop, byField[field.Id]);
            if (crop.Plan.Count > 0)
            {
                plannedCards.UnionWith(cropCards);
            }

            var (rows, unplanned) = CropPlanning.Progress(crop.Plan, cropCards, today);
            foreach (var r in rows.Where(r => r.Planned.From <= query.To && r.Planned.To >= query.From))
            {
                var s = stages.GetValueOrDefault(r.Planned.Stage);
                stages[r.Planned.Stage] = (s.Planned + r.Planned.Cost, s.Actual + r.ActualCost, s.Ops + 1, s.Done + (r.Status == PlanStatus.Done ? 1 : 0),
                    s.Late + (r.Status == PlanStatus.Late ? 1 : 0));
                if (r.Status == PlanStatus.Late)
                {
                    late.Add(new LateOperationDto(field.Id, field.Number, crop.Id, SugarMapping.LabelOf(crop), r.Planned.OperationCode, r.Planned.OperationName,
                        r.Planned.Stage.ToString(), r.Planned.To, r.RemainingQty, r.Planned.Unit.ToString()));
                }
            }
        }

        // Only the work on planned crops, so that each week compares a plan with its own work.
        foreach (var card in plannedCards.Where(c => c.PostingDate >= query.From && c.PostingDate <= query.To))
        {
            var w = EstateMapping.WeekOf(card.PostingDate);
            var x = weeks[w];
            weeks[w] = (x.PlannedHa, x.DoneHa + (card.Unit == WorkUnit.Hectare ? card.Quantity : 0m), x.PlannedCost, x.ActualCost + card.TotalCost);
        }

        var current = crops.Where(x => x.Crop.Status is CropStatus.Growing or CropStatus.Harvesting).ToList();
        return new PlantationReportDto(query.From, query.To,
            weeks.Select(w => new PlantationWeekDto(w.Key, Math.Round(w.Value.PlannedHa, 2), Math.Round(w.Value.DoneHa, 2), Rounding.ToCurrency(w.Value.PlannedCost),
                Rounding.ToCurrency(w.Value.ActualCost))).ToList(),
            stages.OrderBy(s => s.Key).Select(s => new StagePlanDto(s.Key.ToString(), s.Value.Planned, s.Value.Actual, s.Value.Ops, s.Value.Done, s.Value.Late)).ToList(),
            late.OrderBy(l => l.PlannedTo).ThenBy(l => l.FieldNumber, StringComparer.Ordinal).ToList(),
            current.Count(x => x.Crop.Plan.Count > 0), current.Count(x => x.Crop.Plan.Count == 0));
    }

    private async Task<Result<T?>> LoadAsync<T>(Guid? id, Guid companyId, Func<Guid, CancellationToken, Task<T?>> load, Func<T, Guid> companyOf, string what,
        CancellationToken cancellationToken)
        where T : Entity
    {
        if (!await access.CanAccessAsync(companyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", companyId);
        }

        if (id is not { } existing)
        {
            return (T?)null;
        }

        var record = await load(existing, cancellationToken).ConfigureAwait(false);
        return record is null || companyOf(record) != companyId ? Error.NotFound(what, existing) : record;
    }

    private async Task SaveAsync<T>(T record, bool isNew, Action<T> add, CancellationToken cancellationToken)
        where T : Entity
    {
        if (isNew)
        {
            record.CreatedAt = clock.GetUtcNow();
            record.CreatedBy = currentUser.Username;
            add(record);
        }
        else
        {
            record.ModifiedAt = clock.GetUtcNow();
            record.ModifiedBy = currentUser.Username;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>The estate step's records as the API gives them.</summary>
public static class EstateMapping
{
    public static DateOnly Today(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(WeighbridgeTicket.AddisAbaba).DateTime);
    }

    /// <summary>The Monday of the week a day is in.</summary>
    public static DateOnly WeekOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    public static OperationProcedureDto ToDto(OperationProcedure p, IReadOnlyList<CaneField> fields)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(fields);
        return new(p.Id, p.CompanyId, p.Code, p.Name, p.ForCrop.ToString(), p.Remark, p.IsActive,
            p.Lines.Select(l => new ProcedureLineDto(l.Sequence, l.OperationId, l.OperationCode, l.OperationName, l.Stage.ToString(), l.Unit.ToString(), l.QtyPerHa,
                l.CostPerUnit, l.CostPerHa, l.StartDay, l.Days)).ToList(),
            p.CostPerHa, fields.Sum(f => f.Crops.Count(c => c.ProcedureId == p.Id && c.Status is CropStatus.Growing or CropStatus.Harvesting)));
    }

    public static MachineRateDto ToDto(MachineRate r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new(r.Id, r.CompanyId, r.MachineId, r.MachineCode, r.OperationId, r.OperationCode, r.ImplementId, r.ImplementCode, r.MachinePart, r.ConsumablePart,
            r.MaintenancePart, r.RatePerHour, r.HaPerHour, r.RatePerHa, r.FuelLitresPerHour, r.IsActive);
    }

    public static CanalDto ToDto(Canal c, IReadOnlyList<CaneField> fields)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(fields);
        var on = fields.Where(f => f.CanalId == c.Id && f.IsActive).ToList();
        return new(c.Id, c.CompanyId, c.Code, c.Name, c.Level.ToString(), c.ParentId, c.Bank.ToString(), c.LengthKm, c.CommandAreaHa, c.IsActive, on.Count,
            on.Sum(f => f.NetHa));
    }

    public static WeatherStationDto ToDto(WeatherStation s, IReadOnlyList<CaneField> fields)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(fields);
        return new(s.Id, s.CompanyId, s.Code, s.Name, s.FieldId, fields.FirstOrDefault(f => f.Id == s.FieldId)?.Number, s.Latitude, s.Longitude, s.IsActive);
    }

    public static PlannedOperationDto ToDto(PlanProgress r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var p = r.Planned;
        return new(p.Id, p.Sequence, p.OperationId, p.OperationCode, p.OperationName, p.Stage.ToString(), p.Unit.ToString(), p.Qty, p.Cost, p.From, p.To, r.DoneQty,
            r.ActualCost, r.FirstDone, r.LastDone, r.Status.ToString());
    }
}
