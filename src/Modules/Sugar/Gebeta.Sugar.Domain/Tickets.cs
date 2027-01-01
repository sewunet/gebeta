using Gebeta.SharedKernel;

namespace Gebeta.Sugar.Domain;

public enum HarvestMethod
{
    /// <summary>Burnt to clear the trash, then cut by hand: the usual way.</summary>
    BurntManual,
    GreenManual,
    Mechanical,
}

/// <summary>Who hauled the load: an estate machine, or a hired truck by its plate.</summary>
public sealed record TicketDetails(CaneField Field, DateTimeOffset WeighedAt, HarvestMethod Method, DateTimeOffset? BurntAt, Machine? Haulage, string? TruckPlate,
    string? Trailer, string? Driver, decimal GrossKg, decimal TareKg, int StaleAfterHours, string? Remark, bool FactoryCut = false, bool FactoryHauled = false);

/// <summary>
/// A weighbridge ticket (docs/modules/sugar.md): one load of cane from a field, weighed gross and tare. Submitting adds the net tonnes to the field's crop and, with
/// the first load, starts its harvest.
/// </summary>
public sealed class WeighbridgeTicket : DocumentBase
{
    /// <summary>The time the estate keeps: East Africa Time, three hours ahead of UTC all year.</summary>
    public static readonly TimeSpan AddisAbaba = TimeSpan.FromHours(3);

    private WeighbridgeTicket()
    {
        FieldNumber = string.Empty;
    }

    private WeighbridgeTicket(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        FieldNumber = string.Empty;
    }

    public override string DocumentType => "Weighbridge Ticket";

    public Guid FieldId { get; private set; }
    public string FieldNumber { get; private set; }
    public Guid CropId { get; private set; }
    public DateTimeOffset WeighedAt { get; private set; }
    public HarvestMethod Method { get; private set; }
    public DateTimeOffset? BurntAt { get; private set; }
    public Guid? HaulageMachineId { get; private set; }

    /// <summary>The estate machine's code, or the hired truck's plate.</summary>
    public string? Haulage { get; private set; }

    public string? Trailer { get; private set; }
    public string? Driver { get; private set; }
    public decimal GrossKg { get; private set; }
    public decimal TareKg { get; private set; }
    public int StaleAfterHours { get; private set; }
    public string? Remark { get; private set; }

    /// <summary>The outgrower whose cane it is; null for the estate's own.</summary>
    public Guid? GrowerId { get; private set; }

    /// <summary>Outgrower cane cut by the factory's gangs or harvesters: charged per tonne.</summary>
    public bool FactoryCut { get; private set; }

    /// <summary>Outgrower cane hauled by the factory's trucks: charged per tonne.</summary>
    public bool FactoryHauled { get; private set; }

    /// <summary>The sucrose in the cane in percent, as the factory's laboratory reports it for the load; the cane price is adjusted by it.</summary>
    public decimal? Pol { get; private set; }

    /// <summary>The cane payment run that paid the grower for the load.</summary>
    public Guid? PaymentRunId { get; private set; }

    public decimal NetKg => GrossKg - TareKg;
    public decimal NetTonnes => Math.Round(NetKg / 1000m, 3, MidpointRounding.AwayFromZero);

    /// <summary>Hours from burning to weighing.</summary>
    public decimal? HoursSinceBurn => BurntAt is { } burnt ? Math.Round((decimal)(WeighedAt - burnt).TotalHours, 1, MidpointRounding.AwayFromZero) : null;

    /// <summary>Burnt cane weighed too long after burning has lost sucrose.</summary>
    public bool IsStale => HoursSinceBurn is { } hours && hours > StaleAfterHours;

