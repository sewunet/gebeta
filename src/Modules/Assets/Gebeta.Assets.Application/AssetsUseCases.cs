using Gebeta.Application;
using Gebeta.Assets.Contracts;
using Gebeta.Assets.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Assets.Application;

public interface IAssetsUnitOfWork : IUnitOfWork;

public interface IAssetsNumbers : IDocumentNumbers;

public sealed record CategoryInput(string Code, string Name, DepreciationMethod Method, int UsefulLifeMonths, decimal? DecliningRatePercent, TaxDepreciationClass TaxClass,
    string? AssetAccountCode, string? AccumulatedDepreciationAccountCode, string? DepreciationExpenseAccountCode);

public sealed record CreateCategoryCommand(Guid CompanyId, CategoryInput Category) : ICommand<AssetCategoryDto>;

public sealed record UpdateCategoryCommand(Guid Id, CategoryInput Category) : ICommand<AssetCategoryDto>;

public sealed record ListCategoriesQuery(Guid CompanyId) : IQuery<IReadOnlyList<AssetCategoryDto>>;

/// <param name="Method">Leave out to take the category's method, life and rate.</param>
/// <param name="DepreciationStart">Defaults to the date available for use.</param>
/// <param name="OpeningAccumulatedDepreciation">At cut-over: depreciation charged in the old system (already in the opening balances).</param>
public sealed record CreateAssetCommand(Guid CompanyId, string Description, Guid CategoryId, DateOnly AvailableForUse, decimal Cost, decimal ResidualValue,
    DepreciationMethod? Method, int? UsefulLifeMonths, decimal? DecliningRatePercent, DateOnly? DepreciationStart, decimal OpeningAccumulatedDepreciation,
    string? TagNumber, string? Location, string? Custodian, Guid? ParentAssetId, string? PurchaseReference) : ICommand<AssetDto>;

public sealed record SubmitAssetCommand(Guid Id) : ICommand<AssetDto>;

public sealed record CancelAssetCommand(Guid Id) : ICommand<AssetDto>;

public sealed record GetAssetQuery(Guid Id) : IQuery<AssetDto>;

public sealed record ListAssetsQuery(Guid CompanyId) : IQuery<IReadOnlyList<AssetDto>>;

public sealed record AssetRegisterQuery(Guid CompanyId) : IQuery<AssetRegisterDto>;

/// <param name="ProceedsAccountCode">Where the sale proceeds went: a bank or cash account, or receivable when invoiced.</param>
public sealed record DisposeAssetCommand(Guid Id, DateOnly Date, DisposalMethod Method, decimal Proceeds, string? ProceedsAccountCode, string? Reason) : ICommand<AssetDto>;

/// <summary>What a run would charge for the month containing <paramref name="Date"/>, without posting.</summary>
public sealed record PreviewDepreciationQuery(Guid CompanyId, DateOnly Date) : IQuery<DepreciationRunDto>;

public sealed record PostDepreciationCommand(Guid CompanyId, DateOnly Date) : ICommand<DepreciationRunDto>;

public sealed record CancelDepreciationCommand(Guid RunId, string Reason) : ICommand<DepreciationRunDto>;

public sealed record ListDepreciationRunsQuery(Guid CompanyId) : IQuery<IReadOnlyList<DepreciationRunDto>>;

