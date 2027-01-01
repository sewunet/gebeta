using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

public sealed record IrrigationLineInput(DateOnly Date, TimeOnly Start, TimeOnly End, decimal AreaHa);

/// <param name="AmendedFromId">A cancelled record this one corrects: it gets the next number and shows what it replaces.</param>
public sealed record CreateIrrigationCommand(Guid CompanyId, Guid FieldId, IReadOnlyList<IrrigationLineInput> Lines, string? Irrigator, string? Remark,
    Guid? AmendedFromId = null) : ICommand<IrrigationRecordDto>;

public sealed record UpdateIrrigationCommand(Guid Id, CreateIrrigationCommand Body) : ICommand<IrrigationRecordDto>;

public sealed record DeleteIrrigationCommand(Guid Id) : ICommand<IrrigationRecordDto>;

public sealed record SubmitIrrigationCommand(Guid Id) : ICommand<IrrigationRecordDto>;

public sealed record CancelIrrigationCommand(Guid Id) : ICommand<IrrigationRecordDto>;

public sealed record GetIrrigationQuery(Guid Id) : IQuery<IrrigationRecordDto>;

public sealed record ListIrrigationQuery(Guid CompanyId, Guid? FieldId, DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<IrrigationRecordDto>>;

public sealed record IrrigationReportQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IrrigationReportDto>;

/// <param name="DaysAhead">How far ahead to look for crops whose drying off starts; 21 days when left out.</param>
public sealed record DryListQuery(Guid CompanyId, DateOnly? AsOf, int? DaysAhead) : IQuery<DryListDto>;

/// <summary>Irrigation records, the weekly irrigation report and the dry list (docs/modules/sugar.md, "Irrigation").</summary>
public sealed class SugarIrrigationHandler(
    ISugarRepository sugar,
    ISugarEstateRepository estate,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISugarNumbers numbers,
    ISugarUnitOfWork unitOfWork,
    TimeProvider clock)
    : SugarDocumentHandlerBase(access, currentUser, numbers, unitOfWork, clock),
      ICommandHandler<CreateIrrigationCommand, IrrigationRecordDto>,
      ICommandHandler<UpdateIrrigationCommand, IrrigationRecordDto>,
      ICommandHandler<DeleteIrrigationCommand, IrrigationRecordDto>,
      ICommandHandler<SubmitIrrigationCommand, IrrigationRecordDto>,
      ICommandHandler<CancelIrrigationCommand, IrrigationRecordDto>,
      IQueryHandler<GetIrrigationQuery, IrrigationRecordDto>,
      IQueryHandler<ListIrrigationQuery, IReadOnlyList<IrrigationRecordDto>>,
      IQueryHandler<IrrigationReportQuery, IrrigationReportDto>,
      IQueryHandler<DryListQuery, DryListDto>
{
    public const string Pattern = "IRR-.FY.-.#####";
    public const int DefaultDaysAhead = 21;
    public const int MaxReportDays = 366;

    public async Task<Result<IrrigationRecordDto>> Handle(CreateIrrigationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var record = built.Value;
        if (await AmendAsync(record, command.AmendedFromId, estate.GetIrrigationAsync, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await SaveNewAsync(record, Pattern, () => estate.Add(record), cancellationToken).ConfigureAwait(false);
        return await DtoAsync(record, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IrrigationRecordDto>> Handle(UpdateIrrigationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, estate.GetIrrigationAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Irrigation record", command.Id);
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

    public async Task<Result<IrrigationRecordDto>> Handle(DeleteIrrigationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, estate.GetIrrigationAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Irrigation record", command.Id);
        }

        var dto = await DtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DeleteAsync(draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : dto;
    }

    /// <summary>Submits a round of water. Two rounds on one field may not overlap in time.</summary>
    public async Task<Result<IrrigationRecordDto>> Handle(SubmitIrrigationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var record = await AccessibleAsync(command.Id, estate.GetIrrigationAsync, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return Error.NotFound("Irrigation record", command.Id);
        }

        var others = (await estate.IrrigationsAsync(record.CompanyId, record.FieldId, record.PostingDate.AddDays(-IrrigationRecord.MaxDays), record.LastDate,
                cancellationToken).ConfigureAwait(false))
            .Where(o => o.Id != record.Id && o.DocStatus == DocStatus.Submitted).ToList();
        foreach (var o in others)
        {
            if (o.Lines.FirstOrDefault(l => record.Lines.Any(m => m.Date == l.Date && m.Start < l.End && l.Start < m.End)) is { } clash)
            {
                return Error.Validation($"Field {record.FieldNumber} was already watered {clash.Start:HH\\:mm}–{clash.End:HH\\:mm} on {clash.Date:yyyy-MM-dd} ({o.Name}).");
            }
        }

        try
        {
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

    public async Task<Result<IrrigationRecordDto>> Handle(CancelIrrigationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var record = await AccessibleAsync(command.Id, estate.GetIrrigationAsync, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return Error.NotFound("Irrigation record", command.Id);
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

    public async Task<Result<IrrigationRecordDto>> Handle(GetIrrigationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var record = await AccessibleAsync(query.Id, estate.GetIrrigationAsync, cancellationToken).ConfigureAwait(false);
        return record is null ? Error.NotFound("Irrigation record", query.Id) : await DtoAsync(record, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<IrrigationRecordDto>>> Handle(ListIrrigationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var fields = (await sugar.FieldsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(f => f.Id);
        var canals = (await estate.CanalsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Code);
        var records = await estate.IrrigationsAsync(query.CompanyId, query.FieldId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        return records.Select(r => ToDto(r, fields.GetValueOrDefault(r.FieldId), canals, null, null, null, null)).ToList();
    }

    /// <summary>Each week, section and field: the rounds of water, the hectares and hours, the last round, and the days between rounds.</summary>
    public async Task<Result<IrrigationReportDto>> Handle(IrrigationReportQuery query, CancellationToken cancellationToken)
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

        var fields = await sugar.FieldsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var sections = (await sugar.SectionsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Id, s => s.Code);
        var all = (await estate.IrrigationsAsync(query.CompanyId, null, null, query.To, cancellationToken).ConfigureAwait(false))
            .Where(r => r.DocStatus == DocStatus.Submitted).ToList();
        var inPeriod = all.Where(r => r.PostingDate >= query.From).ToList();

        var weeks = new List<IrrigationWeekDto>();
        for (var w = EstateMapping.WeekOf(query.From); w <= query.To; w = w.AddDays(7))
        {
            var lines = inPeriod.SelectMany(r => r.Lines.Where(l => l.Date >= w && l.Date < w.AddDays(7) && l.Date >= query.From && l.Date <= query.To)
                .Select(l => (r.FieldId, r.Id, Line: l))).ToList();
            weeks.Add(new IrrigationWeekDto(w, lines.Select(x => x.Id).Distinct().Count(), lines.Select(x => x.FieldId).Distinct().Count(),
                lines.Sum(x => x.Line.AreaHa), lines.Sum(x => x.Line.Hours)));
        }

        var bySection = inPeriod.GroupBy(r => r.SectionId).Select(g => new IrrigationSectionDto(g.Key, sections.GetValueOrDefault(g.Key, "?"), g.Count(),
            g.Sum(r => r.AreaHa), g.Sum(r => r.Hours))).OrderBy(s => s.SectionCode, StringComparer.Ordinal).ToList();
        var today = EstateMapping.Today(Clock);
        var asOf = query.To < today ? query.To : today;
        var rows = fields.Where(f => f.IsActive && f.Irrigation != IrrigationMethod.Rainfed).Select(f =>
        {
            var mine = inPeriod.Where(r => r.FieldId == f.Id).OrderBy(r => r.PostingDate).ToList();
            var last = all.Where(r => r.FieldId == f.Id).Select(r => (DateOnly?)r.LastDate).Max();
            var gaps = mine.Zip(mine.Skip(1), (a, b) => b.PostingDate.DayNumber - a.LastDate.DayNumber).ToList();
            var crop = f.CropOn(asOf);
            return new IrrigationFieldDto(f.Id, f.Number, f.SectionId, sections.GetValueOrDefault(f.SectionId, "?"), f.CanalId, f.Canal, f.NetHa, f.Irrigation.ToString(),
                crop is null ? null : SugarMapping.LabelOf(crop), mine.Count, mine.Sum(r => r.AreaHa), mine.Sum(r => r.Hours), last,
                last is { } l ? asOf.DayNumber - l.DayNumber : null, gaps.Count == 0 ? null : Math.Round((decimal)gaps.Average(), 1, MidpointRounding.AwayFromZero),
                gaps.Count == 0 ? null : gaps.Max());
        }).OrderBy(r => r.FieldNumber, StringComparer.Ordinal).ToList();
        return new IrrigationReportDto(query.From, query.To, weeks, bySection, rows);
    }

    /// <summary>
    /// The crops to dry off: each growing crop whose drying off (its harvest less the days of drying off in the settings) starts by the day looked ahead to. The
    /// harvest is the crop plan's first harvesting operation, or its start plus the usual age at harvest.
    /// </summary>
    public async Task<Result<DryListDto>> Handle(DryListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var ahead = query.DaysAhead ?? DefaultDaysAhead;
        if (ahead is < 0 or > 180)
        {
            return Error.Validation("Look ahead from 0 to 180 days.");
        }

        var asOf = query.AsOf ?? EstateMapping.Today(Clock);
        var settings = await sugar.GetSettingsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) ?? SugarSettings.For(query.CompanyId);
        var sections = (await sugar.SectionsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Id, s => s.Code);
        var fields = await sugar.FieldsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var records = (await estate.IrrigationsAsync(query.CompanyId, null, null, asOf, cancellationToken).ConfigureAwait(false))
            .Where(r => r.DocStatus == DocStatus.Submitted).ToLookup(r => r.FieldId);
        var rows = new List<DryListRowDto>();
        foreach (var f in fields.Where(f => f.IsActive && f.Irrigation != IrrigationMethod.Rainfed))
        {
            if (f.CurrentCrop is not { Status: CropStatus.Growing } crop)
            {
                continue; // a crop being cut is past drying off
            }

            var harvest = CropPlanning.PlannedHarvest(crop, settings.PlantCaneMonths, settings.RatoonMonths);
            var dryOff = harvest.AddDays(-settings.DryOffDays);
            if (dryOff > asOf.AddDays(ahead))
            {
                continue;
            }

            var watered = records[f.Id].Where(r => r.CropId == crop.Id || r.PostingDate >= crop.StartedOn).Select(r => (DateOnly?)r.LastDate).Max();
            var status = harvest <= asOf ? DryOffStatus.HarvestDue
                : dryOff > asOf ? DryOffStatus.Due
                : watered is { } w && w >= dryOff ? DryOffStatus.IrrigatedAfterDryOff
                : DryOffStatus.DryingOff;
            rows.Add(new DryListRowDto(f.Id, f.Number, sections.GetValueOrDefault(f.SectionId, "?"), crop.Id, SugarMapping.LabelOf(crop), crop.VarietyCode, crop.AreaHa,
                crop.AgeMonths(asOf), harvest, crop.Plan.Any(p => p.Stage == OperationStage.Harvesting), dryOff, watered,
                watered is { } d ? asOf.DayNumber - d.DayNumber : null, status.ToString()));
        }

        return new DryListDto(asOf, ahead, settings.DryOffDays, rows.OrderBy(r => r.DryOffFrom).ThenBy(r => r.FieldNumber, StringComparer.Ordinal).ToList());
    }

    private async Task<Result<IrrigationRecord>> BuildAsync(CreateIrrigationCommand c, CancellationToken cancellationToken)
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

        try
        {
            return IrrigationRecord.Create(field, (c.Lines ?? []).Select(l => new IrrigationLine(l.Date, l.Start, l.End, l.AreaHa)).ToList(), c.Irrigator, c.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    private async Task<IrrigationRecordDto> DtoAsync(IrrigationRecord record, CancellationToken cancellationToken)
    {
        var field = await sugar.GetFieldAsync(record.FieldId, cancellationToken).ConfigureAwait(false);
        var canals = (await estate.CanalsAsync(record.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Code);

        // The round it is: the submitted rounds of the same crop up to it; and the days since the round before it on the field.
        var earlier = (await estate.IrrigationsAsync(record.CompanyId, record.FieldId, null, record.PostingDate, cancellationToken).ConfigureAwait(false))
            .Where(o => o.Id != record.Id && o.DocStatus == DocStatus.Submitted && (o.PostingDate < record.PostingDate || (o.PostingDate == record.PostingDate
                && string.CompareOrdinal(o.Name, record.Name) < 0)))
            .ToList();
        var round = record.DocStatus == DocStatus.Cancelled ? (int?)null : earlier.Count(o => o.CropId == record.CropId) + 1;
        var previous = earlier.Select(o => (DateOnly?)o.LastDate).Max();
        var from = record.AmendedFromId is { } a ? await UnitOfWork.DocumentAsync<IrrigationRecord>(a, cancellationToken).ConfigureAwait(false) : null;
        var by = record.DocStatus == DocStatus.Cancelled ? await UnitOfWork.AmendmentOfAsync<IrrigationRecord>(record.Id, cancellationToken).ConfigureAwait(false) : null;
        return ToDto(record, field, canals, round, previous is { } p ? record.PostingDate.DayNumber - p.DayNumber : null, from, by);
    }

    private static IrrigationRecordDto ToDto(IrrigationRecord r, CaneField? field, IReadOnlyDictionary<Guid, string> canals, int? round, int? sincePrevious,
        DocumentLink? from, DocumentLink? by)
    {
        var crop = r.CropId is { } id ? field?.Crops.FirstOrDefault(c => c.Id == id) : null;
        return new IrrigationRecordDto(r.Id, r.CompanyId, r.Name, r.DocStatus.ToString(), r.PostingDate, r.LastDate, r.FieldId, r.FieldNumber, r.CropId,
            crop is null ? null : SugarMapping.LabelOf(crop), r.CanalId, r.CanalId is { } c ? canals.GetValueOrDefault(c) : null, r.Method.ToString(), r.Irrigator,
            r.Remark, r.Lines.Select(l => new IrrigationLineDto(l.Date, l.Start, l.End, l.AreaHa, l.Hours)).ToList(), r.AreaHa, r.Hours, field?.NetHa ?? 0m, round,
            sincePrevious, from?.Id, from?.Number, by?.Id, by?.Number);
    }
}
