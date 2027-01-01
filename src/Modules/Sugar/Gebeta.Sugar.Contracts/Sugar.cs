namespace Gebeta.Sugar.Contracts;

public static class SugarPermissions
{
    /// <summary>Campaigns, farm sections, varieties, the field operations catalogue, machines and the estate settings.</summary>
    public const string SetupRead = "sugar.setup.read";
    public const string SetupEdit = "sugar.setup.edit";

    /// <summary>Fields and their crops; editing also plants, finishes and takes back harvests, ratoons and abandons crops.</summary>
    public const string FieldsRead = "sugar.fields.read";
    public const string FieldsCreate = "sugar.fields.create";
    public const string FieldsEdit = "sugar.fields.edit";

    /// <summary>Field job cards: creating also edits and deletes drafts and amends cancelled ones; submitting adds the cost to the crop and issues the materials.</summary>
    public const string JobCardsRead = "sugar.job-cards.read";
    public const string JobCardsCreate = "sugar.job-cards.create";
    public const string JobCardsSubmit = "sugar.job-cards.submit";
    public const string JobCardsCancel = "sugar.job-cards.cancel";

    /// <summary>Weighbridge tickets, as job cards; submitting adds the cane to the crop.</summary>
    public const string WeighbridgeRead = "sugar.weighbridge.read";
    public const string WeighbridgeCreate = "sugar.weighbridge.create";
    public const string WeighbridgeSubmit = "sugar.weighbridge.submit";
    public const string WeighbridgeCancel = "sugar.weighbridge.cancel";

    /// <summary>Yield by campaign, the daily cane supply and the field costs.</summary>
    public const string ReportsRead = "sugar.reports.read";

    /// <summary>Outgrowers and cooperatives, their plots, the cane prices and the grower statements.</summary>
    public const string GrowersRead = "sugar.growers.read";
    public const string GrowersEdit = "sugar.growers.edit";

    /// <summary>Advances to growers, as job cards; submitting posts them.</summary>
    public const string AdvancesRead = "sugar.advances.read";
    public const string AdvancesCreate = "sugar.advances.create";
    public const string AdvancesSubmit = "sugar.advances.submit";
    public const string AdvancesCancel = "sugar.advances.cancel";

    /// <summary>Cane payment runs: submitting pays the cane and recovers the advances; submitting also records the payment from the bank.</summary>
    public const string PaymentsRead = "sugar.payments.read";
    public const string PaymentsCreate = "sugar.payments.create";
    public const string PaymentsSubmit = "sugar.payments.submit";
    public const string PaymentsCancel = "sugar.payments.cancel";

    public const string MillRead = "sugar.mill.read";
    public const string MillCreate = "sugar.mill.create";
    public const string MillSubmit = "sugar.mill.submit";
    public const string MillCancel = "sugar.mill.cancel";

    /// <summary>Sugar allocations and loading orders: submitting an order checks the buyer's payment and invoices it; the sugar sales report.</summary>
    public const string SalesRead = "sugar.sales.read";
    public const string SalesCreate = "sugar.sales.create";
    public const string SalesSubmit = "sugar.sales.submit";
    public const string SalesCancel = "sugar.sales.cancel";

    /// <summary>Gate passes: submitting lets the truck out and takes the bags out of the warehouse.</summary>
    public const string GatePassesRead = "sugar.gate-passes.read";
    public const string GatePassesCreate = "sugar.gate-passes.create";
    public const string GatePassesSubmit = "sugar.gate-passes.submit";
    public const string GatePassesCancel = "sugar.gate-passes.cancel";

    /// <summary>Machine down time, as job cards; the machinery report.</summary>
    public const string DowntimeRead = "sugar.downtime.read";
    public const string DowntimeCreate = "sugar.downtime.create";
    public const string DowntimeSubmit = "sugar.downtime.submit";
    public const string DowntimeCancel = "sugar.downtime.cancel";

    /// <summary>Irrigation records, as job cards; the irrigation report and the dry list.</summary>
    public const string IrrigationRead = "sugar.irrigation.read";
    public const string IrrigationCreate = "sugar.irrigation.create";
    public const string IrrigationSubmit = "sugar.irrigation.submit";
    public const string IrrigationCancel = "sugar.irrigation.cancel";

    /// <summary>Field observations (yield estimates, growth, weather, soil moisture, smut) and their reports; editing also corrects and deletes them.</summary>
    public const string ObservationsRead = "sugar.observations.read";
    public const string ObservationsEdit = "sugar.observations.edit";
}