/// <summary>
/// Fixed assets (docs/modules/assets.md): categories, the register, monthly depreciation runs posted to the general ledger through Accounting
/// (<see cref="AssetJournalRequested"/>), and disposal with its gain or loss.
/// </summary>
public sealed class AssetsHandler(
    IAssetRepository assets,
    ICompanyDirectory companies,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IAssetsNumbers numbers,
    IAssetsUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateCategoryCommand, AssetCategoryDto>,
      ICommandHandler<UpdateCategoryCommand, AssetCategoryDto>,
      IQueryHandler<ListCategoriesQuery, IReadOnlyList<AssetCategoryDto>>,
      ICommandHandler<CreateAssetCommand, AssetDto>,
      ICommandHandler<SubmitAssetCommand, AssetDto>,
      ICommandHandler<CancelAssetCommand, AssetDto>,
      IQueryHandler<GetAssetQuery, AssetDto>,
      IQueryHandler<ListAssetsQuery, IReadOnlyList<AssetDto>>,
      IQueryHandler<AssetRegisterQuery, AssetRegisterDto>,
      ICommandHandler<DisposeAssetCommand, AssetDto>,
      IQueryHandler<PreviewDepreciationQuery, DepreciationRunDto>,
      ICommandHandler<PostDepreciationCommand, DepreciationRunDto>,
      ICommandHandler<CancelDepreciationCommand, DepreciationRunDto>,
      IQueryHandler<ListDepreciationRunsQuery, IReadOnlyList<DepreciationRunDto>>
{
    public const string AssetPattern = "AST-.FY.-.#####";
    public const string RunPattern = "DEP-.FY.-.#####";
    public const string GainAccount = "4250";
    public const string LossAccount = "6950";

    public async Task<Result<AssetCategoryDto>> Handle(CreateCategoryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var c = command.Category;
        AssetCategory category;
        try
        {
            category = AssetCategory.Create(command.CompanyId, c.Code, c.Name, c.Method, c.UsefulLifeMonths, c.DecliningRatePercent, c.TaxClass, c.AssetAccountCode,
                c.AccumulatedDepreciationAccountCode, c.DepreciationExpenseAccountCode);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await assets.ListCategoriesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Any(x => x.Code == category.Code))
        {
            return Error.Conflict($"Category {category.Code} already exists.");
        }

        category.CreatedAt = clock.GetUtcNow();
        category.CreatedBy = currentUser.Username;
        assets.Add(category);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(category);
    }

    public async Task<Result<AssetCategoryDto>> Handle(UpdateCategoryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var category = await assets.GetCategoryAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (category is null || !await access.CanAccessAsync(category.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Asset category", command.Id);
        }

        var c = command.Category;
        try
        {
            category.Update(c.Code, c.Name, c.Method, c.UsefulLifeMonths, c.DecliningRatePercent, c.TaxClass, c.AssetAccountCode, c.AccumulatedDepreciationAccountCode,
                c.DepreciationExpenseAccountCode);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await assets.ListCategoriesAsync(category.CompanyId, cancellationToken).ConfigureAwait(false)).Any(x => x.Code == category.Code && x.Id != category.Id))
        {
            return Error.Conflict($"Category {category.Code} already exists.");
        }

        category.ModifiedAt = clock.GetUtcNow();
        category.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(category);
    }

    public async Task<Result<IReadOnlyList<AssetCategoryDto>>> Handle(ListCategoriesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await assets.ListCategoriesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    public async Task<Result<AssetDto>> Handle(CreateAssetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var category = await assets.GetCategoryAsync(command.CategoryId, cancellationToken).ConfigureAwait(false);
        if (category is null || category.CompanyId != command.CompanyId)
        {
            return Error.Validation("Choose a category of this company.");
        }

        if (command.ParentAssetId is { } parentId)
        {
            var parent = await assets.GetAsync(parentId, cancellationToken).ConfigureAwait(false);
            if (parent is null || parent.CompanyId != command.CompanyId || parent.DocStatus == DocStatus.Cancelled || parent.IsDisposed)
            {
                return Error.Validation("The parent asset must be an asset of this company still held.");
            }
        }

        Asset asset;
        try
        {
            asset = Asset.Create(command.CompanyId, command.Description, category, command.AvailableForUse, command.Cost, command.ResidualValue, command.Method,
                command.UsefulLifeMonths, command.DecliningRatePercent, command.DepreciationStart, command.OpeningAccumulatedDepreciation, command.TagNumber,
                command.Location, command.Custodian, command.ParentAssetId, command.PurchaseReference);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        asset.AssignName(await numbers.NextAsync(command.CompanyId, asset.DocumentType, AssetPattern, command.AvailableForUse, cancellationToken).ConfigureAwait(false));
        asset.CreatedAt = clock.GetUtcNow();
        asset.CreatedBy = currentUser.Username;
        assets.Add(asset);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await DetailAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AssetDto>> Handle(SubmitAssetCommand command, CancellationToken cancellationToken) =>
        await ActAsync(command?.Id ?? Guid.Empty, a => a.Submit(), cancellationToken).ConfigureAwait(false);

    public async Task<Result<AssetDto>> Handle(CancelAssetCommand command, CancellationToken cancellationToken) =>
        await ActAsync(command?.Id ?? Guid.Empty, a => a.Cancel(), cancellationToken).ConfigureAwait(false);

    public async Task<Result<AssetDto>> Handle(GetAssetQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var asset = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return asset is null ? Error.NotFound("Asset", query.Id) : await DetailAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<AssetDto>>> Handle(ListAssetsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await assets.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var categories = (await assets.ListCategoriesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var numbersById = list.ToDictionary(a => a.Id, a => a.Name);
        return list.Select(a => ToDto(a, categories, numbersById, null)).ToList();
    }

    /// <summary>Assets in use and fully depreciated, by category: what the asset and accumulated depreciation accounts should hold.</summary>
    public async Task<Result<AssetRegisterDto>> Handle(AssetRegisterQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var categories = (await assets.ListCategoriesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var held = (await assets.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Where(a => a.DocStatus == DocStatus.Submitted && !a.IsDisposed).ToList();
        var rows = held.GroupBy(a => a.CategoryId).Select(g =>
        {
            var c = categories.GetValueOrDefault(g.Key);
            return new AssetRegisterRow(g.Key, c?.Name ?? "?", c?.TaxClass.ToString() ?? "", g.Count(), g.Sum(a => a.Cost), g.Sum(a => a.AccumulatedDepreciation),
                g.Sum(a => a.BookValue));
        }).OrderBy(r => r.CategoryName, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new AssetRegisterDto(Today(), rows, rows.Sum(r => r.Cost), rows.Sum(r => r.AccumulatedDepreciation), rows.Sum(r => r.BookValue));
    }

    /// <summary>Disposal: depreciation must be posted up to the month before; the journal removes cost and accumulated depreciation and books the gain or loss.</summary>
    public async Task<Result<AssetDto>> Handle(DisposeAssetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var asset = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (asset is null)
        {
            return Error.NotFound("Asset", command.Id);
        }

        var company = await companies.GetAsync(asset.CompanyId, cancellationToken).ConfigureAwait(false);
        var ethiopian = company?.UsesEthiopianFiscalYear ?? true;
        var category = (await assets.GetCategoryAsync(asset.CategoryId, cancellationToken).ConfigureAwait(false))!;
        var period = AssetPeriod.Containing(command.Date, ethiopian);
        var previousMonth = AssetPeriod.Containing(period.Start.AddDays(-1), ethiopian);
        var due = asset.ChargeFor(previousMonth, ethiopian) > 0m;

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            asset.Dispose(command.Date, command.Method, command.Proceeds, command.ProceedsAccountCode, command.Reason, period, due);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        asset.ModifiedAt = clock.GetUtcNow();
        asset.ModifiedBy = currentUser.Username;
        unitOfWork.Publish(new AssetJournalRequested(asset.DisposalId!.Value, asset.Name!, asset.CompanyId, command.Date,
            $"Disposal of {asset.Name} {asset.Description} ({command.Method.ToString().ToLowerInvariant()}){(asset.DisposalReason is { } r ? ": " + r : "")}",
            asset.DisposalLines(category, GainAccount, LossAccount).Select(l => new AssetJournalLine(l.AccountCode, l.Debit, l.Credit)).ToList(), asset.ModifiedAt.Value));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await DetailAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<DepreciationRunDto>> Handle(PreviewDepreciationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var company = await AccessibleCompanyAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        if (company is null)
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var period = AssetPeriod.Containing(query.Date, company.UsesEthiopianFiscalYear);
        var lines = await ChargesAsync(query.CompanyId, period, company.UsesEthiopianFiscalYear, cancellationToken).ConfigureAwait(false);
        return new DepreciationRunDto(null, null, query.CompanyId, period.Label, period.Start, period.End, "Preview", lines.Sum(l => l.Line.Amount),
            lines.Select(l => ToDto(l.Line)).ToList(), null, null, null);
    }

    /// <summary>
    /// Posts a month's depreciation: every asset in use with a charge due, one journal (expense against accumulated depreciation by account). Months
    /// are posted in order, under a lock on the latest run, so two runs cannot post the same month.
    /// </summary>
    public async Task<Result<DepreciationRunDto>> Handle(PostDepreciationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var company = await AccessibleCompanyAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        if (company is null)
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var ethiopian = company.UsesEthiopianFiscalYear;
        var period = AssetPeriod.Containing(command.Date, ethiopian);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var latest = await assets.LatestPostedRunAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        var charges = await ChargesAsync(command.CompanyId, period, ethiopian, cancellationToken).ConfigureAwait(false);
        DepreciationRun run;
        try
        {
            run = DepreciationRun.Create(command.CompanyId, period, charges.Select(c => c.Line).ToList(), latest?.End);
            foreach (var (asset, line) in charges)
            {
                asset.Depreciate(line.Amount, period.End);
                asset.ModifiedAt = clock.GetUtcNow();
                asset.ModifiedBy = currentUser.Username;
            }
        }
        catch (DomainException ex)
        {
            return ex.Code == "assets.run_exists" ? Error.Conflict(ex.Message) : Error.Validation(ex.Message);
        }

        run.AssignNumber(await numbers.NextAsync(command.CompanyId, "Depreciation Run", RunPattern, period.End, cancellationToken).ConfigureAwait(false));
        run.CreatedAt = clock.GetUtcNow();
        run.CreatedBy = currentUser.Username;
        assets.Add(run);
        unitOfWork.Publish(new AssetJournalRequested(run.Id, run.Number!, run.CompanyId, period.End, $"Depreciation {period.Label} ({run.Lines.Count} assets)",
            run.JournalLines().Select(l => new AssetJournalLine(l.AccountCode, l.Debit, l.Credit)).ToList(), run.CreatedAt));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(run);
    }

    /// <summary>Cancels the latest run: its charges come off the assets and its journal is reversed. Refused once one of its assets is disposed of.</summary>
    public async Task<Result<DepreciationRunDto>> Handle(CancelDepreciationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var run = await assets.GetRunAsync(command.RunId, cancellationToken).ConfigureAwait(false);
        if (run is null || !await access.CanAccessAsync(run.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Depreciation run", command.RunId);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var latest = await assets.LatestPostedRunAsync(run.CompanyId, cancellationToken).ConfigureAwait(false);
        if (run.Status == DepreciationRunStatus.Posted && latest?.Id != run.Id)
        {
            return Error.Validation($"Cancel the later depreciation first ({latest?.Label}).");
        }

        var company = await companies.GetAsync(run.CompanyId, cancellationToken).ConfigureAwait(false);
        var previousEnd = run.Start.AddDays(-1);
        try
        {
            run.Cancel(command.Reason);
            foreach (var asset in await assets.GetManyAsync(run.Lines.Select(l => l.AssetId).ToList(), cancellationToken).ConfigureAwait(false))
            {
                var started = AssetPeriod.Containing(asset.DepreciationStart, company?.UsesEthiopianFiscalYear ?? true);
                asset.UndoDepreciation(run.Lines.Where(l => l.AssetId == asset.Id).Sum(l => l.Amount), previousEnd >= started.End ? previousEnd : null);
                asset.ModifiedAt = clock.GetUtcNow();
                asset.ModifiedBy = currentUser.Username;
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        run.ModifiedAt = clock.GetUtcNow();
        run.ModifiedBy = currentUser.Username;
        unitOfWork.Publish(new AssetJournalCancelled(run.Id, run.ModifiedAt.Value));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(run);
    }

    public async Task<Result<IReadOnlyList<DepreciationRunDto>>> Handle(ListDepreciationRunsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await assets.ListRunsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    private async Task<List<(Asset Asset, DepreciationLine Line)>> ChargesAsync(Guid companyId, AssetPeriod period, bool ethiopian, CancellationToken cancellationToken)
    {
        var categories = (await assets.ListCategoriesAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var result = new List<(Asset, DepreciationLine)>();
        foreach (var asset in (await assets.InUseAsync(companyId, cancellationToken).ConfigureAwait(false)).OrderBy(a => a.Name, StringComparer.Ordinal))
        {
            var amount = asset.ChargeFor(period, ethiopian);
            if (amount > 0m && categories.TryGetValue(asset.CategoryId, out var category) && category.TaxClass != TaxDepreciationClass.NotDepreciable)
            {
                result.Add((asset, new DepreciationLine(asset.Id, asset.Name!, asset.Description, category.Id, amount, category.DepreciationExpenseAccountCode,
                    category.AccumulatedDepreciationAccountCode)));
            }
        }

        return result;
    }

    private async Task<Result<AssetDto>> ActAsync(Guid id, Action<Asset> action, CancellationToken cancellationToken)
    {
        var asset = await AccessibleAsync(id, cancellationToken).ConfigureAwait(false);
        if (asset is null)
        {
            return Error.NotFound("Asset", id);
        }

        try
        {
            action(asset);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        asset.ModifiedAt = clock.GetUtcNow();
        asset.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DetailAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The asset with its schedule: the months posted by runs, then the months still to come up to the end of its life.</summary>
    private async Task<AssetDto> DetailAsync(Asset asset, CancellationToken cancellationToken)
    {
        var company = await companies.GetAsync(asset.CompanyId, cancellationToken).ConfigureAwait(false);
        var ethiopian = company?.UsesEthiopianFiscalYear ?? true;
        var categories = (await assets.ListCategoriesAsync(asset.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var parentNumbers = new Dictionary<Guid, string?>();
        if (asset.ParentAssetId is { } parentId && await assets.GetAsync(parentId, cancellationToken).ConfigureAwait(false) is { } parent)
        {
            parentNumbers[parentId] = parent.Name;
        }

        var schedule = new List<DepreciationScheduleRow>();
        var accumulated = asset.OpeningAccumulatedDepreciation;
        foreach (var run in (await assets.ListRunsAsync(asset.CompanyId, cancellationToken).ConfigureAwait(false))
                     .Where(r => r.Status == DepreciationRunStatus.Posted).OrderBy(r => r.End))
        {
            if (run.Lines.FirstOrDefault(l => l.AssetId == asset.Id) is { } line)
            {
                accumulated += line.Amount;
                schedule.Add(new DepreciationScheduleRow(run.Label, run.End, line.Amount, accumulated, asset.Cost - accumulated, true));
            }
        }

        if (!asset.IsDisposed && asset.DocStatus != DocStatus.Cancelled
            && !(categories.GetValueOrDefault(asset.CategoryId)?.TaxClass == TaxDepreciationClass.NotDepreciable))
        {
            // The months to come, worked out on a copy of the asset as if each were posted in turn.
            var projection = Project(asset, ethiopian);
            schedule.AddRange(projection);
        }

        return ToDto(asset, categories, parentNumbers, schedule);
    }

    private static List<DepreciationScheduleRow> Project(Asset asset, bool ethiopian)
    {
        var rows = new List<DepreciationScheduleRow>();
        var accumulated = asset.AccumulatedDepreciation;
        var start = asset.DepreciatedUpTo is { } done ? done.AddDays(1) : asset.DepreciationStart;
        var period = AssetPeriod.Containing(start, ethiopian);
        var monthNumber = period.MonthNumberFrom(asset.DepreciationStart, ethiopian);
        for (var guard = 0; guard < 1200; guard++, monthNumber++, period = period.Next(ethiopian))
        {
            var bookValue = asset.Cost - accumulated;
            var left = bookValue - asset.ResidualValue;
            if (left <= 0m)
            {
                break;
            }

            decimal amount;
            if (asset.Method == DepreciationMethod.DecliningBalance)
            {
                amount = Math.Min(Rounding.ToCurrency(bookValue * asset.DecliningRatePercent!.Value / 100m / 12m), left);
                if (amount < 0.01m || rows.Count >= 120)
                {
                    break; // declining balance never quite ends; ten years are shown
                }
            }
            else
            {
                var monthsLeft = asset.UsefulLifeMonths - monthNumber + 1;
                amount = monthsLeft <= 1 ? left : Rounding.ToCurrency(left / monthsLeft);
            }

            accumulated += amount;
            rows.Add(new DepreciationScheduleRow(period.Label, period.End, amount, accumulated, asset.Cost - accumulated, false));
        }

        return rows;
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private async Task<CompanyInfo?> AccessibleCompanyAsync(Guid companyId, CancellationToken cancellationToken) =>
        await access.CanAccessAsync(companyId, cancellationToken).ConfigureAwait(false)
            ? await companies.GetAsync(companyId, cancellationToken).ConfigureAwait(false)
            : null;

    private async Task<Asset?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var asset = await assets.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return asset is not null && await access.CanAccessAsync(asset.CompanyId, cancellationToken).ConfigureAwait(false) ? asset : null;
    }

    private static string StateOf(Asset a) => a.DocStatus switch
    {
        DocStatus.Draft => "Draft",
        DocStatus.Cancelled => "Cancelled",
        _ when a.IsDisposed => "Disposed",
        _ when a.IsFullyDepreciated => "FullyDepreciated",
        _ => "InUse",
    };

    private static AssetCategoryDto ToDto(AssetCategory c) => new(c.Id, c.CompanyId, c.Code, c.Name, c.Method.ToString(), c.UsefulLifeMonths, c.DecliningRatePercent,
        c.TaxClass.ToString(), c.AssetAccountCode, c.AccumulatedDepreciationAccountCode, c.DepreciationExpenseAccountCode);

    private static AssetDto ToDto(Asset a, IReadOnlyDictionary<Guid, AssetCategory> categories, IReadOnlyDictionary<Guid, string?> assetNumbers,
        IReadOnlyList<DepreciationScheduleRow>? schedule) =>
        new(a.Id, a.Name, a.CompanyId, a.Description, a.CategoryId, categories.GetValueOrDefault(a.CategoryId)?.Name ?? "?", a.PostingDate, a.TagNumber, a.Location,
            a.Custodian, a.ParentAssetId, a.ParentAssetId is { } p ? assetNumbers.GetValueOrDefault(p) : null, a.PurchaseReference, a.Cost, a.ResidualValue,
            a.Method.ToString(), a.UsefulLifeMonths, a.DecliningRatePercent, a.DepreciationStart, a.OpeningAccumulatedDepreciation, a.AccumulatedDepreciation,
            a.BookValue, a.DepreciatedUpTo, a.DocStatus.ToString(), StateOf(a), a.DisposedOn, a.DisposalMethod?.ToString(), a.DisposalProceeds, a.DisposalReason,
            schedule);

    private static DepreciationLineDto ToDto(DepreciationLine l) => new(l.AssetId, l.AssetNumber, l.Description, l.Amount, l.ExpenseAccountCode, l.AccumulatedAccountCode);

    private static DepreciationRunDto ToDto(DepreciationRun r) => new(r.Id, r.Number, r.CompanyId, r.Label, r.Start, r.End, r.Status.ToString(), r.Total,
        r.Lines.Select(ToDto).ToList(), r.CancelReason, r.CreatedAt, r.CreatedBy);
}
