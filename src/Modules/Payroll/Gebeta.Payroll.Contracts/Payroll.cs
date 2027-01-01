namespace Gebeta.Payroll.Contracts;

/// <summary>Permissions defined by the Payroll module.</summary>
public static class PayrollPermissions
{
    public const string CalculatorUse = "payroll.calculator.use";
    public const string TaxTablesRead = "payroll.tax-tables.read";
    public const string StructuresRead = "payroll.structures.read";
    public const string StructuresCreate = "payroll.structures.create";
    public const string AssignmentsRead = "payroll.assignments.read";
    public const string AssignmentsCreate = "payroll.assignments.create";
    public const string SlipsRead = "payroll.salary-slips.read";
    public const string SlipsCreate = "payroll.salary-slips.create";
    public const string SlipsSubmit = "payroll.salary-slips.submit";
    public const string SlipsCancel = "payroll.salary-slips.cancel";
    public const string BackPaymentsRead = "payroll.back-payments.read";
    public const string BackPaymentsCreate = "payroll.back-payments.create";
    public const string BackPaymentsSubmit = "payroll.back-payments.submit";
    public const string BackPaymentsCancel = "payroll.back-payments.cancel";
    public const string ProfilesEdit = "payroll.profiles.edit";
    public const string RunsRead = "payroll.runs.read";
    public const string RunsCreate = "payroll.runs.create";
    public const string RunsEdit = "payroll.runs.edit";
    public const string RunsSubmit = "payroll.runs.submit";
    public const string ReportsRead = "payroll.reports.read";

    public const string AdditionalRead = "payroll.additional-salary.read";
    public const string AdditionalCreate = "payroll.additional-salary.create";
    public const string AdditionalSubmit = "payroll.additional-salary.submit";
    public const string AdditionalCancel = "payroll.additional-salary.cancel";
    public const string LoansRead = "payroll.loans.read";
    public const string LoansCreate = "payroll.loans.create";
    public const string LoansEdit = "payroll.loans.edit";
    public const string LoansSubmit = "payroll.loans.submit";
    public const string LoansCancel = "payroll.loans.cancel";

    /// <summary>Self-service: an employee sees their own submitted payslips.</summary>
    public const string SelfRead = "payroll.self.read";

    public const string OvertimeRead = "payroll.overtime.read";
    public const string OvertimeCreate = "payroll.overtime.create";
    public const string OvertimeEdit = "payroll.overtime.edit";

    /// <summary>Submit an overtime sheet (it is then paid with the month's slips) or cancel it.</summary>
    public const string OvertimeSubmit = "payroll.overtime.submit";
    public const string OvertimeCancel = "payroll.overtime.cancel";

    public const string PieceworkRead = "payroll.piecework.read";

    /// <summary>Keep piece rates and prepare piece-work sheets.</summary>
    public const string PieceworkCreate = "payroll.piecework.create";
    public const string PieceworkEdit = "payroll.piecework.edit";

    /// <summary>Submit a piece-work sheet (it is then paid with the month's slips) or cancel it.</summary>
    public const string PieceworkSubmit = "payroll.piecework.submit";
    public const string PieceworkCancel = "payroll.piecework.cancel";

    /// <summary>Part of net pay in cash: see the requests; make them for employees; approve or reject them.</summary>
    public const string DistributionsRead = "payroll.distributions.read";
    public const string DistributionsCreate = "payroll.distributions.create";
    public const string DistributionsCancel = "payroll.distributions.cancel";
    public const string DistributionsApprove = "payroll.distributions.approve";

    /// <summary>Keep the salary scale (grades and steps), apply a revision and move employees up a step.</summary>
    public const string ScaleCreate = "payroll.scale.create";
    public const string ScaleEdit = "payroll.scale.edit";
}

/// <summary>A salary component. Type: Earning, Deduction or EmployerContribution.</summary>
public sealed record SalaryComponentDto(
    string Name,
    string Abbreviation,
    string Type,
    string? Formula = null,
    decimal? Amount = null,
    string? Condition = null,
    bool IsTaxable = true,
    bool DependsOnPaymentDays = false);

