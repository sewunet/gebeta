using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

public interface ISugarUnitOfWork : IUnitOfWork;

public interface ISugarNumbers : IDocumentNumbers;

/// <summary>Sugar's way to Stock, or none: <see cref="ISugarStock.Available"/> says which.</summary>
public interface ISugarStockAccess : ISugarStock;

/// <summary>Sugar's way to Accounting, or none: <see cref="ISugarLedger.Available"/> says which.</summary>
public interface ISugarLedgerAccess : ISugarLedger;

public sealed record ListSetupQuery(Guid CompanyId) : IQuery<SugarSetupDto>;

/// <summary>Everything set up for the estate, for the setup screen and the pickers on the forms.</summary>
public sealed record SugarSetupDto(IReadOnlyList<CampaignDto> Campaigns, IReadOnlyList<FarmSectionDto> Sections, IReadOnlyList<VarietyDto> Varieties,
    IReadOnlyList<FieldOperationDto> Operations, IReadOnlyList<MachineDto> Machines, SugarSettingsDto Settings, bool StockInstalled, IReadOnlyList<CanePriceDto> Prices,
    bool LedgerInstalled, IReadOnlyList<MillProductDto> Products, IReadOnlyList<CrushingSeasonDto> Seasons);

/// <param name="Id">The campaign to change; none for a new one.</param>
public sealed record SaveCampaignCommand(Guid? Id, Guid CompanyId, string Name, DateOnly StartsOn, DateOnly EndsOn, bool IsCurrent) : ICommand<CampaignDto>;

public sealed record SaveSectionCommand(Guid? Id, Guid CompanyId, string Code, string Name, string? Supervisor, bool IsActive = true) : ICommand<FarmSectionDto>;

public sealed record SaveVarietyCommand(Guid? Id, Guid CompanyId, string Code, string Name, string? Remark, bool IsActive = true) : ICommand<VarietyDto>;

public sealed record SaveOperationCommand(Guid? Id, Guid CompanyId, string Code, string Name, OperationStage Stage, WorkUnit Unit, bool IsMachineWork, decimal StandardRate,
    bool IsActive = true) : ICommand<FieldOperationDto>;

public sealed record SaveMachineCommand(Guid? Id, Guid CompanyId, string Code, string Name, MachineKind Kind, string? PlateNumber, string? AssetNumber, decimal RatePerHour,
    decimal? FuelLitresPerHour, bool IsActive = true) : ICommand<MachineDto>;

/// <param name="Accounts">The accounts of cane payments; none to keep them as they are.</param>
public sealed record SaveSugarSettingsCommand(Guid CompanyId, decimal FuelPricePerLitre, int StaleAfterHours, string? MaterialsAccountCode,
    SugarAccountsInput? Accounts = null, EstateSettingsInput? Estate = null) : ICommand<SugarSettingsDto>;

/// <summary>The machine hours a day, the days of drying off before harvest, and the usual age at harvest.</summary>
public sealed record EstateSettingsInput(int MachineHoursPerDay, int DryOffDays, int PlantCaneMonths, int RatoonMonths);

/// <summary>An empty code is the default account.</summary>
public sealed record SugarAccountsInput(string? Cane, string? GrowerPayable, string? GrowerAdvances, string? ServicesIncome, string? LevyPayable, string? Withholding,
    string? Sales = null, string? CostOfSales = null);

