using Gebeta.SharedKernel;

namespace Gebeta.Sugar.Domain;

public enum IrrigationMethod
{
    Furrow,
    Sprinkler,
    Drip,
    Overhead,
    Rainfed,
    Other,
}

public enum CropStatus
{
    Growing,

    /// <summary>The first load has been weighed; the field is being cut.</summary>
    Harvesting,
    Harvested,

    /// <summary>Lost to fire, flood or disease before harvest.</summary>
    Abandoned,
}

/// <param name="NetHa">The area under cane: the gross area less roads, canals and drains.</param>
public sealed record FieldDetails(string Number, Guid SectionId, decimal GrossHa, decimal NetHa, string? SoilType, IrrigationMethod Irrigation, string? Canal,
    string? Village, decimal? Latitude, decimal? Longitude, string? Supervisor, string? Remark, Guid? CanalId = null);

/// <summary>
/// A cane field of the estate and its crops (docs/modules/sugar.md). The cane on it is its crop: plant cane (cycle 0), then a ratoon from the same stools after each
/// harvest. A field has at most one crop growing or being harvested. Job cards add their cost to the crop and weighbridge tickets its tonnes.
/// </summary>
public sealed class CaneField : Entity, IAudited
{
    /// <summary>Months are counted as the mean month of the Gregorian calendar.</summary>
    public const decimal DaysPerMonth = 30.4375m;

    private readonly List<Crop> _crops = [];

    private CaneField()
    {
        Number = string.Empty;
    }

    public Guid CompanyId { get; private init; }
    public string Number { get; private set; }
    public Guid SectionId { get; private set; }
    public decimal GrossHa { get; private set; }
    public decimal NetHa { get; private set; }
    public string? SoilType { get; private set; }
    public IrrigationMethod Irrigation { get; private set; }
    public string? Canal { get; private set; }

    /// <summary>The canal of the register that waters the field; <see cref="Canal"/> then holds its code.</summary>
    public Guid? CanalId { get; private set; }

    public string? Village { get; private set; }
    public decimal? Latitude { get; private set; }
    public decimal? Longitude { get; private set; }
    public string? Supervisor { get; private set; }
    public string? Remark { get; private set; }
    public bool IsActive { get; private set; } = true;

    /// <summary>The outgrower who owns the plot; null for the estate's own field.</summary>
    public Guid? GrowerId { get; private set; }

    public string? GrowerName { get; private set; }

    public IReadOnlyList<Crop> Crops => _crops;

    /// <summary>The crop growing or being harvested, if any.</summary>
    public Crop? CurrentCrop => _crops.FirstOrDefault(c => c.Status is CropStatus.Growing or CropStatus.Harvesting);

    /// <summary>The crop last started, whatever became of it.</summary>
    public Crop? LatestCrop => _crops.OrderByDescending(c => c.Cycle).ThenByDescending(c => c.StartedOn).FirstOrDefault();

    public static CaneField Create(Guid companyId, FieldDetails details)
    {
        var field = new CaneField { CompanyId = companyId };
        field.Update(details);
        return field;
    }

    public static string NormalizeNumber(string? number) => Text.Required(number, 30, "sugar.field_number", "Give the field number.").ToUpperInvariant();

    public void Update(FieldDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (details.GrossHa <= 0m || details.GrossHa > 2000m)
        {
            throw new DomainException("sugar.field_area", "Give the field's gross area in hectares (more than 0).");
        }

        if (details.NetHa <= 0m || details.NetHa > details.GrossHa)
        {
            throw new DomainException("sugar.field_net_area", "The net cane area is more than 0 and not more than the gross area.");
        }

        if (details.Latitude is < -90m or > 90m || details.Longitude is < -180m or > 180m)
        {
            throw new DomainException("sugar.field_location", "Give the latitude and longitude in degrees, such as 8.5412 and 39.2687.");
        }

        if (CurrentCrop is { } crop && crop.AreaHa > Math.Round(details.NetHa, 2, MidpointRounding.AwayFromZero))
        {
            throw new DomainException("sugar.field_net_area", $"The crop on the field covers {crop.AreaHa:0.##} ha: the net area cannot be less.");
        }

        Number = NormalizeNumber(details.Number);
        SectionId = details.SectionId;
        GrossHa = Math.Round(details.GrossHa, 2, MidpointRounding.AwayFromZero);
        NetHa = Math.Round(details.NetHa, 2, MidpointRounding.AwayFromZero);
        SoilType = Text.Optional(details.SoilType, 60);
        Irrigation = details.Irrigation;
        Canal = Text.Optional(details.Canal, 60);
        CanalId = details.CanalId;
        Village = Text.Optional(details.Village, 140);
        Latitude = details.Latitude is { } lat ? Math.Round(lat, 6, MidpointRounding.AwayFromZero) : null;
        Longitude = details.Longitude is { } lon ? Math.Round(lon, 6, MidpointRounding.AwayFromZero) : null;
        Supervisor = Text.Optional(details.Supervisor, 140);
        Remark = Text.Optional(details.Remark, 300);
    }

