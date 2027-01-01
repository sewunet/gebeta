using Gebeta.SharedKernel;

namespace Gebeta.Sugar.Domain;

/// <summary>The stage of the crop a field operation belongs to.</summary>
public enum OperationStage
{
    LandPreparation,
    Planting,
    Cultivation,
    Irrigation,
    Harvesting,
}

/// <summary>What an operation's work is counted in.</summary>
public enum WorkUnit
{
    Hectare,
    Hour,
    Tonne,
    Each,
}

public enum MachineKind
{
    Tractor,
    Harvester,
    GrabLoader,
    Trailer,
    Implement,
    Other,
}

internal static class Text
{
    public static string Required(string? value, int max, string code, string message)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            throw new DomainException(code, message);
        }

        return text.Length > max ? throw new DomainException(code, $"{message} It can be at most {max} characters.") : text;
    }

    public static string? Optional(string? value, int max)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return text.Length > max ? text[..max] : text;
    }

    public static string Code(string? value, string code, string message) => Required(value, 30, code, message).ToUpperInvariant();
}

/// <summary>The estate's season, such as "2018/19" in Ethiopian years. Campaigns do not overlap; one is the current one.</summary>
public sealed class Campaign : Entity, IAudited
{
    private Campaign()
    {
        Name = string.Empty;
    }

    public Guid CompanyId { get; private init; }
    public string Name { get; private set; }
    public DateOnly StartsOn { get; private set; }
    public DateOnly EndsOn { get; private set; }
    public bool IsCurrent { get; private set; }

    public static Campaign Create(Guid companyId, string name, DateOnly startsOn, DateOnly endsOn)
    {
        var campaign = new Campaign { CompanyId = companyId };
        campaign.Update(name, startsOn, endsOn);
        return campaign;
    }

    public void Update(string name, DateOnly startsOn, DateOnly endsOn)
    {
        if (endsOn <= startsOn)
        {
            throw new DomainException("sugar.campaign_dates", "A campaign ends after it starts.");
        }

        if (endsOn.DayNumber - startsOn.DayNumber > 731)
        {
            throw new DomainException("sugar.campaign_dates", "A campaign is at most two years long.");
        }

        Name = Text.Required(name, 40, "sugar.campaign_name", "Give the campaign a name, such as 2018/19.");
        StartsOn = startsOn;
        EndsOn = endsOn;
    }

    public bool Covers(DateOnly date) => date >= StartsOn && date <= EndsOn;

    public bool Overlaps(Campaign other) => other.Id != Id && StartsOn <= other.EndsOn && other.StartsOn <= EndsOn;

    public void MarkCurrent(bool current) => IsCurrent = current;
}

/// <summary>A block of fields with its supervisor.</summary>
public sealed class FarmSection : Entity, IAudited
{
    private FarmSection()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private init; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public string? Supervisor { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static FarmSection Create(Guid companyId, string code, string name, string? supervisor)
    {
        var section = new FarmSection { CompanyId = companyId };
        section.Update(code, name, supervisor, true);
        return section;
    }

    public void Update(string code, string name, string? supervisor, bool isActive)
    {
        Code = Text.Code(code, "sugar.section_code", "Give the section a code.");
        Name = Text.Required(name, 140, "sugar.section_name", "Give the section a name.");
        Supervisor = Text.Optional(supervisor, 140);
        IsActive = isActive;
    }
}

/// <summary>A cane variety grown on the estate, such as N14 or B52-298.</summary>
public sealed class Variety : Entity, IAudited
{
    private Variety()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private init; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public string? Remark { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Variety Create(Guid companyId, string code, string name, string? remark)
    {
        var variety = new Variety { CompanyId = companyId };
        variety.Update(code, name, remark, true);
        return variety;
    }

    public void Update(string code, string name, string? remark, bool isActive)
    {
        Code = Text.Code(code, "sugar.variety_code", "Give the variety a code.");
        Name = Text.Required(name, 140, "sugar.variety_name", "Give the variety a name.");
        Remark = Text.Optional(remark, 300);
        IsActive = isActive;
    }
}

/// <summary>Work done on a field, from the estate's catalogue: ploughing, furrowing, planting, fertilising, weeding, irrigating, cutting, loading.</summary>
public sealed class FieldOperation : Entity, IAudited
{
    private FieldOperation()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private init; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public OperationStage Stage { get; private set; }
    public WorkUnit Unit { get; private set; }

    /// <summary>Machine work takes a machine and its hour meter on a job card; labour work does not.</summary>
    public bool IsMachineWork { get; private set; }