/// <summary>
/// Calculate one salary without saving anything. When <see cref="Components"/> is empty the standard
/// Ethiopian structure is used (basic salary, income tax, 7% employee and 11% employer pension).
/// </summary>
public sealed record CalculateSalaryRequest(
    decimal Base,
    DateOnly PayrollDate,
    decimal PaymentDays = 30,
    decimal TotalWorkingDays = 30,
    IReadOnlyList<SalaryComponentDto>? Components = null,
    IReadOnlyDictionary<string, decimal>? Additional = null,
    IReadOnlyDictionary<string, decimal>? Variables = null);

public sealed record SalaryLineDto(string Component, string Abbreviation, string Type, decimal Amount, string? Formula);

public sealed record SalaryCalculationDto(
    IReadOnlyList<SalaryLineDto> Lines,
    decimal GrossPay,
    decimal TaxableEarnings,
    decimal TotalDeductions,
    decimal NetPay,
    decimal EmployerContributions,
    string TaxTable);

public sealed record TaxSlabDto(decimal Over, decimal? UpTo, decimal RatePercent, decimal Deduction);

public sealed record TaxTableDto(string Code, string Name, DateOnly ValidFrom, DateOnly? ValidTo, string LegalSource, IReadOnlyList<TaxSlabDto> Slabs);

/// <param name="Variables">Pay values the formulas use besides the base; every assignment gives them.</param>
public sealed record SalaryStructureDto(Guid Id, Guid CompanyId, string Name, bool IsActive, IReadOnlyList<SalaryComponentDto> Components, IReadOnlyList<string>? Variables = null);

public sealed record SalaryStructureAssignmentDto(Guid Id, Guid EmployeeId, Guid StructureId, decimal Base, DateOnly FromDate, IReadOnlyDictionary<string, decimal>? Values = null,
    Guid? GradeId = null, string? GradeCode = null, int? Step = null);

/// <param name="Steps">The monthly salary of each step, step 1 first.</param>
public sealed record SalaryGradeDto(Guid Id, Guid CompanyId, string Code, string Name, int Rank, bool IsActive, IReadOnlyList<decimal> Steps);

/// <summary>New assignments made by applying the scale or moving employees up a step; those left out and why.</summary>
public sealed record ScaleChangeDto(DateOnly FromDate, IReadOnlyList<ScaleChangeRowDto> Changed, IReadOnlyList<string> Skipped);

/// <summary>An employee placed on the salary scale on a date: their grade and step, the base it pays, and what the next step would pay (none on the top step).</summary>
public sealed record ScalePlacementDto(Guid EmployeeId, string EmployeeNumber, string EmployeeName, Guid GradeId, string GradeCode, string GradeName, int Step, int Steps,
    decimal Base, decimal? NextStepBase, DateOnly Since);

public sealed record ScaleChangeRowDto(Guid EmployeeId, string GradeCode, int FromStep, int ToStep, decimal FromBase, decimal ToBase);

public sealed record SalarySlipDto(
    Guid Id,
    string? Number,
    Guid CompanyId,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    string EthiopianPeriod,
    string Status,
    string StructureName,
    decimal Base,
    decimal PaymentDays,
    decimal TotalWorkingDays,
    IReadOnlyList<SalaryLineDto> Lines,
    decimal GrossPay,
    decimal TaxableEarnings,
    decimal TotalDeductions,
    decimal NetPay,
    decimal EmployerContributions,
    string TaxTable,
    bool IsHistory = false,
    Guid? AmendedFromId = null,
    string? AmendedFromNumber = null,
    Guid? AmendedById = null,
    string? AmendedByNumber = null);

/// <summary>Line of a submitted slip in the integration event (Accounting builds the payroll journal from these).</summary>
public sealed record SalarySlipLineData(string Abbreviation, string Component, string Type, decimal Amount);

/// <summary>Published when a salary slip is submitted. Accounting (or an external ledger connector) posts the journal.</summary>
public sealed record SalarySlipSubmitted(
    Guid SlipId,
    string Number,
    Guid CompanyId,
    Guid EmployeeId,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal GrossPay,
    decimal TotalDeductions,
    decimal NetPay,
    decimal EmployerContributions,
    IReadOnlyList<SalarySlipLineData> Lines,
    DateTimeOffset OccurredAt,
    Guid? CostCenterId = null); // the employee's cost centre for the salary cost; none means the company's Main one

