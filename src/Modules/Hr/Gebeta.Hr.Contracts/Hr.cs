namespace Gebeta.Hr.Contracts;

public static class HrPermissions
{
    public const string LeaveRead = "hr.leave.read";
    public const string LeaveApply = "hr.leave.apply";
    public const string LeaveApprove = "hr.leave.approve";
    public const string LeaveCancel = "hr.leave.cancel";
    public const string LeaveAllocate = "hr.leave.allocate";
    public const string AttendanceRead = "hr.attendance.read";
    public const string AttendanceCreate = "hr.attendance.create";
    public const string AttendanceEdit = "hr.attendance.edit";
    public const string AttendanceDelete = "hr.attendance.delete";

    /// <summary>Self-service: an employee sees their own leave and balance, and applies for leave for themselves.</summary>
    public const string SelfRead = "hr.self.read";
    public const string SelfApply = "hr.self.apply";

    /// <summary>Per diem and expense claims: see them, make them for employees, approve or reject, pay; and keep the per diem grades.</summary>
    public const string ClaimsRead = "hr.claims.read";
    public const string ClaimsCreate = "hr.claims.create";
    public const string ClaimsApprove = "hr.claims.approve";
    public const string ClaimsCancel = "hr.claims.cancel";
    public const string ClaimsPay = "hr.claims.pay";
    public const string GradesCreate = "hr.grades.create";
    public const string GradesEdit = "hr.grades.edit";

    /// <summary>Separations: see them; start, submit, complete and cancel them and keep clearance templates; clear an employee for a department.</summary>
    public const string SeparationsRead = "hr.separations.read";
    public const string SeparationsCreate = "hr.separations.create";
    public const string SeparationsEdit = "hr.separations.edit";
    public const string SeparationsSubmit = "hr.separations.submit";
    public const string SeparationsCancel = "hr.separations.cancel";
    public const string SeparationsClear = "hr.separations.clear";

    /// <summary>Disciplinary actions: see them; take, cancel them and keep the measures of the work rules.</summary>
    public const string DisciplineRead = "hr.discipline.read";
    public const string DisciplineCreate = "hr.discipline.create";
    public const string DisciplineEdit = "hr.discipline.edit";
    public const string DisciplineCancel = "hr.discipline.cancel";

    /// <summary>Appraisals: see them; keep templates and areas, open and cancel appraisals; review (score) them.</summary>
    public const string AppraisalsRead = "hr.appraisals.read";
    public const string AppraisalsCreate = "hr.appraisals.create";
    public const string AppraisalsEdit = "hr.appraisals.edit";
    public const string AppraisalsCancel = "hr.appraisals.cancel";
    public const string AppraisalsReview = "hr.appraisals.review";

    /// <summary>Employee guarantees: see them; record, release and cancel them and keep the collateral types.</summary>
    public const string GuaranteesRead = "hr.guarantees.read";
    public const string GuaranteesCreate = "hr.guarantees.create";
    public const string GuaranteesEdit = "hr.guarantees.edit";
    public const string GuaranteesSubmit = "hr.guarantees.submit";
    public const string GuaranteesCancel = "hr.guarantees.cancel";

    /// <summary>Jobs, promotions and transfers: see them; record jobs and prepare promotions and transfers; approve them.</summary>
    public const string JobsRead = "hr.jobs.read";
    public const string JobsCreate = "hr.jobs.create";
    public const string JobsEdit = "hr.jobs.edit";
    public const string JobsCancel = "hr.jobs.cancel";
    public const string JobsApprove = "hr.jobs.approve";

    /// <summary>Internal vacancies: see them; announce, take applications, score, award.</summary>
    public const string VacanciesRead = "hr.vacancies.read";
    public const string VacanciesCreate = "hr.vacancies.create";
    public const string VacanciesEdit = "hr.vacancies.edit";
    public const string VacanciesCancel = "hr.vacancies.cancel";
    public const string LeavePlansRead = "hr.leave-plans.read";
    public const string LeavePlansCreate = "hr.leave-plans.create";
    public const string LeavePlansEdit = "hr.leave-plans.edit";
    public const string LeavePlansApprove = "hr.leave-plans.approve";
    public const string LeavePlansCancel = "hr.leave-plans.cancel";
    public const string TrainingRead = "hr.training.read";
    public const string TrainingCreate = "hr.training.create";
    public const string TrainingEdit = "hr.training.edit";
    public const string TrainingApprove = "hr.training.approve";
    public const string TrainingCancel = "hr.training.cancel";
    public const string RecordsRead = "hr.records.read";
    public const string RecordsEdit = "hr.records.edit";
}