public static class SugarAccounts
{
    /// <summary>Where materials used on the fields are issued to until the cane is harvested (the default chart's Work in Progress).</summary>
    public const string GrowingCane = "1350";

    /// <summary>Sugar sold (the default chart's Sales).</summary>
    public const string Sales = "4100";

    /// <summary>What the sugar loaded cost, when it leaves the warehouse (the default chart's Cost of Sales).</summary>
    public const string CostOfSales = "5000";

    /// <summary>Ethiopia's standard VAT rate, used when Accounting is not installed to say otherwise.</summary>
    public const decimal VatPercent = 15m;
}

public sealed record CampaignDto(Guid Id, Guid CompanyId, string Name, DateOnly StartsOn, DateOnly EndsOn, bool IsCurrent);

public sealed record FarmSectionDto(Guid Id, Guid CompanyId, string Code, string Name, string? Supervisor, bool IsActive, int Fields, decimal NetHa);

public sealed record VarietyDto(Guid Id, Guid CompanyId, string Code, string Name, string? Remark, bool IsActive);

/// <param name="Stage">LandPreparation, Planting, Cultivation, Irrigation or Harvesting.</param>
/// <param name="Unit">Hectare, Hour, Tonne or Each.</param>
public sealed record FieldOperationDto(Guid Id, Guid CompanyId, string Code, string Name, string Stage, string Unit, bool IsMachineWork, decimal StandardRate, bool IsActive);

/// <param name="Kind">Tractor, Harvester, GrabLoader, Trailer, Implement or Other.</param>
public sealed record MachineDto(Guid Id, Guid CompanyId, string Code, string Name, string Kind, string? PlateNumber, string? AssetNumber, decimal RatePerHour,
    decimal? FuelLitresPerHour, bool IsActive);

/// <param name="Accounts">The accounts a cane payment run posts to, as in force (the defaults when none is set).</param>
/// <param name="MachineHoursPerDay">The hours a machine is meant to work a day (utilization).</param>
/// <param name="DryOffDays">Days before harvest that irrigation stops.</param>
/// <param name="PlantCaneMonths">The usual age at harvest, when a crop's plan has no harvest date.</param>
public sealed record SugarSettingsDto(Guid CompanyId, decimal FuelPricePerLitre, int StaleAfterHours, string MaterialsAccountCode, SugarAccountsDto Accounts,
    int MachineHoursPerDay = 16, int DryOffDays = 42, int PlantCaneMonths = 18, int RatoonMonths = 12);

public sealed record SugarAccountsDto(string Cane, string GrowerPayable, string GrowerAdvances, string ServicesIncome, string LevyPayable, string Withholding,
    string Sales = SugarAccounts.Sales, string CostOfSales = SugarAccounts.CostOfSales);

/// <param name="Status">Growing, Harvesting, Harvested or Abandoned.</param>
/// <param name="Label">Plant cane, or ratoon 1, 2…</param>
/// <param name="AgeMonths">Age today, or at the end of its harvest.</param>
public sealed record CropDto(Guid Id, Guid FieldId, int Cycle, string Label, Guid VarietyId, string VarietyCode, DateOnly StartedOn, decimal AreaHa, decimal? EstimatedTch,
    string Status, DateOnly? HarvestStartedOn, DateOnly? HarvestEndedOn, DateOnly? AbandonedOn, string? AbandonReason, decimal AgeMonths, decimal Tonnes, int Loads,
    decimal? Tch, decimal? Tchm, decimal MachineCost, decimal FuelCost, decimal LabourCost, decimal MaterialCost, decimal TotalCost, decimal? CostPerHa,
    decimal? CostPerTonne, string? ProcedureCode = null, decimal PlannedCost = 0m);

/// <param name="Irrigation">Furrow, Sprinkler, Drip, Overhead, Rainfed or Other.</param>
/// <param name="Crops">Newest first; the current crop, if any, is the first.</param>
public sealed record CaneFieldDto(Guid Id, Guid CompanyId, string Number, Guid SectionId, string SectionCode, decimal GrossHa, decimal NetHa, string? SoilType,
    string Irrigation, string? Canal, string? Village, decimal? Latitude, decimal? Longitude, string? Supervisor, string? Remark, bool IsActive, CropDto? CurrentCrop,
    IReadOnlyList<CropDto> Crops, Guid? GrowerId, string? GrowerName, Guid? CanalId = null);

