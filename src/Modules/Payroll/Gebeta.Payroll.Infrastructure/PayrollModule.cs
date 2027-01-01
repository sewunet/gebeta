using Gebeta.Application;
using Gebeta.Messaging;
using Gebeta.Modularity;
using Gebeta.Payroll.Application;
using Gebeta.Payroll.Contracts;
using Gebeta.Payroll.Domain.BackPay;
using Gebeta.Payroll.Domain.Salary;
using Gebeta.Payroll.Infrastructure.Persistence;
using Gebeta.Payroll.Presentation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Payroll.Infrastructure;

/// <summary>
/// Payroll (docs/modules/payroll.md). Runs on Core alone; HR adds payment days from attendance,
/// Accounting posts the payroll journal, Cash Management pays cash salaries.
/// </summary>
public sealed class PayrollModule : IErpModule
{
    public const string Id = "payroll";

    public ModuleInfo Info { get; } = new(Id, "Payroll", new Version(0, 2, 0));
    public IReadOnlyList<string> Requires { get; } = [ModuleLoader.CoreModuleId];
    public IReadOnlyList<string> Enhances { get; } = ["hr", "accounting", "cash", "manufacturing"];
    public IReadOnlyList<Type> PermissionNames => [typeof(PayrollPermissions)];

    public void Register(ModuleRegistrationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var services = context.Services;
        context.RequireInstitutions();

        services.AddDbContext<PayrollDbContext>((sp, options) => PayrollDbContext.Configure(options, sp.GetRequiredService<ICurrentInstitution>().Required.MainConnection));
        services.AddScoped<IChangeHistory, Gebeta.Persistence.ModuleChangeHistory<PayrollDbContext>>(); // this module's records in /api/history
        services.AddScoped<IRecordPermissions, Persistence.PayrollRecordPermissions>(); // which permission guards a record, for its attachments
        services.AddScoped<IRelatedDocuments, Persistence.PayrollRelatedDocuments>(); // links in /api/documents/{id}/related
        services.AddScoped<IAlertCondition, Persistence.LoansNearlyRepaidCondition>(); // saved conditions for alert rules
        services.AddScoped<IPayrollUnitOfWork>(sp => sp.GetRequiredService<PayrollDbContext>());
        services.AddScoped<IPayrollNumbers, PayrollNumbers>();
        services.AddScoped<ISalaryStructureRepository, SalaryStructureRepository>();
        services.AddScoped<ISalaryStructureAssignmentRepository, AssignmentRepository>();
        services.AddScoped<ISalarySlipRepository, SalarySlipRepository>();
        services.AddScoped<IBackPaymentRepository, BackPaymentRepository>();
        services.AddScoped<IAdditionalPayRepository, AdditionalPayRepository>();
        services.AddScoped<IPayrollRunRepository, PayrollRunRepository>();
        services.AddScoped<IPayrollProfileRepository, PayrollProfileRepository>();
        var payrollOptions = new PayrollOptions();
        context.Configuration.GetSection(PayrollOptions.Section).Bind(payrollOptions);
        services.AddSingleton(payrollOptions);
        services.AddSingleton<SlipFigures>();
        services.AddScoped<IQueryHandler<PayrollComparisonQuery, PayrollComparisonDto>, PayrollComparisonHandler>();
        services.AddScoped<IQueryHandler<PayrollChecksQuery, PayrollChecksDto>, PayrollChecksHandler>();
        services.AddScoped<IModuleMigrator, PayrollMigrator>();
        services.AddOutboxDispatcher<PayrollDbContext>(Id, PayrollDbContext.SchemaName);
        services.AddIntegrationEventConsumer<SalaryDeductionRequested, SalaryDeductionRequestedConsumer, PayrollDbContext>(Id);
        services.AddIntegrationEventConsumer<PromotionApproved, PromotionApprovedConsumer, PayrollDbContext>(Id); // HR's promotions onto the salary scale
        services.AddIntegrationEventConsumer<EmployeeCostCenterChanged, EmployeeCostCenterChangedConsumer, PayrollDbContext>(Id);
        context.Capabilities.Provide<IPayScale, PayrollPayScale>(); // the salary scale for HR's promotions // HR advances not accounted for
        services.AddIntegrationEventConsumer<FinalPayRequested, FinalPayRequestedConsumer, PayrollDbContext>(Id); // HR separations: severance and leave pay
        services.AddIntegrationEventConsumer<SalaryEarningRequested, SalaryEarningRequestedConsumer, PayrollDbContext>(Id); // HR claims paid with salary

        // Payment days: HR provides them from attendance when installed; otherwise joining/leaving dates.
        context.Capabilities.UseWithFallback<IPaymentDaysProvider, NoAttendanceData>()
            .UseWithFallback<IShopFloorTimeLookup, NoShopFloorTime>()
            .UseWithFallback<IAttendanceExtraHoursLookup, NoAttendanceExtraHours>();
        services.AddScoped<IShopFloorTime, ShopFloorTimeAccess>();
        services.AddScoped<IAttendanceOvertime, AttendanceOvertimeAccess>();
        services.AddScoped<Gebeta.Payroll.Domain.Piecework.IPieceworkRepository, PieceworkRepository>();
        services.AddScoped<PieceworkHandler>();
        services.AddScoped<ICommandHandler<CreatePieceRateCommand, PieceRateDto>>(sp => sp.GetRequiredService<PieceworkHandler>());
        services.AddScoped<ICommandHandler<UpdatePieceRateCommand, PieceRateDto>>(sp => sp.GetRequiredService<PieceworkHandler>());
        services.AddScoped<IQueryHandler<ListPieceRatesQuery, IReadOnlyList<PieceRateDto>>>(sp => sp.GetRequiredService<PieceworkHandler>());
        services.AddScoped<ICommandHandler<CreatePieceworkSheetCommand, PieceworkSheetDto>>(sp => sp.GetRequiredService<PieceworkHandler>());
        services.AddScoped<ICommandHandler<UpdatePieceworkSheetCommand, PieceworkSheetDto>>(sp => sp.GetRequiredService<PieceworkHandler>());
        services.AddScoped<ICommandHandler<SubmitPieceworkSheetCommand, PieceworkSheetDto>>(sp => sp.GetRequiredService<PieceworkHandler>());
        services.AddScoped<ICommandHandler<CancelPieceworkSheetCommand, PieceworkSheetDto>>(sp => sp.GetRequiredService<PieceworkHandler>());
        services.AddScoped<ICommandHandler<DeletePieceworkSheetCommand, PieceworkSheetDto>>(sp => sp.GetRequiredService<PieceworkHandler>());
        services.AddScoped<IQueryHandler<GetPieceworkSheetQuery, PieceworkSheetDto>>(sp => sp.GetRequiredService<PieceworkHandler>());
        services.AddScoped<IQueryHandler<ListPieceworkSheetsQuery, IReadOnlyList<PieceworkSheetDto>>>(sp => sp.GetRequiredService<PieceworkHandler>());
        services.AddScoped<IQueryHandler<SuggestPieceworkQuery, PieceworkSuggestionDto>>(sp => sp.GetRequiredService<PieceworkHandler>());
        services.AddScoped<Gebeta.Payroll.Domain.Overtime.IOvertimeRepository, OvertimeRepository>();
        services.AddScoped<OvertimeHandler>();
        services.AddScoped<ICommandHandler<CreateOvertimeSheetCommand, OvertimeSheetDto>>(sp => sp.GetRequiredService<OvertimeHandler>());
        services.AddScoped<ICommandHandler<UpdateOvertimeSheetCommand, OvertimeSheetDto>>(sp => sp.GetRequiredService<OvertimeHandler>());
        services.AddScoped<ICommandHandler<SubmitOvertimeSheetCommand, OvertimeSheetDto>>(sp => sp.GetRequiredService<OvertimeHandler>());
        services.AddScoped<ICommandHandler<CancelOvertimeSheetCommand, OvertimeSheetDto>>(sp => sp.GetRequiredService<OvertimeHandler>());
        services.AddScoped<ICommandHandler<DeleteOvertimeSheetCommand, OvertimeSheetDto>>(sp => sp.GetRequiredService<OvertimeHandler>());
        services.AddScoped<IQueryHandler<GetOvertimeSheetQuery, OvertimeSheetDto>>(sp => sp.GetRequiredService<OvertimeHandler>());
        services.AddScoped<IQueryHandler<ListOvertimeSheetsQuery, IReadOnlyList<OvertimeSheetDto>>>(sp => sp.GetRequiredService<OvertimeHandler>());
        services.AddScoped<IQueryHandler<SuggestOvertimeQuery, IReadOnlyList<OvertimeLineDto>>>(sp => sp.GetRequiredService<OvertimeHandler>());
        services.AddScoped<IPayrollPaymentDays, PayrollPaymentDays>();

        services.AddScoped<IQueryHandler<CalculateSalaryQuery, SalaryCalculationDto>, CalculateSalaryHandler>();
        services.AddScoped<IQueryHandler<ListTaxTablesQuery, IReadOnlyList<TaxTableDto>>, ListTaxTablesHandler>();

        services.AddScoped<SalaryStructureHandler>();
        services.AddScoped<ICommandHandler<CreateSalaryStructureCommand, SalaryStructureDto>>(sp => sp.GetRequiredService<SalaryStructureHandler>());
        services.AddScoped<IQueryHandler<ListSalaryStructuresQuery, IReadOnlyList<SalaryStructureDto>>>(sp => sp.GetRequiredService<SalaryStructureHandler>());

        services.AddScoped<AssignmentHandler>();
        services.AddScoped<ICommandHandler<AssignSalaryStructureCommand, SalaryStructureAssignmentDto>>(sp => sp.GetRequiredService<AssignmentHandler>());
        services.AddScoped<IQueryHandler<ListAssignmentsQuery, IReadOnlyList<SalaryStructureAssignmentDto>>>(sp => sp.GetRequiredService<AssignmentHandler>());

        services.AddScoped<SalarySlipHandler>();
        services.AddScoped<ICommandHandler<DeleteSalarySlipCommand, SalarySlipDto>>(sp => sp.GetRequiredService<SalarySlipHandler>());
        services.AddScoped<PayrollSelfServiceHandler>();
        services.AddScoped<IAdditionalSalaryRepository, AdditionalSalaryRepository>();
        services.AddScoped<ISalaryPaymentDistributionRepository, SalaryPaymentDistributionRepository>();
        services.AddScoped<ISalaryGradeRepository, SalaryGradeRepository>();
        services.AddScoped<SalaryScaleHandler>();
        services.AddScoped<ICommandHandler<CreateSalaryGradeCommand, SalaryGradeDto>>(sp => sp.GetRequiredService<SalaryScaleHandler>());
        services.AddScoped<ICommandHandler<UpdateSalaryGradeCommand, SalaryGradeDto>>(sp => sp.GetRequiredService<SalaryScaleHandler>());
        services.AddScoped<IQueryHandler<ListSalaryGradesQuery, IReadOnlyList<SalaryGradeDto>>>(sp => sp.GetRequiredService<SalaryScaleHandler>());
        services.AddScoped<ICommandHandler<ApplySalaryScaleCommand, ScaleChangeDto>>(sp => sp.GetRequiredService<SalaryScaleHandler>());
        services.AddScoped<ICommandHandler<StepIncreaseCommand, ScaleChangeDto>>(sp => sp.GetRequiredService<SalaryScaleHandler>());
        services.AddScoped<IQueryHandler<ListScalePlacementsQuery, IReadOnlyList<ScalePlacementDto>>>(sp => sp.GetRequiredService<SalaryScaleHandler>());
        services.AddScoped<SalaryDistributionHandler>();
        services.AddScoped<ICommandHandler<RequestSalaryDistributionCommand, SalaryPaymentDistributionDto>>(sp => sp.GetRequiredService<SalaryDistributionHandler>());
        services.AddScoped<ICommandHandler<DecideSalaryDistributionCommand, SalaryPaymentDistributionDto>>(sp => sp.GetRequiredService<SalaryDistributionHandler>());
        services.AddScoped<IQueryHandler<ListSalaryDistributionsQuery, IReadOnlyList<SalaryPaymentDistributionDto>>>(sp => sp.GetRequiredService<SalaryDistributionHandler>());
        services.AddScoped<IEmployeeLoanRepository, EmployeeLoanRepository>();
        services.AddScoped<EmployeeLoanHandler>();
        services.AddScoped<ICommandHandler<CreateEmployeeLoanCommand, EmployeeLoanDto>>(sp => sp.GetRequiredService<EmployeeLoanHandler>());
        services.AddScoped<ICommandHandler<EmployeeLoanActionCommand, EmployeeLoanDto>>(sp => sp.GetRequiredService<EmployeeLoanHandler>());
        services.AddScoped<ICommandHandler<SettleEmployeeLoanCommand, EmployeeLoanDto>>(sp => sp.GetRequiredService<EmployeeLoanHandler>());
        services.AddScoped<ICommandHandler<UpdateEmployeeLoanCommand, EmployeeLoanDto>>(sp => sp.GetRequiredService<EmployeeLoanHandler>());
        services.AddScoped<ICommandHandler<DeleteEmployeeLoanCommand, EmployeeLoanDto>>(sp => sp.GetRequiredService<EmployeeLoanHandler>());
        services.AddScoped<IQueryHandler<GetEmployeeLoanQuery, EmployeeLoanDto>>(sp => sp.GetRequiredService<EmployeeLoanHandler>());
        services.AddScoped<IQueryHandler<ListEmployeeLoansQuery, IReadOnlyList<EmployeeLoanDto>>>(sp => sp.GetRequiredService<EmployeeLoanHandler>());
        services.AddScoped<AdditionalSalaryHandler>();
        services.AddScoped<ICommandHandler<CreateAdditionalSalaryCommand, AdditionalSalaryDto>>(sp => sp.GetRequiredService<AdditionalSalaryHandler>());
        services.AddScoped<ICommandHandler<SubmitAdditionalSalaryCommand, AdditionalSalaryDto>>(sp => sp.GetRequiredService<AdditionalSalaryHandler>());
        services.AddScoped<ICommandHandler<CancelAdditionalSalaryCommand, AdditionalSalaryDto>>(sp => sp.GetRequiredService<AdditionalSalaryHandler>());
        services.AddScoped<ICommandHandler<UpdateAdditionalSalaryCommand, AdditionalSalaryDto>>(sp => sp.GetRequiredService<AdditionalSalaryHandler>());
        services.AddScoped<ICommandHandler<DeleteAdditionalSalaryCommand, AdditionalSalaryDto>>(sp => sp.GetRequiredService<AdditionalSalaryHandler>());
        services.AddScoped<IQueryHandler<GetAdditionalSalaryQuery, AdditionalSalaryDto>>(sp => sp.GetRequiredService<AdditionalSalaryHandler>());
        services.AddScoped<IQueryHandler<ListAdditionalSalariesQuery, IReadOnlyList<AdditionalSalaryDto>>>(sp => sp.GetRequiredService<AdditionalSalaryHandler>());
        services.AddScoped<IQueryHandler<MySalarySlipsQuery, IReadOnlyList<SalarySlipDto>>>(sp => sp.GetRequiredService<PayrollSelfServiceHandler>());
        services.AddScoped<IQueryHandler<MySalarySlipQuery, SalarySlipDto>>(sp => sp.GetRequiredService<PayrollSelfServiceHandler>());
        services.AddScoped<ICommandHandler<CreateSalarySlipCommand, SalarySlipDto>>(sp => sp.GetRequiredService<SalarySlipHandler>());
        services.AddScoped<ICommandHandler<SubmitSalarySlipCommand, SalarySlipDto>>(sp => sp.GetRequiredService<SalarySlipHandler>());
        services.AddScoped<ICommandHandler<CancelSalarySlipCommand, SalarySlipDto>>(sp => sp.GetRequiredService<SalarySlipHandler>());
        services.AddScoped<ICommandHandler<RecordSalarySlipHistoryCommand, SalarySlipDto>, SlipHistoryHandler>();
        services.AddScoped<IQueryHandler<GetSalarySlipQuery, SalarySlipDto>>(sp => sp.GetRequiredService<SalarySlipHandler>());
        services.AddScoped<IQueryHandler<ListSalarySlipsQuery, IReadOnlyList<SalarySlipDto>>>(sp => sp.GetRequiredService<SalarySlipHandler>());

        services.AddScoped<BackPaymentHandler>();
        services.AddScoped<ICommandHandler<CreateBackPaymentCommand, SalaryBackPaymentDto>>(sp => sp.GetRequiredService<BackPaymentHandler>());
        services.AddScoped<ICommandHandler<SubmitBackPaymentCommand, SalaryBackPaymentDto>>(sp => sp.GetRequiredService<BackPaymentHandler>());
        services.AddScoped<ICommandHandler<UpdateBackPaymentCommand, SalaryBackPaymentDto>>(sp => sp.GetRequiredService<BackPaymentHandler>());
        services.AddScoped<ICommandHandler<DeleteBackPaymentCommand, SalaryBackPaymentDto>>(sp => sp.GetRequiredService<BackPaymentHandler>());
        services.AddScoped<ICommandHandler<CancelBackPaymentCommand, SalaryBackPaymentDto>>(sp => sp.GetRequiredService<BackPaymentHandler>());
        services.AddScoped<IQueryHandler<GetBackPaymentQuery, SalaryBackPaymentDto>>(sp => sp.GetRequiredService<BackPaymentHandler>());
        services.AddScoped<IQueryHandler<ListBackPaymentsQuery, IReadOnlyList<SalaryBackPaymentDto>>>(sp => sp.GetRequiredService<BackPaymentHandler>());

        services.AddScoped<PayrollProfileHandler>();
        services.AddScoped<ICommandHandler<UpdatePayrollProfileCommand, PayrollProfileDto>>(sp => sp.GetRequiredService<PayrollProfileHandler>());
        services.AddScoped<IQueryHandler<GetPayrollProfileQuery, PayrollProfileDto>>(sp => sp.GetRequiredService<PayrollProfileHandler>());
        services.AddScoped<PayrollRunHandler>();
        services.AddScoped<ICommandHandler<CreatePayrollRunCommand, PayrollRunDto>>(sp => sp.GetRequiredService<PayrollRunHandler>());
        services.AddScoped<ICommandHandler<GeneratePayrollRunCommand, PayrollRunDto>>(sp => sp.GetRequiredService<PayrollRunHandler>());
        services.AddScoped<ICommandHandler<SubmitPayrollRunCommand, PayrollRunDto>>(sp => sp.GetRequiredService<PayrollRunHandler>());
        services.AddScoped<ICommandHandler<UpdatePayrollRunCommand, PayrollRunDto>>(sp => sp.GetRequiredService<PayrollRunHandler>());
        services.AddScoped<ICommandHandler<DeletePayrollRunCommand, PayrollRunDto>>(sp => sp.GetRequiredService<PayrollRunHandler>());
        services.AddScoped<IQueryHandler<GetPayrollRunQuery, PayrollRunDto>>(sp => sp.GetRequiredService<PayrollRunHandler>());
        services.AddScoped<IQueryHandler<ListPayrollRunsQuery, IReadOnlyList<PayrollRunDto>>>(sp => sp.GetRequiredService<PayrollRunHandler>());
        services.AddScoped<PayrollReportsHandler>();
        services.AddScoped<IQueryHandler<IncomeTaxDeclarationQuery, IncomeTaxDeclarationDto>>(sp => sp.GetRequiredService<PayrollReportsHandler>());
        services.AddScoped<IQueryHandler<PensionScheduleQuery, PensionScheduleDto>>(sp => sp.GetRequiredService<PayrollReportsHandler>());
        services.AddScoped<IQueryHandler<BankTransferQuery, BankTransferDto>>(sp => sp.GetRequiredService<PayrollReportsHandler>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints) => PayrollEndpoints.Map(endpoints);
}