/// <summary>Published when a submitted salary slip is cancelled; the journal is reversed.</summary>
public sealed record SalarySlipCancelled(Guid SlipId, string Number, Guid CompanyId, DateTimeOffset OccurredAt);

/// <summary>
/// Capability: payment days for an employee in a period. HR provides it from attendance and unpaid leave;
/// without HR, Payroll uses the employee's joining and leaving dates. Null means "no information".
/// </summary>
public interface IPaymentDaysProvider
{
    Task<decimal?> GetPaymentDaysAsync(Guid employeeId, DateOnly periodStart, DateOnly periodEnd, decimal totalWorkingDays, CancellationToken cancellationToken);
}

public sealed record BackPaymentMonthDto(
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    string EthiopianMonth,
    string Source,
    string TaxTable,
    decimal OldGross,
    decimal NewGross,
    decimal OldTax,
    decimal NewTax,
    decimal GrossArrears,
    decimal AdditionalTax,
    decimal OtherDeductionsArrears,
    decimal EmployerContributionsArrears,
    decimal NetArrears);

public sealed record AdditionalPayDto(string Name, string Abbreviation, string Type, decimal Amount, Guid? SalarySlipId);

public sealed record SalaryBackPaymentDto(
    Guid Id,
    string? Number,
    Guid CompanyId,
    Guid EmployeeId,
    string EmployeeNumber,
    string EmployeeName,
    decimal NewBase,
    DateOnly EffectiveFrom,
    DateOnly EffectiveTo,
    DateOnly PayrollDate,
    string Reason,
    string? Reference,
    string Status,
    IReadOnlyList<BackPaymentMonthDto> Months,
    decimal TotalGrossArrears,
    decimal TotalAdditionalTax,
    decimal TotalOtherDeductions,
    decimal TotalEmployerContributions,
    decimal NetArrears,
    IReadOnlyList<AdditionalPayDto> Entries,
    Guid? AmendedFromId = null,
    string? AmendedFromNumber = null,
    Guid? AmendedById = null,
    string? AmendedByNumber = null,
    Guid? AssignmentId = null);

/// <summary>Published when a back payment is submitted; its amounts are paid in the payroll month.</summary>
public sealed record SalaryBackPaymentSubmitted(Guid BackPaymentId, string Number, Guid CompanyId, Guid EmployeeId, DateOnly PayrollDate,
    decimal GrossArrears, decimal AdditionalTax, decimal NetArrears, DateTimeOffset OccurredAt);

public sealed record SalaryBackPaymentCancelled(Guid BackPaymentId, string Number, Guid CompanyId, DateTimeOffset OccurredAt);

public sealed record PayrollProfileDto(Guid EmployeeId, string PaymentMethod, string? BankName, string? BankAccountNumber, string? PensionNumber, Guid? CostCenterId = null);

public sealed record PayrollRunIssueDto(Guid EmployeeId, string EmployeeName, string Reason);

public sealed record PayrollRunDto(
    Guid Id,
    string? Number,
    Guid CompanyId,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    string Status,
    bool SlipsGenerated,
    int SlipCount,
    decimal TotalGross,
    decimal TotalNet,
    IReadOnlyList<PayrollRunIssueDto> Issues);

/// <summary>One employee in the monthly employment income tax declaration.</summary>
public sealed record IncomeTaxRow(string EmployeeNumber, string EmployeeName, string? Tin, DateOnly DateOfJoining, decimal BasicSalary,
    decimal TaxableEarnings, decimal NonTaxableEarnings, decimal TaxWithheld, decimal EmployeePension, decimal NetPay);

public sealed record IncomeTaxDeclarationDto(string CompanyName, string CompanyTin, DateOnly PeriodStart, DateOnly PeriodEnd, string EthiopianMonth,
    IReadOnlyList<IncomeTaxRow> Rows, decimal TotalTaxableEarnings, decimal TotalTaxWithheld, int Employees);

public sealed record PensionRow(string EmployeeNumber, string EmployeeName, string? PensionNumber, string? Tin, decimal BasicSalary,
    decimal EmployeeContribution, decimal EmployerContribution, decimal Total);