/// <param name="Basis">Day or Hour.</param>
public sealed record LabourLineDto(string Description, int Workers, decimal Quantity, string Basis, decimal Rate, decimal Amount);

public sealed record MaterialLineDto(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Rate, Guid? WarehouseId, decimal Amount);

/// <param name="Status">Draft, Submitted or Cancelled.</param>
public sealed record FieldJobCardDto(Guid Id, Guid CompanyId, string? Number, string Status, DateOnly Date, Guid FieldId, string FieldNumber, Guid? CropId, string? CropLabel,
    Guid OperationId, string OperationCode, string OperationName, string Stage, string Unit, decimal Quantity, Guid? MachineId, string? MachineCode, decimal? MeterStart,
    decimal? MeterEnd, decimal Hours, decimal MachineRate, decimal FuelLitres, decimal FuelPricePerLitre, IReadOnlyList<LabourLineDto> Labour,
    IReadOnlyList<MaterialLineDto> Materials, decimal MachineCost, decimal FuelCost, decimal LabourCost, decimal MaterialCost, decimal TotalCost, string? Supervisor,
    string? Remark, Guid? StockEntryId, string? StockEntryNumber, Guid? AmendedFromId, string? AmendedFromNumber, Guid? AmendedById, string? AmendedByNumber,
    Guid? GrowerId, bool ChargeToGrower, Guid? PaymentRunId, Guid? ImplementId = null, string? ImplementCode = null, Guid? MachineRateId = null,
    decimal? ExpectedHours = null);

/// <param name="Method">BurntManual, GreenManual or Mechanical.</param>
public sealed record WeighbridgeTicketDto(Guid Id, Guid CompanyId, string? Number, string Status, DateOnly Date, DateTimeOffset WeighedAt, Guid FieldId, string FieldNumber,
    Guid CropId, string? CropLabel, string Method, DateTimeOffset? BurntAt, decimal? HoursSinceBurn, bool IsStale, Guid? HaulageMachineId, string? Haulage,
    string? Trailer, string? Driver, decimal GrossKg, decimal TareKg, decimal NetKg, decimal NetTonnes, string? Remark, Guid? AmendedFromId, string? AmendedFromNumber,
    Guid? AmendedById, string? AmendedByNumber, Guid? GrowerId, bool FactoryCut, bool FactoryHauled, decimal? Pol, Guid? PaymentRunId);

public sealed record YieldRowDto(Guid FieldId, string FieldNumber, string SectionCode, Guid CropId, string VarietyCode, int Cycle, string Label, decimal AreaHa,
    DateOnly StartedOn, DateOnly? HarvestEndedOn, decimal AgeMonths, decimal Tonnes, decimal? Tch, decimal? Tchm, decimal? EstimatedTch, decimal? TchDifference,
    decimal TotalCost, decimal? CostPerHa, decimal? CostPerTonne, string Status);

/// <param name="Group">A variety code, or "Plant cane", "Ratoon 1"…</param>
public sealed record YieldTotalDto(string Group, int Crops, decimal AreaHa, decimal Tonnes, decimal? Tch, decimal TotalCost, decimal? CostPerTonne);

/// <param name="Rows">Each crop whose harvest ended in the campaign, or is being harvested in it.</param>
public sealed record YieldReportDto(Guid CampaignId, string CampaignName, IReadOnlyList<YieldRowDto> Rows, IReadOnlyList<YieldTotalDto> ByVariety,
    IReadOnlyList<YieldTotalDto> ByCycle, YieldTotalDto Total);

public sealed record CaneSupplyRowDto(DateOnly Date, string SectionCode, string Method, int Loads, decimal Tonnes, decimal StaleTonnes);

public sealed record CaneSupplyDayDto(DateOnly Date, int Loads, decimal Tonnes, decimal StaleTonnes);

public sealed record CaneSupplyReportDto(DateOnly From, DateOnly To, IReadOnlyList<CaneSupplyRowDto> Rows, IReadOnlyList<CaneSupplyDayDto> Days, int Loads, decimal Tonnes,
    decimal StaleTonnes);

public sealed record FieldCostRowDto(Guid FieldId, string FieldNumber, string SectionCode, string Stage, int Cards, decimal Quantity, decimal MachineCost, decimal FuelCost,
    decimal LabourCost, decimal MaterialCost, decimal TotalCost);