    /// <summary>
    /// Makes the field an outgrower's plot, or the estate's own (null). Each crop keeps the owner it was started under, so the owner can only change between crops.
    /// </summary>
    public void SetOwner(Grower? grower)
    {
        if (grower?.Id == GrowerId)
        {
            return;
        }

        if (CurrentCrop is { } crop)
        {
            throw new DomainException("sugar.field_in_crop", $"Field {Number} has {crop.Label} on it: change its owner after the harvest.");
        }

        if (grower is not null && (grower.CompanyId != CompanyId || !grower.IsActive))
        {
            throw new DomainException("sugar.grower", "Choose a grower of this company who is active.");
        }

        GrowerId = grower?.Id;
        GrowerName = grower?.Name;
    }

    /// <summary>The grower's name as Core has it now.</summary>
    internal void RenameGrower(string name) => GrowerName = name;

    public void SetActive(bool active)
    {
        if (!active && CurrentCrop is not null)
        {
            throw new DomainException("sugar.field_in_crop", $"Field {Number} has cane on it: finish the harvest or abandon the crop first.");
        }

        IsActive = active;
    }

    public Crop Crop(Guid cropId) =>
        _crops.FirstOrDefault(c => c.Id == cropId) ?? throw new DomainException("sugar.crop", $"That crop is not on field {Number}.");

    /// <summary>The crop that was on the field on <paramref name="date"/>: started by then and not yet harvested or abandoned.</summary>
    public Crop? CropOn(DateOnly date) =>
        _crops.Where(c => c.StartedOn <= date && (c.EndedOn is not { } end || end >= date)).OrderByDescending(c => c.StartedOn).FirstOrDefault();

    /// <summary>Plants cane on a field with nothing growing: cycle 0, plant cane.</summary>
    public Crop Plant(Variety variety, DateOnly plantedOn, decimal? areaHa, decimal? estimatedTch)
    {
        ArgumentNullException.ThrowIfNull(variety);
        EnsureOpen();
        if (variety.CompanyId != CompanyId || !variety.IsActive)
        {
            throw new DomainException("sugar.variety", "Choose a variety of this company that is in use.");
        }

        if (LatestCrop is { EndedOn: { } ended } && plantedOn < ended)
        {
            throw new DomainException("sugar.crop_date", $"The last crop on field {Number} ended on {ended:yyyy-MM-dd}: plant on or after that day.");
        }

        var crop = new Crop(Id, 0, variety, plantedOn, Area(areaHa), estimatedTch) { GrowerId = GrowerId };
        _crops.Add(crop);
        return crop;
    }

    /// <summary>Starts the next ratoon from the stools of the crop just harvested: same variety and area, cycle plus one.</summary>
    public Crop Ratoon(DateOnly? startedOn, decimal? estimatedTch)
    {
        EnsureOpen();
        if (LatestCrop is not { Status: CropStatus.Harvested } last)
        {
            throw new DomainException("sugar.no_harvest", $"Field {Number} has no harvested crop to ratoon: plant it instead.");
        }

        var start = startedOn ?? last.HarvestEndedOn!.Value;
        if (start < last.HarvestEndedOn!.Value)
        {
            throw new DomainException("sugar.crop_date", $"The harvest of field {Number} finished on {last.HarvestEndedOn:yyyy-MM-dd}: the ratoon starts on or after that day.");
        }

        var crop = new Crop(Id, last.Cycle + 1, last.VarietyId, last.VarietyCode, start, Math.Min(last.AreaHa, NetHa), estimatedTch ?? last.EstimatedTch) { GrowerId = GrowerId };
        _crops.Add(crop);
        return crop;
    }

