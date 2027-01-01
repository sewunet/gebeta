using Gebeta.SharedKernel;

namespace Gebeta.Sugar.Domain;

public enum GrowerKind
{
    /// <summary>A farmer with a contract of their own.</summary>
    Individual,

    /// <summary>A cooperative of outgrowers: it can be paid for its members and takes a levy on their cane.</summary>
    Cooperative,
}

/// <param name="LevyPerTonne">A cooperative's levy on each tonne its members deliver.</param>
/// <param name="PayToCooperative">A member whose net is paid to the cooperative's bank account.</param>
public sealed record GrowerDetails(string Code, GrowerKind Kind, Guid? CooperativeId, decimal? LevyPerTonne, bool PayToCooperative, string? ContractNumber,
    DateOnly? ContractDate, decimal? LandHa, string? Village, string? BankName, string? BankAccount, string? Remark);

/// <summary>
/// An outgrower (docs/modules/sugar.md): a farmer or cooperative growing cane on their own land under contract with the factory. The grower is a Core supplier;
/// Sugar keeps the contract, the cooperative, the bank account and the land. The name, TIN and whether withholding applies are Core's, copied here.
/// </summary>
public sealed class Grower : Entity, IAudited
{
    private Grower()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private init; }

    /// <summary>The Core party (a supplier).</summary>
    public Guid PartyId { get; private init; }

    public string Code { get; private set; }
    public string Name { get; private set; }
    public string? Tin { get; private set; }
    public bool IsSubjectToWithholding { get; private set; } = true;
    public GrowerKind Kind { get; private set; }
    public Guid? CooperativeId { get; private set; }
    public decimal LevyPerTonne { get; private set; }
    public bool PayToCooperative { get; private set; }
    public string? ContractNumber { get; private set; }
    public DateOnly? ContractDate { get; private set; }
    public decimal? LandHa { get; private set; }
    public string? Village { get; private set; }
    public string? BankName { get; private set; }
    public string? BankAccount { get; private set; }
    public string? Remark { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Grower Create(Guid companyId, Guid partyId, string name, string? tin, bool subjectToWithholding, GrowerDetails details, Grower? cooperative)
    {
        var grower = new Grower { CompanyId = companyId, PartyId = partyId };
        grower.Refresh(name, tin, subjectToWithholding);
        grower.Update(details, cooperative, true);
        return grower;
    }

    /// <summary>The supplier's name, TIN and withholding as Core has them now.</summary>
    public void Refresh(string name, string? tin, bool subjectToWithholding)
    {
        Name = Text.Required(name, 140, "sugar.grower_name", "The supplier has no name.");
        Tin = Text.Optional(tin, 20);
        IsSubjectToWithholding = subjectToWithholding;
    }

    public void Update(GrowerDetails details, Grower? cooperative, bool isActive)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (details.CooperativeId is { } coopId)
        {
            if (details.Kind == GrowerKind.Cooperative)
            {
                throw new DomainException("sugar.cooperative", "A cooperative is not a member of another cooperative.");
            }

            if (cooperative is null || cooperative.Id != coopId || cooperative.Id == Id || cooperative.CompanyId != CompanyId || cooperative.Kind != GrowerKind.Cooperative)
            {
                throw new DomainException("sugar.cooperative", "Choose a cooperative of this company.");
            }
        }

        if (details.PayToCooperative && details.CooperativeId is null)
        {
            throw new DomainException("sugar.cooperative", "Only a member of a cooperative can be paid through it.");
        }

        if (details.LevyPerTonne is < 0m || (details.LevyPerTonne > 0m && details.Kind != GrowerKind.Cooperative))
        {
            throw new DomainException("sugar.levy", "A levy per tonne is set on a cooperative, and it cannot be negative.");
        }

        if (details.LandHa is <= 0m or > 100_000m)
        {
            throw new DomainException("sugar.land", "Give the land under contract in hectares (more than 0).");
        }

        Code = Text.Code(details.Code, "sugar.grower_code", "Give the grower a code.");
        Kind = details.Kind;
        CooperativeId = details.CooperativeId;
        LevyPerTonne = details.Kind == GrowerKind.Cooperative ? Rounding.ToCurrency(details.LevyPerTonne ?? 0m) : 0m;
        PayToCooperative = details.PayToCooperative;
        ContractNumber = Text.Optional(details.ContractNumber, 60);
        ContractDate = details.ContractDate;
        LandHa = details.LandHa is { } land ? Math.Round(land, 2, MidpointRounding.AwayFromZero) : null;
        Village = Text.Optional(details.Village, 140);
        BankName = Text.Optional(details.BankName, 140);
        BankAccount = Text.Optional(details.BankAccount, 40);
        Remark = Text.Optional(details.Remark, 300);
        IsActive = isActive;
    }
}

