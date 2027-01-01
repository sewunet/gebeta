namespace Gebeta.Sugar.Contracts;

// The estate step (docs/modules/sugar.md, section 5): operation procedures and crop plans, machine rates and down time, irrigation, field observations.

/// <param name="Stage">LandPreparation, Planting, Cultivation, Irrigation or Harvesting.</param>
/// <param name="StartDay">Days from the crop's start; negative for land preparation before planting.</param>
public sealed record ProcedureLineDto(int Sequence, Guid OperationId, string OperationCode, string OperationName, string Stage, string Unit, decimal QtyPerHa,
    decimal CostPerUnit, decimal CostPerHa, int StartDay, int Days);

/// <param name="ForCrop">PlantCane or Ratoon.</param>
/// <param name="Crops">Crops now planned from it.</param>
public sealed record OperationProcedureDto(Guid Id, Guid CompanyId, string Code, string Name, string ForCrop, string? Remark, bool IsActive,
    IReadOnlyList<ProcedureLineDto> Lines, decimal CostPerHa, int Crops);

public sealed record MachineRateDto(Guid Id, Guid CompanyId, Guid MachineId, string MachineCode, Guid OperationId, string OperationCode, Guid? ImplementId,
    string? ImplementCode, decimal MachinePart, decimal ConsumablePart, decimal MaintenancePart, decimal RatePerHour, decimal? HaPerHour, decimal? RatePerHa,
    decimal? FuelLitresPerHour, bool IsActive);

/// <param name="Level">Main, Secondary, Tertiary, Quaternary or FieldDitch.</param>
/// <param name="Bank">None, Left or Right.</param>
/// <param name="Fields">The fields it waters directly, and their net area.</param>
public sealed record CanalDto(Guid Id, Guid CompanyId, string Code, string Name, string Level, Guid? ParentId, string Bank, decimal? LengthKm, decimal? CommandAreaHa,
    bool IsActive, int Fields, decimal FieldsNetHa);

public sealed record WeatherStationDto(Guid Id, Guid CompanyId, string Code, string Name, Guid? FieldId, string? FieldNumber, decimal? Latitude, decimal? Longitude,
    bool IsActive);

/// <summary>The estate step's setup, for its screens and the pickers on the forms.</summary>
public sealed record EstateSetupDto(IReadOnlyList<OperationProcedureDto> Procedures, IReadOnlyList<MachineRateDto> MachineRates, IReadOnlyList<CanalDto> Canals,
    IReadOnlyList<WeatherStationDto> Stations);

/// <param name="Status">NotStarted, InProgress, Done or Late.</param>
public sealed record PlannedOperationDto(Guid Id, int Sequence, Guid OperationId, string OperationCode, string OperationName, string Stage, string Unit, decimal Qty,
    decimal Cost, DateOnly From, DateOnly To, decimal DoneQty, decimal ActualCost, DateOnly? FirstDone, DateOnly? LastDone, string Status);

public sealed record UnplannedWorkDto(Guid OperationId, string OperationCode, string OperationName, string Stage, string Unit, decimal Qty, decimal Cost);

public sealed record StagePlanDto(string Stage, decimal PlannedCost, decimal ActualCost, int Operations, int Done, int Late);

/// <summary>A crop's plan against the job cards done.</summary>
public sealed record CropPlanDto(Guid FieldId, string FieldNumber, Guid CropId, string CropLabel, decimal AreaHa, DateOnly StartedOn, Guid? ProcedureId,
    string? ProcedureCode, IReadOnlyList<PlannedOperationDto> Operations, IReadOnlyList<UnplannedWorkDto> Unplanned, IReadOnlyList<StagePlanDto> Stages,
    decimal PlannedCost, decimal ActualCost, DateOnly PlannedHarvest);

/// <param name="WeekStart">The Monday of the week.</param>
public sealed record PlantationWeekDto(DateOnly WeekStart, decimal PlannedHa, decimal DoneHa, decimal PlannedCost, decimal ActualCost);

public sealed record LateOperationDto(Guid FieldId, string FieldNumber, Guid CropId, string CropLabel, string OperationCode, string OperationName, string Stage,
    DateOnly PlannedTo, decimal RemainingQty, string Unit);

/// <summary>
/// The financial plantation card: hectares and cost planned each week (planned operations spread over their days) against what job cards did, with each stage
/// of the crops on the estate and the operations that are late.
/// </summary>
public sealed record PlantationReportDto(DateOnly From, DateOnly To, IReadOnlyList<PlantationWeekDto> Weeks, IReadOnlyList<StagePlanDto> Stages,
    IReadOnlyList<LateOperationDto> Late, int CropsPlanned, int CropsUnplanned);