    /// <summary>The planned cost of one unit of work, for comparing with what job cards cost.</summary>
    public decimal StandardRate { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static FieldOperation Create(Guid companyId, string code, string name, OperationStage stage, WorkUnit unit, bool isMachineWork, decimal standardRate)
    {
        var operation = new FieldOperation { CompanyId = companyId };
        operation.Update(code, name, stage, unit, isMachineWork, standardRate, true);
        return operation;
    }

    public void Update(string code, string name, OperationStage stage, WorkUnit unit, bool isMachineWork, decimal standardRate, bool isActive)
    {
        if (standardRate < 0m)
        {
            throw new DomainException("sugar.rate", "A standard rate cannot be negative.");
        }

        Code = Text.Code(code, "sugar.operation_code", "Give the operation a code.");
        Name = Text.Required(name, 140, "sugar.operation_name", "Give the operation a name.");
        Stage = stage;
        Unit = unit;
        IsMachineWork = isMachineWork;
        StandardRate = Rounding.ToCurrency(standardRate);
        IsActive = isActive;
    }
}

/// <summary>
/// A machine of the estate (tractor, harvester, grab loader, trailer or implement) with what an engine hour costs. The plate and the asset number are kept as text
/// so the machine can be matched with Fleet and Fixed assets; Sugar does not depend on either.
/// </summary>
public sealed class Machine : Entity, IAudited
{
    private Machine()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private init; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public MachineKind Kind { get; private set; }
    public string? PlateNumber { get; private set; }
    public string? AssetNumber { get; private set; }

    /// <summary>Cost of one engine hour without fuel (operator, wear, depreciation), in birr.</summary>
    public decimal RatePerHour { get; private set; }

    /// <summary>The usual fuel burnt in an hour, to check what a job card says.</summary>
    public decimal? FuelLitresPerHour { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static Machine Create(Guid companyId, string code, string name, MachineKind kind, string? plateNumber, string? assetNumber, decimal ratePerHour,
        decimal? fuelLitresPerHour)
    {
        var machine = new Machine { CompanyId = companyId };
        machine.Update(code, name, kind, plateNumber, assetNumber, ratePerHour, fuelLitresPerHour, true);
        return machine;
    }

    public void Update(string code, string name, MachineKind kind, string? plateNumber, string? assetNumber, decimal ratePerHour, decimal? fuelLitresPerHour, bool isActive)
    {
        if (ratePerHour < 0m || fuelLitresPerHour < 0m)
        {
            throw new DomainException("sugar.rate", "A rate cannot be negative.");
        }

        Code = Text.Code(code, "sugar.machine_code", "Give the machine a code.");
        Name = Text.Required(name, 140, "sugar.machine_name", "Give the machine a name.");
        Kind = kind;
        PlateNumber = Text.Optional(plateNumber, 20)?.ToUpperInvariant();
        AssetNumber = Text.Optional(assetNumber, 60);
        RatePerHour = Rounding.ToCurrency(ratePerHour);
        FuelLitresPerHour = fuelLitresPerHour is { } l ? Math.Round(l, 2, MidpointRounding.AwayFromZero) : null;
        IsActive = isActive;
    }
}

/// <summary>A company's estate settings.</summary>
public sealed class SugarSettings : Entity, IAudited
{
    public const int DefaultStaleAfterHours = 48;

    private SugarSettings()
    {
    }

    public Guid CompanyId { get; private init; }

    /// <summary>What a litre of diesel costs the estate, for the fuel on job cards.</summary>
    public decimal FuelPricePerLitre { get; private set; }

    /// <summary>Burnt cane weighed later than this is stale: it has lost sucrose.</summary>
    public int StaleAfterHours { get; private set; } = DefaultStaleAfterHours;

    /// <summary>The account materials issued to the fields are charged to; null for the default (Work in Progress).</summary>
    public string? MaterialsAccountCode { get; private set; }

    /// <summary>Outgrower cane bought goes to production, with the materials: Work in Progress.</summary>
    public const string DefaultCaneAccount = "1350";
    public const string DefaultGrowerPayableAccount = "2100";
    public const string DefaultGrowerAdvancesAccount = "1200";
    public const string DefaultServicesIncomeAccount = "4200";
    public const string DefaultLevyPayableAccount = "2100";
    public const string DefaultWithholdingAccount = "2400";

    /// <summary>The accounts a cane payment run posts to; null for the defaults above. An estate that keeps an account for each creates it and gives its code.</summary>
    public string? CaneAccountCode { get; private set; }
    public string? GrowerPayableAccountCode { get; private set; }
    public string? GrowerAdvancesAccountCode { get; private set; }
    public string? ServicesIncomeAccountCode { get; private set; }
    public string? LevyPayableAccountCode { get; private set; }
    public string? WithholdingAccountCode { get; private set; }