public sealed record PensionScheduleDto(string CompanyName, string CompanyTin, DateOnly PeriodStart, DateOnly PeriodEnd, string EthiopianMonth,
    IReadOnlyList<PensionRow> Rows, decimal TotalEmployee, decimal TotalEmployer, decimal Total);

/// <param name="NetPay">What this row pays: all of the net pay, or its bank or cash part when the employee takes part of it in cash.</param>
/// <param name="Distribution">The salary payment distribution that split the net pay, if any.</param>
public sealed record BankTransferRow(string EmployeeNumber, string EmployeeName, string? BankName, string? AccountNumber, decimal NetPay, string? Distribution = null);

/// <param name="Status">Draft, Approved, Rejected or Cancelled.</param>
public sealed record SalaryPaymentDistributionDto(Guid Id, string Number, Guid CompanyId, Guid EmployeeId, string EmployeeName, DateOnly EffectiveFrom,
    DateOnly? EffectiveTo, decimal CashAmount, string? Reason, string Status, string? DecidedBy, DateTimeOffset? DecidedAt, string? RejectionReason, string? RequestedBy);

public sealed record BankTransferDto(string CompanyName, DateOnly PeriodStart, DateOnly PeriodEnd, IReadOnlyList<BankTransferRow> BankTransfers,
    IReadOnlyList<BankTransferRow> Cash, IReadOnlyList<string> Issues, decimal TotalBank, decimal TotalCash);

/// <summary>An amount paid on top of the formulas in one month (overtime, a one-off allowance or deduction).</summary>
public sealed record SlipAdditionalDto(string Component, string Abbreviation, string Type, bool IsTaxable, decimal Amount);

public sealed record AdditionalSalaryLineDto(Guid EmployeeId, string EmployeeNumber, string EmployeeName, decimal Amount, string? Note);

