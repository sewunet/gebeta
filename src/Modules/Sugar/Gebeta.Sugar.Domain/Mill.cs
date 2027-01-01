using Gebeta.SharedKernel;

namespace Gebeta.Sugar.Domain;

/// <summary>What the mill makes: sugar by grade and bag, and the by-products.</summary>
public enum ProductKind
{
    Sugar,
    Molasses,
    Bagasse,
    Other,
}

/// <summary>Why the mill stood while it should have crushed.</summary>
public enum StoppageCause
{
    Mechanical,
    Electrical,
    Process,
    NoCane,
    NoPowerOrSteam,
    Cleaning,
    Other,
}

/// <param name="UnitKg">The weight of one unit counted on the mill report: 50 for a 50 kg bag, 1000 when molasses is counted in tonnes.</param>
/// <param name="StandardCost">What one unit is received into stock at.</param>
public sealed record MillProductDetails(string Code, string Name, ProductKind Kind, decimal UnitKg, decimal StandardCost, Guid? WarehouseId);

/// <summary>
/// A product of the mill, such as plantation white sugar in 50 kg bags, raw sugar in 100 kg bags or molasses in tonnes. With an item (and Stock installed, a
/// warehouse) what the mill report says was made is received into stock at the standard cost.
/// </summary>
public sealed class MillProduct : Entity, IAudited
{
    private MillProduct()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private init; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public ProductKind Kind { get; private set; }
    public decimal UnitKg { get; private set; }
    public decimal StandardCost { get; private set; }
    public Guid? ItemId { get; private set; }
    public string? ItemCode { get; private set; }
    public Guid? WarehouseId { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static MillProduct Create(Guid companyId, MillProductDetails details, Guid? itemId, string? itemCode)
    {
        var product = new MillProduct { CompanyId = companyId };
        product.Update(details, itemId, itemCode, true);
        return product;
    }

    public void Update(MillProductDetails details, Guid? itemId, string? itemCode, bool isActive)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (details.UnitKg is <= 0m or > 100_000m)
        {
            throw new DomainException("sugar.unit_kg", "Give the weight of one unit in kg, such as 50 for a 50 kg bag or 1000 for a tonne.");
        }

        if (details.StandardCost < 0m)
        {
            throw new DomainException("sugar.rate", "A standard cost cannot be negative.");
        }

        if (details.WarehouseId is not null && itemId is null)
        {
            throw new DomainException("sugar.product_item", "Choose the item that is received into the warehouse.");
        }

        Code = Text.Code(details.Code, "sugar.product_code", "Give the product a code.");
        Name = Text.Required(details.Name, 140, "sugar.product_name", "Give the product a name.");
        Kind = details.Kind;
        UnitKg = Math.Round(details.UnitKg, 3, MidpointRounding.AwayFromZero);
        StandardCost = Math.Round(details.StandardCost, 4, MidpointRounding.AwayFromZero);
        ItemId = itemId;
        ItemCode = itemId is null ? null : Text.Optional(itemCode, 60);
        WarehouseId = itemId is null ? null : details.WarehouseId;
        IsActive = isActive;
    }
}

/// <summary>The plan of a season: cane to crush, sugar to make and the days of crushing.</summary>
public sealed record SeasonPlan(decimal CaneTonnes, decimal SugarTonnes, int Days);

/// <summary>
/// The crushing season of a campaign: the day crushing started, the day it ended, and the plan. Mill reports are made for the days between; the plan gives what the
/// season-to-date report compares with.
/// </summary>
public sealed class CrushingSeason : Entity, IAudited
{
    private CrushingSeason()
    {
    }

    public Guid CompanyId { get; private init; }
    public Guid CampaignId { get; private init; }
    public DateOnly? StartedOn { get; private set; }
    public DateOnly? EndedOn { get; private set; }
    public decimal PlanCaneTonnes { get; private set; }
    public decimal PlanSugarTonnes { get; private set; }
    public int PlanDays { get; private set; }
    public string? Remark { get; private set; }