public sealed record FieldCostReportDto(Guid CampaignId, string CampaignName, IReadOnlyList<FieldCostRowDto> Rows, decimal MachineCost, decimal FuelCost, decimal LabourCost,
    decimal MaterialCost, decimal TotalCost);

/// <summary>An item used on a field, issued from a warehouse.</summary>
public sealed record SugarStockLine(Guid ItemId, decimal Qty, Guid WarehouseId);

/// <param name="Rate">The standard cost of one unit received.</param>
public sealed record SugarReceiptLine(Guid ItemId, decimal Qty, Guid WarehouseId, decimal Rate);

/// <param name="Rates">The valuation rate of each item issued.</param>
public sealed record SugarStockMovement(Guid EntryId, string Number, decimal Value, IReadOnlyDictionary<Guid, decimal> Rates);

/// <summary>
/// Materials used on the estate's fields, issued from Stock to <see cref="SugarAccounts.GrowingCane"/> (or the account the settings name). Provided by Stock;
/// without it Sugar keeps the quantities and the rates typed.
/// </summary>
public interface ISugarStock
{
    bool Available { get; }

    /// <summary>Issues and posts the items; null and a reason when Stock refuses (not enough in the warehouse).</summary>
    Task<(SugarStockMovement? Movement, string? Problem)> IssueAsync(Guid companyId, string reference, DateOnly date, string accountCode, IReadOnlyList<SugarStockLine> lines,
        CancellationToken cancellationToken);

    /// <summary>Receives what the mill made and posts it, crediting the account given; null and a reason when Stock refuses.</summary>
    Task<(SugarStockMovement? Movement, string? Problem)> ReceiveAsync(Guid companyId, string reference, DateOnly date, string accountCode,
        IReadOnlyList<SugarReceiptLine> lines, CancellationToken cancellationToken);

    /// <summary>Cancels an issue or a receipt, putting the stock back as it was; a reason when Stock refuses.</summary>
    Task<string?> CancelAsync(Guid entryId, CancellationToken cancellationToken);
}

/// <param name="Kind">Individual or Cooperative.</param>
/// <param name="AdvanceBalance">Advances and amounts carried forward still to recover.</param>
/// <param name="Unpaid">Net of submitted runs not yet paid from the bank.</param>
public sealed record GrowerDto(Guid Id, Guid CompanyId, Guid PartyId, string Code, string Name, string? Tin, bool IsSubjectToWithholding, string Kind, Guid? CooperativeId,
    string? CooperativeName, decimal LevyPerTonne, bool PayToCooperative, string? ContractNumber, DateOnly? ContractDate, decimal? LandHa, string? Village, string? BankName,
    string? BankAccount, string? Remark, bool IsActive, int Plots, decimal PlotHa, decimal AdvanceBalance, decimal Unpaid);

public sealed record CanePriceDto(Guid Id, Guid CompanyId, Guid CampaignId, string CampaignName, DateOnly EffectiveFrom, decimal PricePerTonne, decimal? BasePol,
    decimal PremiumPerPoint, decimal DeductionPerPoint, decimal CuttingPerTonne, decimal HaulagePerTonne, string? Remark);

/// <param name="Kind">Cash, Inputs or CarriedForward.</param>
public sealed record GrowerAdvanceDto(Guid Id, Guid CompanyId, string? Number, string Status, DateOnly Date, Guid GrowerId, string GrowerCode, string GrowerName, string Kind,
    string Description, decimal Amount, string? PaidFromAccount, decimal Recovered, decimal Balance, Guid? FromRunId, Guid? AmendedFromId, string? AmendedFromNumber,
    Guid? AmendedById, string? AmendedByNumber);

public sealed record AdvanceRecoveryDto(Guid AdvanceId, decimal Amount);

public sealed record PaymentLineDto(Guid GrowerId, string GrowerCode, string GrowerName, string? Tin, Guid? CooperativeId, string? CooperativeName, string PayTo,
    string? BankName, string? BankAccount, int Loads, decimal Tonnes, decimal CaneValue, decimal Quality, decimal Gross, decimal Cutting, decimal Haulage, decimal Services,
    decimal Charges, decimal Levy, decimal WithholdingRatePercent, decimal Withholding, decimal AdvancesRecovered, decimal CarriedForward, decimal Net,
    IReadOnlyList<Guid> TicketIds, IReadOnlyList<Guid> CardIds, IReadOnlyList<AdvanceRecoveryDto> Recoveries);