    public static WeighbridgeTicket Create(TicketDetails d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var field = d.Field;
        var weighedOn = DateOnly.FromDateTime(d.WeighedAt.ToOffset(AddisAbaba).DateTime);
        var crop = field.CropOn(weighedOn) is { Status: CropStatus.Growing or CropStatus.Harvesting } c
            ? c
            : throw new DomainException("sugar.no_crop", $"Field {field.Number} has no crop growing or being harvested on {weighedOn:yyyy-MM-dd}.");
        if (d.TareKg <= 0m || d.GrossKg <= d.TareKg)
        {
            throw new DomainException("sugar.weights", "Give the gross and the tare weight in kg: the gross is more than the tare.");
        }

        if (d.GrossKg - d.TareKg > 120_000m)
        {
            throw new DomainException("sugar.weights", "A load of more than 120 tonnes is a mistake in the weights.");
        }

        DateTimeOffset? burntAt = null;
        if (d.Method == HarvestMethod.BurntManual)
        {
            if (d.BurntAt is not { } burnt)
            {
                throw new DomainException("sugar.burnt_at", "Give when the cane was burnt.");
            }

            if (burnt > d.WeighedAt || d.WeighedAt - burnt > TimeSpan.FromDays(30))
            {
                throw new DomainException("sugar.burnt_at", "The cane was burnt before it was weighed, and at most 30 days before.");
            }

            burntAt = burnt;
        }

        if (d.Haulage is { } machine && (machine.CompanyId != field.CompanyId || !machine.IsActive))
        {
            throw new DomainException("sugar.machine", "Choose a machine of this company that is in use.");
        }

        return new WeighbridgeTicket(field.CompanyId, weighedOn)
        {
            FieldId = field.Id, FieldNumber = field.Number, CropId = crop.Id, WeighedAt = d.WeighedAt.ToUniversalTime(), Method = d.Method, BurntAt = burntAt?.ToUniversalTime(),
            HaulageMachineId = d.Haulage?.Id, Haulage = d.Haulage?.Code ?? Text.Optional(d.TruckPlate, 20)?.ToUpperInvariant(), Trailer = Text.Optional(d.Trailer, 30),
            Driver = Text.Optional(d.Driver, 140), GrossKg = Math.Round(d.GrossKg, 0, MidpointRounding.AwayFromZero),
            TareKg = Math.Round(d.TareKg, 0, MidpointRounding.AwayFromZero), StaleAfterHours = d.StaleAfterHours, Remark = Text.Optional(d.Remark, 300),
            GrowerId = crop.GrowerId, FactoryCut = crop.GrowerId is not null && d.FactoryCut, FactoryHauled = crop.GrowerId is not null && d.FactoryHauled,
        };
    }

    /// <summary>The laboratory's pol for the load: on a draft or a submitted ticket, until the grower is paid for it.</summary>
    public void RecordPol(decimal? pol)
    {
        if (DocStatus == DocStatus.Cancelled || PaymentRunId is not null)
        {
            throw new DomainException("sugar.ticket_paid", $"{Name ?? "The ticket"} is {(PaymentRunId is not null ? "paid" : "cancelled")}: its pol cannot change.");
        }

        if (pol is < 1m or > 30m)
        {
            throw new DomainException("sugar.pol", "Give the pol in percent, from 1 to 30.");
        }

        Pol = pol is { } p ? Math.Round(p, 2, MidpointRounding.AwayFromZero) : null;
    }

    public void PayIn(Guid runId)
    {
        if (GrowerId is null || DocStatus != DocStatus.Submitted || PaymentRunId is not null)
        {
            throw new DomainException("sugar.ticket_paid", $"{Name} is not outgrower cane still to pay.");
        }

        PaymentRunId = runId;
    }

    public void Unpay(Guid runId)
    {
        if (PaymentRunId == runId)
        {
            PaymentRunId = null;
        }
    }
}

public interface ISugarRepository
{
    Task<IReadOnlyList<Campaign>> CampaignsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<Campaign?> GetCampaignAsync(Guid id, CancellationToken cancellationToken);
    void Add(Campaign campaign);

    Task<IReadOnlyList<FarmSection>> SectionsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<FarmSection?> GetSectionAsync(Guid id, CancellationToken cancellationToken);
    void Add(FarmSection section);

    Task<IReadOnlyList<Variety>> VarietiesAsync(Guid companyId, CancellationToken cancellationToken);
    Task<Variety?> GetVarietyAsync(Guid id, CancellationToken cancellationToken);
    void Add(Variety variety);

    Task<IReadOnlyList<FieldOperation>> OperationsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<FieldOperation?> GetOperationAsync(Guid id, CancellationToken cancellationToken);
    void Add(FieldOperation operation);

    Task<IReadOnlyList<Machine>> MachinesAsync(Guid companyId, CancellationToken cancellationToken);
    Task<Machine?> GetMachineAsync(Guid id, CancellationToken cancellationToken);
    void Add(Machine machine);

    Task<SugarSettings?> GetSettingsAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(SugarSettings settings);

    /// <summary>Whether a code (or number) is taken by another record of the same kind in the company.</summary>
    Task<bool> CodeTakenAsync<T>(Guid companyId, string code, Guid? exceptId, CancellationToken cancellationToken)
        where T : Entity;