    /// <summary>Sugar made as a % of cane crushed, by the plan.</summary>
    public decimal? PlanRecovery => PlanCaneTonnes > 0m ? Math.Round(PlanSugarTonnes / PlanCaneTonnes * 100m, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>Tonnes of cane a day, by the plan.</summary>
    public decimal? PlanTcd => PlanDays > 0 ? Math.Round(PlanCaneTonnes / PlanDays, 1, MidpointRounding.AwayFromZero) : null;

    public static CrushingSeason Create(Campaign campaign, DateOnly? startedOn, DateOnly? endedOn, SeasonPlan plan, string? remark)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        var season = new CrushingSeason { CompanyId = campaign.CompanyId, CampaignId = campaign.Id };
        season.Update(campaign, startedOn, endedOn, plan, remark);
        return season;
    }

    public void Update(Campaign campaign, DateOnly? startedOn, DateOnly? endedOn, SeasonPlan plan, string? remark)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        ArgumentNullException.ThrowIfNull(plan);
        if (campaign.Id != CampaignId)
        {
            throw new DomainException("sugar.campaign", "A season stays with its campaign.");
        }

        if (startedOn is { } s && !campaign.Covers(s))
        {
            throw new DomainException("sugar.season_dates", $"Crushing starts within campaign {campaign.Name} ({campaign.StartsOn:yyyy-MM-dd} to {campaign.EndsOn:yyyy-MM-dd}).");
        }

        if (endedOn is { } e)
        {
            if (startedOn is null)
            {
                throw new DomainException("sugar.season_dates", "Give the day crushing started before the day it ended.");
            }

            if (e < startedOn || !campaign.Covers(e))
            {
                throw new DomainException("sugar.season_dates", "Crushing ends after it starts, within the campaign.");
            }
        }

        if (plan.CaneTonnes < 0m || plan.SugarTonnes < 0m || plan.Days is < 0 or > 366)
        {
            throw new DomainException("sugar.plan", "Give the plan in tonnes (not negative) and the days of crushing, at most 366.");
        }

        if (plan.SugarTonnes > plan.CaneTonnes && plan.CaneTonnes > 0m)
        {
            throw new DomainException("sugar.plan", "The plan makes less sugar than the cane it crushes.");
        }

        StartedOn = startedOn;
        EndedOn = endedOn;
        PlanCaneTonnes = Math.Round(plan.CaneTonnes, 3, MidpointRounding.AwayFromZero);
        PlanSugarTonnes = Math.Round(plan.SugarTonnes, 3, MidpointRounding.AwayFromZero);
        PlanDays = plan.Days;
        Remark = Text.Optional(remark, 300);
    }

    /// <summary>Refuses a day the mill did not crush on: before the start, or after the end.</summary>
    public void EnsureCrushingOn(DateOnly date, Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        if (StartedOn is not { } started)
        {
            throw new DomainException("sugar.not_crushing", $"Crushing has not started in campaign {campaign.Name}: give the day it started in Estate setup.");
        }

        if (date < started)
        {
            throw new DomainException("sugar.not_crushing", $"Crushing started on {started:yyyy-MM-dd}.");
        }

        if (date > (EndedOn ?? campaign.EndsOn))
        {
            throw new DomainException("sugar.not_crushing", EndedOn is { } ended ? $"Crushing ended on {ended:yyyy-MM-dd}." : $"Campaign {campaign.Name} ends on {campaign.EndsOn:yyyy-MM-dd}.");
        }
    }
}

public sealed record Stoppage(StoppageCause Cause, decimal Hours, string? Remark);

/// <param name="Qty">Units made (bags, or tonnes for a product counted in tonnes).</param>
/// <param name="Rate">The product's standard cost per unit when the report was made.</param>
/// <param name="WarehouseId">Received into this warehouse on submit; none when it is only reported.</param>
public sealed record MillOutput(Guid ProductId, string ProductCode, string ProductName, ProductKind Kind, decimal UnitKg, decimal Qty, Guid? ItemId, Guid? WarehouseId,
    decimal Rate)
{
    public decimal Tonnes => Math.Round(Qty * UnitKg / 1000m, 3, MidpointRounding.AwayFromZero);
    public decimal Value => Rounding.ToCurrency(Qty * Rate);
}