    /// <summary>The accounts of sugar sales: the income, and the cost of the sugar loaded; null for the defaults (Sales, Cost of Sales).</summary>
    public string? SalesAccountCode { get; private set; }
    public string? CostOfSalesAccountCode { get; private set; }

    public string SalesAccount => SalesAccountCode ?? DefaultSalesAccount;
    public string CostOfSalesAccount => CostOfSalesAccountCode ?? DefaultCostOfSalesAccount;
    public const string DefaultSalesAccount = "4100";
    public const string DefaultCostOfSalesAccount = "5000";

    public string CaneAccount => CaneAccountCode ?? DefaultCaneAccount;
    public string GrowerPayableAccount => GrowerPayableAccountCode ?? DefaultGrowerPayableAccount;
    public string GrowerAdvancesAccount => GrowerAdvancesAccountCode ?? DefaultGrowerAdvancesAccount;
    public string ServicesIncomeAccount => ServicesIncomeAccountCode ?? DefaultServicesIncomeAccount;
    public string LevyPayableAccount => LevyPayableAccountCode ?? DefaultLevyPayableAccount;
    public string WithholdingAccount => WithholdingAccountCode ?? DefaultWithholdingAccount;

    public const int DefaultMachineHoursPerDay = 16;
    public const int DefaultDryOffDays = 42;
    public const int DefaultPlantCaneMonths = 18;
    public const int DefaultRatoonMonths = 12;

    /// <summary>The hours a machine is meant to work in a day: what its utilization is counted against.</summary>
    public int MachineHoursPerDay { get; private set; } = DefaultMachineHoursPerDay;

    /// <summary>The days before harvest that irrigation stops, so the cane ripens.</summary>
    public int DryOffDays { get; private set; } = DefaultDryOffDays;

    /// <summary>The usual age at harvest, for a crop whose plan has no harvest date.</summary>
    public int PlantCaneMonths { get; private set; } = DefaultPlantCaneMonths;

    public int RatoonMonths { get; private set; } = DefaultRatoonMonths;

    public static SugarSettings For(Guid companyId) => new() { CompanyId = companyId };

    public void UpdateEstate(int machineHoursPerDay, int dryOffDays, int plantCaneMonths, int ratoonMonths)
    {
        if (machineHoursPerDay is < 1 or > 24)
        {
            throw new DomainException("sugar.machine_hours", "A machine works from 1 to 24 hours a day.");
        }

        if (dryOffDays is < 0 or > 120)
        {
            throw new DomainException("sugar.dry_off", "Give the days of drying off before harvest, from 0 to 120.");
        }

        if (plantCaneMonths is < 6 or > 36 || ratoonMonths is < 6 or > 36)
        {
            throw new DomainException("sugar.harvest_age", "Give the age at harvest in months, from 6 to 36.");
        }

        MachineHoursPerDay = machineHoursPerDay;
        DryOffDays = dryOffDays;
        PlantCaneMonths = plantCaneMonths;
        RatoonMonths = ratoonMonths;
    }

    public void UpdateAccounts(string? cane, string? growerPayable, string? growerAdvances, string? servicesIncome, string? levyPayable, string? withholding,
        string? sales = null, string? costOfSales = null)
    {
        SalesAccountCode = Text.Optional(sales, 20);
        CostOfSalesAccountCode = Text.Optional(costOfSales, 20);
        CaneAccountCode = Text.Optional(cane, 20);
        GrowerPayableAccountCode = Text.Optional(growerPayable, 20);
        GrowerAdvancesAccountCode = Text.Optional(growerAdvances, 20);
        ServicesIncomeAccountCode = Text.Optional(servicesIncome, 20);
        LevyPayableAccountCode = Text.Optional(levyPayable, 20);
        WithholdingAccountCode = Text.Optional(withholding, 20);
    }

    public void Update(decimal fuelPricePerLitre, int staleAfterHours, string? materialsAccountCode)
    {
        if (fuelPricePerLitre < 0m)
        {
            throw new DomainException("sugar.fuel_price", "A fuel price cannot be negative.");
        }

        if (staleAfterHours is < 1 or > 720)
        {
            throw new DomainException("sugar.stale_hours", "Give the hours after burning, from 1 to 720, after which cane is stale.");
        }

        FuelPricePerLitre = Math.Round(fuelPricePerLitre, 4, MidpointRounding.AwayFromZero);
        StaleAfterHours = staleAfterHours;
        MaterialsAccountCode = Text.Optional(materialsAccountCode, 20);
    }
}
