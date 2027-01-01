using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

/// <param name="ItemId">The item received into stock; none to only report the product.</param>
/// <param name="WarehouseId">Where it is received when Stock is installed.</param>
public sealed record SaveMillProductCommand(Guid? Id, Guid CompanyId, string Code, string Name, ProductKind Kind, decimal UnitKg, decimal StandardCost, Guid? ItemId,
    Guid? WarehouseId, bool IsActive = true) : ICommand<MillProductDto>;

public sealed record SaveSeasonCommand(Guid? Id, Guid CompanyId, Guid CampaignId, DateOnly? StartedOn, DateOnly? EndedOn, decimal PlanCaneTonnes, decimal PlanSugarTonnes,
    int PlanDays, string? Remark) : ICommand<CrushingSeasonDto>;

public sealed record StoppageInput(StoppageCause Cause, decimal Hours, string? Remark);

public sealed record OutputInput(Guid ProductId, decimal Qty);

/// <param name="OpeningYard">Cane in the yard before the season's first report; after that, what the last report left.</param>
/// <param name="AmendedFromId">A cancelled report of the same day this one corrects.</param>
public sealed record CreateMillReportCommand(Guid CompanyId, DateOnly Date, decimal CaneCrushed, decimal HoursCrushed, IReadOnlyList<StoppageInput>? Stoppages,
    decimal? PolPercentCane, decimal? Purity, decimal? FibrePercent, IReadOnlyList<OutputInput>? Outputs, string? Remark, decimal? OpeningYard = null,
    Guid? AmendedFromId = null) : ICommand<DailyMillReportDto>;

public sealed record UpdateMillReportCommand(Guid Id, CreateMillReportCommand Body) : ICommand<DailyMillReportDto>;

public sealed record DeleteMillReportCommand(Guid Id) : ICommand<DailyMillReportDto>;

public sealed record SubmitMillReportCommand(Guid Id) : ICommand<DailyMillReportDto>;

public sealed record CancelMillReportCommand(Guid Id) : ICommand<DailyMillReportDto>;

public sealed record GetMillReportQuery(Guid Id) : IQuery<DailyMillReportDto>;