/// <param name="CaneReceived">Tonnes weighed on the day (the submitted tickets).</param>
/// <param name="OpeningYard">Cane in the yard at the start of the day: what the last report left.</param>
public sealed record MillReportDetails(CrushingSeason Season, Campaign Campaign, DateOnly Date, decimal CaneReceived, decimal OpeningYard, decimal CaneCrushed,
    decimal HoursCrushed, IReadOnlyList<Stoppage> Stoppages, decimal? PolPercentCane, decimal? Purity, decimal? FibrePercent, IReadOnlyList<MillOutput> Outputs,
    string? Remark);

/// <summary>
/// The mill's day (docs/modules/sugar.md, step 3): the cane received, crushed and left in the yard, the hours crushed and the stoppages, the laboratory's
/// figures, and what was made. It works out TCD, time efficiency, recovery and TC/TS. Submitting receives the sugar and the by-products into stock.
/// </summary>
public sealed class DailyMillReport : DocumentBase
{
    private List<Stoppage> _stoppages = [];
    private List<MillOutput> _outputs = [];

    private DailyMillReport()
    {
    }

    private DailyMillReport(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
    }

    public override string DocumentType => "Mill Report";

    public Guid SeasonId { get; private set; }
    public Guid CampaignId { get; private set; }
    public decimal CaneReceived { get; private set; }
    public decimal OpeningYard { get; private set; }
    public decimal CaneCrushed { get; private set; }
    public decimal ClosingYard { get; private set; }
    public decimal HoursCrushed { get; private set; }
    public decimal? PolPercentCane { get; private set; }
    public decimal? Purity { get; private set; }
    public decimal? FibrePercent { get; private set; }
    public string? Remark { get; private set; }
    public Guid? StockEntryId { get; private set; }
    public string? StockEntryNumber { get; private set; }
    public IReadOnlyList<Stoppage> Stoppages => _stoppages;
    public IReadOnlyList<MillOutput> Outputs => _outputs;

    public decimal StoppageHours => _stoppages.Sum(s => s.Hours);

    /// <summary>Tonnes of cane crushed a day at the rate of the hours crushed.</summary>
    public decimal? Tcd => HoursCrushed > 0m ? Math.Round(CaneCrushed / HoursCrushed * 24m, 1, MidpointRounding.AwayFromZero) : null;

    /// <summary>Hours crushed as a % of the day.</summary>
    public decimal TimeEfficiency => Math.Round(HoursCrushed / 24m * 100m, 1, MidpointRounding.AwayFromZero);

    public decimal SugarTonnes => Tonnes(ProductKind.Sugar);
    public decimal MolassesTonnes => Tonnes(ProductKind.Molasses);
    public decimal BagasseTonnes => Tonnes(ProductKind.Bagasse);

    /// <summary>Sugar made as a % of cane crushed.</summary>
    public decimal? Recovery => Percent(SugarTonnes);

    /// <summary>Tonnes of cane crushed for each tonne of sugar.</summary>
    public decimal? TcTs => SugarTonnes > 0m ? Math.Round(CaneCrushed / SugarTonnes, 2, MidpointRounding.AwayFromZero) : null;

    public decimal? MolassesPercent => Percent(MolassesTonnes);
    public decimal? BagassePercent => Percent(BagasseTonnes);

    /// <summary>Whether submitting receives anything into stock.</summary>
    public bool ReceivesStock => _outputs.Any(o => o.ItemId is not null && o.WarehouseId is not null);

    public static DailyMillReport Create(Guid companyId, MillReportDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var report = new DailyMillReport(companyId, details.Date);
        report.Apply(details);
        return report;
    }

    /// <summary>The cane received and in the yard at the start, worked out again when a draft is submitted (tickets and reports may have changed since).</summary>
    public void Restate(decimal caneReceived, decimal openingYard)
    {
        if (DocStatus != DocStatus.Draft)
        {
            throw new DomainException("document.not_draft", $"{Name} is {DocStatus.ToString().ToLowerInvariant()}: only a draft is worked out again.");
        }

        Yard(caneReceived, openingYard, CaneCrushed);
    }

    public void RecordReceipt(Guid entryId, string number)
    {
        StockEntryId = entryId;
        StockEntryNumber = number;
    }