/// <param name="Reason">Breakdown, ScheduledMaintenance, WaitingForParts, PreventiveUpkeep, Refuelling, Service, Transport, NoWork, NoOperator, Weather, NoFuel,
/// NoTransport, FieldCondition or Other.</param>
/// <param name="Kind">Mechanical, Operational or NonOperational.</param>
public sealed record DowntimeLineDto(string Reason, string Kind, TimeOnly From, TimeOnly To, decimal Hours, string? Note);

/// <param name="WorkedHours">The machine's hours on submitted job cards that day.</param>
public sealed record MachineDowntimeDto(Guid Id, Guid CompanyId, string? Number, string Status, DateOnly Date, Guid MachineId, string MachineCode, string? Remark,
    IReadOnlyList<DowntimeLineDto> Lines, decimal Hours, decimal MechanicalHours, decimal OperationalHours, decimal NonOperationalHours, decimal WorkedHours,
    Guid? AmendedFromId, string? AmendedFromNumber, Guid? AmendedById, string? AmendedByNumber);

/// <param name="PlannedHours">Days in the period × the hours a machine is meant to work a day.</param>
/// <param name="Utilization">Hours worked of the planned hours.</param>
/// <param name="Availability">The planned hours less mechanical down time, of the planned hours.</param>
public sealed record MachineryRowDto(Guid MachineId, string MachineCode, string MachineName, string Kind, int DaysWorked, int Cards, decimal Hours,
    decimal? ExpectedHours, decimal Ha, decimal FuelLitres, decimal? LitresPerHour, decimal? StandardLitresPerHour, decimal MechanicalHours, decimal OperationalHours,
    decimal NonOperationalHours, decimal PlannedHours, decimal? Utilization, decimal? Availability, decimal Cost);

public sealed record MachineryOperationDto(Guid OperationId, string OperationCode, string OperationName, string Unit, int Cards, decimal Hours, decimal Qty, decimal Cost,
    decimal? CostPerUnit, decimal? QtyPerHour, decimal? StandardQtyPerHour);

public sealed record MachineryFieldDto(Guid FieldId, string FieldNumber, decimal Hours, decimal FuelLitres, decimal Cost);

/// <param name="Month">yyyy-MM.</param>
public sealed record MachineryMonthDto(string Month, Guid MachineId, string MachineCode, decimal Hours, decimal FuelLitres);

public sealed record DowntimeByReasonDto(string Reason, string Kind, decimal Hours, int Machines);

/// <summary>The machinery report: each machine's hours, fuel and down time against the hours it was meant to work, each mechanical operation and field.</summary>
public sealed record MachineryReportDto(DateOnly From, DateOnly To, int MachineHoursPerDay, IReadOnlyList<MachineryRowDto> Machines,
    IReadOnlyList<MachineryOperationDto> Operations, IReadOnlyList<MachineryFieldDto> Fields, IReadOnlyList<MachineryMonthDto> Months,
    IReadOnlyList<DowntimeByReasonDto> Downtime);

public sealed record IrrigationLineDto(DateOnly Date, TimeOnly Start, TimeOnly End, decimal AreaHa, decimal Hours);

/// <param name="Round">The round of water on the crop this is (1 for the first), counting submitted records.</param>
/// <param name="DaysSincePrevious">Days since the round before it on the field.</param>
public sealed record IrrigationRecordDto(Guid Id, Guid CompanyId, string? Number, string Status, DateOnly Date, DateOnly LastDate, Guid FieldId, string FieldNumber,
    Guid? CropId, string? CropLabel, Guid? CanalId, string? CanalCode, string Method, string? Irrigator, string? Remark, IReadOnlyList<IrrigationLineDto> Lines,
    decimal AreaHa, decimal Hours, decimal FieldNetHa, int? Round, int? DaysSincePrevious, Guid? AmendedFromId, string? AmendedFromNumber, Guid? AmendedById,
    string? AmendedByNumber);

public sealed record IrrigationWeekDto(DateOnly WeekStart, int Records, int Fields, decimal AreaHa, decimal Hours);

public sealed record IrrigationSectionDto(Guid SectionId, string SectionCode, int Records, decimal AreaHa, decimal Hours);

/// <param name="AverageIntervalDays">The mean days between rounds in the period; none with fewer than two.</param>
public sealed record IrrigationFieldDto(Guid FieldId, string FieldNumber, Guid SectionId, string SectionCode, Guid? CanalId, string? Canal, decimal NetHa,
    string Irrigation, string? CropLabel, int Rounds, decimal AreaHa, decimal Hours, DateOnly? LastIrrigated, int? DaysSince, decimal? AverageIntervalDays,
    int? LongestGapDays);