public sealed record CanePaymentRunDto(Guid Id, Guid CompanyId, string? Number, string Status, DateOnly Date, Guid CampaignId, string CampaignName, DateOnly PeriodTo,
    string? Remark, IReadOnlyList<PaymentLineDto> Lines, decimal Tonnes, decimal Gross, decimal Charges, decimal Levy, decimal Withholding, decimal AdvancesRecovered,
    decimal CarriedForward, decimal Net, DateOnly? PaidOn, string? PaidFromAccount, string? PaymentReference, Guid? AmendedFromId, string? AmendedFromNumber,
    Guid? AmendedById, string? AmendedByNumber);

/// <param name="Kind">Cane (a load weighed), Advance, Payment (a run's net, owed to the grower) or Paid (the money left the bank).</param>
/// <param name="Owed">To the grower (positive) or by the grower (negative), after this line.</param>
public sealed record StatementLineDto(DateOnly Date, string Kind, Guid? DocumentId, string? Number, string Description, decimal? Tonnes, decimal Amount, decimal Owed);

/// <param name="Owed">To the grower (positive: net of runs not paid yet, less advances outstanding) or by the grower (negative).</param>
public sealed record GrowerStatementDto(Guid GrowerId, string GrowerCode, string GrowerName, DateOnly From, DateOnly To, decimal Opening, IReadOnlyList<StatementLineDto> Lines,
    decimal Tonnes, decimal Gross, decimal Deductions, decimal Paid, decimal Owed, decimal UnpaidTonnes);

public sealed record SugarJournalLine(string AccountCode, decimal Debit, decimal Credit, string? Description);

/// <summary>
/// An advance paid to a grower, a cane payment run or its payment from the bank, to post in the general ledger. Accounting posts it when installed (once per source);
/// without it Sugar keeps the grower's balance on its own statement.
/// </summary>
public sealed record SugarJournalRequested(Guid SourceId, string SourceNumber, Guid CompanyId, DateOnly PostingDate, string Remark, IReadOnlyList<SugarJournalLine> Lines,
    DateTimeOffset OccurredAt);

/// <summary>A posted advance, run or payment was cancelled: Accounting reverses its journal.</summary>
public sealed record SugarJournalCancelled(Guid SourceId, DateTimeOffset OccurredAt);

/// <summary>The withholding Accounting applies on supplies of goods (Income Tax Proclamation 979/2016): the rate, the threshold and the rate without a TIN.</summary>
public sealed record SugarWithholding(decimal RatePercent, decimal GoodsThreshold, decimal NoTinRatePercent);

/// <summary>What Sugar asks Accounting right away. Without Accounting any code is accepted and the Ethiopian default withholding applies.</summary>
public interface ISugarLedger
{
    bool Available { get; }

    /// <summary>The first code that is not an account one can post to; null when all are.</summary>
    Task<string?> UnknownAccountAsync(Guid companyId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken);