    private void Apply(MillReportDetails d)
    {
        ArgumentNullException.ThrowIfNull(d.Season);
        if (d.Season.CompanyId != CompanyId)
        {
            throw new DomainException("sugar.season", "Choose a crushing season of this company.");
        }

        d.Season.EnsureCrushingOn(d.Date, d.Campaign);
        if (d.CaneCrushed < 0m)
        {
            throw new DomainException("sugar.crushed", "Cane crushed cannot be negative.");
        }

        if (d.HoursCrushed is < 0m or > 24m)
        {
            throw new DomainException("sugar.hours", "Give the hours crushed, from 0 to 24.");
        }

        if (d.CaneCrushed > 0m && d.HoursCrushed == 0m)
        {
            throw new DomainException("sugar.hours", "Give the hours the mill crushed.");
        }

        var stoppages = (d.Stoppages ?? []).ToList();
        if (stoppages.Any(s => s.Hours is <= 0m or > 24m))
        {
            throw new DomainException("sugar.stoppage", "Give each stoppage's hours, more than 0.");
        }

        if (d.HoursCrushed + stoppages.Sum(s => s.Hours) > 24m)
        {
            throw new DomainException("sugar.stoppage", $"Hours crushed and stopped come to {d.HoursCrushed + stoppages.Sum(s => s.Hours):0.##}: a day has 24.");
        }

        if (d.PolPercentCane is < 0m or > 30m || d.Purity is < 0m or > 100m || d.FibrePercent is < 0m or > 40m)
        {
            throw new DomainException("sugar.laboratory", "Give pol % cane from 0 to 30, purity from 0 to 100 and fibre % cane from 0 to 40.");
        }

        var outputs = (d.Outputs ?? []).ToList();
        if (outputs.Any(o => o.Qty <= 0m))
        {
            throw new DomainException("sugar.output", "Give the quantity made of each product, more than 0.");
        }

        if (outputs.GroupBy(o => o.ProductId).Any(g => g.Count() > 1))
        {
            throw new DomainException("sugar.output", "Give each product once.");
        }

        SeasonId = d.Season.Id;
        CampaignId = d.Season.CampaignId;
        HoursCrushed = Math.Round(d.HoursCrushed, 2, MidpointRounding.AwayFromZero);
        Yard(d.CaneReceived, d.OpeningYard, d.CaneCrushed);
        _stoppages = stoppages.Select(s => s with { Hours = Math.Round(s.Hours, 2, MidpointRounding.AwayFromZero), Remark = Text.Optional(s.Remark, 140) }).ToList();
        PolPercentCane = Round(d.PolPercentCane, 2);
        Purity = Round(d.Purity, 2);
        FibrePercent = Round(d.FibrePercent, 2);
        _outputs = outputs.Select(o => o with { Qty = Math.Round(o.Qty, 3, MidpointRounding.AwayFromZero) }).ToList();
        if (SugarTonnes > CaneCrushed && CaneCrushed > 0m)
        {
            throw new DomainException("sugar.output", "More sugar than cane crushed: check the bags and their weight.");
        }

        Remark = Text.Optional(d.Remark, 300);
    }

    private void Yard(decimal received, decimal opening, decimal crushed)
    {
        if (received < 0m || opening < 0m)
        {
            throw new DomainException("sugar.yard", "Cane received and in the yard cannot be negative.");
        }

        var closing = opening + received - crushed;
        if (closing < 0m)
        {
            throw new DomainException("sugar.yard",
                $"{crushed:0.###} t crushed is more than the {opening + received:0.###} t there was: {opening:0.###} t in the yard and {received:0.###} t received.");
        }

        CaneReceived = Math.Round(received, 3, MidpointRounding.AwayFromZero);
        OpeningYard = Math.Round(opening, 3, MidpointRounding.AwayFromZero);
        CaneCrushed = Math.Round(crushed, 3, MidpointRounding.AwayFromZero);
        ClosingYard = Math.Round(closing, 3, MidpointRounding.AwayFromZero);
    }

    private decimal Tonnes(ProductKind kind) => _outputs.Where(o => o.Kind == kind).Sum(o => o.Tonnes);

    private decimal? Percent(decimal tonnes) => CaneCrushed > 0m ? Math.Round(tonnes / CaneCrushed * 100m, 2, MidpointRounding.AwayFromZero) : null;

    private static decimal? Round(decimal? value, int digits) => value is { } v ? Math.Round(v, digits, MidpointRounding.AwayFromZero) : null;
}