/// <summary>What a tonne of outgrower cane is paid, and what the factory's cutting and haulage cost the grower.</summary>
/// <param name="BasePol">The pol the price is for; null for no quality adjustment.</param>
/// <param name="PremiumPerPoint">Birr per tonne for each point of pol above the base.</param>
/// <param name="DeductionPerPoint">Birr per tonne for each point of pol below the base.</param>
public sealed record PriceTerms(decimal PricePerTonne, decimal? BasePol, decimal PremiumPerPoint, decimal DeductionPerPoint, decimal CuttingPerTonne, decimal HaulagePerTonne);

/// <summary>
/// The cane price of a campaign from a day on (docs/modules/sugar.md). A load is paid at the price in force on the day it was weighed; a campaign can have
/// its price revised during the season with a new one from a later day.
/// </summary>
public sealed class CanePrice : Entity, IAudited
{
    private CanePrice()
    {
    }

    public Guid CompanyId { get; private init; }
    public Guid CampaignId { get; private init; }
    public DateOnly EffectiveFrom { get; private set; }
    public decimal PricePerTonne { get; private set; }
    public decimal? BasePol { get; private set; }
    public decimal PremiumPerPoint { get; private set; }
    public decimal DeductionPerPoint { get; private set; }
    public decimal CuttingPerTonne { get; private set; }
    public decimal HaulagePerTonne { get; private set; }
    public string? Remark { get; private set; }

    public PriceTerms Terms => new(PricePerTonne, BasePol, PremiumPerPoint, DeductionPerPoint, CuttingPerTonne, HaulagePerTonne);

    public static CanePrice Create(Campaign campaign, DateOnly effectiveFrom, PriceTerms terms, string? remark)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        var price = new CanePrice { CompanyId = campaign.CompanyId, CampaignId = campaign.Id };
        price.Update(campaign, effectiveFrom, terms, remark);
        return price;
    }

    public void Update(Campaign campaign, DateOnly effectiveFrom, PriceTerms terms, string? remark)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        ArgumentNullException.ThrowIfNull(terms);
        if (campaign.Id != CampaignId)
        {
            throw new DomainException("sugar.campaign", "A cane price stays with its campaign.");
        }

        if (!campaign.Covers(effectiveFrom))
        {
            throw new DomainException("sugar.price_date", $"The price starts within campaign {campaign.Name}: {campaign.StartsOn:yyyy-MM-dd} to {campaign.EndsOn:yyyy-MM-dd}.");
        }

        if (terms.PricePerTonne <= 0m)
        {
            throw new DomainException("sugar.price", "Give the price of a tonne of cane.");
        }

        if (terms.PremiumPerPoint < 0m || terms.DeductionPerPoint < 0m || terms.CuttingPerTonne < 0m || terms.HaulagePerTonne < 0m)
        {
            throw new DomainException("sugar.rate", "A rate cannot be negative.");
        }

        if (terms.BasePol is < 1m or > 30m)
        {
            throw new DomainException("sugar.pol", "Give the base pol in percent, from 1 to 30.");
        }

        EffectiveFrom = effectiveFrom;
        PricePerTonne = Rounding.ToCurrency(terms.PricePerTonne);
        BasePol = terms.BasePol is { } pol ? Math.Round(pol, 2, MidpointRounding.AwayFromZero) : null;
        PremiumPerPoint = BasePol is null ? 0m : Rounding.ToCurrency(terms.PremiumPerPoint);
        DeductionPerPoint = BasePol is null ? 0m : Rounding.ToCurrency(terms.DeductionPerPoint);
        CuttingPerTonne = Rounding.ToCurrency(terms.CuttingPerTonne);
        HaulagePerTonne = Rounding.ToCurrency(terms.HaulagePerTonne);
        Remark = Text.Optional(remark, 300);
    }

    /// <summary>The price in force on a day: the latest that started by then.</summary>
    public static CanePrice? On(IEnumerable<CanePrice> prices, DateOnly date) =>
        prices.Where(p => p.EffectiveFrom <= date).OrderByDescending(p => p.EffectiveFrom).FirstOrDefault();
}

public enum AdvanceKind
{
    Cash,

    /// <summary>Fertiliser, seed cane or other inputs handed to the grower.</summary>
    Inputs,