    public Crop FinishHarvest(DateOnly endedOn, DateOnly? lastLoadOn)
    {
        var crop = CurrentCrop ?? throw new DomainException("sugar.no_crop", $"Field {Number} has no crop being harvested.");
        crop.FinishHarvest(endedOn, lastLoadOn);
        return crop;
    }

    /// <summary>Takes back the harvest last finished, while no new crop has started.</summary>
    public Crop ReopenHarvest()
    {
        if (CurrentCrop is { } current)
        {
            throw new DomainException("sugar.field_in_crop", $"Field {Number} already has {current.Label} on it.");
        }

        var crop = LatestCrop is { Status: CropStatus.Harvested } last ? last : throw new DomainException("sugar.not_harvested", $"Field {Number} has no harvest to take back.");
        crop.ReopenHarvest();
        return crop;
    }

    public Crop Abandon(DateOnly on, string reason)
    {
        var crop = CurrentCrop ?? throw new DomainException("sugar.no_crop", $"Field {Number} has no crop on it.");
        crop.Abandon(on, reason);
        return crop;
    }

    private void EnsureOpen()
    {
        if (!IsActive)
        {
            throw new DomainException("sugar.field_inactive", $"Field {Number} is not in use.");
        }

        if (CurrentCrop is { } current)
        {
            throw new DomainException("sugar.field_in_crop", $"Field {Number} already has {current.Label} on it.");
        }
    }

    private decimal Area(decimal? areaHa)
    {
        var area = Math.Round(areaHa ?? NetHa, 2, MidpointRounding.AwayFromZero);
        return area <= 0m || area > NetHa
            ? throw new DomainException("sugar.crop_area", $"The crop covers more than 0 and at most the {NetHa:0.##} ha net area of field {Number}.")
            : area;
    }
}

/// <summary>One crop on a field: plant cane or a ratoon, with what it cost and what it gave.</summary>
public sealed class Crop : Entity, IAudited
{
    private List<PlannedOperation> _plan = [];

    private Crop()
    {
        VarietyCode = string.Empty;
    }

    internal Crop(Guid fieldId, int cycle, Variety variety, DateOnly startedOn, decimal areaHa, decimal? estimatedTch)
        : this(fieldId, cycle, variety.Id, variety.Code, startedOn, areaHa, estimatedTch)
    {
    }

    internal Crop(Guid fieldId, int cycle, Guid varietyId, string varietyCode, DateOnly startedOn, decimal areaHa, decimal? estimatedTch)
    {
        if (estimatedTch is < 0m or > 400m)
        {
            throw new DomainException("sugar.tch", "Give the estimated yield in tonnes of cane per hectare, up to 400.");
        }

        FieldId = fieldId;
        Cycle = cycle;
        VarietyId = varietyId;
        VarietyCode = varietyCode;
        StartedOn = startedOn;
        AreaHa = areaHa;
        EstimatedTch = estimatedTch is { } e ? Math.Round(e, 2, MidpointRounding.AwayFromZero) : null;
    }

    public Guid FieldId { get; private init; }

    /// <summary>Changes to a crop show in its field's history.</summary>
    Guid? IAudited.HistoryOwnerId => FieldId;

    /// <summary>0 for plant cane, then 1, 2, 3… for each ratoon.</summary>
    public int Cycle { get; private init; }

    /// <summary>The outgrower the crop was grown for (the plot's owner when it started); null for the estate's own.</summary>
    public Guid? GrowerId { get; internal init; }

    public Guid VarietyId { get; private init; }
    public string VarietyCode { get; private init; }

    /// <summary>The day it was planted, or for a ratoon the day the stools started again.</summary>
    public DateOnly StartedOn { get; private init; }

    public decimal AreaHa { get; private init; }
    public decimal? EstimatedTch { get; private set; }
    public CropStatus Status { get; private set; } = CropStatus.Growing;
    public DateOnly? HarvestStartedOn { get; private set; }
    public DateOnly? HarvestEndedOn { get; private set; }
    public DateOnly? AbandonedOn { get; private set; }
    public string? AbandonReason { get; private set; }

