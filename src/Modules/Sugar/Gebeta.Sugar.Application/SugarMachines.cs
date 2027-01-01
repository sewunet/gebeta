using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

public sealed record DowntimeLineInput(DowntimeReason Reason, TimeOnly From, TimeOnly To, string? Note);

/// <param name="AmendedFromId">A cancelled record this one corrects: it gets the next number and shows what it replaces.</param>
public sealed record CreateDowntimeCommand(Guid CompanyId, Guid MachineId, DateOnly Date, IReadOnlyList<DowntimeLineInput> Lines, string? Remark,
    Guid? AmendedFromId = null) : ICommand<MachineDowntimeDto>;

public sealed record UpdateDowntimeCommand(Guid Id, CreateDowntimeCommand Body) : ICommand<MachineDowntimeDto>;

public sealed record DeleteDowntimeCommand(Guid Id) : ICommand<MachineDowntimeDto>;

public sealed record SubmitDowntimeCommand(Guid Id) : ICommand<MachineDowntimeDto>;

public sealed record CancelDowntimeCommand(Guid Id) : ICommand<MachineDowntimeDto>;

public sealed record GetDowntimeQuery(Guid Id) : IQuery<MachineDowntimeDto>;

public sealed record ListDowntimeQuery(Guid CompanyId, Guid? MachineId, DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<MachineDowntimeDto>>;

public sealed record MachineryReportQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<MachineryReportDto>;

/// <summary>Machine down time (drafts edited or deleted, submitted, cancelled, amended) and the machinery report (docs/modules/sugar.md, "Machines").</summary>
public sealed class SugarMachinesHandler(
    ISugarRepository sugar,
    ISugarEstateRepository estate,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISugarNumbers numbers,
    ISugarUnitOfWork unitOfWork,
    TimeProvider clock)
    : SugarDocumentHandlerBase(access, currentUser, numbers, unitOfWork, clock),
      ICommandHandler<CreateDowntimeCommand, MachineDowntimeDto>,
      ICommandHandler<UpdateDowntimeCommand, MachineDowntimeDto>,
      ICommandHandler<DeleteDowntimeCommand, MachineDowntimeDto>,
      ICommandHandler<SubmitDowntimeCommand, MachineDowntimeDto>,
      ICommandHandler<CancelDowntimeCommand, MachineDowntimeDto>,
      IQueryHandler<GetDowntimeQuery, MachineDowntimeDto>,
      IQueryHandler<ListDowntimeQuery, IReadOnlyList<MachineDowntimeDto>>,
      IQueryHandler<MachineryReportQuery, MachineryReportDto>
{
    public const string Pattern = "MDT-.FY.-.#####";

    /// <summary>A machinery report covers at most a year.</summary>
    public const int MaxReportDays = 366;

    public async Task<Result<MachineDowntimeDto>> Handle(CreateDowntimeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var record = built.Value;
        if (await AmendAsync(record, command.AmendedFromId, estate.GetDowntimeAsync, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await SaveNewAsync(record, Pattern, () => estate.Add(record), cancellationToken).ConfigureAwait(false);
        return await DtoAsync(record, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MachineDowntimeDto>> Handle(UpdateDowntimeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, estate.GetDowntimeAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Machine downtime", command.Id);
        }

        if (EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        return await ReplaceAsync(draft, built.Value, cancellationToken).ConfigureAwait(false) is { } failed
            ? failed
            : await DtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MachineDowntimeDto>> Handle(DeleteDowntimeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, estate.GetDowntimeAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Machine downtime", command.Id);
        }

        var dto = await DtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DeleteAsync(draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : dto;
    }

    public async Task<Result<MachineDowntimeDto>> Handle(SubmitDowntimeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var record = await AccessibleAsync(command.Id, estate.GetDowntimeAsync, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return Error.NotFound("Machine downtime", command.Id);
        }

        try
        {
            record.CheckAgainst(await estate.DowntimeAsync(record.CompanyId, record.MachineId, record.PostingDate, record.PostingDate, cancellationToken)
                .ConfigureAwait(false));
            var worked = await WorkedHoursAsync(record, cancellationToken).ConfigureAwait(false);
            if (worked + record.Hours > 24m)
            {
                throw new DomainException("sugar.downtime_hours",
                    $"{record.MachineCode} worked {worked:0.#} hours on job cards that day: with {record.Hours:0.#} hours stood it comes to more than 24.");
            }

            record.Submit();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(record);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(record, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MachineDowntimeDto>> Handle(CancelDowntimeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var record = await AccessibleAsync(command.Id, estate.GetDowntimeAsync, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return Error.NotFound("Machine downtime", command.Id);
        }

        try
        {
            record.Cancel();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(record);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(record, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MachineDowntimeDto>> Handle(GetDowntimeQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var record = await AccessibleAsync(query.Id, estate.GetDowntimeAsync, cancellationToken).ConfigureAwait(false);
        return record is null ? Error.NotFound("Machine downtime", query.Id) : await DtoAsync(record, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<MachineDowntimeDto>>> Handle(ListDowntimeQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var records = await estate.DowntimeAsync(query.CompanyId, query.MachineId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        return records.Select(r => ToDto(r, 0m, null, null)).ToList();
    }

    /// <summary>
    /// Each machine over the period: days and hours worked on submitted job cards (and the hours the rates say the work should have taken), hectares, fuel and its
    /// litres an hour against the machine's usual, down time by kind, and its utilization (hours worked of the planned hours) and mechanical availability.
    /// </summary>
    public async Task<Result<MachineryReportDto>> Handle(MachineryReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.To < query.From || query.To.DayNumber - query.From.DayNumber > MaxReportDays)
        {
            return Error.Validation($"Give a period of at most {MaxReportDays} days, the end after the start.");
        }

        var settings = await sugar.GetSettingsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) ?? SugarSettings.For(query.CompanyId);
        var machines = (await sugar.MachinesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(m => m.Id);
        var cards = (await sugar.JobCardsAsync(query.CompanyId, query.From, query.To, null, cancellationToken).ConfigureAwait(false))
            .Where(c => c.DocStatus == DocStatus.Submitted && c.MachineId is not null).ToList();
        var down = (await estate.DowntimeAsync(query.CompanyId, null, query.From, query.To, cancellationToken).ConfigureAwait(false))
            .Where(d => d.DocStatus == DocStatus.Submitted).ToList();
        var rates = (await estate.MachineRatesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.Id);
        var days = query.To.DayNumber - query.From.DayNumber + 1;
        var planned = days * settings.MachineHoursPerDay;

        var rows = machines.Values.Where(m => m.Kind != MachineKind.Implement)
            .Select(m =>
            {
                var mine = cards.Where(c => c.MachineId == m.Id).ToList();
                var stood = down.Where(d => d.MachineId == m.Id).ToList();
                if (mine.Count == 0 && stood.Count == 0 && !m.IsActive)
                {
                    return null;
                }

                var hours = mine.Sum(c => c.Hours);
                var fuel = mine.Sum(c => c.FuelLitres);
                var expected = mine.Where(c => c.ExpectedHours is not null).ToList();
                var mechanical = stood.Sum(d => d.HoursOf(DowntimeKind.Mechanical));
                return new MachineryRowDto(m.Id, m.Code, m.Name, m.Kind.ToString(), mine.Select(c => c.PostingDate).Distinct().Count(), mine.Count, hours,
                    expected.Count == 0 ? null : expected.Sum(c => c.ExpectedHours!.Value), mine.Where(c => c.Unit == WorkUnit.Hectare).Sum(c => c.Quantity), fuel,
                    hours > 0m ? Math.Round(fuel / hours, 2, MidpointRounding.AwayFromZero) : null, m.FuelLitresPerHour, mechanical,
                    stood.Sum(d => d.HoursOf(DowntimeKind.Operational)), stood.Sum(d => d.HoursOf(DowntimeKind.NonOperational)), planned,
                    planned > 0 ? Math.Round(hours / planned * 100m, 1, MidpointRounding.AwayFromZero) : null,
                    planned > 0 ? Math.Round(Math.Max(0m, planned - mechanical) / planned * 100m, 1, MidpointRounding.AwayFromZero) : null,
                    mine.Sum(c => c.MachineCost + c.FuelCost));
            })
            .OfType<MachineryRowDto>().OrderBy(r => r.MachineCode, StringComparer.Ordinal).ToList();

        var operations = cards.GroupBy(c => c.OperationId).Select(g =>
        {
            var first = g.First();
            var hours = g.Sum(c => c.Hours);
            var qty = g.Sum(c => c.Quantity);
            var cost = g.Sum(c => c.MachineCost + c.FuelCost);
            var standards = g.Select(c => c.MachineRateId is { } id && rates.TryGetValue(id, out var r) ? r.HaPerHour : null).OfType<decimal>().ToList();
            return new MachineryOperationDto(g.Key, first.OperationCode, first.OperationName, first.Unit.ToString(), g.Count(), hours, qty, cost,
                qty > 0m ? Rounding.ToCurrency(cost / qty) : null, hours > 0m ? Math.Round(qty / hours, 3, MidpointRounding.AwayFromZero) : null,
                standards.Count == 0 ? null : Math.Round(standards.Average(), 3, MidpointRounding.AwayFromZero));
        }).OrderBy(o => o.OperationCode, StringComparer.Ordinal).ToList();

        var fields = cards.GroupBy(c => c.FieldId).Select(g => new MachineryFieldDto(g.Key, g.First().FieldNumber, g.Sum(c => c.Hours), g.Sum(c => c.FuelLitres),
            g.Sum(c => c.MachineCost + c.FuelCost))).OrderByDescending(f => f.Hours).ToList();
        var months = cards.GroupBy(c => (Month: $"{c.PostingDate:yyyy-MM}", c.MachineId)).Select(g => new MachineryMonthDto(g.Key.Month, g.Key.MachineId!.Value,
            g.First().MachineCode!, g.Sum(c => c.Hours), g.Sum(c => c.FuelLitres))).OrderBy(m => m.Month, StringComparer.Ordinal)
            .ThenBy(m => m.MachineCode, StringComparer.Ordinal).ToList();
        var reasons = down.SelectMany(d => d.Lines.Select(l => (d.MachineId, Line: l))).GroupBy(x => x.Line.Reason)
            .Select(g => new DowntimeByReasonDto(g.Key.ToString(), DowntimeLine.KindOf(g.Key).ToString(), g.Sum(x => x.Line.Hours), g.Select(x => x.MachineId).Distinct().Count()))
            .OrderByDescending(r => r.Hours).ToList();
        return new MachineryReportDto(query.From, query.To, settings.MachineHoursPerDay, rows, operations, fields, months, reasons);
    }

    private async Task<Result<MachineDowntime>> BuildAsync(CreateDowntimeCommand c, CancellationToken cancellationToken)
    {
        if (!await Access.CanAccessAsync(c.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", c.CompanyId);
        }

        var machine = await sugar.GetMachineAsync(c.MachineId, cancellationToken).ConfigureAwait(false);
        if (machine is null || machine.CompanyId != c.CompanyId)
        {
            return Error.Validation("Choose a machine of this company.");
        }

        try
        {
            return MachineDowntime.Create(machine, c.Date, (c.Lines ?? []).Select(l => new DowntimeLine(l.Reason, l.From, l.To, l.Note)).ToList(), c.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    private async Task<decimal> WorkedHoursAsync(MachineDowntime record, CancellationToken cancellationToken) =>
        (await sugar.JobCardsAsync(record.CompanyId, record.PostingDate, record.PostingDate, null, cancellationToken).ConfigureAwait(false))
            .Where(c => c.DocStatus == DocStatus.Submitted && c.MachineId == record.MachineId).Sum(c => c.Hours);

    private async Task<MachineDowntimeDto> DtoAsync(MachineDowntime record, CancellationToken cancellationToken)
    {
        var from = record.AmendedFromId is { } a ? await UnitOfWork.DocumentAsync<MachineDowntime>(a, cancellationToken).ConfigureAwait(false) : null;
        var by = record.DocStatus == DocStatus.Cancelled ? await UnitOfWork.AmendmentOfAsync<MachineDowntime>(record.Id, cancellationToken).ConfigureAwait(false) : null;
        return ToDto(record, await WorkedHoursAsync(record, cancellationToken).ConfigureAwait(false), from, by);
    }

    private static MachineDowntimeDto ToDto(MachineDowntime r, decimal worked, DocumentLink? from, DocumentLink? by) =>
        new(r.Id, r.CompanyId, r.Name, r.DocStatus.ToString(), r.PostingDate, r.MachineId, r.MachineCode, r.Remark,
            r.Lines.Select(l => new DowntimeLineDto(l.Reason.ToString(), l.Kind.ToString(), l.From, l.To, l.Hours, l.Note)).ToList(), r.Hours,
            r.HoursOf(DowntimeKind.Mechanical), r.HoursOf(DowntimeKind.Operational), r.HoursOf(DowntimeKind.NonOperational), worked, from?.Id, from?.Number, by?.Id,
            by?.Number);
}