    /// <summary>What a cane payment could not cover (the services charged were more than the cane): owed until the next payment.</summary>
    CarriedForward,
}

/// <summary>
/// An advance to an outgrower before harvest (docs/modules/sugar.md), in cash or in inputs, recovered from their cane payments; or what a payment run carried
/// forward. Submitting posts it (Dr grower advances, Cr the account it was paid from); cane payment runs recover it, oldest first.
/// </summary>
public sealed class GrowerAdvance : DocumentBase
{
    private GrowerAdvance()
    {
        GrowerCode = string.Empty;
        GrowerName = string.Empty;
        Description = string.Empty;
    }

    private GrowerAdvance(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        GrowerCode = string.Empty;
        GrowerName = string.Empty;
        Description = string.Empty;
    }

    public override string DocumentType => "Grower Advance";

    public Guid GrowerId { get; private set; }
    public string GrowerCode { get; private set; }
    public string GrowerName { get; private set; }
    public AdvanceKind Kind { get; private set; }
    public string Description { get; private set; }
    public decimal Amount { get; private set; }

    /// <summary>The account credited: the cash or bank account it was paid from, or the account of the inputs. None for an amount carried forward.</summary>
    public string? PaidFromAccount { get; private set; }

    public decimal Recovered { get; private set; }

    /// <summary>The payment run that carried the amount forward.</summary>
    public Guid? FromRunId { get; private set; }

    public decimal Balance => Amount - Recovered;

    public static GrowerAdvance Create(Grower grower, DateOnly date, AdvanceKind kind, string description, decimal amount, string? paidFromAccount)
    {
        ArgumentNullException.ThrowIfNull(grower);
        if (kind == AdvanceKind.CarriedForward)
        {
            throw new DomainException("sugar.advance_kind", "An amount is carried forward by a cane payment run, not by hand.");
        }

        if (!grower.IsActive)
        {
            throw new DomainException("sugar.grower", $"{grower.Name} is not active.");
        }

        return Build(grower, date, kind, description, amount, Text.Required(paidFromAccount, 20, "sugar.advance_account", "Give the account the advance was paid from."), null);
    }

    /// <summary>What a run could not cover, owed by the grower from the run's date.</summary>
    public static GrowerAdvance CarryForward(Grower grower, DateOnly date, decimal amount, Guid runId, string runNumber) =>
        Build(grower, date, AdvanceKind.CarriedForward, $"Carried forward from {runNumber}", amount, null, runId);

    private static GrowerAdvance Build(Grower grower, DateOnly date, AdvanceKind kind, string description, decimal amount, string? account, Guid? runId)
    {
        if (amount <= 0m)
        {
            throw new DomainException("sugar.advance_amount", "Give the amount of the advance.");
        }

        return new GrowerAdvance(grower.CompanyId, date)
        {
            GrowerId = grower.Id, GrowerCode = grower.Code, GrowerName = grower.Name, Kind = kind,
            Description = Text.Required(description, 300, "sugar.advance_description", "Say what the advance was for."), Amount = Rounding.ToCurrency(amount),
            PaidFromAccount = account, FromRunId = runId,
        };
    }

    public void Recover(decimal amount)
    {
        if (DocStatus != DocStatus.Submitted || amount <= 0m || amount > Balance)
        {
            throw new DomainException("sugar.advance_recovery", $"{Name} has {Balance:N2} left to recover.");
        }

        Recovered += amount;
    }

    public void Unrecover(decimal amount)
    {
        if (amount <= 0m || amount > Recovered)
        {
            throw new DomainException("sugar.advance_recovery", $"{Name} had {Recovered:N2} recovered.");
        }

        Recovered -= amount;
    }

    /// <summary>An advance partly recovered stays: cancel the payment runs that recovered it first.</summary>
    public void EnsureCancellable()
    {
        if (Recovered > 0m)
        {
            throw new DomainException("sugar.advance_recovered", $"{Recovered:N2} of {Name} was recovered from cane payments: cancel those runs first.");
        }
    }
}

/// <summary>A load of outgrower cane to pay, at the terms in force on the day it was weighed.</summary>
public sealed record LoadToPay(Guid TicketId, decimal Tonnes, decimal? Pol, bool FactoryCut, bool FactoryHauled, PriceTerms Terms);

/// <summary>An advance still to recover, oldest first.</summary>
public sealed record AdvanceOwed(Guid AdvanceId, decimal Balance);