    /// <summary>Net tonnes of cane weighed from submitted tickets.</summary>
    public decimal Tonnes { get; private set; }

    public int Loads { get; private set; }
    public decimal MachineCost { get; private set; }
    public decimal FuelCost { get; private set; }
    public decimal LabourCost { get; private set; }
    public decimal MaterialCost { get; private set; }

    public decimal TotalCost => MachineCost + FuelCost + LabourCost + MaterialCost;

    /// <summary>The procedure the crop's plan was made from, if any.</summary>
    public Guid? ProcedureId { get; private set; }

    public string? ProcedureCode { get; private set; }

    /// <summary>The operations planned for the crop, in order (docs/modules/sugar.md, "Plan against actual").</summary>
    public IReadOnlyList<PlannedOperation> Plan => _plan;

    public decimal PlannedCost => _plan.Sum(p => p.Cost);

    public DateOnly? EndedOn => HarvestEndedOn ?? AbandonedOn;

    public string Label => Cycle == 0 ? "plant cane" : $"ratoon {Cycle}";

    /// <summary>Tonnes of cane per hectare.</summary>
    public decimal? Tch => Tonnes > 0m && AreaHa > 0m ? Math.Round(Tonnes / AreaHa, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>The crop's age in months on <paramref name="asOf"/>, or at the end of its harvest.</summary>
    public decimal AgeMonths(DateOnly asOf)
    {
        var until = EndedOn is { } end && end < asOf ? end : asOf;
        return Math.Max(0m, Math.Round((until.DayNumber - StartedOn.DayNumber) / CaneField.DaysPerMonth, 1, MidpointRounding.AwayFromZero));
    }

    /// <summary>Tonnes of cane per hectare per month of age at harvest: compares plant cane with ratoons cut younger.</summary>
    public decimal? Tchm
    {
        get
        {
            if (Tch is not { } tch || HarvestEndedOn is not { } end)
            {
                return null;
            }

            var months = (end.DayNumber - StartedOn.DayNumber) / CaneField.DaysPerMonth;
            return months <= 0m ? null : Math.Round(tch / months, 2, MidpointRounding.AwayFromZero);
        }
    }

    public decimal? CostPerHa => AreaHa > 0m && TotalCost > 0m ? Rounding.ToCurrency(TotalCost / AreaHa) : null;

    public decimal? CostPerTonne => Tonnes > 0m && TotalCost > 0m ? Rounding.ToCurrency(TotalCost / Tonnes) : null;

    public void Estimate(decimal? estimatedTch)
    {
        if (estimatedTch is < 0m or > 400m)
        {
            throw new DomainException("sugar.tch", "Give the estimated yield in tonnes of cane per hectare, up to 400.");
        }

        EstimatedTch = estimatedTch is { } e ? Math.Round(e, 2, MidpointRounding.AwayFromZero) : null;
    }

    /// <summary>Adds (or, with a negative sign, takes off) the cost of a job card.</summary>
    public void AddCost(decimal machine, decimal fuel, decimal labour, decimal material, int sign = 1)
    {
        MachineCost += sign * machine;
        FuelCost += sign * fuel;
        LabourCost += sign * labour;
        MaterialCost += sign * material;
    }

    /// <summary>A load weighed: the first starts the harvest. A harvested crop takes no more loads.</summary>
    public void AddLoad(decimal tonnes, DateOnly weighedOn)
    {
        if (Status is not (CropStatus.Growing or CropStatus.Harvesting))
        {
            throw new DomainException("sugar.crop_closed", $"The {Label} is {Status.ToString().ToLowerInvariant()}: it takes no more cane.");
        }

        if (weighedOn < StartedOn)
        {
            throw new DomainException("sugar.crop_date", $"The {Label} started on {StartedOn:yyyy-MM-dd}: cane cannot be weighed from it before then.");
        }

        Tonnes += tonnes;
        Loads++;
        Status = CropStatus.Harvesting;
        HarvestStartedOn = HarvestStartedOn is { } first && first < weighedOn ? first : weighedOn;
    }

    /// <summary>A load's ticket cancelled. With no loads left a crop being harvested is growing again.</summary>
    public void RemoveLoad(decimal tonnes, Func<DateOnly?> firstRemaining)
    {
        ArgumentNullException.ThrowIfNull(firstRemaining);
        Tonnes = Math.Max(0m, Tonnes - tonnes);
        Loads = Math.Max(0, Loads - 1);
        if (Loads == 0 && Status == CropStatus.Harvesting)
        {
            Status = CropStatus.Growing;
            HarvestStartedOn = null;
        }
        else if (Loads > 0)
        {
            HarvestStartedOn = firstRemaining() ?? HarvestStartedOn;
        }
    }

    /// <summary>The field is cut: the crop is harvested and its yield final. <paramref name="lastLoadOn"/> is the day of its last weighed load.</summary>
    public void FinishHarvest(DateOnly endedOn, DateOnly? lastLoadOn)
    {
        if (Status != CropStatus.Harvesting)
        {
            throw new DomainException("sugar.not_harvesting", $"The {Label} is not being harvested: weigh its cane first.");
        }

        if (lastLoadOn is { } last && endedOn < last)
        {
            throw new DomainException("sugar.crop_date", $"Cane from the {Label} was weighed on {last:yyyy-MM-dd}: the harvest finished on or after that day.");
        }

        Status = CropStatus.Harvested;
        HarvestEndedOn = endedOn;
    }

    /// <summary>Takes back a finished harvest, to weigh loads that were missed. Not once the next ratoon has started.</summary>
    public void ReopenHarvest()
    {
        if (Status != CropStatus.Harvested)
        {
            throw new DomainException("sugar.not_harvested", $"The {Label} is not harvested.");
        }

        Status = CropStatus.Harvesting;
        HarvestEndedOn = null;
    }

    /// <summary>
    /// Plans the crop from a procedure: each operation for the crop's area, at its cost, on the days counted from the crop's start. A crop planned again takes the
    /// new plan; what was done stays on the job cards and is set against it.
    /// </summary>
    public void ApplyPlan(OperationProcedure procedure)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        if (Status is not (CropStatus.Growing or CropStatus.Harvesting))
        {
            throw new DomainException("sugar.crop_closed", $"The {Label} is {Status.ToString().ToLowerInvariant()}: it is not planned any more.");
        }

        if (!procedure.IsActive)
        {
            throw new DomainException("sugar.procedure", $"Procedure {procedure.Code} is not in use.");
        }

        if ((procedure.ForCrop == ProcedureCrop.PlantCane) != (Cycle == 0))
        {
            throw new DomainException("sugar.procedure", Cycle == 0
                ? $"Procedure {procedure.Code} is for a ratoon: choose a plant cane procedure."
                : $"Procedure {procedure.Code} is for plant cane: choose a ratoon procedure.");
        }

        ProcedureId = procedure.Id;
        ProcedureCode = procedure.Code;
        _plan = procedure.Lines.Select(l =>
        {
            var qty = Math.Round(l.QtyPerHa * AreaHa, 3, MidpointRounding.AwayFromZero);
            var from = StartedOn.AddDays(l.StartDay);
            return new PlannedOperation(Guid.CreateVersion7(), l.Sequence, l.OperationId, l.OperationCode, l.OperationName, l.Stage, l.Unit, qty,
                Rounding.ToCurrency(qty * l.CostPerUnit), from, from.AddDays(l.Days - 1));
        }).ToList();
    }

    public void ClearPlan()
    {
        ProcedureId = null;
        ProcedureCode = null;
        _plan = [];
    }

    public void Abandon(DateOnly on, string reason)
    {
        if (Status is not (CropStatus.Growing or CropStatus.Harvesting))
        {
            throw new DomainException("sugar.crop_closed", $"The {Label} is already {Status.ToString().ToLowerInvariant()}.");
        }

        if (on < StartedOn)
        {
            throw new DomainException("sugar.crop_date", $"The {Label} started on {StartedOn:yyyy-MM-dd}.");
        }

        Status = CropStatus.Abandoned;
        AbandonedOn = on;
        AbandonReason = Text.Required(reason, 300, "sugar.abandon_reason", "Say why the crop was lost (fire, flood, smut…).");
    }
}
