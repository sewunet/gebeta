using Gebeta.Application;
using Gebeta.Modularity;
using Gebeta.Payroll.Application;
using Gebeta.Payroll.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Payroll.Presentation;

public static class PayrollEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var payroll = endpoints.MapGroup("/api/payroll").WithTags("Payroll");

        var additional = endpoints.MapGroup("/api/payroll/additional-salaries").WithTags("Payroll: Additional salary");
        additional.MapGet("/", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ListAdditionalSalariesQuery, IReadOnlyList<AdditionalSalaryDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListAdditionalSalariesQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListAdditionalSalaries").RequirePermission(PayrollPermissions.AdditionalRead);
        additional.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetAdditionalSalaryQuery, AdditionalSalaryDto> h, CancellationToken ct) =>
                (await h.Handle(new GetAdditionalSalaryQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetAdditionalSalary").RequirePermission(PayrollPermissions.AdditionalRead);
        additional.MapPost("/", async (CreateAdditionalSalaryCommand command, ICommandHandler<CreateAdditionalSalaryCommand, AdditionalSalaryDto> h, CancellationToken ct) =>
                Created(await h.Handle(command, ct).ConfigureAwait(false), r => $"/api/payroll/additional-salaries/{r.Id}"))
            .WithName("CreateAdditionalSalary").RequirePermission(PayrollPermissions.AdditionalCreate);
        additional.MapPut("/{id:guid}", async (Guid id, CreateAdditionalSalaryCommand body, ICommandHandler<UpdateAdditionalSalaryCommand, AdditionalSalaryDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateAdditionalSalaryCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateAdditionalSalary").RequirePermission(PayrollPermissions.AdditionalCreate);
        additional.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteAdditionalSalaryCommand, AdditionalSalaryDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteAdditionalSalaryCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteAdditionalSalary").RequirePermission(PayrollPermissions.AdditionalCreate);
        additional.MapPost("/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitAdditionalSalaryCommand, AdditionalSalaryDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitAdditionalSalaryCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitAdditionalSalary").RequirePermission(PayrollPermissions.AdditionalSubmit);
        additional.MapPost("/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelAdditionalSalaryCommand, AdditionalSalaryDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelAdditionalSalaryCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelAdditionalSalary").RequirePermission(PayrollPermissions.AdditionalCancel);

        // The salary scale: grades and steps; a revision applied from a date; the annual step increase.
        var scale = endpoints.MapGroup("/api/payroll/salary-grades").WithTags("Payroll: Salary scale");
        scale.MapGet("/", async (Guid companyId, IQueryHandler<ListSalaryGradesQuery, IReadOnlyList<SalaryGradeDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListSalaryGradesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSalaryGrades").RequirePermission(PayrollPermissions.StructuresRead);
        scale.MapPost("/", async (CreateSalaryGradeCommand command, ICommandHandler<CreateSalaryGradeCommand, SalaryGradeDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateSalaryGrade").RequirePermission(PayrollPermissions.ScaleCreate);
        scale.MapPut("/{id:guid}", async (Guid id, SalaryGradeInput body, ICommandHandler<UpdateSalaryGradeCommand, SalaryGradeDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateSalaryGradeCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSalaryGrade").RequirePermission(PayrollPermissions.ScaleEdit);
        scale.MapGet("/placements", async (Guid companyId, DateOnly? asOf, IQueryHandler<ListScalePlacementsQuery, IReadOnlyList<ScalePlacementDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListScalePlacementsQuery(companyId, asOf ?? DateOnly.FromDateTime(DateTime.Today)), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListScalePlacements").RequirePermission(PayrollPermissions.StructuresRead);
        scale.MapPost("/apply", async (ApplySalaryScaleCommand command, ICommandHandler<ApplySalaryScaleCommand, ScaleChangeDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("ApplySalaryScale").RequirePermission(PayrollPermissions.ScaleEdit);
        scale.MapPost("/step-increase", async (StepIncreaseCommand command, ICommandHandler<StepIncreaseCommand, ScaleChangeDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("StepIncrease").RequirePermission(PayrollPermissions.ScaleEdit);

        // Part of net pay in cash, the rest by bank transfer, for an approved period.
        var distributions = endpoints.MapGroup("/api/payroll/distributions").WithTags("Payroll: Salary payment distribution");
        distributions.MapGet("/", async (Guid companyId, IQueryHandler<ListSalaryDistributionsQuery, IReadOnlyList<SalaryPaymentDistributionDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListSalaryDistributionsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSalaryDistributions").RequirePermission(PayrollPermissions.DistributionsRead);
        distributions.MapPost("/", async (RequestSalaryDistributionCommand command, ICommandHandler<RequestSalaryDistributionCommand, SalaryPaymentDistributionDto> h,
                CancellationToken ct) => (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("RequestSalaryDistribution").RequirePermission(PayrollPermissions.DistributionsCreate);
        distributions.MapPost("/{id:guid}/cancel", async (Guid id, ICommandHandler<DecideSalaryDistributionCommand, SalaryPaymentDistributionDto> h, CancellationToken ct) =>
                (await h.Handle(new DecideSalaryDistributionCommand(id, "cancel"), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSalaryDistribution").RequirePermission(PayrollPermissions.DistributionsCancel);
        distributions.MapPost("/{id:guid}/{action:regex(^(approve|reject)$)}", async (Guid id, string action, DecisionBody? body,
                ICommandHandler<DecideSalaryDistributionCommand, SalaryPaymentDistributionDto> h, CancellationToken ct) =>
                (await h.Handle(new DecideSalaryDistributionCommand(id, action, body?.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DecideSalaryDistribution").RequirePermission(PayrollPermissions.DistributionsApprove);

        var loans = endpoints.MapGroup("/api/payroll/loans").WithTags("Payroll: Loans and standing deductions");
        loans.MapGet("/", async (Guid companyId, Guid? employeeId, IQueryHandler<ListEmployeeLoansQuery, IReadOnlyList<EmployeeLoanDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListEmployeeLoansQuery(companyId, employeeId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListEmployeeLoans").RequirePermission(PayrollPermissions.LoansRead);
        loans.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetEmployeeLoanQuery, EmployeeLoanDto> h, CancellationToken ct) =>
                (await h.Handle(new GetEmployeeLoanQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetEmployeeLoan").RequirePermission(PayrollPermissions.LoansRead);
        loans.MapPost("/", async (CreateEmployeeLoanCommand command, ICommandHandler<CreateEmployeeLoanCommand, EmployeeLoanDto> h, CancellationToken ct) =>
                Created(await h.Handle(command, ct).ConfigureAwait(false), r => $"/api/payroll/loans/{r.Id}"))
            .WithName("CreateEmployeeLoan").RequirePermission(PayrollPermissions.LoansCreate);
        loans.MapPut("/{id:guid}", async (Guid id, CreateEmployeeLoanCommand body, ICommandHandler<UpdateEmployeeLoanCommand, EmployeeLoanDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateEmployeeLoanCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateEmployeeLoan").RequirePermission(PayrollPermissions.LoansCreate);
        loans.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteEmployeeLoanCommand, EmployeeLoanDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteEmployeeLoanCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteEmployeeLoan").RequirePermission(PayrollPermissions.LoansCreate);
        loans.MapPost("/{id:guid}/{action:regex(^(submit|pause|resume|cancel)$)}", async (Guid id, string action, ICommandHandler<EmployeeLoanActionCommand, EmployeeLoanDto> h,
                CancellationToken ct) =>
                (await h.Handle(new EmployeeLoanActionCommand(id, Enum.Parse<LoanAction>(action, ignoreCase: true)), ct).ConfigureAwait(false)).ToHttp())
            .WithName("EmployeeLoanAction").RequirePermissionByAction(PayrollPermissions.LoansEdit, ("cancel", PayrollPermissions.LoansCancel), ("submit", PayrollPermissions.LoansSubmit));
        loans.MapPost("/{id:guid}/settle", async (Guid id, SettleLoanBody body, ICommandHandler<SettleEmployeeLoanCommand, EmployeeLoanDto> h, CancellationToken ct) =>
                (await h.Handle(new SettleEmployeeLoanCommand(id, body.Date, body.Reference), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SettleEmployeeLoan").RequirePermission(PayrollPermissions.LoansEdit);

        // Self-service: always the signed-in employee's own payslips.
        payroll.MapGet("/my/salary-slips", async (IQueryHandler<MySalarySlipsQuery, IReadOnlyList<SalarySlipDto>> handler, CancellationToken ct) =>
                (await handler.Handle(new MySalarySlipsQuery(), ct).ConfigureAwait(false)).ToHttp())
            .WithName("MySalarySlips").RequirePermission(PayrollPermissions.SelfRead);
        payroll.MapGet("/my/salary-slips/{id:guid}", async (Guid id, IQueryHandler<MySalarySlipQuery, SalarySlipDto> handler, CancellationToken ct) =>
                (await handler.Handle(new MySalarySlipQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("MySalarySlip").RequirePermission(PayrollPermissions.SelfRead);

        payroll.MapPost("/calculator", async (CalculateSalaryRequest request, IQueryHandler<CalculateSalaryQuery, SalaryCalculationDto> handler, CancellationToken ct) =>
                (await handler.Handle(new CalculateSalaryQuery(request), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CalculateSalary")
            .RequirePermission(PayrollPermissions.CalculatorUse);

        payroll.MapGet("/tax-tables", async (IQueryHandler<ListTaxTablesQuery, IReadOnlyList<TaxTableDto>> handler, CancellationToken ct) =>
                (await handler.Handle(new ListTaxTablesQuery(), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListTaxTables")
            .RequirePermission(PayrollPermissions.TaxTablesRead);

        // Salary structures
        payroll.MapGet("/structures", async (Guid companyId, IQueryHandler<ListSalaryStructuresQuery, IReadOnlyList<SalaryStructureDto>> handler, CancellationToken ct) =>
                (await handler.Handle(new ListSalaryStructuresQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSalaryStructures")
            .RequirePermission(PayrollPermissions.StructuresRead);

        payroll.MapPost("/structures", async (CreateSalaryStructureCommand command, ICommandHandler<CreateSalaryStructureCommand, SalaryStructureDto> handler, CancellationToken ct) =>
                Created(await handler.Handle(command, ct).ConfigureAwait(false), r => $"/api/payroll/structures/{r.Id}"))
            .WithName("CreateSalaryStructure")
            .RequirePermission(PayrollPermissions.StructuresCreate);

        // Assignments
        payroll.MapGet("/employees/{employeeId:guid}/assignments", async (Guid employeeId, IQueryHandler<ListAssignmentsQuery, IReadOnlyList<SalaryStructureAssignmentDto>> handler, CancellationToken ct) =>
                (await handler.Handle(new ListAssignmentsQuery(employeeId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListAssignments")
            .RequirePermission(PayrollPermissions.AssignmentsRead);

        payroll.MapPost("/assignments", async (AssignSalaryStructureCommand command, ICommandHandler<AssignSalaryStructureCommand, SalaryStructureAssignmentDto> handler, CancellationToken ct) =>
                Created(await handler.Handle(command, ct).ConfigureAwait(false), r => $"/api/payroll/employees/{r.EmployeeId}/assignments"))
            .WithName("AssignSalaryStructure")
            .RequirePermission(PayrollPermissions.AssignmentsCreate);

        // Salary slips
        payroll.MapGet("/salary-slips", async (Guid companyId, DateOnly? from, DateOnly? to, IQueryHandler<ListSalarySlipsQuery, IReadOnlyList<SalarySlipDto>> handler, CancellationToken ct) =>
                (await handler.Handle(new ListSalarySlipsQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSalarySlips")
            .RequirePermission(PayrollPermissions.SlipsRead);

        payroll.MapGet("/salary-slips/{id:guid}", async (Guid id, IQueryHandler<GetSalarySlipQuery, SalarySlipDto> handler, CancellationToken ct) =>
                (await handler.Handle(new GetSalarySlipQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSalarySlip")
            .RequirePermission(PayrollPermissions.SlipsRead);

        payroll.MapPost("/salary-slips", async (CreateSalarySlipCommand command, ICommandHandler<CreateSalarySlipCommand, SalarySlipDto> handler, CancellationToken ct) =>
                Created(await handler.Handle(command, ct).ConfigureAwait(false), r => $"/api/payroll/salary-slips/{r.Id}"))
            .WithName("CreateSalarySlip")
            .RequirePermission(PayrollPermissions.SlipsCreate);

        payroll.MapDelete("/salary-slips/{id:guid}", async (Guid id, ICommandHandler<DeleteSalarySlipCommand, SalarySlipDto> handler, CancellationToken ct) =>
                (await handler.Handle(new DeleteSalarySlipCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSalarySlip")
            .RequirePermission(PayrollPermissions.SlipsCreate);

        payroll.MapPost("/salary-slips/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitSalarySlipCommand, SalarySlipDto> handler, CancellationToken ct) =>
                (await handler.Handle(new SubmitSalarySlipCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitSalarySlip")
            .RequirePermission(PayrollPermissions.SlipsSubmit);

        payroll.MapPost("/salary-slips/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelSalarySlipCommand, SalarySlipDto> handler, CancellationToken ct) =>
                (await handler.Handle(new CancelSalarySlipCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelSalarySlip")
            .RequirePermission(PayrollPermissions.SlipsCancel);

        MapBackPayments(endpoints);
        MapOvertime(endpoints);
        MapPiecework(endpoints);
        RunAndReportEndpoints.Map(endpoints);
    }

    public static void MapPiecework(IEndpointRouteBuilder endpoints)
    {
        var rates = endpoints.MapGroup("/api/payroll/piece-rates").WithTags("Payroll: Piece work");
        rates.MapGet("/", async (Guid companyId, IQueryHandler<ListPieceRatesQuery, IReadOnlyList<PieceRateDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListPieceRatesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListPieceRates").RequirePermission(PayrollPermissions.PieceworkRead);
        rates.MapPost("/", async (CreatePieceRateCommand command, ICommandHandler<CreatePieceRateCommand, PieceRateDto> h, CancellationToken ct) =>
                Created(await h.Handle(command, ct).ConfigureAwait(false), r => $"/api/payroll/piece-rates/{r.Id}"))
            .WithName("CreatePieceRate").RequirePermission(PayrollPermissions.PieceworkCreate);
        rates.MapPut("/{id:guid}", async (Guid id, PieceRateBody body, ICommandHandler<UpdatePieceRateCommand, PieceRateDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdatePieceRateCommand(id, body.Operation, body.Uom, body.Rate, body.IsActive), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdatePieceRate").RequirePermission(PayrollPermissions.PieceworkEdit);

        var pw = endpoints.MapGroup("/api/payroll/piecework").WithTags("Payroll: Piece work");
        pw.MapGet("/", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ListPieceworkSheetsQuery, IReadOnlyList<PieceworkSheetDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListPieceworkSheetsQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListPieceworkSheets").RequirePermission(PayrollPermissions.PieceworkRead);
        pw.MapGet("/suggest", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<SuggestPieceworkQuery, PieceworkSuggestionDto> h, CancellationToken ct) =>
                (await h.Handle(new SuggestPieceworkQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SuggestPiecework").RequirePermission(PayrollPermissions.PieceworkCreate, PayrollPermissions.PieceworkEdit);
        pw.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetPieceworkSheetQuery, PieceworkSheetDto> h, CancellationToken ct) =>
                (await h.Handle(new GetPieceworkSheetQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetPieceworkSheet").RequirePermission(PayrollPermissions.PieceworkRead);
        pw.MapPost("/", async (CreatePieceworkSheetCommand command, ICommandHandler<CreatePieceworkSheetCommand, PieceworkSheetDto> h, CancellationToken ct) =>
                Created(await h.Handle(command, ct).ConfigureAwait(false), r => $"/api/payroll/piecework/{r.Id}"))
            .WithName("CreatePieceworkSheet").RequirePermission(PayrollPermissions.PieceworkCreate);
        pw.MapPut("/{id:guid}", async (Guid id, PieceworkBody body, ICommandHandler<UpdatePieceworkSheetCommand, PieceworkSheetDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdatePieceworkSheetCommand(id, body.PayrollDate, body.Lines ?? [], body.Remark), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdatePieceworkSheet").RequirePermission(PayrollPermissions.PieceworkEdit);
        pw.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeletePieceworkSheetCommand, PieceworkSheetDto> h, CancellationToken ct) =>
                (await h.Handle(new DeletePieceworkSheetCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeletePieceworkSheet").RequirePermission(PayrollPermissions.PieceworkCreate);
        pw.MapPost("/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitPieceworkSheetCommand, PieceworkSheetDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitPieceworkSheetCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitPieceworkSheet").RequirePermission(PayrollPermissions.PieceworkSubmit);
        pw.MapPost("/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelPieceworkSheetCommand, PieceworkSheetDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelPieceworkSheetCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelPieceworkSheet").RequirePermission(PayrollPermissions.PieceworkCancel);
    }

    public static void MapOvertime(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var ot = endpoints.MapGroup("/api/payroll/overtime").WithTags("Payroll: Overtime");
        ot.MapGet("/", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ListOvertimeSheetsQuery, IReadOnlyList<OvertimeSheetDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListOvertimeSheetsQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListOvertimeSheets").RequirePermission(PayrollPermissions.OvertimeRead);
        ot.MapGet("/suggest", async (Guid companyId, DateOnly from, DateOnly to, OvertimeSource? source, Guid? exceptSheetId,
                    IQueryHandler<SuggestOvertimeQuery, IReadOnlyList<OvertimeLineDto>> h, CancellationToken ct) =>
                (await h.Handle(new SuggestOvertimeQuery(companyId, from, to, source ?? OvertimeSource.JobCards, exceptSheetId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SuggestOvertime").RequirePermission(PayrollPermissions.OvertimeCreate, PayrollPermissions.OvertimeEdit);
        ot.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetOvertimeSheetQuery, OvertimeSheetDto> h, CancellationToken ct) =>
                (await h.Handle(new GetOvertimeSheetQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetOvertimeSheet").RequirePermission(PayrollPermissions.OvertimeRead);
        ot.MapPost("/", async (CreateOvertimeSheetCommand command, ICommandHandler<CreateOvertimeSheetCommand, OvertimeSheetDto> h, CancellationToken ct) =>
                Created(await h.Handle(command, ct).ConfigureAwait(false), r => $"/api/payroll/overtime/{r.Id}"))
            .WithName("CreateOvertimeSheet").RequirePermission(PayrollPermissions.OvertimeCreate);
        ot.MapPut("/{id:guid}", async (Guid id, OvertimeBody body, ICommandHandler<UpdateOvertimeSheetCommand, OvertimeSheetDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateOvertimeSheetCommand(id, body.PayrollDate, body.Lines ?? [], body.Remark), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateOvertimeSheet").RequirePermission(PayrollPermissions.OvertimeEdit);
        ot.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteOvertimeSheetCommand, OvertimeSheetDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteOvertimeSheetCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteOvertimeSheet").RequirePermission(PayrollPermissions.OvertimeCreate);
        ot.MapPost("/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitOvertimeSheetCommand, OvertimeSheetDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitOvertimeSheetCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitOvertimeSheet").RequirePermission(PayrollPermissions.OvertimeSubmit);
        ot.MapPost("/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelOvertimeSheetCommand, OvertimeSheetDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelOvertimeSheetCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelOvertimeSheet").RequirePermission(PayrollPermissions.OvertimeCancel);
    }

    public static void MapBackPayments(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var backPayments = endpoints.MapGroup("/api/payroll/back-payments").WithTags("Payroll: Back payments");

        backPayments.MapGet("/", async (Guid companyId, IQueryHandler<ListBackPaymentsQuery, IReadOnlyList<SalaryBackPaymentDto>> handler, CancellationToken ct) =>
                (await handler.Handle(new ListBackPaymentsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListBackPayments")
            .RequirePermission(PayrollPermissions.BackPaymentsRead);

        backPayments.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetBackPaymentQuery, SalaryBackPaymentDto> handler, CancellationToken ct) =>
                (await handler.Handle(new GetBackPaymentQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetBackPayment")
            .RequirePermission(PayrollPermissions.BackPaymentsRead);

        backPayments.MapPost("/", async (CreateBackPaymentCommand command, ICommandHandler<CreateBackPaymentCommand, SalaryBackPaymentDto> handler, CancellationToken ct) =>
                Created(await handler.Handle(command, ct).ConfigureAwait(false), r => $"/api/payroll/back-payments/{r.Id}"))
            .WithName("CreateBackPayment")
            .RequirePermission(PayrollPermissions.BackPaymentsCreate);
        backPayments.MapPut("/{id:guid}", async (Guid id, CreateBackPaymentCommand body, ICommandHandler<UpdateBackPaymentCommand, SalaryBackPaymentDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateBackPaymentCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateBackPayment").RequirePermission(PayrollPermissions.BackPaymentsCreate);
        backPayments.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteBackPaymentCommand, SalaryBackPaymentDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteBackPaymentCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteBackPayment").RequirePermission(PayrollPermissions.BackPaymentsCreate);

        backPayments.MapPost("/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitBackPaymentCommand, SalaryBackPaymentDto> handler, CancellationToken ct) =>
                (await handler.Handle(new SubmitBackPaymentCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitBackPayment")
            .RequirePermission(PayrollPermissions.BackPaymentsSubmit);

        backPayments.MapPost("/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelBackPaymentCommand, SalaryBackPaymentDto> handler, CancellationToken ct) =>
                (await handler.Handle(new CancelBackPaymentCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelBackPayment")
            .RequirePermission(PayrollPermissions.BackPaymentsCancel);
    }

    private static IResult Created<T>(Gebeta.SharedKernel.Result<T> result, Func<T, string> location) =>
        result.IsSuccess ? Results.Created(location(result.Value), result.Value) : result.ToHttp();
}

/// <summary>Body of a loan settlement: the date, and the receipt or order reference.</summary>
public sealed record SettleLoanBody(DateOnly Date, string? Reference);

public sealed record PieceRateBody(string Operation, string Uom, decimal Rate, bool IsActive);

public sealed record PieceworkBody(DateOnly PayrollDate, IReadOnlyList<PieceworkLineInput>? Lines, string? Remark);

public sealed record OvertimeBody(DateOnly PayrollDate, IReadOnlyList<OvertimeLineInput>? Lines, string? Remark);

public sealed record DecisionBody(string? Reason);