/// <summary>The withholding on supplies of goods: the rate above the threshold, and the higher rate for a supplier without a TIN.</summary>
public sealed record WithholdingTerms(decimal RatePercent, decimal GoodsThreshold, decimal NoTinRatePercent)
{
    /// <summary>Income Tax Proclamation 979/2016 as amended by 1395/2025, as Accounting applies it by default: 3% on goods above 20,000 birr, 30% without a TIN.</summary>
    public static WithholdingTerms EthiopianDefault { get; } = new(3m, 20_000m, 30m);
}

public sealed record AdvanceRecovery(Guid AdvanceId, decimal Amount);

/// <summary>
/// One grower in a cane payment run: what their cane is worth and what is taken off it.
/// Net = gross − charges (cutting, haulage, services) − levy − withholding − advances recovered, and never below zero: what is left over is carried forward.
/// </summary>
public sealed record PaymentLine(
    Guid GrowerId, string GrowerCode, string GrowerName, string? Tin, Guid? CooperativeId, string? CooperativeName, string PayTo, string? BankName, string? BankAccount,
    int Loads, decimal Tonnes, decimal CaneValue, decimal Quality, decimal Gross, decimal Cutting, decimal Haulage, decimal Services, decimal Levy,
    decimal WithholdingRatePercent, decimal Withholding, decimal AdvancesRecovered, decimal CarriedForward, decimal Net,
    IReadOnlyList<Guid> TicketIds, IReadOnlyList<Guid> CardIds, IReadOnlyList<AdvanceRecovery> Recoveries)
{
    public decimal Charges => Cutting + Haulage + Services;
}

/// <summary>The money rules of a cane payment, kept apart so they can be tested on their own.</summary>
public static class CanePayment
{
    public static PaymentLine Calculate(Grower grower, Grower? cooperative, IReadOnlyList<LoadToPay> loads, IReadOnlyList<(Guid CardId, decimal Cost)> services,
        IReadOnlyList<AdvanceOwed> advances, WithholdingTerms withholding)
    {
        ArgumentNullException.ThrowIfNull(grower);
        ArgumentNullException.ThrowIfNull(loads);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(advances);
        ArgumentNullException.ThrowIfNull(withholding);
        decimal tonnes = 0m, value = 0m, quality = 0m, cutting = 0m, haulage = 0m;
        foreach (var load in loads)
        {
            tonnes += load.Tonnes;
            value += Rounding.ToCurrency(load.Tonnes * load.Terms.PricePerTonne);
            if (load.Pol is { } pol && load.Terms.BasePol is { } basePol && pol != basePol)
            {
                var perPoint = pol > basePol ? load.Terms.PremiumPerPoint : -load.Terms.DeductionPerPoint;
                quality += Rounding.ToCurrency(load.Tonnes * Math.Abs(pol - basePol) * perPoint);
            }

            cutting += load.FactoryCut ? Rounding.ToCurrency(load.Tonnes * load.Terms.CuttingPerTonne) : 0m;
            haulage += load.FactoryHauled ? Rounding.ToCurrency(load.Tonnes * load.Terms.HaulagePerTonne) : 0m;
        }

        var gross = Math.Max(0m, value + quality);
        var serviceCost = services.Sum(s => s.Cost);
        var levy = cooperative is { LevyPerTonne: > 0m } coop ? Rounding.ToCurrency(tonnes * coop.LevyPerTonne) : 0m;

        // Withholding on the cane as a supply of goods, on the whole of it once above the threshold (as Accounting does on a purchase invoice).
        var rate = !grower.IsSubjectToWithholding || gross <= withholding.GoodsThreshold ? 0m
            : string.IsNullOrWhiteSpace(grower.Tin) ? withholding.NoTinRatePercent : withholding.RatePercent;
        var withheld = Rounding.ToCurrency(gross * rate / 100m);

        var left = gross - cutting - haulage - serviceCost - levy - withheld;
        var recoveries = new List<AdvanceRecovery>();
        foreach (var advance in advances.Where(a => a.Balance > 0m))
        {
            if (left <= 0m)
            {
                break;
            }

            var take = Math.Min(advance.Balance, left);
            recoveries.Add(new AdvanceRecovery(advance.AdvanceId, take));
            left -= take;
        }

        var carried = left < 0m ? -left : 0m;
        var payTo = grower.PayToCooperative && cooperative is not null ? cooperative : grower;
        return new PaymentLine(grower.Id, grower.Code, grower.Name, grower.Tin, cooperative?.Id, cooperative?.Name, payTo.Name, payTo.BankName, payTo.BankAccount,
            loads.Count, tonnes, value, quality, gross, cutting, haulage, serviceCost, levy, rate, withheld, recoveries.Sum(r => r.Amount), carried, Math.Max(0m, left),
            loads.Select(l => l.TicketId).ToList(), services.Select(s => s.CardId).ToList(), recoveries);
    }
}