/// <summary>Campaigns, sections, varieties, the operations catalogue, machines and the settings (docs/modules/sugar.md, "Setup").</summary>
public sealed class SugarSetupHandler(
    ISugarRepository sugar,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISugarUnitOfWork unitOfWork,
    ISugarStockAccess stock,
    ISugarLedgerAccess ledger,
    TimeProvider clock)
    : IQueryHandler<ListSetupQuery, SugarSetupDto>,
      ICommandHandler<SaveCampaignCommand, CampaignDto>,
      ICommandHandler<SaveSectionCommand, FarmSectionDto>,
      ICommandHandler<SaveVarietyCommand, VarietyDto>,
      ICommandHandler<SaveOperationCommand, FieldOperationDto>,
      ICommandHandler<SaveMachineCommand, MachineDto>,
      ICommandHandler<SaveSugarSettingsCommand, SugarSettingsDto>
{
    public async Task<Result<SugarSetupDto>> Handle(ListSetupQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var c = query.CompanyId;
        var fields = await sugar.FieldsAsync(c, cancellationToken).ConfigureAwait(false);
        var settings = await sugar.GetSettingsAsync(c, cancellationToken).ConfigureAwait(false) ?? SugarSettings.For(c);
        var campaigns = await sugar.CampaignsAsync(c, cancellationToken).ConfigureAwait(false);
        var submitted = (await sugar.MillReportsAsync(c, null, null, null, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted).ToList();
        var seasons = (await sugar.SeasonsAsync(c, cancellationToken).ConfigureAwait(false))
            .Select(s => MillMapping.ToDto(s, campaigns.FirstOrDefault(x => x.Id == s.CampaignId)?.Name ?? "?", submitted.Where(r => r.SeasonId == s.Id).ToList()))
            .OrderByDescending(s => s.StartedOn).ToList();
        return new SugarSetupDto(
            (await sugar.CampaignsAsync(c, cancellationToken).ConfigureAwait(false)).Select(SugarMapping.ToDto).ToList(),
            (await sugar.SectionsAsync(c, cancellationToken).ConfigureAwait(false)).Select(s => SugarMapping.ToDto(s, fields)).ToList(),
            (await sugar.VarietiesAsync(c, cancellationToken).ConfigureAwait(false)).Select(SugarMapping.ToDto).ToList(),
            (await sugar.OperationsAsync(c, cancellationToken).ConfigureAwait(false)).Select(SugarMapping.ToDto).ToList(),
            (await sugar.MachinesAsync(c, cancellationToken).ConfigureAwait(false)).Select(SugarMapping.ToDto).ToList(),
            SugarMapping.ToDto(settings), stock.Available, await PricesAsync(c, cancellationToken).ConfigureAwait(false), ledger.Available,
            (await sugar.ProductsAsync(c, cancellationToken).ConfigureAwait(false)).OrderBy(p => p.Kind).ThenBy(p => p.Code, StringComparer.Ordinal).Select(MillMapping.ToDto).ToList(),
            seasons);
    }

    public async Task<Result<CampaignDto>> Handle(SaveCampaignCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await LoadAsync(command.Id, command.CompanyId, sugar.GetCampaignAsync, c => c.CompanyId, "Campaign", cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var campaign = loaded.Value;
        try
        {
            if (campaign is null)
            {
                campaign = Campaign.Create(command.CompanyId, command.Name, command.StartsOn, command.EndsOn);
            }
            else
            {
                campaign.Update(command.Name, command.StartsOn, command.EndsOn);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var others = (await sugar.CampaignsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Where(o => o.Id != campaign.Id).ToList();
        if (others.FirstOrDefault(o => o.Name.Equals(campaign.Name, StringComparison.OrdinalIgnoreCase)) is { } named)
        {
            return Error.Conflict($"There is already a campaign {named.Name}.");
        }

        if (others.FirstOrDefault(campaign.Overlaps) is { } overlap)
        {
            return Error.Validation($"The dates overlap campaign {overlap.Name} ({overlap.StartsOn:yyyy-MM-dd} to {overlap.EndsOn:yyyy-MM-dd}).");
        }

        if (command.IsCurrent || others.Count == 0)
        {
            // One campaign is the current one: the list as loaded is not tracked, so the others are loaded again to change them.
            foreach (var o in others.Where(o => o.IsCurrent))
            {
                (await sugar.GetCampaignAsync(o.Id, cancellationToken).ConfigureAwait(false))!.MarkCurrent(false);
            }

            campaign.MarkCurrent(true);
        }
        else if (campaign.IsCurrent)
        {
            return Error.Validation("One campaign is the current one: make another current instead.");
        }

        await SaveAsync(campaign, command.Id is null, sugar.Add, cancellationToken).ConfigureAwait(false);
        return SugarMapping.ToDto(campaign);
    }

    public async Task<Result<FarmSectionDto>> Handle(SaveSectionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await LoadAsync(command.Id, command.CompanyId, sugar.GetSectionAsync, s => s.CompanyId, "Farm section", cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var section = loaded.Value;
        try
        {
            if (section is null)
            {
                section = FarmSection.Create(command.CompanyId, command.Code, command.Name, command.Supervisor);
            }
            else
            {
                section.Update(command.Code, command.Name, command.Supervisor, command.IsActive);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await sugar.CodeTakenAsync<FarmSection>(command.CompanyId, section.Code, section.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"There is already a section {section.Code}.");
        }

        await SaveAsync(section, command.Id is null, sugar.Add, cancellationToken).ConfigureAwait(false);
        return SugarMapping.ToDto(section, await sugar.FieldsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<VarietyDto>> Handle(SaveVarietyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await LoadAsync(command.Id, command.CompanyId, sugar.GetVarietyAsync, v => v.CompanyId, "Variety", cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var variety = loaded.Value;
        try
        {
            if (variety is null)
            {
                variety = Variety.Create(command.CompanyId, command.Code, command.Name, command.Remark);
            }
            else
            {
                variety.Update(command.Code, command.Name, command.Remark, command.IsActive);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await sugar.CodeTakenAsync<Variety>(command.CompanyId, variety.Code, variety.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"There is already a variety {variety.Code}.");
        }

        await SaveAsync(variety, command.Id is null, sugar.Add, cancellationToken).ConfigureAwait(false);
        return SugarMapping.ToDto(variety);
    }

    public async Task<Result<FieldOperationDto>> Handle(SaveOperationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await LoadAsync(command.Id, command.CompanyId, sugar.GetOperationAsync, o => o.CompanyId, "Field operation", cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var operation = loaded.Value;
        try
        {
            if (operation is null)
            {
                operation = FieldOperation.Create(command.CompanyId, command.Code, command.Name, command.Stage, command.Unit, command.IsMachineWork, command.StandardRate);
            }
            else
            {
                operation.Update(command.Code, command.Name, command.Stage, command.Unit, command.IsMachineWork, command.StandardRate, command.IsActive);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await sugar.CodeTakenAsync<FieldOperation>(command.CompanyId, operation.Code, operation.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"There is already an operation {operation.Code}.");
        }

        await SaveAsync(operation, command.Id is null, sugar.Add, cancellationToken).ConfigureAwait(false);
        return SugarMapping.ToDto(operation);
    }

    public async Task<Result<MachineDto>> Handle(SaveMachineCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await LoadAsync(command.Id, command.CompanyId, sugar.GetMachineAsync, m => m.CompanyId, "Machine", cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error!;
        }

        var machine = loaded.Value;
        try
        {
            if (machine is null)
            {
                machine = Machine.Create(command.CompanyId, command.Code, command.Name, command.Kind, command.PlateNumber, command.AssetNumber, command.RatePerHour,
                    command.FuelLitresPerHour);
            }
            else
            {
                machine.Update(command.Code, command.Name, command.Kind, command.PlateNumber, command.AssetNumber, command.RatePerHour, command.FuelLitresPerHour,
                    command.IsActive);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await sugar.CodeTakenAsync<Machine>(command.CompanyId, machine.Code, machine.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"There is already a machine {machine.Code}.");
        }

        await SaveAsync(machine, command.Id is null, sugar.Add, cancellationToken).ConfigureAwait(false);
        return SugarMapping.ToDto(machine);
    }

    public async Task<Result<SugarSettingsDto>> Handle(SaveSugarSettingsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var settings = await sugar.GetSettingsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        var isNew = settings is null;
        settings ??= SugarSettings.For(command.CompanyId);
        try
        {
            settings.Update(command.FuelPricePerLitre, command.StaleAfterHours, command.MaterialsAccountCode);
            if (command.Accounts is { } a)
            {
                settings.UpdateAccounts(a.Cane, a.GrowerPayable, a.GrowerAdvances, a.ServicesIncome, a.LevyPayable, a.Withholding, a.Sales, a.CostOfSales);
            }

            if (command.Estate is { } e)
            {
                settings.UpdateEstate(e.MachineHoursPerDay, e.DryOffDays, e.PlantCaneMonths, e.RatoonMonths);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var codes = new[] { settings.MaterialsAccountCode ?? SugarAccounts.GrowingCane, settings.CaneAccount, settings.GrowerPayableAccount, settings.GrowerAdvancesAccount,
            settings.ServicesIncomeAccount, settings.LevyPayableAccount, settings.WithholdingAccount, settings.SalesAccount, settings.CostOfSalesAccount };
        if (await ledger.UnknownAccountAsync(command.CompanyId, codes.Distinct().ToList(), cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return Error.Validation($"There is no account {unknown} to post to in the chart of accounts.");
        }

        await SaveAsync(settings, isNew, sugar.Add, cancellationToken).ConfigureAwait(false);
        return SugarMapping.ToDto(settings);
    }

    private async Task<IReadOnlyList<CanePriceDto>> PricesAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var campaigns = (await sugar.CampaignsAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Name);
        return (await sugar.PricesAsync(companyId, cancellationToken).ConfigureAwait(false))
            .OrderByDescending(p => p.EffectiveFrom).Select(p => SugarMapping.ToDto(p, campaigns.GetValueOrDefault(p.CampaignId, "?"))).ToList();
    }

    /// <summary>The record to change (null for a new one), when the user may reach its company and it stays there.</summary>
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