    Task<IReadOnlyList<CaneField>> FieldsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<CaneField?> GetFieldAsync(Guid id, CancellationToken cancellationToken);
    void Add(CaneField field);

    Task<FieldJobCard?> GetJobCardAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<FieldJobCard>> JobCardsAsync(Guid companyId, DateOnly? from, DateOnly? to, Guid? fieldId, CancellationToken cancellationToken);
    Task<IReadOnlyList<FieldJobCard>> SubmittedCardsOfMachineAsync(Guid machineId, CancellationToken cancellationToken);
    Task<IReadOnlyList<FieldJobCard>> SubmittedCardsOfCropsAsync(IReadOnlyCollection<Guid> cropIds, CancellationToken cancellationToken);
    void Add(FieldJobCard card);

    Task<WeighbridgeTicket?> GetTicketAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<WeighbridgeTicket>> TicketsAsync(Guid companyId, DateOnly? from, DateOnly? to, Guid? fieldId, CancellationToken cancellationToken);
    Task<IReadOnlyList<WeighbridgeTicket>> SubmittedTicketsOfCropAsync(Guid cropId, CancellationToken cancellationToken);
    void Add(WeighbridgeTicket ticket);

    Task<IReadOnlyList<Grower>> GrowersAsync(Guid companyId, CancellationToken cancellationToken);
    Task<Grower?> GetGrowerAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> PartyIsGrowerAsync(Guid companyId, Guid partyId, Guid? exceptId, CancellationToken cancellationToken);
    void Add(Grower grower);

    Task<IReadOnlyList<CanePrice>> PricesAsync(Guid companyId, CancellationToken cancellationToken);
    Task<CanePrice?> GetPriceAsync(Guid id, CancellationToken cancellationToken);
    void Add(CanePrice price);

    Task<GrowerAdvance?> GetAdvanceAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<GrowerAdvance>> AdvancesAsync(Guid companyId, Guid? growerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<GrowerAdvance>> AdvancesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    void Add(GrowerAdvance advance);

    /// <summary>Submitted outgrower loads weighed up to a day and not paid yet.</summary>
    Task<IReadOnlyList<WeighbridgeTicket>> UnpaidGrowerTicketsAsync(Guid companyId, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Submitted job cards on outgrower plots, to charge, done up to a day and not charged yet.</summary>
    Task<IReadOnlyList<FieldJobCard>> UnchargedGrowerCardsAsync(Guid companyId, DateOnly to, CancellationToken cancellationToken);

    Task<IReadOnlyList<WeighbridgeTicket>> TicketsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    Task<IReadOnlyList<FieldJobCard>> JobCardsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<CanePaymentRun?> GetRunAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<CanePaymentRun>> RunsAsync(Guid companyId, Guid? campaignId, CancellationToken cancellationToken);
    void Add(CanePaymentRun run);

    Task<IReadOnlyList<MillProduct>> ProductsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<MillProduct?> GetProductAsync(Guid id, CancellationToken cancellationToken);
    void Add(MillProduct product);

    Task<IReadOnlyList<CrushingSeason>> SeasonsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<CrushingSeason?> GetSeasonAsync(Guid id, CancellationToken cancellationToken);
    Task<CrushingSeason?> SeasonOfCampaignAsync(Guid campaignId, CancellationToken cancellationToken);
    void Add(CrushingSeason season);

    Task<DailyMillReport?> GetMillReportAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<DailyMillReport>> MillReportsAsync(Guid companyId, Guid? seasonId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
    void Add(DailyMillReport report);

    /// <summary>Tonnes of cane on the submitted tickets of a day.</summary>
    Task<decimal> CaneReceivedAsync(Guid companyId, DateOnly date, CancellationToken cancellationToken);

    Task<SugarAllocation?> GetAllocationAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The allocations whose period overlaps from–to (all when both are null).</summary>
    Task<IReadOnlyList<SugarAllocation>> AllocationsAsync(Guid companyId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
    void Add(SugarAllocation allocation);

    Task<LoadingOrder?> GetLoadingOrderAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<LoadingOrder>> LoadingOrdersAsync(Guid companyId, Guid? allocationId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
    void Add(LoadingOrder order);

    Task<GatePass?> GetGatePassAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<GatePass>> GatePassesAsync(Guid companyId, Guid? loadingOrderId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
    void Add(GatePass pass);
}