public sealed record LeaveApplicationDto(Guid Id, string? Number, Guid CompanyId, Guid EmployeeId, string EmployeeName, string Type,
    DateOnly FromDate, DateOnly ToDate, decimal Days, bool IsPaid, string? Reason, string Status, string? ApprovedBy, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record LeaveBalanceDto(string Type, decimal Allocated, decimal Taken, decimal Balance);

public sealed record AllocationResultDto(int FiscalYear, int Allocated, int AlreadyAllocated, decimal TotalDays);

public sealed record AttendanceDto(Guid EmployeeId, DateOnly Date, string Status);

/// <summary>Published when leave is approved (Payroll and others may react).</summary>
public sealed record LeaveApproved(Guid LeaveId, Guid CompanyId, Guid EmployeeId, string Type, DateOnly FromDate, DateOnly ToDate, decimal Days, bool IsPaid,
    DateTimeOffset OccurredAt);

/// <summary>Self-service: my leave balances and my applications.</summary>
public sealed record MyLeaveDto(IReadOnlyList<LeaveBalanceDto> Balances, IReadOnlyList<LeaveApplicationDto> Applications);


/// <param name="TripRule">None, Breakfast or Dinner.</param>
public sealed record PerDiemComponentDto(string Name, decimal SharePercent, string TripRule);

public sealed record CategoryLimitDto(Guid CategoryId, decimal MonthlyLimit);

/// <param name="Basis">FixedRate or SalaryPercent.</param>
public sealed record PerDiemGradeDto(Guid Id, Guid CompanyId, string Code, string Name, decimal DailyRate, decimal? BedLimitPerNight, decimal? MonthlyExpenseLimit,
    bool IsActive, string Basis, decimal? SalaryPercent, IReadOnlyList<PerDiemComponentDto> Components, TimeOnly? DepartureAfter, TimeOnly? ReturnBefore,
    IReadOnlyList<CategoryLimitDto> CategoryLimits);

public sealed record ExpenseCategoryDto(Guid Id, Guid CompanyId, string Name, string AccountCode, bool IsActive);

public sealed record PerDiemLineDto(string Name, decimal SharePercent, decimal Rate, int Days, int ProvidedFree, int TripRuleOff, decimal Amount);

public sealed record EmployeeGradeDto(Guid EmployeeId, Guid GradeId, string GradeCode);

/// <param name="Kind">PerDiem or Expense.</param>
/// <param name="State">Draft, Pending, Approved, Rejected, Paid or Cancelled.</param>
/// <param name="UsedThisMonth">Expense claims: the employee's other expense claims in the same Ethiopian month (not rejected or cancelled).</param>
public sealed record PerDiemClaimDto(Guid Id, string? Number, Guid CompanyId, string Kind, Guid EmployeeId, string EmployeeName, string GradeCode, DateOnly Date,
    string Purpose, string? Destination, DateOnly? FromDate, DateOnly? ToDate, int Days, int Nights, decimal DailyRate, decimal PerDiemAmount, decimal HotelReceipts,
    decimal? BedLimitPerNight, decimal HotelRefund, decimal ExpenseAmount, decimal? MonthlyLimit, decimal? UsedThisMonth, string AccountCode, decimal Total,
    string Status, string State, string? ApprovedBy, DateTimeOffset? ApprovedAt, string? RejectReason, DateOnly? PaidOn, string? PaidFromAccountCode,
    string? PaymentReference, Guid? AdvanceId = null, string? AdvanceNumber = null, decimal FromAdvance = 0m, string Basis = "FixedRate", decimal? SalaryBase = null,
    decimal? SalaryPercent = null, TimeOnly? DepartureTime = null, TimeOnly? ReturnTime = null, IReadOnlyList<PerDiemLineDto>? Lines = null, Guid? CategoryId = null,
    string? CategoryName = null, decimal? CategoryLimit = null, decimal? UsedInCategory = null, bool PaidWithSalary = false, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record AdvanceSettlementDto(Guid Id, DateOnly Date, string Kind, decimal Amount, string? Reference, Guid? SourceId, string? AccountCode);

/// <param name="State">Draft, Pending, Approved, Rejected, Outstanding, Settled or Cancelled.</param>
public sealed record EmployeeAdvanceDto(Guid Id, string? Number, Guid CompanyId, Guid EmployeeId, string EmployeeName, DateOnly Date, string Purpose, decimal Amount,
    DateOnly SettleBy, string Status, string State, string? ApprovedBy, DateTimeOffset? ApprovedAt, string? RejectReason, DateOnly? PaidOn, string? PaidFromAccountCode,
    string? PaymentReference, decimal Settled, decimal Outstanding, bool Overdue, IReadOnlyList<AdvanceSettlementDto> Settlements, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <summary>A paid claim to post in the general ledger (Accounting posts it when installed, once per source).</summary>
public sealed record HrJournalRequested(Guid SourceId, string SourceNumber, Guid CompanyId, DateOnly PostingDate, string Remark, IReadOnlyList<HrJournalLine> Lines,
    DateTimeOffset OccurredAt);

public sealed record HrJournalLine(string AccountCode, decimal Debit, decimal Credit);

/// <summary>A paid claim was cancelled: Accounting reverses its journal.</summary>
public sealed record HrJournalCancelled(Guid SourceId, DateTimeOffset OccurredAt);

/// <summary>An employee advance as Accounting needs it to pay a supplier's invoice out of it.</summary>
public sealed record EmployeeAdvanceInfo(Guid Id, Guid CompanyId, string? Number, Guid EmployeeId, string EmployeeName, string Purpose, decimal Outstanding);

/// <summary>Employee advances with money still to account for (provided by HR; Accounting pays supplier invoices out of them).</summary>
public interface IEmployeeAdvanceLookup
{
    Task<EmployeeAdvanceInfo?> GetAsync(Guid advanceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<EmployeeAdvanceInfo>> OpenAsync(Guid companyId, CancellationToken cancellationToken);
}

/// <summary>Accounting paid a supplier's invoice out of an employee advance (the employee paid the supplier with it): HR records it against the advance.</summary>
public sealed record AdvanceSpentOnInvoice(Guid AdvanceId, Guid PaymentId, string PaymentNumber, string InvoiceNumbers, string SupplierName, DateOnly Date, decimal Amount,
    DateTimeOffset OccurredAt);

/// <summary>That payment was cancelled: the amount is outstanding on the advance again.</summary>
public sealed record AdvanceInvoicePaymentCancelled(Guid AdvanceId, Guid PaymentId, DateTimeOffset OccurredAt);

public sealed record ClearanceTemplateDto(Guid Id, Guid CompanyId, string Name, IReadOnlyList<string> Departments);

public sealed record ClearanceItemDto(string Department, bool Cleared, string? ClearedBy, DateTimeOffset? ClearedAt, string? Remark);

/// <param name="State">Draft, Clearance (submitted, departments clearing), Completed or Cancelled.</param>
/// <param name="SeverancePayableByLaw">The law's default for the reason and service; <paramref name="SeveranceOverride"/> says why HR decided otherwise.</param>
public sealed record SeparationDto(Guid Id, string? Number, Guid CompanyId, Guid EmployeeId, string EmployeeName, DateOnly DateOfJoining, DateOnly NoticeDate,
    string Reason, DateOnly LastWorkingDay, decimal MonthlyWage, decimal DailyWage, decimal ServiceYears, bool SeverancePayable, bool SeverancePayableByLaw,
    string? SeveranceOverride, decimal SeveranceDays, decimal AdditionalDays, decimal SeveranceAmount, decimal LeaveDays, decimal LeavePay,
    decimal AdvancesOutstanding, decimal NetSettlement, string Status, string State, IReadOnlyList<ClearanceItemDto> Clearance, string? Remark,
    DateTimeOffset? CompletedAt, string? CompletedBy, bool PaidThroughPayroll = false, bool SeveranceTaxable = false, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record DisciplinaryActionTypeDto(Guid Id, Guid CompanyId, string Name, string Kind, int? ValidityMonths, bool IsActive);

/// <param name="State">Draft, InForce, Expired or Cancelled.</param>
public sealed record DisciplinaryActionDto(Guid Id, string? Number, Guid CompanyId, Guid EmployeeId, string EmployeeName, Guid TypeId, string TypeName, string Kind,
    DateOnly Date, DateOnly IncidentDate, DateOnly KnownOn, string Description, DateOnly? ExpiresOn, DateOnly? SuspensionFrom, DateOnly? SuspensionTo,
    string Status, string State, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record CollateralTypeDto(Guid Id, Guid CompanyId, string Name, bool IsActive);

public sealed record GuaranteeWitnessDto(Guid EmployeeId, string EmployeeName, DateOnly Date);

public sealed record GuarantorDto(string FullName, DateOnly DateOfBirth, string? SubCity, string? Woreda, string? Kebele, string? HouseNumber, string? Phone,
    string? PlaceOfWork, decimal? MonthlyIncome);

/// <param name="Kind">ForOthers (the employee guarantees someone to an outside organisation) or OfEmployee (a guarantor stands for the employee).</param>
/// <param name="State">Draft, Active, Released or Cancelled.</param>
public sealed record EmployeeGuaranteeDto(Guid Id, string? Number, Guid CompanyId, string Kind, Guid EmployeeId, string EmployeeName, DateOnly Date,
    string? Beneficiary, string? BeneficiaryAddress, string? GuaranteedPerson, decimal? Amount, GuarantorDto? Guarantor, Guid? CollateralTypeId,
    string? CollateralTypeName, decimal? CollateralValue, string? CollateralDescription, IReadOnlyList<GuaranteeWitnessDto> Witnesses, string? Remark,
    string Status, string State, DateOnly? ReleasedOn, string? ReleaseReason, string? ReleasedBy, Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

/// <param name="Reason">Hire, Promotion, Transfer, Demotion or Correction.</param>
/// <param name="Employees">Employees whose job in force today is at this branch.</param>
public sealed record BranchOfficeDto(Guid Id, Guid CompanyId, string Name, string? Address, string? Phone, bool IsActive, int Employees);

public sealed record EmployeeJobDto(Guid Id, Guid EmployeeId, DateOnly FromDate, string Designation, string Department, string? Location, string Reason, string? SourceNumber,
    string? Remark);

public sealed record JobChangeLineDto(Guid EmployeeId, string EmployeeName, string? FromDesignation, string? FromDepartment, string? FromLocation, string ToDesignation,
    string ToDepartment, string? ToLocation, string? FromGradeCode, int? FromStep, decimal? FromBase, Guid? ToGradeId, string? ToGradeCode, int? ToStep, decimal? ToBase);

/// <param name="Kind">Promotion or Transfer.</param>
/// <param name="Status">Draft or Submitted (approved).</param>
public sealed record JobChangeDto(Guid Id, string? Number, Guid CompanyId, string Kind, DateOnly Date, string Reason, Guid? CostCenterId, string Status,
    IReadOnlyList<JobChangeLineDto> Lines, string? PreparedBy);

public sealed record VacancyCriterionDto(string Name, decimal Weight);

/// <param name="Status">Applied, Rejected or Selected.</param>
/// <param name="Rank">The place among those scored and not rejected; none before scoring.</param>
public sealed record VacancyApplicantDto(Guid EmployeeId, string EmployeeName, string? CurrentDesignation, string? CurrentDepartment, string? CurrentGradeCode,
    DateOnly AppliedOn, IReadOnlyDictionary<string, decimal> Scores, decimal? Total, int? Rank, string Status, string? RejectReason, bool SelfApplied);

/// <param name="State">Draft, Open, Closed, Awarded or Cancelled.</param>
public sealed record VacancyDto(Guid Id, string? Number, Guid CompanyId, DateOnly Date, string Designation, string Department, string? Location, Guid? GradeId,
    string? GradeCode, int Positions, DateOnly ClosingDate, decimal PassMark, string? Requirements, string State, IReadOnlyList<VacancyCriterionDto> Criteria,
    IReadOnlyList<VacancyApplicantDto> Applicants, int ApplicantCount, Guid? PromotionId, string? PromotionNumber, string Status = "Draft", Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record AppraisalCriterionDto(string Name, decimal Weight);

public sealed record AppraisalTemplateDto(Guid Id, Guid CompanyId, string Name, IReadOnlyList<AppraisalCriterionDto> Criteria, bool IsActive);

public sealed record ImprovementAreaDto(Guid Id, string Name);

public sealed record CriterionScoreDto(string Name, decimal Weight, decimal? Self, decimal? Reviewer);

/// <param name="State">Open (waiting for the self assessment), SelfAssessed, Reviewed or Cancelled.</param>
/// <param name="Rating">Excellent, VeryGood, Good, Satisfactory or Unsatisfactory, from the reviewer's total.</param>
public sealed record AppraisalDto(Guid Id, string? Number, Guid CompanyId, Guid EmployeeId, string EmployeeName, string TemplateName, DateOnly PeriodFrom, DateOnly PeriodTo,
    string? Reviewer, IReadOnlyList<CriterionScoreDto> Scores, decimal? SelfTotal, decimal? Total, string? Rating, string? Reflection, DateTimeOffset? SelfAssessedAt,
    IReadOnlyList<string> ImprovementAreas, string? ReviewerComment, string? ReviewedBy, DateTimeOffset? ReviewedAt, string Status, string State,
    Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record LeavePlanPartDto(DateOnly From, DateOnly To, decimal Days, Guid? ApplicationId);

public sealed record LeavePlanDto(Guid Id, Guid CompanyId, Guid EmployeeId, string EmployeeName, string? Department, int FiscalYear, string Status,
    IReadOnlyList<LeavePlanPartDto> Parts, decimal TotalDays, string? DecidedBy, string? RejectReason);

public sealed record LeaveExpiryRowDto(Guid EmployeeId, string EmployeeNumber, string EmployeeName, decimal Days);

/// <summary>Annual leave of <paramref name="FiscalYear"/> and earlier left unused; <paramref name="Applied"/> when it was taken off the balances.</summary>
public sealed record LeaveExpiryDto(int FiscalYear, bool Applied, IReadOnlyList<LeaveExpiryRowDto> Rows, decimal TotalDays);

/// <param name="WeeklyHours">Five weekdays and Saturday: at most 48 (Art. 61).</param>
public sealed record AttendancePolicyDto(TimeOnly StartTime, int GraceMinutes, decimal WeekdayHours, decimal SaturdayHours, int BreakMinutes, decimal WeeklyHours);

public sealed record UnmatchedBadgeDto(string Badge, int Punches);

public sealed record PunchProblemDto(int Line, string Problem);

/// <summary>What an imported device log gave: punches added, ones already there, badges matching no employee, lines that could not be used.</summary>
public sealed record PunchImportDto(int Imported, int Duplicates, DateOnly From, DateOnly To, IReadOnlyList<UnmatchedBadgeDto> Unmatched, int UnmatchedPunches,
    IReadOnlyList<PunchProblemDto> Problems, int ProblemCount);

public sealed record PunchDto(Guid Id, Guid EmployeeId, DateTime Time, string Direction, string Source, string? Device, string? Reason);

public sealed record AttendanceDayDto(Guid EmployeeId, string EmployeeNumber, string EmployeeName, DateOnly Date, DateTime? FirstIn, DateTime? LastOut, int Punches,
    decimal Hours, decimal NormalHours, int LateMinutes, decimal ExtraHours, string? ExtraKind, string Status);

/// <param name="ExtraHours">Beyond the normal hours on working days (× 1.5 when approved as overtime, Art. 68).</param>
/// <param name="RestDayHours">Worked on Sunday or a holiday (× 2 and × 2.5).</param>
public sealed record AttendanceSummaryDto(Guid EmployeeId, string EmployeeNumber, string EmployeeName, int DaysPresent, int DaysLate, int LateMinutes, int HalfDays,
    int Absences, int MissingPunches, decimal Hours, decimal ExtraHours, decimal RestDayHours);

public sealed record AttendanceDaysDto(DateOnly From, DateOnly To, IReadOnlyList<AttendanceSummaryDto> Summary, IReadOnlyList<AttendanceDayDto> Days, IReadOnlyList<PunchDto> Punches);

public sealed record AttendanceProcessDto(DateOnly From, DateOnly To, int Absences, int HalfDays, int AlreadyRecorded, int MissingPunches);

/// <param name="TrainingsDelivered">Trainings held against this line; <paramref name="Trained"/> the people who attended them.</param>
public sealed record TrainingPlanDto(Guid Id, Guid CompanyId, int FiscalYear, string Subject, string Kind, string? Provider, string? Location, string Priority, string SkillGap,
    string ExpectedOutcome, decimal PlannedCost, int FemaleTrainees, int MaleTrainees, IReadOnlyList<int> Months, IReadOnlyList<string> Departments, string Status,
    string? ApprovedBy, int TrainingsDelivered, int Trained, decimal ActualCost);

public sealed record TrainingParticipantDto(Guid EmployeeId, string EmployeeName, string? Department, int DaysPresent, string Result, decimal? Score, string? Certificate,
    int? Feedback, string? FeedbackComment, int? Impact, string? ImpactNote, string? ImpactBy);

public sealed record TrainingEventDto(Guid Id, string? Number, Guid CompanyId, string Title, string Kind, Guid? PlanId, string? Provider, string? Location, DateOnly StartDate,
    DateOnly EndDate, int Days, decimal Cost, string State, IReadOnlyList<TrainingParticipantDto> Participants, int ParticipantCount, int Passed, decimal? AverageFeedback,
    decimal? AverageImpact, string Status = "Draft", Guid? AmendedFromId = null, string? AmendedFromNumber = null, Guid? AmendedById = null, string? AmendedByNumber = null);

public sealed record CommitmentGuarantorDto(string FullName, string? Phone, string? SubCity, string? Woreda, string? Kebele, string? HouseNumber, string? Workplace, decimal? MonthlySalary);

/// <param name="OutstandingToday">What the employee would repay leaving today: the cost of the service months not yet served.</param>
public sealed record TrainingCommitmentDto(Guid Id, Guid CompanyId, Guid EmployeeId, string EmployeeName, string Program, string Institution, string Level, DateOnly StartDate,
    DateOnly EndDate, decimal Cost, int ServiceMonths, DateOnly ServiceEnds, int MonthsServed, decimal OutstandingToday, CommitmentGuarantorDto Guarantor, IReadOnlyList<string> Witnesses,
    string? EmployeeObligation, string? CompanyObligation, string Status, string? DecidedBy, string? RejectReason);

public sealed record EmployeeTrainingDto(IReadOnlyList<TrainingEventDto> Trainings, IReadOnlyList<TrainingCommitmentDto> Commitments, decimal OutstandingToday);

public sealed record AddressDto(string? Region, string? SubCity, string? Woreda, string? Kebele, string? HouseNumber, string? Town);

public sealed record EmergencyContactDto(string? Name, string? Relationship, string? Phone);

public sealed record ChildDto(string? Name, string? Sex, DateOnly DateOfBirth, int? Age = null);

public sealed record EducationDto(string? Level, string? Field, string? Institution, int YearCompleted, decimal? Cgpa, bool Verified = false, string? VerifiedBy = null, DateOnly? VerifiedOn = null);

public sealed record ExperienceDto(string? Employer, string? Position, DateOnly From, DateOnly To);

/// <param name="RetiresOn">The day the employee reaches pensionable age (60).</param>
public sealed record EmployeeRecordDto(Guid EmployeeId, string EmployeeNumber, string EmployeeName, DateOnly DateOfJoining, DateOnly? DateOfBirth, int? Age, DateOnly? RetiresOn,
    AddressDto BirthPlace, string Nationality, string? MaritalStatus, string? MotherName, string? SpouseName, string? FaydaNumber, string? PensionNumber, string? Phone,
    string? PersonalEmail, AddressDto Address, EmergencyContactDto? Emergency, IReadOnlyList<ChildDto> Children, IReadOnlyList<EducationDto> Education,
    IReadOnlyList<ExperienceDto> Experience, decimal PriorYears, decimal ServiceYears, string? HighestEducation);

/// <param name="Missing">What the record still lacks: DateOfBirth, Fayda, Pension, Phone, Emergency, Education.</param>
public sealed record EmployeeRecordSummaryDto(Guid EmployeeId, string EmployeeNumber, string EmployeeName, string? Department, int? Age, DateOnly? RetiresOn, string? HighestEducation,
    int UnverifiedEducation, decimal PriorYears, decimal ServiceYears, int Children, IReadOnlyList<string> Missing);