/// <summary>The weekly irrigation report, each section and each field with its rounds and the gaps between them (and the canal it is on, for the diagram).</summary>
public sealed record IrrigationReportDto(DateOnly From, DateOnly To, IReadOnlyList<IrrigationWeekDto> Weeks, IReadOnlyList<IrrigationSectionDto> Sections,
    IReadOnlyList<IrrigationFieldDto> Fields);

/// <param name="HarvestFromPlan">The harvest date is the crop plan's; otherwise its start plus the usual age at harvest.</param>
/// <param name="Status">Due, DryingOff, IrrigatedAfterDryOff or HarvestDue.</param>
public sealed record DryListRowDto(Guid FieldId, string FieldNumber, string SectionCode, Guid CropId, string CropLabel, string VarietyCode, decimal AreaHa,
    decimal AgeMonths, DateOnly PlannedHarvest, bool HarvestFromPlan, DateOnly DryOffFrom, DateOnly? LastIrrigated, int? DaysSinceIrrigated, string Status);

/// <summary>The dry list: the crops to be dried off before harvest, from the days ahead looked at, with their last water.</summary>
public sealed record DryListDto(DateOnly AsOf, int DaysAhead, int DryOffDays, IReadOnlyList<DryListRowDto> Rows);

public sealed record GrowthPicketDto(int Number, decimal HeightCm, int? Stalks);

/// <param name="Kind">YieldEstimate, Growth, Weather, SoilMoisture or Smut.</param>
/// <param name="Moisture">Dry, Moist or Wet.</param>
public sealed record FieldObservationDto(Guid Id, Guid CompanyId, string Kind, DateOnly Date, Guid? FieldId, string? FieldNumber, Guid? CropId, string? CropLabel,
    decimal? CropAgeMonths, Guid? StationId, string? StationCode, string? ObservedBy, string? Remark,
    decimal? RowSpacingM, decimal? SampleLengthM, int? SampleRows, int? StalkCount, decimal? StalkWeightKg, decimal? Tch, decimal? StalksPerHa,
    IReadOnlyList<GrowthPicketDto> Pickets, decimal? StandardHeightCm, decimal? AverageHeightCm, decimal? AverageStalks,
    decimal? RainfallMm, decimal? TempMaxC, decimal? TempMinC, decimal? HumidityPercent, decimal? EvaporationMm, decimal? WindKmh,
    decimal? DepthCm, string? Moisture, decimal? MoisturePercent,
    decimal? AreaInspectedHa, int? StoolsUprooted, int? WhipsUprooted, int? Labourers, decimal? WhipsPerHa);

/// <param name="Month">yyyy-MM.</param>
/// <param name="Station">The station's code, or the field's number when read at a field.</param>
public sealed record WeatherMonthDto(string Month, string Station, int Readings, decimal RainfallMm, int RainDays, decimal? AvgTempMaxC, decimal? AvgTempMinC,
    decimal? AvgHumidityPercent, decimal EvaporationMm);

public sealed record RainDayDto(DateOnly Date, string Station, decimal RainfallMm);

public sealed record GrowthPointDto(Guid FieldId, string FieldNumber, Guid CropId, string CropLabel, string VarietyCode, DateOnly Date, decimal AgeMonths,
    decimal? AverageHeightCm, decimal? AverageStalks, decimal? StandardHeightCm);

/// <param name="Tch">The mean of the crop's samples in the period; <paramref name="EstimatedTonnes"/> is it × the crop's area.</param>
public sealed record YieldEstimateRowDto(Guid FieldId, string FieldNumber, Guid CropId, string CropLabel, decimal AreaHa, DateOnly LastDate, int Samples, decimal Tch,
    decimal EstimatedTonnes, decimal? CropEstimatedTch);

public sealed record SmutRowDto(Guid FieldId, string FieldNumber, string? CropLabel, DateOnly Date, decimal AreaInspectedHa, int StoolsUprooted, int WhipsUprooted,
    decimal? WhipsPerHa);

public sealed record MoistureRowDto(Guid FieldId, string FieldNumber, DateOnly Date, decimal DepthCm, string Condition, decimal? MoisturePercent,
    DateOnly? LastIrrigated);

/// <summary>The field observations of a period: the monthly weather and the daily rainfall, cane growth by age, yield estimates, smut and soil moisture.</summary>
public sealed record ObservationReportDto(DateOnly From, DateOnly To, IReadOnlyList<WeatherMonthDto> WeatherMonths, IReadOnlyList<RainDayDto> RainDays,
    IReadOnlyList<GrowthPointDto> Growth, IReadOnlyList<YieldEstimateRowDto> Yield, IReadOnlyList<SmutRowDto> Smut, IReadOnlyList<MoistureRowDto> Moisture);