public sealed record ListMillReportsQuery(Guid CompanyId, Guid? SeasonId, DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<DailyMillReportDto>>;

/// <summary>What a report for the day starts from.</summary>
public sealed record MillDayQuery(Guid CompanyId, DateOnly Date) : IQuery<MillDayDto>;

public sealed record SeasonReportQuery(Guid SeasonId) : IQuery<SeasonReportDto>;

/// <summary>
/// The mill (docs/modules/sugar.md, step 3): its products and seasons, the daily mill report (drafts edited or deleted, submitted in day order with what was made
/// received into Stock, cancelled from the last day back, amended with the next number), and the season to date.
/// </summary>
public sealed class SugarMillHandler(
    ISugarRepository sugar,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISugarNumbers numbers,
    ISugarUnitOfWork unitOfWork,
    IItemDirectory items,
    ISugarStockAccess stock,
    TimeProvider clock)
    : SugarDocumentHandlerBase(access, currentUser, numbers, unitOfWork, clock),
      ICommandHandler<SaveMillProductCommand, MillProductDto>,
      ICommandHandler<SaveSeasonCommand, CrushingSeasonDto>,
      ICommandHandler<CreateMillReportCommand, DailyMillReportDto>,
      ICommandHandler<UpdateMillReportCommand, DailyMillReportDto>,
      ICommandHandler<DeleteMillReportCommand, DailyMillReportDto>,
      ICommandHandler<SubmitMillReportCommand, DailyMillReportDto>,
      ICommandHandler<CancelMillReportCommand, DailyMillReportDto>,
      IQueryHandler<GetMillReportQuery, DailyMillReportDto>,
      IQueryHandler<ListMillReportsQuery, IReadOnlyList<DailyMillReportDto>>,
      IQueryHandler<MillDayQuery, MillDayDto>,
      IQueryHandler<SeasonReportQuery, SeasonReportDto>
{
    public const string ReportPattern = "DMR-.FY.-.#####";

    // ---------------------------------------------------------------- setup

    public async Task<Result<MillProductDto>> Handle(SaveMillProductCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await Access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        MillProduct? product = null;
        if (command.Id is { } id)
        {
            product = await sugar.GetProductAsync(id, cancellationToken).ConfigureAwait(false);
            if (product is null || product.CompanyId != command.CompanyId)
            {
                return Error.NotFound("Mill product", id);
            }
        }

        string? itemCode = null;
        if (command.ItemId is { } itemId)
        {
            var item = await items.GetAsync(itemId, cancellationToken).ConfigureAwait(false);
            if (item is null || item.CompanyId != command.CompanyId || !item.IsActive)
            {
                return Error.Validation("Choose an item of this company that is in use.");
            }

            if (stock.Available && command.WarehouseId is not null && !item.IsStockItem)
            {
                return Error.Validation($"{item.Code} is not a stock item: it cannot be received into a warehouse.");
            }

            itemCode = item.Code;
        }

        var details = new MillProductDetails(command.Code, command.Name, command.Kind, command.UnitKg, command.StandardCost, stock.Available ? command.WarehouseId : null);
        try
        {
            if (product is null)
            {
                product = MillProduct.Create(command.CompanyId, details, command.ItemId, itemCode);
            }
            else
            {
                product.Update(details, command.ItemId, itemCode, command.IsActive);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await sugar.ProductsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Any(p => p.Id != product.Id && p.Code == product.Code))
        {
            return Error.Conflict($"There is already a product {product.Code}.");
        }

        await SaveAsync(product, command.Id is null, sugar.Add, cancellationToken).ConfigureAwait(false);
        return MillMapping.ToDto(product);
    }

    public async Task<Result<CrushingSeasonDto>> Handle(SaveSeasonCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await Access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var campaign = await sugar.GetCampaignAsync(command.CampaignId, cancellationToken).ConfigureAwait(false);
        if (campaign is null || campaign.CompanyId != command.CompanyId)
        {
            return Error.Validation("Choose a campaign of this company.");
        }

        CrushingSeason? season = null;
        if (command.Id is { } id)
        {
            season = await sugar.GetSeasonAsync(id, cancellationToken).ConfigureAwait(false);
            if (season is null || season.CompanyId != command.CompanyId)
            {
                return Error.NotFound("Crushing season", id);
            }
        }

        if (await sugar.SeasonOfCampaignAsync(campaign.Id, cancellationToken).ConfigureAwait(false) is { } other && other.Id != season?.Id)
        {
            return Error.Conflict($"Campaign {campaign.Name} already has its crushing season.");
        }

        var plan = new SeasonPlan(command.PlanCaneTonnes, command.PlanSugarTonnes, command.PlanDays);
        try
        {
            if (season is null)
            {
                season = CrushingSeason.Create(campaign, command.StartedOn, command.EndedOn, plan, command.Remark);
            }
            else
            {
                season.Update(campaign, command.StartedOn, command.EndedOn, plan, command.Remark);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var reports = command.Id is null ? [] : Kept(await sugar.MillReportsAsync(command.CompanyId, season.Id, null, null, cancellationToken).ConfigureAwait(false));
        if (reports.Count > 0)
        {
            var first = reports.Min(r => r.PostingDate);
            var last = reports.Max(r => r.PostingDate);
            if (season.StartedOn is not { } started || started > first)
            {
                return Error.Validation($"There is a mill report for {first:yyyy-MM-dd}: crushing started by then.");
            }

            if (season.EndedOn is { } ended && ended < last)
            {
                return Error.Validation($"There is a mill report for {last:yyyy-MM-dd}: crushing ended after it.");
            }
        }

        await SaveAsync(season, command.Id is null, sugar.Add, cancellationToken).ConfigureAwait(false);
        var submitted = reports.Where(r => r.DocStatus == DocStatus.Submitted).ToList();
        return MillMapping.ToDto(season, campaign.Name, submitted);
    }

    // ---------------------------------------------------------------- mill reports

    public async Task<Result<DailyMillReportDto>> Handle(CreateMillReportCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, null, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var report = built.Value.Report;
        if (await AmendAsync(report, command.AmendedFromId, sugar.GetMillReportAsync, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await SaveNewAsync(report, ReportPattern, () => sugar.Add(report), cancellationToken).ConfigureAwait(false);
        return await DtoAsync(report, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<DailyMillReportDto>> Handle(UpdateMillReportCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetMillReportAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Mill report", command.Id);
        }

        if (EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, draft.Id, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        return await ReplaceAsync(draft, built.Value.Report, cancellationToken).ConfigureAwait(false) is { } failed
            ? failed
            : await DtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<DailyMillReportDto>> Handle(DeleteMillReportCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetMillReportAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Mill report", command.Id);
        }

        var shown = await DtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DeleteAsync(draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>Works the cane received and the yard out again, receives what was made into Stock, and submits. The days are submitted in order.</summary>
    public async Task<Result<DailyMillReportDto>> Handle(SubmitMillReportCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var report = await AccessibleAsync(command.Id, sugar.GetMillReportAsync, cancellationToken).ConfigureAwait(false);
        if (report is null)
        {
            return Error.NotFound("Mill report", command.Id);
        }

        if (report.DocStatus != DocStatus.Draft)
        {
            return Error.Validation($"{report.Name} is {report.DocStatus.ToString().ToLowerInvariant()}: only a draft is submitted.");
        }

        var season = Kept(await sugar.MillReportsAsync(report.CompanyId, report.SeasonId, null, null, cancellationToken).ConfigureAwait(false))
            .Where(r => r.Id != report.Id && r.DocStatus == DocStatus.Submitted).ToList();
        if (season.FirstOrDefault(r => r.PostingDate >= report.PostingDate) is { } later)
        {
            return Error.Validation($"{later.Name} for {later.PostingDate:yyyy-MM-dd} is already submitted: mill reports are submitted day by day, in order.");
        }

        var previous = season.OrderByDescending(r => r.PostingDate).FirstOrDefault();
        try
        {
            report.Restate(await sugar.CaneReceivedAsync(report.CompanyId, report.PostingDate, cancellationToken).ConfigureAwait(false),
                previous?.ClosingYard ?? report.OpeningYard);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        SugarStockMovement? received = null;
        if (report.ReceivesStock && stock.Available)
        {
            var settings = await sugar.GetSettingsAsync(report.CompanyId, cancellationToken).ConfigureAwait(false);
            var lines = report.Outputs.Where(o => o.ItemId is not null && o.WarehouseId is not null)
                .Select(o => new SugarReceiptLine(o.ItemId!.Value, o.Qty, o.WarehouseId!.Value, o.Rate)).ToList();
            var (movement, problem) = await stock.ReceiveAsync(report.CompanyId, report.Name!, report.PostingDate, settings?.MaterialsAccountCode ?? SugarAccounts.GrowingCane,
                lines, cancellationToken).ConfigureAwait(false);
            if (movement is null)
            {
                return Error.Validation($"Stock did not receive what the mill made: {problem}");
            }

            received = movement;
            report.RecordReceipt(movement.EntryId, movement.Number);
        }

        try
        {
            report.Submit();
            Touch(report);
            await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            if (received is not null)
            {
                await stock.CancelAsync(received.EntryId, cancellationToken).ConfigureAwait(false); // nothing stays received for a report that was not submitted
            }

            return Error.Validation(ex.Message);
        }

        return await DtoAsync(report, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Cancels the last day's report and takes what it received out of Stock again.</summary>
    public async Task<Result<DailyMillReportDto>> Handle(CancelMillReportCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var report = await AccessibleAsync(command.Id, sugar.GetMillReportAsync, cancellationToken).ConfigureAwait(false);
        if (report is null)
        {
            return Error.NotFound("Mill report", command.Id);
        }

        var later = Kept(await sugar.MillReportsAsync(report.CompanyId, report.SeasonId, null, null, cancellationToken).ConfigureAwait(false))
            .Where(r => r.DocStatus == DocStatus.Submitted && r.PostingDate > report.PostingDate).OrderByDescending(r => r.PostingDate).FirstOrDefault();
        if (later is not null)
        {
            return Error.Validation($"{later.Name} for {later.PostingDate:yyyy-MM-dd} starts from this day's yard: cancel the later reports first, from the last day back.");
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            report.Cancel();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (report.StockEntryId is { } entryId && await stock.CancelAsync(entryId, cancellationToken).ConfigureAwait(false) is { } problem)
        {
            return Error.Validation($"Stock did not take back what {report.StockEntryNumber} received: {problem}");
        }

        Touch(report);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(report, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<DailyMillReportDto>> Handle(GetMillReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var report = await AccessibleAsync(query.Id, sugar.GetMillReportAsync, cancellationToken).ConfigureAwait(false);
        return report is null
            ? Error.NotFound("Mill report", query.Id)
            : await DtoAsync(report, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<DailyMillReportDto>>> Handle(ListMillReportsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var campaigns = (await sugar.CampaignsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Name);
        return (await sugar.MillReportsAsync(query.CompanyId, query.SeasonId, query.From, query.To, cancellationToken).ConfigureAwait(false))
            .OrderByDescending(r => r.PostingDate).ThenByDescending(r => r.Name, StringComparer.Ordinal)
            .Select(r => MillMapping.ToDto(r, campaigns.GetValueOrDefault(r.CampaignId, "?"))).ToList();
    }

    public async Task<Result<MillDayDto>> Handle(MillDayQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var received = await sugar.CaneReceivedAsync(query.CompanyId, query.Date, cancellationToken).ConfigureAwait(false);
        var found = await SeasonOnAsync(query.CompanyId, query.Date, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return new MillDayDto(query.Date, null, found.Error!.Message, received, 0m, null, null, null);
        }

        var (season, _) = found.Value;
        var reports = Kept(await sugar.MillReportsAsync(query.CompanyId, season.Id, null, null, cancellationToken).ConfigureAwait(false));
        var sameDay = reports.FirstOrDefault(r => r.PostingDate == query.Date);
        var previous = reports.Where(r => r.DocStatus == DocStatus.Submitted && r.PostingDate < query.Date).OrderByDescending(r => r.PostingDate).FirstOrDefault();
        return new MillDayDto(query.Date, season.Id, null, received, previous?.ClosingYard ?? 0m, previous?.Name, sameDay?.Id, sameDay?.Name);
    }

    public async Task<Result<SeasonReportDto>> Handle(SeasonReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var season = await sugar.GetSeasonAsync(query.SeasonId, cancellationToken).ConfigureAwait(false);
        if (season is null || !await Access.CanAccessAsync(season.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Crushing season", query.SeasonId);
        }

        var reports = (await sugar.MillReportsAsync(season.CompanyId, season.Id, null, null, cancellationToken).ConfigureAwait(false))
            .Where(r => r.DocStatus == DocStatus.Submitted).OrderBy(r => r.PostingDate).ToList();
        return MillMapping.Report(season, await CampaignNameAsync(season.CampaignId, cancellationToken).ConfigureAwait(false), reports);
    }

    // ---------------------------------------------------------------- helpers

    private static List<DailyMillReport> Kept(IReadOnlyList<DailyMillReport> reports) => reports.Where(r => r.DocStatus != DocStatus.Cancelled).ToList();

    private async Task<DailyMillReportDto> DtoAsync(DailyMillReport report, CancellationToken cancellationToken)
    {
        var from = report.AmendedFromId is { } a ? await UnitOfWork.DocumentAsync<DailyMillReport>(a, cancellationToken).ConfigureAwait(false) : null;
        var by = report.DocStatus == DocStatus.Cancelled ? await UnitOfWork.AmendmentOfAsync<DailyMillReport>(report.Id, cancellationToken).ConfigureAwait(false) : null;
        return MillMapping.ToDto(report, await CampaignNameAsync(report.CampaignId, cancellationToken).ConfigureAwait(false), from, by);
    }

    private async Task<string> CampaignNameAsync(Guid campaignId, CancellationToken cancellationToken) =>
        (await sugar.GetCampaignAsync(campaignId, cancellationToken).ConfigureAwait(false))?.Name ?? "?";

    /// <summary>The campaign covering a day and its crushing season.</summary>
    private async Task<Result<(CrushingSeason Season, Campaign Campaign)>> SeasonOnAsync(Guid companyId, DateOnly date, CancellationToken cancellationToken)
    {
        var campaign = (await sugar.CampaignsAsync(companyId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(c => c.Covers(date));
        if (campaign is null)
        {
            return Error.Validation($"No campaign covers {date:yyyy-MM-dd}.");
        }

        var season = await sugar.SeasonOfCampaignAsync(campaign.Id, cancellationToken).ConfigureAwait(false);
        if (season is null)
        {
            return Error.Validation($"Campaign {campaign.Name} has no crushing season yet: set it up in Estate setup.");
        }

        try
        {
            season.EnsureCrushingOn(date, campaign);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return (season, campaign);
    }

    private async Task<Result<(DailyMillReport Report, string CampaignName)>> BuildAsync(CreateMillReportCommand c, Guid? replacing, CancellationToken cancellationToken)
    {
        if (!await Access.CanAccessAsync(c.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", c.CompanyId);
        }

        var found = await SeasonOnAsync(c.CompanyId, c.Date, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var (season, campaign) = found.Value;
        var reports = Kept(await sugar.MillReportsAsync(c.CompanyId, season.Id, null, null, cancellationToken).ConfigureAwait(false));
        if (reports.FirstOrDefault(r => r.PostingDate == c.Date && r.Id != replacing) is { } sameDay)
        {
            return Error.Conflict($"{sameDay.Name} is already the mill report for {c.Date:yyyy-MM-dd}.");
        }

        var previous = reports.Where(r => r.DocStatus == DocStatus.Submitted && r.PostingDate < c.Date).OrderByDescending(r => r.PostingDate).FirstOrDefault();
        var products = (await sugar.ProductsAsync(c.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var outputs = new List<MillOutput>();
        foreach (var o in c.Outputs ?? [])
        {
            if (!products.TryGetValue(o.ProductId, out var p) || !p.IsActive)
            {
                return Error.Validation("Choose products of the mill that are in use.");
            }

            outputs.Add(new MillOutput(p.Id, p.Code, p.Name, p.Kind, p.UnitKg, o.Qty, p.ItemId, stock.Available ? p.WarehouseId : null, p.StandardCost));
        }

        try
        {
            var report = DailyMillReport.Create(c.CompanyId, new MillReportDetails(season, campaign, c.Date,
                await sugar.CaneReceivedAsync(c.CompanyId, c.Date, cancellationToken).ConfigureAwait(false),
                previous?.ClosingYard ?? c.OpeningYard ?? 0m, c.CaneCrushed, c.HoursCrushed,
                (c.Stoppages ?? []).Select(s => new Stoppage(s.Cause, s.Hours, s.Remark)).ToList(), c.PolPercentCane, c.Purity, c.FibrePercent, outputs, c.Remark));
            return (report, campaign.Name);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    private async Task SaveAsync<T>(T record, bool isNew, Action<T> add, CancellationToken cancellationToken)
        where T : Entity
    {
        if (isNew)
        {
            record.CreatedAt = Clock.GetUtcNow();
            record.CreatedBy = CurrentUser.Username;
            add(record);
        }
        else
        {
            Touch(record);
        }

        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal static class MillMapping
{
    public static MillProductDto ToDto(MillProduct p) =>
        new(p.Id, p.CompanyId, p.Code, p.Name, p.Kind.ToString(), p.UnitKg, p.StandardCost, p.ItemId, p.ItemCode, p.WarehouseId, p.IsActive);

    /// <param name="submitted">The season's submitted reports.</param>
    public static CrushingSeasonDto ToDto(CrushingSeason s, string campaignName, IReadOnlyList<DailyMillReport> submitted) =>
        new(s.Id, s.CompanyId, s.CampaignId, campaignName, s.StartedOn, s.EndedOn, s.PlanCaneTonnes, s.PlanSugarTonnes, s.PlanDays, s.PlanRecovery, s.PlanTcd, s.Remark,
            submitted.Count, submitted.Sum(r => r.CaneCrushed), submitted.Sum(r => r.SugarTonnes));

    public static DailyMillReportDto ToDto(DailyMillReport r, string campaignName, DocumentLink? amendedFrom = null, DocumentLink? amendedBy = null) =>
        new(r.Id, r.CompanyId, r.Name, r.DocStatus.ToString(), r.PostingDate, r.SeasonId, r.CampaignId, campaignName, r.CaneReceived, r.OpeningYard, r.CaneCrushed,
            r.ClosingYard, r.HoursCrushed, r.StoppageHours, r.Stoppages.Select(s => new StoppageDto(s.Cause.ToString(), s.Hours, s.Remark)).ToList(), r.PolPercentCane,
            r.Purity, r.FibrePercent,
            r.Outputs.Select(o => new MillOutputDto(o.ProductId, o.ProductCode, o.ProductName, o.Kind.ToString(), o.UnitKg, o.Qty, o.Tonnes, o.ItemId, o.WarehouseId, o.Rate,
                o.Value)).ToList(),
            r.SugarTonnes, r.MolassesTonnes, r.BagasseTonnes, r.Tcd, r.TimeEfficiency, r.Recovery, r.TcTs, r.MolassesPercent, r.BagassePercent,
            r.Outputs.Sum(o => o.Value), r.Remark, r.StockEntryId, r.StockEntryNumber, amendedFrom?.Id, amendedFrom?.Number, amendedBy?.Id, amendedBy?.Number);

    /// <param name="reports">The season's submitted reports, by day.</param>
    public static SeasonReportDto Report(CrushingSeason season, string campaignName, IReadOnlyList<DailyMillReport> reports)
    {
        decimal? Pct(decimal part, decimal whole, int digits = 2) => whole > 0m ? Math.Round(part / whole * 100m, digits, MidpointRounding.AwayFromZero) : null;
        decimal? PlanTo(DateOnly date, decimal total) =>
            season.StartedOn is { } started && season.PlanDays > 0
                ? Math.Round(total / season.PlanDays * Math.Min(season.PlanDays, date.DayNumber - started.DayNumber + 1), 3, MidpointRounding.AwayFromZero)
                : null;

        var days = new List<SeasonDayDto>();
        decimal cane = 0m, sugar = 0m;
        foreach (var r in reports)
        {
            cane += r.CaneCrushed;
            sugar += r.SugarTonnes;
            days.Add(new SeasonDayDto(r.PostingDate, r.Id, r.Name!, r.CaneReceived, r.CaneCrushed, r.ClosingYard, r.HoursCrushed, r.StoppageHours, r.Tcd, r.TimeEfficiency,
                r.SugarTonnes, r.Recovery, cane, sugar, Pct(sugar, cane), PlanTo(r.PostingDate, season.PlanCaneTonnes)));
        }

        var hours = reports.Sum(r => r.HoursCrushed);
        var stopped = reports.Sum(r => r.StoppageHours);
        var stoppages = reports.SelectMany(r => r.Stoppages.Select(s => (r.Id, s))).GroupBy(x => x.s.Cause)
            .Select(g => new StoppageTotalDto(g.Key.ToString(), g.Sum(x => x.s.Hours), Pct(g.Sum(x => x.s.Hours), stopped, 1) ?? 0m, g.Select(x => x.Id).Distinct().Count()))
            .OrderByDescending(s => s.Hours).ToList();
        var products = reports.SelectMany(r => r.Outputs).GroupBy(o => o.ProductId)
            .Select(g => new ProductTotalDto(g.Key, g.First().ProductCode, g.First().ProductName, g.First().Kind.ToString(), g.Sum(o => o.Qty), g.Sum(o => o.Tonnes)))
            .OrderBy(p => p.Kind == nameof(ProductKind.Sugar) ? 0 : 1).ThenBy(p => p.Code, StringComparer.Ordinal).ToList();
        var last = reports.Count > 0 ? reports[^1].PostingDate : (DateOnly?)null;
        var planCane = last is { } l ? PlanTo(l, season.PlanCaneTonnes) : null;
        var planSugar = last is { } d ? PlanTo(d, season.PlanSugarTonnes) : null;
        return new SeasonReportDto(ToDto(season, campaignName, reports), days, reports.Sum(r => r.CaneReceived), cane, hours, stopped,
            hours > 0m ? Math.Round(cane / hours * 24m, 1, MidpointRounding.AwayFromZero) : null,
            reports.Count > 0 ? Math.Round(hours / (reports.Count * 24m) * 100m, 1, MidpointRounding.AwayFromZero) : null,
            sugar, reports.Sum(r => r.MolassesTonnes), reports.Sum(r => r.BagasseTonnes), Pct(sugar, cane),
            sugar > 0m ? Math.Round(cane / sugar, 2, MidpointRounding.AwayFromZero) : null,
            planCane is { } pc ? Pct(cane, pc, 1) : null, planSugar is { } ps ? Pct(sugar, ps, 1) : null, stoppages, products);
    }
}