/// <summary>
/// A cane payment run (docs/modules/sugar.md): every outgrower's cane weighed up to a day and not yet paid, with the services, levy, withholding and advances
/// taken off. Submitting marks the loads and services paid, recovers the advances and posts the run; recording the payment posts the money leaving the bank.
/// </summary>
public sealed class CanePaymentRun : DocumentBase
{
    private List<PaymentLine> _lines = [];

    private CanePaymentRun()
    {
        CampaignName = string.Empty;
    }

    private CanePaymentRun(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        CampaignName = string.Empty;
    }

    public override string DocumentType => "Cane Payment Run";

    public Guid CampaignId { get; private set; }
    public string CampaignName { get; private set; }

    /// <summary>Loads weighed and services done up to this day are paid.</summary>
    public DateOnly PeriodTo { get; private set; }

    public string? Remark { get; private set; }
    public IReadOnlyList<PaymentLine> Lines => _lines;

    public DateOnly? PaidOn { get; private set; }

    /// <summary>The payment's own journal, apart from the run's.</summary>
    public Guid? PaymentId { get; private set; }

    public string? PaidFromAccount { get; private set; }
    public string? PaymentReference { get; private set; }

    public decimal Tonnes => _lines.Sum(l => l.Tonnes);
    public decimal Gross => _lines.Sum(l => l.Gross);
    public decimal Charges => _lines.Sum(l => l.Charges);
    public decimal Levy => _lines.Sum(l => l.Levy);
    public decimal Withholding => _lines.Sum(l => l.Withholding);
    public decimal AdvancesRecovered => _lines.Sum(l => l.AdvancesRecovered);
    public decimal CarriedForward => _lines.Sum(l => l.CarriedForward);
    public decimal Net => _lines.Sum(l => l.Net);

    public static CanePaymentRun Create(Guid companyId, Campaign campaign, DateOnly periodTo, DateOnly date, IReadOnlyList<PaymentLine> lines, string? remark)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        ArgumentNullException.ThrowIfNull(lines);
        if (campaign.CompanyId != companyId)
        {
            throw new DomainException("sugar.campaign", "Choose a campaign of this company.");
        }

        if (periodTo > date)
        {
            throw new DomainException("sugar.period", "The run pays cane weighed up to its own date at the latest.");
        }

        if (lines.Count == 0)
        {
            throw new DomainException("sugar.nothing_to_pay", $"No outgrower cane weighed up to {periodTo:yyyy-MM-dd} is still to pay.");
        }

        return new CanePaymentRun(companyId, date)
        {
            CampaignId = campaign.Id, CampaignName = campaign.Name, PeriodTo = periodTo, _lines = lines.OrderBy(l => l.GrowerCode, StringComparer.Ordinal).ToList(),
            Remark = Text.Optional(remark, 300),
        };
    }

    /// <summary>The run worked out again at submitting, so it pays what is still unpaid then.</summary>
    public void Recalculate(IReadOnlyList<PaymentLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (DocStatus != DocStatus.Draft)
        {
            throw new DomainException("sugar.run_not_draft", "Only a draft run is worked out again.");
        }

        if (lines.Count == 0)
        {
            throw new DomainException("sugar.nothing_to_pay", $"No outgrower cane weighed up to {PeriodTo:yyyy-MM-dd} is still to pay.");
        }

        _lines = lines.OrderBy(l => l.GrowerCode, StringComparer.Ordinal).ToList();
    }

    public void RecordPayment(DateOnly paidOn, string account, string? reference)
    {
        if (DocStatus != DocStatus.Submitted || PaidOn is not null)
        {
            throw new DomainException("sugar.run_paid", PaidOn is null ? "Submit the run before recording its payment." : $"{Name} was paid on {PaidOn:yyyy-MM-dd}.");
        }

        if (paidOn < PostingDate)
        {
            throw new DomainException("sugar.paid_on", $"The money is paid on or after the run's date, {PostingDate:yyyy-MM-dd}.");
        }

        PaidOn = paidOn;
        PaymentId = Guid.CreateVersion7();
        PaidFromAccount = Text.Required(account, 20, "sugar.paid_from", "Give the bank account the money was paid from.");
        PaymentReference = Text.Optional(reference, 60);
    }
}
