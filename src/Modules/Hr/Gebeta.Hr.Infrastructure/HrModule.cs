using Gebeta.Application;
using Gebeta.Hr.Application;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Attendance;
using Gebeta.Hr.Domain.Records;
using Gebeta.Hr.Domain.Training;
using Gebeta.Hr.Infrastructure.Persistence;
using Gebeta.Hr.Presentation;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Gebeta.Hr.Domain.Leave;
using Gebeta.Payroll.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Hr.Infrastructure;

/// <summary>
/// HR (docs/modules/hr.md): leave under Ethiopian labour law and attendance. Runs on Core alone;
/// with Payroll installed it provides payment days (unpaid leave, absences, sick leave beyond full pay).
/// </summary>
public sealed class HrModule : IErpModule
{
    public const string Id = "hr";

    public ModuleInfo Info { get; } = new(Id, "HR", new Version(0, 1, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = ["payroll", "accounting", "cash"];
    public IReadOnlyList<Type> PermissionNames => [typeof(HrPermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        context.RequireInstitutions();

        services.AddDbContext<HrDbContext>((sp, options) => HrDbContext.Configure(options, sp.GetRequiredService<ICurrentInstitution>().Required.MainConnection));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<HrDbContext>>(); // this module's records in /api/history
        services.AddScoped<IHrUnitOfWork>(sp => sp.GetRequiredService<HrDbContext>());
        services.AddScoped<IHrNumbers, HrNumbers>();
        services.AddScoped<ILeaveRepository, LeaveRepository>();
        services.AddScoped<IAttendanceRepository, AttendanceRepository>();
        services.AddScoped<Gebeta.Hr.Domain.Travel.IPerDiemRepository, PerDiemRepository>();
        services.AddScoped<Gebeta.Hr.Domain.Travel.IEmployeeAdvanceRepository, EmployeeAdvanceRepository>();
        services.AddScoped<Gebeta.Hr.Domain.Leaving.ISeparationRepository, SeparationRepository>();
        services.AddScoped<Gebeta.Hr.Domain.Discipline.IDisciplineRepository, DisciplineRepository>();
        services.AddScoped<Gebeta.Hr.Domain.Performance.IAppraisalRepository, AppraisalRepository>();
        services.AddScoped<AppraisalHandler>();
        services.AddScoped<ICommandHandler<CreateAppraisalTemplateCommand, AppraisalTemplateDto>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<ICommandHandler<UpdateAppraisalTemplateCommand, AppraisalTemplateDto>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<ICommandHandler<CreateImprovementAreaCommand, ImprovementAreaDto>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<ICommandHandler<OpenAppraisalCommand, AppraisalDto>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<ICommandHandler<UpdateAppraisalCommand, AppraisalDto>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<ICommandHandler<DeleteAppraisalCommand, AppraisalDto>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<ICommandHandler<AssessSelfCommand, AppraisalDto>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<ICommandHandler<ReviewAppraisalCommand, AppraisalDto>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<ICommandHandler<CancelAppraisalCommand, AppraisalDto>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<ICommandHandler<AssessMyselfCommand, AppraisalDto>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<IQueryHandler<ListAppraisalTemplatesQuery, IReadOnlyList<AppraisalTemplateDto>>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<IQueryHandler<ListImprovementAreasQuery, IReadOnlyList<ImprovementAreaDto>>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<IQueryHandler<ListAppraisalsQuery, IReadOnlyList<AppraisalDto>>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<IQueryHandler<GetAppraisalQuery, AppraisalDto>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<IQueryHandler<MyAppraisalsQuery, IReadOnlyList<AppraisalDto>>>(sp => sp.GetRequiredService<AppraisalHandler>());
        services.AddScoped<Gebeta.Hr.Domain.Guarantees.IGuaranteeRepository, GuaranteeRepository>();
        services.AddScoped<GuaranteeHandler>();
        services.AddScoped<ICommandHandler<CreateCollateralTypeCommand, CollateralTypeDto>>(sp => sp.GetRequiredService<GuaranteeHandler>());
        services.AddScoped<ICommandHandler<UpdateCollateralTypeCommand, CollateralTypeDto>>(sp => sp.GetRequiredService<GuaranteeHandler>());
        services.AddScoped<IQueryHandler<ListCollateralTypesQuery, IReadOnlyList<CollateralTypeDto>>>(sp => sp.GetRequiredService<GuaranteeHandler>());
        services.AddScoped<ICommandHandler<RecordGuaranteeCommand, EmployeeGuaranteeDto>>(sp => sp.GetRequiredService<GuaranteeHandler>());
        services.AddScoped<ICommandHandler<UpdateGuaranteeCommand, EmployeeGuaranteeDto>>(sp => sp.GetRequiredService<GuaranteeHandler>());
        services.AddScoped<ICommandHandler<DeleteGuaranteeCommand, EmployeeGuaranteeDto>>(sp => sp.GetRequiredService<GuaranteeHandler>());
        services.AddScoped<IQueryHandler<ListGuaranteesQuery, IReadOnlyList<EmployeeGuaranteeDto>>>(sp => sp.GetRequiredService<GuaranteeHandler>());
        services.AddScoped<ICommandHandler<GuaranteeActionCommand, EmployeeGuaranteeDto>>(sp => sp.GetRequiredService<GuaranteeHandler>());
        services.AddScoped<ICommandHandler<ReleaseGuaranteeCommand, EmployeeGuaranteeDto>>(sp => sp.GetRequiredService<GuaranteeHandler>());
        services.AddScoped<Gebeta.Hr.Domain.Jobs.IJobRepository, JobRepository>();
        context.Capabilities.UseWithFallback<Gebeta.Payroll.Contracts.IPayScale, NoPayScale>(); // the salary scale, when Payroll is installed
        services.AddScoped<IHrPayScale, HrPayScale>();
        services.AddScoped<JobHandler>();
        services.AddScoped<ICommandHandler<RecordJobCommand, EmployeeJobDto>>(sp => sp.GetRequiredService<JobHandler>());
        services.AddScoped<IQueryHandler<JobHistoryQuery, IReadOnlyList<EmployeeJobDto>>>(sp => sp.GetRequiredService<JobHandler>());
        services.AddScoped<IQueryHandler<CurrentJobsQuery, IReadOnlyList<EmployeeJobDto>>>(sp => sp.GetRequiredService<JobHandler>());
        services.AddScoped<ICommandHandler<CreateJobChangeCommand, JobChangeDto>>(sp => sp.GetRequiredService<JobHandler>());
        services.AddScoped<ICommandHandler<UpdateJobChangeCommand, JobChangeDto>>(sp => sp.GetRequiredService<JobHandler>());
        services.AddScoped<ICommandHandler<DeleteJobChangeCommand, JobChangeDto>>(sp => sp.GetRequiredService<JobHandler>());
        services.AddScoped<IQueryHandler<ListJobChangesQuery, IReadOnlyList<JobChangeDto>>>(sp => sp.GetRequiredService<JobHandler>());
        services.AddScoped<IQueryHandler<GetJobChangeQuery, JobChangeDto>>(sp => sp.GetRequiredService<JobHandler>());
        services.AddScoped<ICommandHandler<JobChangeActionCommand, JobChangeDto>>(sp => sp.GetRequiredService<JobHandler>());
        services.AddScoped<ICommandHandler<CreateBranchOfficeCommand, BranchOfficeDto>>(sp => sp.GetRequiredService<JobHandler>());
        services.AddScoped<ICommandHandler<UpdateBranchOfficeCommand, BranchOfficeDto>>(sp => sp.GetRequiredService<JobHandler>());
        services.AddScoped<IQueryHandler<ListBranchOfficesQuery, IReadOnlyList<BranchOfficeDto>>>(sp => sp.GetRequiredService<JobHandler>());
        services.AddScoped<Gebeta.Hr.Domain.Jobs.IVacancyRepository, VacancyRepository>();
        services.AddScoped<ILeavePlanRepository, LeavePlanRepository>();
        services.AddScoped<LeavePlanHandler>();
        services.AddScoped<ICommandHandler<ProposeLeavePlanCommand, LeavePlanDto>>(sp => sp.GetRequiredService<LeavePlanHandler>());
        services.AddScoped<ICommandHandler<ProposeMyLeavePlanCommand, LeavePlanDto>>(sp => sp.GetRequiredService<LeavePlanHandler>());
        services.AddScoped<ICommandHandler<ChangeLeavePlanCommand, LeavePlanDto>>(sp => sp.GetRequiredService<LeavePlanHandler>());
        services.AddScoped<ICommandHandler<LeavePlanActionCommand, LeavePlanDto>>(sp => sp.GetRequiredService<LeavePlanHandler>());
        services.AddScoped<ICommandHandler<TakeLeavePlanPartCommand, LeavePlanDto>>(sp => sp.GetRequiredService<LeavePlanHandler>());
        services.AddScoped<IQueryHandler<ListLeavePlansQuery, IReadOnlyList<LeavePlanDto>>>(sp => sp.GetRequiredService<LeavePlanHandler>());
        services.AddScoped<IQueryHandler<MyLeavePlansQuery, IReadOnlyList<LeavePlanDto>>>(sp => sp.GetRequiredService<LeavePlanHandler>());
        services.AddScoped<IQueryHandler<LeaveExpiryPreviewQuery, LeaveExpiryDto>>(sp => sp.GetRequiredService<LeavePlanHandler>());
        services.AddScoped<ICommandHandler<ExpireLeaveCommand, LeaveExpiryDto>>(sp => sp.GetRequiredService<LeavePlanHandler>());
        services.AddScoped<VacancyHandler>();
        services.AddScoped<ICommandHandler<AnnounceVacancyCommand, VacancyDto>>(sp => sp.GetRequiredService<VacancyHandler>());
        services.AddScoped<ICommandHandler<UpdateVacancyCommand, VacancyDto>>(sp => sp.GetRequiredService<VacancyHandler>());
        services.AddScoped<ICommandHandler<DeleteVacancyCommand, VacancyDto>>(sp => sp.GetRequiredService<VacancyHandler>());
        services.AddScoped<IQueryHandler<ListVacanciesQuery, IReadOnlyList<VacancyDto>>>(sp => sp.GetRequiredService<VacancyHandler>());
        services.AddScoped<IQueryHandler<GetVacancyQuery, VacancyDto>>(sp => sp.GetRequiredService<VacancyHandler>());
        services.AddScoped<ICommandHandler<VacancyActionCommand, VacancyDto>>(sp => sp.GetRequiredService<VacancyHandler>());
        services.AddScoped<ICommandHandler<ApplyForVacancyCommand, VacancyDto>>(sp => sp.GetRequiredService<VacancyHandler>());
        services.AddScoped<ICommandHandler<ScoreApplicantCommand, VacancyDto>>(sp => sp.GetRequiredService<VacancyHandler>());
        services.AddScoped<ICommandHandler<RejectApplicantCommand, VacancyDto>>(sp => sp.GetRequiredService<VacancyHandler>());
        services.AddScoped<ICommandHandler<AwardVacancyCommand, VacancyDto>>(sp => sp.GetRequiredService<VacancyHandler>());
        services.AddScoped<IQueryHandler<MyVacanciesQuery, IReadOnlyList<VacancyDto>>>(sp => sp.GetRequiredService<VacancyHandler>());
        services.AddScoped<ICommandHandler<ApplyMyselfCommand, VacancyDto>>(sp => sp.GetRequiredService<VacancyHandler>());
        services.AddScoped<DisciplineHandler>();
        services.AddScoped<ICommandHandler<CreateDisciplinaryTypeCommand, DisciplinaryActionTypeDto>>(sp => sp.GetRequiredService<DisciplineHandler>());
        services.AddScoped<ICommandHandler<UpdateDisciplinaryTypeCommand, DisciplinaryActionTypeDto>>(sp => sp.GetRequiredService<DisciplineHandler>());
        services.AddScoped<IQueryHandler<ListDisciplinaryTypesQuery, IReadOnlyList<DisciplinaryActionTypeDto>>>(sp => sp.GetRequiredService<DisciplineHandler>());
        services.AddScoped<ICommandHandler<TakeDisciplinaryActionCommand, DisciplinaryActionDto>>(sp => sp.GetRequiredService<DisciplineHandler>());
        services.AddScoped<ICommandHandler<UpdateDisciplinaryActionCommand, DisciplinaryActionDto>>(sp => sp.GetRequiredService<DisciplineHandler>());
        services.AddScoped<ICommandHandler<DeleteDisciplinaryActionCommand, DisciplinaryActionDto>>(sp => sp.GetRequiredService<DisciplineHandler>());
        services.AddScoped<IQueryHandler<ListDisciplinaryActionsQuery, IReadOnlyList<DisciplinaryActionDto>>>(sp => sp.GetRequiredService<DisciplineHandler>());
        services.AddScoped<ICommandHandler<DisciplinaryActionCommand, DisciplinaryActionDto>>(sp => sp.GetRequiredService<DisciplineHandler>());
        services.AddScoped<SeparationHandler>();
        services.AddScoped<ICommandHandler<CreateClearanceTemplateCommand, ClearanceTemplateDto>>(sp => sp.GetRequiredService<SeparationHandler>());
        services.AddScoped<ICommandHandler<UpdateClearanceTemplateCommand, ClearanceTemplateDto>>(sp => sp.GetRequiredService<SeparationHandler>());
        services.AddScoped<IQueryHandler<ListClearanceTemplatesQuery, IReadOnlyList<ClearanceTemplateDto>>>(sp => sp.GetRequiredService<SeparationHandler>());
        services.AddScoped<ICommandHandler<StartSeparationCommand, SeparationDto>>(sp => sp.GetRequiredService<SeparationHandler>());
        services.AddScoped<ICommandHandler<UpdateSeparationCommand, SeparationDto>>(sp => sp.GetRequiredService<SeparationHandler>());
        services.AddScoped<ICommandHandler<DeleteSeparationCommand, SeparationDto>>(sp => sp.GetRequiredService<SeparationHandler>());
        services.AddScoped<IQueryHandler<GetSeparationQuery, SeparationDto>>(sp => sp.GetRequiredService<SeparationHandler>());
        services.AddScoped<IQueryHandler<ListSeparationsQuery, IReadOnlyList<SeparationDto>>>(sp => sp.GetRequiredService<SeparationHandler>());
        services.AddScoped<ICommandHandler<SeparationActionCommand, SeparationDto>>(sp => sp.GetRequiredService<SeparationHandler>());
        services.AddScoped<ICommandHandler<ClearSeparationCommand, SeparationDto>>(sp => sp.GetRequiredService<SeparationHandler>());
        services.AddScoped<IModuleMigrator, HrMigrator>();
        services.AddOutboxDispatcher<HrDbContext>(Id, HrDbContext.SchemaName);

        // Payment days for Payroll; only used when Payroll is installed.
        context.Capabilities.Provide<IPaymentDaysProvider, HrPaymentDays>();
        context.Capabilities.Provide<IAttendanceExtraHoursLookup, HrAttendanceExtraHours>(); // time-clock extra hours for overtime sheets

        // Employee advances for Accounting, which pays supplier invoices out of them and tells HR.
        context.Capabilities.Provide<IEmployeeAdvanceLookup, HrEmployeeAdvances>();
        services.AddIntegrationEventConsumer<AdvanceSpentOnInvoice, AdvanceSpentOnInvoiceConsumer, HrDbContext>(Id);
        services.AddIntegrationEventConsumer<AdvanceInvoicePaymentCancelled, AdvanceInvoicePaymentCancelledConsumer, HrDbContext>(Id);

        services.AddScoped<LeaveHandler>();
        services.AddScoped<HrSelfServiceHandler>();
        services.AddScoped<IQueryHandler<MyLeaveQuery, MyLeaveDto>>(sp => sp.GetRequiredService<HrSelfServiceHandler>());
        services.AddScoped<ICommandHandler<ApplyMyLeaveCommand, LeaveApplicationDto>>(sp => sp.GetRequiredService<HrSelfServiceHandler>());
        services.AddScoped<ICommandHandler<ApplyLeaveCommand, LeaveApplicationDto>>(sp => sp.GetRequiredService<LeaveHandler>());
        services.AddScoped<ICommandHandler<UpdateLeaveCommand, LeaveApplicationDto>>(sp => sp.GetRequiredService<LeaveHandler>());
        services.AddScoped<ICommandHandler<DeleteLeaveCommand, LeaveApplicationDto>>(sp => sp.GetRequiredService<LeaveHandler>());
        services.AddScoped<ICommandHandler<ApproveLeaveCommand, LeaveApplicationDto>>(sp => sp.GetRequiredService<LeaveHandler>());
        services.AddScoped<ICommandHandler<CancelLeaveCommand, LeaveApplicationDto>>(sp => sp.GetRequiredService<LeaveHandler>());
        services.AddScoped<IQueryHandler<ListLeaveQuery, IReadOnlyList<LeaveApplicationDto>>>(sp => sp.GetRequiredService<LeaveHandler>());
        services.AddScoped<IQueryHandler<LeaveBalanceQuery, IReadOnlyList<LeaveBalanceDto>>>(sp => sp.GetRequiredService<LeaveHandler>());
        services.AddScoped<ICommandHandler<AllocateAnnualLeaveCommand, AllocationResultDto>>(sp => sp.GetRequiredService<LeaveHandler>());
        services.AddScoped<ICommandHandler<RecordOpeningLeaveCommand, LeaveBalanceDto>>(sp => sp.GetRequiredService<LeaveHandler>());
        services.AddScoped<PerDiemHandler>();
        services.AddScoped<ICommandHandler<CreateGradeCommand, PerDiemGradeDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<CreateExpenseCategoryCommand, ExpenseCategoryDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<UpdateExpenseCategoryCommand, ExpenseCategoryDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<IQueryHandler<ListExpenseCategoriesQuery, IReadOnlyList<ExpenseCategoryDto>>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<UpdateGradeCommand, PerDiemGradeDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<IQueryHandler<ListGradesQuery, IReadOnlyList<PerDiemGradeDto>>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<SetEmployeeGradeCommand, EmployeeGradeDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<IQueryHandler<ListEmployeeGradesQuery, IReadOnlyList<EmployeeGradeDto>>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<CreateClaimCommand, PerDiemClaimDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<UpdateClaimCommand, PerDiemClaimDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<DeleteClaimCommand, PerDiemClaimDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<IQueryHandler<GetClaimQuery, PerDiemClaimDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<IQueryHandler<ListClaimsQuery, IReadOnlyList<PerDiemClaimDto>>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<ClaimActionCommand, PerDiemClaimDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<RejectClaimCommand, PerDiemClaimDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<PayClaimCommand, PerDiemClaimDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<RequestAdvanceCommand, EmployeeAdvanceDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<UpdateAdvanceCommand, EmployeeAdvanceDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<DeleteAdvanceCommand, EmployeeAdvanceDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<IQueryHandler<GetAdvanceQuery, EmployeeAdvanceDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<IQueryHandler<ListAdvancesQuery, IReadOnlyList<EmployeeAdvanceDto>>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<AdvanceActionCommand, EmployeeAdvanceDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<RejectAdvanceCommand, EmployeeAdvanceDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<PayAdvanceCommand, EmployeeAdvanceDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<ReturnAdvanceCashCommand, EmployeeAdvanceDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<ICommandHandler<RecoverAdvanceFromSalaryCommand, EmployeeAdvanceDto>>(sp => sp.GetRequiredService<PerDiemHandler>());
        services.AddScoped<IEmployeeRecordRepository, EmployeeRecordRepository>();
        services.AddScoped<RecordHandler>();
        services.AddScoped<IQueryHandler<GetEmployeeRecordQuery, EmployeeRecordDto>>(sp => sp.GetRequiredService<RecordHandler>());
        services.AddScoped<ICommandHandler<ChangePersonalCommand, EmployeeRecordDto>>(sp => sp.GetRequiredService<RecordHandler>());
        services.AddScoped<ICommandHandler<ChangeContactCommand, EmployeeRecordDto>>(sp => sp.GetRequiredService<RecordHandler>());
        services.AddScoped<ICommandHandler<ChangeMyContactCommand, EmployeeRecordDto>>(sp => sp.GetRequiredService<RecordHandler>());
        services.AddScoped<ICommandHandler<ReplaceChildrenCommand, EmployeeRecordDto>>(sp => sp.GetRequiredService<RecordHandler>());
        services.AddScoped<ICommandHandler<ReplaceEducationCommand, EmployeeRecordDto>>(sp => sp.GetRequiredService<RecordHandler>());
        services.AddScoped<ICommandHandler<VerifyEducationCommand, EmployeeRecordDto>>(sp => sp.GetRequiredService<RecordHandler>());
        services.AddScoped<ICommandHandler<ReplaceExperienceCommand, EmployeeRecordDto>>(sp => sp.GetRequiredService<RecordHandler>());
        services.AddScoped<IQueryHandler<MyRecordQuery, EmployeeRecordDto>>(sp => sp.GetRequiredService<RecordHandler>());
        services.AddScoped<IQueryHandler<ListEmployeeRecordsQuery, IReadOnlyList<EmployeeRecordSummaryDto>>>(sp => sp.GetRequiredService<RecordHandler>());
        services.AddScoped<ITrainingRepository, TrainingRepository>();
        services.AddScoped<TrainingHandler>();
        services.AddScoped<ICommandHandler<CreateTrainingPlanCommand, TrainingPlanDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<ChangeTrainingPlanCommand, TrainingPlanDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<TrainingPlanActionCommand, TrainingPlanDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<IQueryHandler<ListTrainingPlansQuery, IReadOnlyList<TrainingPlanDto>>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<ScheduleTrainingCommand, TrainingEventDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<UpdateTrainingCommand, TrainingEventDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<DeleteTrainingCommand, TrainingEventDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<AddTraineesCommand, TrainingEventDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<RemoveTraineeCommand, TrainingEventDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<RecordTrainingResultCommand, TrainingEventDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<TrainingEventActionCommand, TrainingEventDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<EvaluateTrainingCommand, TrainingEventDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<EvaluateMyTrainingCommand, TrainingEventDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<AssessTrainingImpactCommand, TrainingEventDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<IQueryHandler<ListTrainingEventsQuery, IReadOnlyList<TrainingEventDto>>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<IQueryHandler<GetTrainingEventQuery, TrainingEventDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<ProposeCommitmentCommand, TrainingCommitmentDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICommandHandler<CommitmentActionCommand, TrainingCommitmentDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<IQueryHandler<ListCommitmentsQuery, IReadOnlyList<TrainingCommitmentDto>>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<IQueryHandler<GetCommitmentQuery, TrainingCommitmentDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<IQueryHandler<EmployeeTrainingQuery, EmployeeTrainingDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<IQueryHandler<MyTrainingQuery, EmployeeTrainingDto>>(sp => sp.GetRequiredService<TrainingHandler>());
        services.AddScoped<ICheckinRepository, CheckinRepository>();
        services.AddScoped<CheckinHandler>();
        services.AddScoped<IQueryHandler<GetAttendancePolicyQuery, AttendancePolicyDto>>(sp => sp.GetRequiredService<CheckinHandler>());
        services.AddScoped<ICommandHandler<SetAttendancePolicyCommand, AttendancePolicyDto>>(sp => sp.GetRequiredService<CheckinHandler>());
        services.AddScoped<ICommandHandler<ImportPunchesCommand, PunchImportDto>>(sp => sp.GetRequiredService<CheckinHandler>());
        services.AddScoped<ICommandHandler<RecordPunchesCommand, int>>(sp => sp.GetRequiredService<CheckinHandler>());
        services.AddScoped<ICommandHandler<DeletePunchCommand, bool>>(sp => sp.GetRequiredService<CheckinHandler>());
        services.AddScoped<IQueryHandler<AttendanceDaysQuery, AttendanceDaysDto>>(sp => sp.GetRequiredService<CheckinHandler>());
        services.AddScoped<ICommandHandler<ProcessAttendanceCommand, AttendanceProcessDto>>(sp => sp.GetRequiredService<CheckinHandler>());
        services.AddScoped<AttendanceHandler>();
        services.AddScoped<ICommandHandler<MarkAttendanceCommand, AttendanceDto>>(sp => sp.GetRequiredService<AttendanceHandler>());
        services.AddScoped<IQueryHandler<ListAttendanceQuery, IReadOnlyList<AttendanceDto>>>(sp => sp.GetRequiredService<AttendanceHandler>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => HrEndpoints.Map(endpoints);
}

/// <summary>Asks Payroll's salary scale (the IPayScale capability).</summary>
internal sealed class HrPayScale([Microsoft.Extensions.DependencyInjection.FromKeyedServices(HrModule.Id)] Gebeta.Payroll.Contracts.IPayScale inner) : IHrPayScale
{
    public Task<IReadOnlyList<Gebeta.Payroll.Contracts.PayGradeInfo>> GradesAsync(Guid companyId, CancellationToken cancellationToken) => inner.GradesAsync(companyId, cancellationToken);

    public Task<Gebeta.Payroll.Contracts.PayPlacementInfo?> PlacementAsync(Guid employeeId, DateOnly date, CancellationToken cancellationToken) =>
        inner.PlacementAsync(employeeId, date, cancellationToken);
}

/// <summary>Without Payroll there is no salary scale: promotions change the job only.</summary>
internal sealed class NoPayScale : Gebeta.Payroll.Contracts.IPayScale
{
    public Task<IReadOnlyList<Gebeta.Payroll.Contracts.PayGradeInfo>> GradesAsync(Guid companyId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Gebeta.Payroll.Contracts.PayGradeInfo>>([]);

    public Task<Gebeta.Payroll.Contracts.PayPlacementInfo?> PlacementAsync(Guid employeeId, DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult<Gebeta.Payroll.Contracts.PayPlacementInfo?>(null);
}