    Task<SugarWithholding> WithholdingAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>The VAT the company charges on sales: its rate when it is VAT-registered, else 0.</summary>
    Task<decimal> VatPercentAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>The numbers of the invoices and credit notes made for these sales and cancellations (by their ids).</summary>
    Task<IReadOnlyDictionary<Guid, string>> InvoiceNumbersAsync(Guid companyId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}

/// <param name="Kind">Sugar, Molasses, Bagasse or Other.</param>
/// <param name="UnitKg">The weight of one unit counted: 50 for a 50 kg bag, 1000 for a tonne.</param>
public sealed record MillProductDto(Guid Id, Guid CompanyId, string Code, string Name, string Kind, decimal UnitKg, decimal StandardCost, Guid? ItemId, string? ItemCode,
    Guid? WarehouseId, bool IsActive);

/// <param name="CaneCrushed">Cane crushed on the submitted reports so far.</param>
public sealed record CrushingSeasonDto(Guid Id, Guid CompanyId, Guid CampaignId, string CampaignName, DateOnly? StartedOn, DateOnly? EndedOn, decimal PlanCaneTonnes,
    decimal PlanSugarTonnes, int PlanDays, decimal? PlanRecovery, decimal? PlanTcd, string? Remark, int Reports, decimal CaneCrushed, decimal SugarTonnes);

/// <param name="Cause">Mechanical, Electrical, Process, NoCane, NoPowerOrSteam, Cleaning or Other.</param>
public sealed record StoppageDto(string Cause, decimal Hours, string? Remark);

public sealed record MillOutputDto(Guid ProductId, string ProductCode, string ProductName, string Kind, decimal UnitKg, decimal Qty, decimal Tonnes, Guid? ItemId,
    Guid? WarehouseId, decimal Rate, decimal Value);

public sealed record DailyMillReportDto(Guid Id, Guid CompanyId, string? Number, string Status, DateOnly Date, Guid SeasonId, Guid CampaignId, string CampaignName,
    decimal CaneReceived, decimal OpeningYard, decimal CaneCrushed, decimal ClosingYard, decimal HoursCrushed, decimal StoppageHours, IReadOnlyList<StoppageDto> Stoppages,
    decimal? PolPercentCane, decimal? Purity, decimal? FibrePercent, IReadOnlyList<MillOutputDto> Outputs, decimal SugarTonnes, decimal MolassesTonnes,
    decimal BagasseTonnes, decimal? Tcd, decimal TimeEfficiency, decimal? Recovery, decimal? TcTs, decimal? MolassesPercent, decimal? BagassePercent, decimal Value,
    string? Remark, Guid? StockEntryId, string? StockEntryNumber, Guid? AmendedFromId, string? AmendedFromNumber, Guid? AmendedById, string? AmendedByNumber);

/// <summary>What a new report for a day starts from: the cane weighed that day and what the last report left in the yard.</summary>
/// <param name="OpeningFrom">The report the yard comes from; none for the season's first.</param>
public sealed record MillDayDto(DateOnly Date, Guid? SeasonId, string? Problem, decimal CaneReceived, decimal OpeningYard, string? OpeningFrom, Guid? ReportId,
    string? ReportNumber);

/// <param name="PlanCaneToDate">The plan's cane for the days since crushing started, at the plan's TCD.</param>
public sealed record SeasonDayDto(DateOnly Date, Guid ReportId, string Number, decimal CaneReceived, decimal CaneCrushed, decimal ClosingYard, decimal HoursCrushed,
    decimal StoppageHours, decimal? Tcd, decimal TimeEfficiency, decimal SugarTonnes, decimal? Recovery, decimal CaneToDate, decimal SugarToDate, decimal? RecoveryToDate,
    decimal? PlanCaneToDate);

public sealed record StoppageTotalDto(string Cause, decimal Hours, decimal Percent, int Days);

public sealed record ProductTotalDto(Guid ProductId, string Code, string Name, string Kind, decimal Qty, decimal Tonnes);

/// <summary>The season to date (docs/modules/sugar.md, step 3): each day and cumulated, against the plan, and the stoppages ranked.</summary>
public sealed record SeasonReportDto(CrushingSeasonDto Season, IReadOnlyList<SeasonDayDto> Days, decimal CaneReceived, decimal CaneCrushed, decimal HoursCrushed,
    decimal StoppageHours, decimal? Tcd, decimal? TimeEfficiency, decimal SugarTonnes, decimal MolassesTonnes, decimal BagasseTonnes, decimal? Recovery, decimal? TcTs,
    decimal? CanePlanPercent, decimal? SugarPlanPercent, IReadOnlyList<StoppageTotalDto> Stoppages, IReadOnlyList<ProductTotalDto> Products);

/// <param name="Channel">Trading, Distributor, Cooperative, Industrial or Other.</param>
/// <param name="Ordered">On submitted loading orders.</param>
/// <param name="Balance">Still to order.</param>
public sealed record AllocationLineDto(Guid Id, Guid BuyerId, string BuyerName, string? BuyerTin, string Channel, string Region, Guid ProductId, string ProductCode,
    string ProductName, decimal UnitKg, Guid? WarehouseId, decimal Qty, decimal Tonnes, decimal Price, decimal Amount, decimal Ordered, decimal Loaded, decimal Balance);

/// <param name="PeriodFrom">The first day of the period (the posting date).</param>
public sealed record SugarAllocationDto(Guid Id, Guid CompanyId, string? Number, string Status, DateOnly PeriodFrom, DateOnly PeriodTo, string Title, string? Remark,
    IReadOnlyList<AllocationLineDto> Lines, decimal Qty, decimal Tonnes, decimal Amount, decimal Ordered, decimal Loaded, decimal Balance, int Orders, Guid? AmendedFromId,
    string? AmendedFromNumber, Guid? AmendedById, string? AmendedByNumber);

/// <param name="Method">Cpo, BankTransfer or Cash.</param>
public sealed record SalePaymentDto(string Method, string? Reference, string? Bank, DateOnly? PaidOn, decimal Amount, string? DepositAccount, decimal Withheld,
    string? WithholdingReceipt);

public sealed record GatePassSummaryDto(Guid Id, string? Number, string Status, DateOnly Date, decimal Qty, string TruckPlate, string Driver);

/// <param name="Payable">What the buyer pays in money: the total less what they withheld.</param>
/// <param name="IsPaid">The payment is recorded and comes to the order.</param>
/// <param name="InvoiceNumber">The sales invoice Accounting made, once posted.</param>
/// <param name="CreditNoteNumber">The credit note of a cancelled order: the money is owed back to the buyer.</param>
public sealed record LoadingOrderDto(Guid Id, Guid CompanyId, string? Number, string Status, DateOnly Date, Guid AllocationId, string AllocationNumber, Guid AllocationLineId,
    Guid BuyerId, string BuyerName, string? BuyerTin, string Channel, string Region, Guid ProductId, string ProductCode, string ProductName, decimal UnitKg, Guid? WarehouseId,
    decimal Qty, decimal Tonnes, decimal Price, decimal Net, decimal VatPercent, decimal Vat, decimal Total, decimal Payable, SalePaymentDto Payment, bool IsPaid,
    string? TruckPlate, string? Driver, string? Remark, decimal Loaded, decimal Remaining, IReadOnlyList<GatePassSummaryDto> GatePasses, string? InvoiceNumber,
    string? CreditNoteNumber, Guid? AmendedFromId, string? AmendedFromNumber, Guid? AmendedById, string? AmendedByNumber);

public sealed record GatePassDto(Guid Id, Guid CompanyId, string? Number, string Status, DateOnly Date, Guid LoadingOrderId, string LoadingOrderNumber, Guid BuyerId,
    string BuyerName, Guid ProductId, string ProductCode, string ProductName, decimal UnitKg, Guid? WarehouseId, decimal Qty, decimal Tonnes, string TruckPlate, string? Trailer,
    string Driver, string? DriverLicence, string? CheckedBy, string? Remark, Guid? StockEntryId, string? StockEntryNumber, decimal OrderQty, decimal OrderLoaded,
    Guid? AmendedFromId, string? AmendedFromNumber, Guid? AmendedById, string? AmendedByNumber);

/// <param name="Qty">On submitted loading orders in the period.</param>
public sealed record SugarSalesRowDto(Guid BuyerId, string BuyerName, string Channel, string Region, string ProductCode, string ProductName, decimal Allocated, decimal Qty,
    decimal Tonnes, decimal Net, decimal Vat, decimal Loaded, int Orders);

public sealed record SugarSalesTotalDto(string Key, decimal Tonnes, decimal Net);

public sealed record SugarSalesReportDto(DateOnly From, DateOnly To, IReadOnlyList<SugarSalesRowDto> Rows, decimal Tonnes, decimal Net, decimal Vat, decimal LoadedTonnes,
    IReadOnlyList<SugarSalesTotalDto> ByRegion, IReadOnlyList<SugarSalesTotalDto> ByChannel);

/// <summary>
/// A loading order was paid and submitted: Accounting, when installed, makes the sales invoice, already paid into <paramref name="DepositAccount"/> (once per sale;
/// the invoice takes the sale's id). Without Accounting the order keeps its own figures.
/// </summary>
/// <param name="Withheld">Income tax the buyer withheld, a receivable against their receipt.</param>
public sealed record SugarSaleMade(Guid SaleId, string Number, Guid CompanyId, DateOnly Date, Guid BuyerId, string BuyerName, string? BuyerTin, string Description,
    Guid? ItemId, decimal Qty, decimal Price, decimal Net, decimal Vat, decimal Withheld, decimal WithholdingPercent, string SalesAccount, string DepositAccount,
    string PaymentDescription, DateTimeOffset OccurredAt);

/// <summary>
/// A paid loading order was cancelled before anything was loaded: Accounting makes a credit note for its invoice (it takes <paramref name="ReturnId"/>), and what the buyer
/// paid stays to their credit until it is paid back.
/// </summary>
public sealed record SugarSaleCancelled(Guid SaleId, Guid ReturnId, string Number, Guid CompanyId, DateOnly Date, DateTimeOffset OccurredAt);