/// <param name="InSlips">How many of the employees' amounts are already in a salary slip.</param>
public sealed record AdditionalSalaryDto(Guid Id, string? Number, Guid CompanyId, DateOnly PayrollDate, string Component, string Abbreviation, string Type,
    bool IsTaxable, string Status, string? Remark, IReadOnlyList<AdditionalSalaryLineDto> Lines, decimal Total, int InSlips,
    Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <summary>One employee's month in the payroll comparison.</summary>
public sealed record PayFigures(decimal Gross, decimal IncomeTax, decimal EmployeePension, decimal EmployerPension, decimal Net, decimal PaymentDays);

/// <param name="Status">Changed, New, Missing or Same.</param>
/// <param name="ChangePercent">The change in net pay, in percent; null when last month's net was not above zero.</param>
/// <param name="Reasons">What the data says changed: additional salary, back pay, payment days, a new assignment, leaving.</param>
public sealed record PayComparisonRow(Guid EmployeeId, string EmployeeNumber, string EmployeeName, PayFigures? Previous, PayFigures? Current,
    decimal NetChange, decimal? ChangePercent, string Status, bool Flagged, IReadOnlyList<string> Reasons);

public sealed record PayTotals(int Headcount, decimal Gross, decimal IncomeTax, decimal EmployeePension, decimal EmployerPension, decimal Net);

/// <summary>A payroll run against the company's previous month, before it is submitted.</summary>
/// <param name="PreviousPeriodEnd">The day before this period starts; there was no previous month when <see cref="HasPrevious"/> is false.</param>
public sealed record PayrollComparisonDto(Guid RunId, DateOnly PeriodStart, DateOnly PeriodEnd, DateOnly PreviousPeriodEnd, bool HasPrevious,
    decimal ThresholdPercent, IReadOnlyList<PayComparisonRow> Rows, PayTotals PreviousTotals, PayTotals CurrentTotals, int FlaggedCount);

public sealed record LoanRepaymentDto(DateOnly Date, decimal Amount, string Source, string? Reference, bool InSlip);

/// <summary>
/// An employee loan or standing deduction. Status: Draft, Running, Paused, Completed (repaid or stopped) or Cancelled. Balance is what is
/// still owed on a loan after the instalments slips have taken (drafts included); none for a standing deduction.
/// </summary>
public sealed record EmployeeLoanDto(Guid Id, string? Number, Guid CompanyId, Guid EmployeeId, string EmployeeNumber, string EmployeeName, string Kind,
    string Component, string Abbreviation, decimal? Principal, decimal Instalment, DateOnly StartMonth, DateOnly? EndMonth, string Status, decimal Recovered,
    decimal? Balance, string? Remark, IReadOnlyList<LoanRepaymentDto> Repayments, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <summary>One employee failing one payroll check. Severity: Error or Warning.</summary>
public sealed record PayrollCheckRow(Guid EmployeeId, string EmployeeNumber, string EmployeeName, Guid SlipId, string? SlipNumber, string Check, string Severity,
    string Message);

public sealed record PayrollCheckCount(string Check, string Severity, int Employees);

/// <summary>A payroll run's checks before submit: every failure, a count per check, and how many employees are flagged at all.</summary>
public sealed record PayrollChecksDto(Guid RunId, DateOnly PeriodStart, DateOnly PeriodEnd, int SlipsChecked, decimal MinimumNetSharePercent,
    IReadOnlyList<PayrollCheckCount> Counts, IReadOnlyList<PayrollCheckRow> Rows, int Errors, int Warnings, int FlaggedEmployees);


/// <summary>A period an employee worked, from the shop floor (job-card time logs), with the operation and the units completed in it (for piece work).</summary>
public sealed record ShopFloorTime(Guid EmployeeId, DateTimeOffset From, DateTimeOffset To, string Source, string? Operation = null, decimal CompletedQty = 0m);

/// <summary>
/// The time employees logged on the shop floor between two moments, for overtime. Provided by Manufacturing (job-card time logs that name an employee);
/// without it, overtime is entered by hand.
/// </summary>
public interface IShopFloorTimeLookup
{
    Task<IReadOnlyList<ShopFloorTime>> TimeAsync(Guid companyId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}

/// <summary>Extra hours one employee worked on one day by the punches: <paramref name="Kind"/> is Day, Night, RestDay or Holiday (Art. 68).</summary>
public sealed record AttendanceExtraHours(Guid EmployeeId, DateOnly Date, string Kind, decimal Hours);

/// <summary>
/// The extra hours HR reads from the time clock between two dates (inclusive), for overtime. Provided by HR (its attendance days); without it, overtime comes
/// from the shop floor or is entered by hand.
/// </summary>
public interface IAttendanceExtraHoursLookup
{
    Task<IReadOnlyList<AttendanceExtraHours>> ExtraHoursAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

/// <param name="Kind">Day (× 1.5), Night (× 1.75), RestDay (× 2) or Holiday (× 2.5).</param>
public sealed record OvertimeLineDto(Guid EmployeeId, string EmployeeNumber, string EmployeeName, DateOnly Date, string Kind, decimal Hours, decimal HourlyRate, decimal Multiplier,
    decimal Amount, string? Source);

/// <summary>Hours above the legal limits (Proclamation 1156/2019 Art. 67): per day, or per week from <paramref name="Date"/> (a Monday) when <paramref name="Weekly"/>.</summary>
public sealed record OvertimeWarningDto(Guid EmployeeId, string EmployeeName, DateOnly Date, decimal Hours, bool Weekly);

public sealed record OvertimeSheetDto(Guid Id, string? Number, Guid CompanyId, DateOnly PayrollDate, string Status, string? Remark, IReadOnlyList<OvertimeLineDto> Lines, decimal Total,
    decimal TotalHours, IReadOnlyList<OvertimeWarningDto> Warnings, Guid? AdditionalSalaryId, string? AdditionalSalaryNumber, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record PieceRateDto(Guid Id, Guid CompanyId, string Operation, string Uom, decimal Rate, bool IsActive);

public sealed record PieceworkLineDto(Guid EmployeeId, string EmployeeNumber, string EmployeeName, DateOnly Date, string Operation, string Uom, decimal Quantity, decimal Rate,
    decimal Amount, string? Source);

public sealed record PieceworkSheetDto(Guid Id, string? Number, Guid CompanyId, DateOnly PayrollDate, string Status, string? Remark, IReadOnlyList<PieceworkLineDto> Lines,
    decimal Total, Guid? AdditionalSalaryId, string? AdditionalSalaryNumber, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <summary>Units completed on job cards with no piece rate for their operation (so not suggested).</summary>
public sealed record UnratedOperationDto(string Operation, decimal Quantity);

/// <summary>Piece work from job cards: the lines to start a sheet from, the operations without a rate, and units already on another sheet (left out).</summary>
public sealed record PieceworkSuggestionDto(IReadOnlyList<PieceworkLineDto> Lines, IReadOnlyList<UnratedOperationDto> Unrated, int AlreadyPaid);

/// <summary>
/// Another module asks Payroll to deduct an amount from an employee's salary in monthly instalments (an HR advance not accounted for). Payroll records
/// it as a submitted employee loan; its instalments credit Employee Advances (1400), where the amount was debited when it was given.
/// </summary>
public sealed record SalaryDeductionRequested(Guid SourceId, string SourceNumber, Guid CompanyId, Guid EmployeeId, decimal Amount, decimal Instalment,
    DateOnly StartMonth, string Component, string? Remark, DateTimeOffset OccurredAt);

/// <summary>An amount for an employee's final salary slip: severance, unused leave paid out.</summary>
public sealed record FinalPayItem(string Component, string Abbreviation, decimal Amount, bool IsTaxable);

/// <summary>
/// Another module (HR, completing a separation) asks Payroll to pay amounts with the employee's salary of the month containing <paramref name="PayrollDate"/>.
/// Payroll records each as a submitted additional salary (an earning), so the slip takes it into income tax as its component says.
/// </summary>
public sealed record FinalPayRequested(Guid SourceId, string SourceNumber, Guid CompanyId, Guid EmployeeId, DateOnly PayrollDate, IReadOnlyList<FinalPayItem> Items,
    DateTimeOffset OccurredAt);

/// <summary>
/// An amount another module pays with an employee's salary (HR: a per diem or expense claim paid with salary): Payroll adds it as a submitted additional
/// salary for the payroll month containing <paramref name="PayrollDate"/>, under <paramref name="Component"/>.
/// </summary>
public sealed record SalaryEarningRequested(Guid SourceId, string SourceNumber, Guid CompanyId, Guid EmployeeId, DateOnly PayrollDate, string Component,
    string Abbreviation, decimal Amount, bool IsTaxable, string? Remark, DateTimeOffset OccurredAt);

/// <summary>A grade of the salary scale as other modules see it: its steps' monthly salaries, step 1 first.</summary>
public sealed record PayGradeInfo(Guid Id, string Code, string Name, int Rank, IReadOnlyList<decimal> Steps);

/// <summary>An employee's pay on a date: the base, and the grade and step when it comes from the salary scale.</summary>
public sealed record PayPlacementInfo(Guid EmployeeId, decimal Base, Guid? GradeId, string? GradeCode, int? Step);

/// <summary>The salary scale and employees' pay, for HR's promotions (provided by Payroll; without Payroll there is no scale).</summary>
public interface IPayScale
{
    Task<IReadOnlyList<PayGradeInfo>> GradesAsync(Guid companyId, CancellationToken cancellationToken);
    Task<PayPlacementInfo?> PlacementAsync(Guid employeeId, DateOnly date, CancellationToken cancellationToken);
}

/// <summary>
/// HR approved a promotion: from <paramref name="EffectiveDate"/> the employee is on <paramref name="GradeId"/>, at <paramref name="Step"/> or, when none is
/// given, the lowest step paying at least what they earn now, so a promotion never lowers pay. Payroll records it as a new salary assignment.
/// </summary>
public sealed record PromotionApproved(Guid SourceId, string SourceNumber, Guid CompanyId, Guid EmployeeId, Guid GradeId, int? Step, DateOnly EffectiveDate,
    DateTimeOffset OccurredAt);

/// <summary>HR moved an employee to another department whose salary costs go to <paramref name="CostCenterId"/>; Payroll updates the payroll profile.</summary>
public sealed record EmployeeCostCenterChanged(Guid SourceId, string SourceNumber, Guid CompanyId, Guid EmployeeId, Guid CostCenterId, DateTimeOffset OccurredAt);

