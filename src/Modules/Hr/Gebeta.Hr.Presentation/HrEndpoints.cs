using Gebeta.Application;
using Gebeta.Hr.Application;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Leave;
using Gebeta.Hr.Domain.Training;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Hr.Presentation;

public static class HrEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var hr = endpoints.MapGroup("/api/hr").WithTags("HR");

        // Per diem grades, employees' grades, and per diem and expense claims.
        hr.MapGet("/per-diem-grades", async (Guid companyId, IQueryHandler<ListGradesQuery, IReadOnlyList<PerDiemGradeDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListGradesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListPerDiemGrades").RequirePermission(HrPermissions.ClaimsRead);
        hr.MapPost("/per-diem-grades", async (CreateGradeCommand command, ICommandHandler<CreateGradeCommand, PerDiemGradeDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreatePerDiemGrade").RequirePermission(HrPermissions.GradesCreate);
        hr.MapPut("/per-diem-grades/{id:guid}", async (Guid id, GradeInput body, ICommandHandler<UpdateGradeCommand, PerDiemGradeDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateGradeCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdatePerDiemGrade").RequirePermission(HrPermissions.GradesEdit);
        hr.MapGet("/expense-categories", async (Guid companyId, IQueryHandler<ListExpenseCategoriesQuery, IReadOnlyList<ExpenseCategoryDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListExpenseCategoriesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListExpenseCategories").RequirePermission(HrPermissions.ClaimsRead);
        hr.MapPost("/expense-categories", async (CreateExpenseCategoryCommand command, ICommandHandler<CreateExpenseCategoryCommand, ExpenseCategoryDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateExpenseCategory").RequirePermission(HrPermissions.GradesCreate);
        hr.MapPut("/expense-categories/{id:guid}", async (Guid id, ExpenseCategoryBody body, ICommandHandler<UpdateExpenseCategoryCommand, ExpenseCategoryDto> h,
                CancellationToken ct) =>
                (await h.Handle(new UpdateExpenseCategoryCommand(id, body.Name, body.AccountCode, body.IsActive), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateExpenseCategory").RequirePermission(HrPermissions.GradesEdit);
        hr.MapGet("/employee-grades", async (Guid companyId, IQueryHandler<ListEmployeeGradesQuery, IReadOnlyList<EmployeeGradeDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListEmployeeGradesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListEmployeeGrades").RequirePermission(HrPermissions.ClaimsRead);
        hr.MapPut("/employees/{employeeId:guid}/per-diem-grade", async (Guid employeeId, EmployeeGradeBody body, ICommandHandler<SetEmployeeGradeCommand, EmployeeGradeDto> h,
                CancellationToken ct) =>
                (await h.Handle(new SetEmployeeGradeCommand(employeeId, body.GradeId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetEmployeeGrade").RequirePermission(HrPermissions.GradesEdit);
        hr.MapGet("/claims", async (Guid companyId, IQueryHandler<ListClaimsQuery, IReadOnlyList<PerDiemClaimDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListClaimsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListClaims").RequirePermission(HrPermissions.ClaimsRead);
        hr.MapGet("/claims/{id:guid}", async (Guid id, IQueryHandler<GetClaimQuery, PerDiemClaimDto> h, CancellationToken ct) =>
                (await h.Handle(new GetClaimQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetClaim").RequirePermission(HrPermissions.ClaimsRead);
        hr.MapPost("/claims", async (CreateClaimCommand command, ICommandHandler<CreateClaimCommand, PerDiemClaimDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateClaim").RequirePermission(HrPermissions.ClaimsCreate);
        hr.MapPut("/claims/{id:guid}", async (Guid id, CreateClaimCommand body, ICommandHandler<UpdateClaimCommand, PerDiemClaimDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateClaimCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateClaim").RequirePermission(HrPermissions.ClaimsCreate);
        hr.MapDelete("/claims/{id:guid}", async (Guid id, ICommandHandler<DeleteClaimCommand, PerDiemClaimDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteClaimCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteClaim").RequirePermission(HrPermissions.ClaimsCreate);
        hr.MapPost("/claims/{id:guid}/submit", async (Guid id, ICommandHandler<ClaimActionCommand, PerDiemClaimDto> h, CancellationToken ct) =>
                (await h.Handle(new ClaimActionCommand(id, "submit"), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitClaim").RequirePermission(HrPermissions.ClaimsCreate);
        hr.MapPost("/claims/{id:guid}/approve", async (Guid id, ICommandHandler<ClaimActionCommand, PerDiemClaimDto> h, CancellationToken ct) =>
                (await h.Handle(new ClaimActionCommand(id, "approve"), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ApproveClaim").RequirePermission(HrPermissions.ClaimsApprove);
        hr.MapPost("/claims/{id:guid}/reject", async (Guid id, RejectClaimBody body, ICommandHandler<RejectClaimCommand, PerDiemClaimDto> h, CancellationToken ct) =>
                (await h.Handle(new RejectClaimCommand(id, body.Reason ?? string.Empty), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RejectClaim").RequirePermission(HrPermissions.ClaimsApprove);
        hr.MapPost("/claims/{id:guid}/pay", async (Guid id, PayClaimBody body, ICommandHandler<PayClaimCommand, PerDiemClaimDto> h, CancellationToken ct) =>
                (await h.Handle(new PayClaimCommand(id, body.Date, body.FromAccountCode, body.Reference, body.AdvanceId, body.WithSalary), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PayClaim").RequirePermission(HrPermissions.ClaimsPay);
        hr.MapPost("/claims/{id:guid}/cancel", async (Guid id, ICommandHandler<ClaimActionCommand, PerDiemClaimDto> h, CancellationToken ct) =>
                (await h.Handle(new ClaimActionCommand(id, "cancel"), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelClaim").RequirePermission(HrPermissions.ClaimsCancel);

        // Employee advances: requested, approved, paid; accounted for by claims, cash returned or deduction from salary.
        hr.MapGet("/advances", async (Guid companyId, IQueryHandler<ListAdvancesQuery, IReadOnlyList<EmployeeAdvanceDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListAdvancesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListAdvances").RequirePermission(HrPermissions.ClaimsRead);
        hr.MapGet("/advances/{id:guid}", async (Guid id, IQueryHandler<GetAdvanceQuery, EmployeeAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new GetAdvanceQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetAdvance").RequirePermission(HrPermissions.ClaimsRead);
        hr.MapPost("/advances", async (RequestAdvanceCommand command, ICommandHandler<RequestAdvanceCommand, EmployeeAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("RequestAdvance").RequirePermission(HrPermissions.ClaimsCreate);
        hr.MapPut("/advances/{id:guid}", async (Guid id, RequestAdvanceCommand body, ICommandHandler<UpdateAdvanceCommand, EmployeeAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateAdvanceCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateAdvance").RequirePermission(HrPermissions.ClaimsCreate);
        hr.MapDelete("/advances/{id:guid}", async (Guid id, ICommandHandler<DeleteAdvanceCommand, EmployeeAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteAdvanceCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteAdvance").RequirePermission(HrPermissions.ClaimsCreate);
        hr.MapPost("/advances/{id:guid}/submit", async (Guid id, ICommandHandler<AdvanceActionCommand, EmployeeAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new AdvanceActionCommand(id, "submit"), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitAdvance").RequirePermission(HrPermissions.ClaimsCreate);
        hr.MapPost("/advances/{id:guid}/approve", async (Guid id, ICommandHandler<AdvanceActionCommand, EmployeeAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new AdvanceActionCommand(id, "approve"), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ApproveAdvance").RequirePermission(HrPermissions.ClaimsApprove);
        hr.MapPost("/advances/{id:guid}/reject", async (Guid id, RejectClaimBody body, ICommandHandler<RejectAdvanceCommand, EmployeeAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new RejectAdvanceCommand(id, body.Reason ?? string.Empty), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RejectAdvance").RequirePermission(HrPermissions.ClaimsApprove);
        hr.MapPost("/advances/{id:guid}/cancel", async (Guid id, ICommandHandler<AdvanceActionCommand, EmployeeAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new AdvanceActionCommand(id, "cancel"), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelAdvance").RequirePermission(HrPermissions.ClaimsCancel);
        hr.MapPost("/advances/{id:guid}/pay", async (Guid id, PayClaimBody body, ICommandHandler<PayAdvanceCommand, EmployeeAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new PayAdvanceCommand(id, body.Date, body.FromAccountCode ?? string.Empty, body.Reference), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PayAdvance").RequirePermission(HrPermissions.ClaimsPay);
        hr.MapPost("/advances/{id:guid}/return", async (Guid id, ReturnCashBody body, ICommandHandler<ReturnAdvanceCashCommand, EmployeeAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new ReturnAdvanceCashCommand(id, body.Date, body.Amount, body.ToAccountCode ?? string.Empty, body.Reference), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReturnAdvanceCash").RequirePermission(HrPermissions.ClaimsPay);
        hr.MapPost("/advances/{id:guid}/recover-from-salary", async (Guid id, RecoverBody body, ICommandHandler<RecoverAdvanceFromSalaryCommand, EmployeeAdvanceDto> h,
                CancellationToken ct) =>
                (await h.Handle(new RecoverAdvanceFromSalaryCommand(id, body.Date, body.Instalment, body.StartMonth), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecoverAdvanceFromSalary").RequirePermission(HrPermissions.ClaimsApprove);

        // Separations: severance, leave pay and advances worked out; clearance by department; completing records the leaving date.
        hr.MapGet("/clearance-templates", async (Guid companyId, IQueryHandler<ListClearanceTemplatesQuery, IReadOnlyList<ClearanceTemplateDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListClearanceTemplatesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListClearanceTemplates").RequirePermission(HrPermissions.SeparationsRead);
        hr.MapPost("/clearance-templates", async (CreateClearanceTemplateCommand command, ICommandHandler<CreateClearanceTemplateCommand, ClearanceTemplateDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateClearanceTemplate").RequirePermission(HrPermissions.SeparationsCreate);
        hr.MapPut("/clearance-templates/{id:guid}", async (Guid id, ClearanceTemplateBody body, ICommandHandler<UpdateClearanceTemplateCommand, ClearanceTemplateDto> h,
                CancellationToken ct) =>
                (await h.Handle(new UpdateClearanceTemplateCommand(id, body.Name, body.Departments ?? []), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateClearanceTemplate").RequirePermission(HrPermissions.SeparationsEdit);
        hr.MapGet("/separations", async (Guid companyId, IQueryHandler<ListSeparationsQuery, IReadOnlyList<SeparationDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListSeparationsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListSeparations").RequirePermission(HrPermissions.SeparationsRead);
        hr.MapGet("/separations/{id:guid}", async (Guid id, IQueryHandler<GetSeparationQuery, SeparationDto> h, CancellationToken ct) =>
                (await h.Handle(new GetSeparationQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetSeparation").RequirePermission(HrPermissions.SeparationsRead);
        hr.MapPost("/separations", async (StartSeparationCommand command, ICommandHandler<StartSeparationCommand, SeparationDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("StartSeparation").RequirePermission(HrPermissions.SeparationsCreate);
        hr.MapPut("/separations/{id:guid}", async (Guid id, StartSeparationCommand body, ICommandHandler<UpdateSeparationCommand, SeparationDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateSeparationCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateSeparation").RequirePermission(HrPermissions.SeparationsCreate);
        hr.MapDelete("/separations/{id:guid}", async (Guid id, ICommandHandler<DeleteSeparationCommand, SeparationDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteSeparationCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteSeparation").RequirePermission(HrPermissions.SeparationsCreate);
        hr.MapPost("/separations/{id:guid}/complete", async (Guid id, CompleteSeparationBody? body, ICommandHandler<SeparationActionCommand, SeparationDto> h, CancellationToken ct) =>
                (await h.Handle(new SeparationActionCommand(id, "complete", body?.PayThroughPayroll ?? false, body?.SeveranceTaxable ?? true), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CompleteSeparation").RequirePermission(HrPermissions.SeparationsEdit);
        foreach (var action in new[] { "submit", "cancel" })
        {
            hr.MapPost($"/separations/{{id:guid}}/{action}", async (Guid id, ICommandHandler<SeparationActionCommand, SeparationDto> h, CancellationToken ct) =>
                    (await h.Handle(new SeparationActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{char.ToUpperInvariant(action[0])}{action[1..]}Separation").RequirePermission(action == "cancel" ? HrPermissions.SeparationsCancel : HrPermissions.SeparationsSubmit);
        }

        hr.MapPost("/separations/{id:guid}/clear", async (Guid id, ClearBody body, ICommandHandler<ClearSeparationCommand, SeparationDto> h, CancellationToken ct) =>
                (await h.Handle(new ClearSeparationCommand(id, body.Department ?? string.Empty, body.Remark), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ClearSeparation").RequirePermission(HrPermissions.SeparationsClear);

        // Disciplinary actions: the work rules' measures and the measures taken (a suspension reduces payment days).
        hr.MapGet("/disciplinary-types", async (Guid companyId, IQueryHandler<ListDisciplinaryTypesQuery, IReadOnlyList<DisciplinaryActionTypeDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListDisciplinaryTypesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListDisciplinaryTypes").RequirePermission(HrPermissions.DisciplineRead);
        hr.MapPost("/disciplinary-types", async (CreateDisciplinaryTypeCommand command, ICommandHandler<CreateDisciplinaryTypeCommand, DisciplinaryActionTypeDto> h,
                CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateDisciplinaryType").RequirePermission(HrPermissions.DisciplineCreate);
        hr.MapPut("/disciplinary-types/{id:guid}", async (Guid id, DisciplinaryTypeInput body, ICommandHandler<UpdateDisciplinaryTypeCommand, DisciplinaryActionTypeDto> h,
                CancellationToken ct) =>
                (await h.Handle(new UpdateDisciplinaryTypeCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateDisciplinaryType").RequirePermission(HrPermissions.DisciplineEdit);
        hr.MapGet("/disciplinary-actions", async (Guid companyId, IQueryHandler<ListDisciplinaryActionsQuery, IReadOnlyList<DisciplinaryActionDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListDisciplinaryActionsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListDisciplinaryActions").RequirePermission(HrPermissions.DisciplineRead);
        hr.MapPost("/disciplinary-actions", async (TakeDisciplinaryActionCommand command, ICommandHandler<TakeDisciplinaryActionCommand, DisciplinaryActionDto> h,
                CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("TakeDisciplinaryAction").RequirePermission(HrPermissions.DisciplineCreate);
        hr.MapPut("/disciplinary-actions/{id:guid}", async (Guid id, TakeDisciplinaryActionCommand body, ICommandHandler<UpdateDisciplinaryActionCommand, DisciplinaryActionDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateDisciplinaryActionCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateDisciplinaryAction").RequirePermission(HrPermissions.DisciplineCreate);
        hr.MapDelete("/disciplinary-actions/{id:guid}", async (Guid id, ICommandHandler<DeleteDisciplinaryActionCommand, DisciplinaryActionDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteDisciplinaryActionCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteDisciplinaryAction").RequirePermission(HrPermissions.DisciplineCreate);
        foreach (var action in new[] { "submit", "cancel" })
        {
            hr.MapPost($"/disciplinary-actions/{{id:guid}}/{action}", async (Guid id, ICommandHandler<DisciplinaryActionCommand, DisciplinaryActionDto> h, CancellationToken ct) =>
                    (await h.Handle(new DisciplinaryActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{char.ToUpperInvariant(action[0])}{action[1..]}DisciplinaryAction").RequirePermission(action == "cancel" ? HrPermissions.DisciplineCancel : HrPermissions.DisciplineCreate);
        }

        // Employee guarantees: guarantees employees give for others, guarantors standing for employees; and the collateral types.
        hr.MapGet("/collateral-types", async (Guid companyId, IQueryHandler<ListCollateralTypesQuery, IReadOnlyList<CollateralTypeDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListCollateralTypesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListCollateralTypes").RequirePermission(HrPermissions.GuaranteesRead);
        hr.MapPost("/collateral-types", async (CreateCollateralTypeCommand command, ICommandHandler<CreateCollateralTypeCommand, CollateralTypeDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateCollateralType").RequirePermission(HrPermissions.GuaranteesCreate);
        hr.MapPut("/collateral-types/{id:guid}", async (Guid id, CollateralTypeInput body, ICommandHandler<UpdateCollateralTypeCommand, CollateralTypeDto> h,
                CancellationToken ct) =>
                (await h.Handle(new UpdateCollateralTypeCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateCollateralType").RequirePermission(HrPermissions.GuaranteesEdit);
        hr.MapGet("/guarantees", async (Guid companyId, Guid? employeeId, IQueryHandler<ListGuaranteesQuery, IReadOnlyList<EmployeeGuaranteeDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListGuaranteesQuery(companyId, employeeId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListGuarantees").RequirePermission(HrPermissions.GuaranteesRead);
        hr.MapPost("/guarantees", async (RecordGuaranteeCommand command, ICommandHandler<RecordGuaranteeCommand, EmployeeGuaranteeDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordGuarantee").RequirePermission(HrPermissions.GuaranteesCreate);
        hr.MapPut("/guarantees/{id:guid}", async (Guid id, RecordGuaranteeCommand body, ICommandHandler<UpdateGuaranteeCommand, EmployeeGuaranteeDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateGuaranteeCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateGuarantee").RequirePermission(HrPermissions.GuaranteesCreate);
        hr.MapDelete("/guarantees/{id:guid}", async (Guid id, ICommandHandler<DeleteGuaranteeCommand, EmployeeGuaranteeDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteGuaranteeCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteGuarantee").RequirePermission(HrPermissions.GuaranteesCreate);
        foreach (var action in new[] { "submit", "cancel" })
        {
            hr.MapPost($"/guarantees/{{id:guid}}/{action}", async (Guid id, ICommandHandler<GuaranteeActionCommand, EmployeeGuaranteeDto> h, CancellationToken ct) =>
                    (await h.Handle(new GuaranteeActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
                .WithName($"{char.ToUpperInvariant(action[0])}{action[1..]}Guarantee").RequirePermission(action == "cancel" ? HrPermissions.GuaranteesCancel : HrPermissions.GuaranteesSubmit);
        }

        hr.MapPost("/guarantees/{id:guid}/release", async (Guid id, ReleaseBody body, ICommandHandler<ReleaseGuaranteeCommand, EmployeeGuaranteeDto> h, CancellationToken ct) =>
                (await h.Handle(new ReleaseGuaranteeCommand(id, body.Date, body.Reason ?? string.Empty), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReleaseGuarantee").RequirePermission(HrPermissions.GuaranteesEdit);

        // Jobs, promotions and transfers.
        hr.MapGet("/employees/{employeeId:guid}/jobs", async (Guid employeeId, IQueryHandler<JobHistoryQuery, IReadOnlyList<EmployeeJobDto>> h, CancellationToken ct) =>
                (await h.Handle(new JobHistoryQuery(employeeId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("JobHistory").RequirePermission(HrPermissions.JobsRead);
        hr.MapPost("/employees/{employeeId:guid}/jobs", async (Guid employeeId, JobBody body, ICommandHandler<RecordJobCommand, EmployeeJobDto> h, CancellationToken ct) =>
                (await h.Handle(new RecordJobCommand(employeeId, body.FromDate, body.Designation ?? string.Empty, body.Department ?? string.Empty, body.Location,
                    body.Reason ?? Gebeta.Hr.Domain.Jobs.JobChangeReason.Correction, body.Remark), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordJob").RequirePermission(HrPermissions.JobsCreate);
        hr.MapGet("/jobs", async (Guid companyId, DateOnly? asOf, IQueryHandler<CurrentJobsQuery, IReadOnlyList<EmployeeJobDto>> h, CancellationToken ct) =>
                (await h.Handle(new CurrentJobsQuery(companyId, asOf), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CurrentJobs").RequirePermission(HrPermissions.JobsRead);
        hr.MapGet("/branch-offices", async (Guid companyId, IQueryHandler<ListBranchOfficesQuery, IReadOnlyList<BranchOfficeDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListBranchOfficesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListBranchOffices").RequirePermission(HrPermissions.JobsRead);
        hr.MapPost("/branch-offices", async (CreateBranchOfficeCommand command, ICommandHandler<CreateBranchOfficeCommand, BranchOfficeDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateBranchOffice").RequirePermission(HrPermissions.JobsCreate);
        hr.MapPut("/branch-offices/{id:guid}", async (Guid id, BranchOfficeInput body, ICommandHandler<UpdateBranchOfficeCommand, BranchOfficeDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateBranchOfficeCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateBranchOffice").RequirePermission(HrPermissions.JobsEdit);
        hr.MapGet("/job-changes", async (Guid companyId, IQueryHandler<ListJobChangesQuery, IReadOnlyList<JobChangeDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListJobChangesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListJobChanges").RequirePermission(HrPermissions.JobsRead);
        hr.MapGet("/job-changes/{id:guid}", async (Guid id, IQueryHandler<GetJobChangeQuery, JobChangeDto> h, CancellationToken ct) =>
                (await h.Handle(new GetJobChangeQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetJobChange").RequirePermission(HrPermissions.JobsRead);
        hr.MapPost("/job-changes", async (CreateJobChangeCommand command, ICommandHandler<CreateJobChangeCommand, JobChangeDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateJobChange").RequirePermission(HrPermissions.JobsCreate);
        hr.MapPut("/job-changes/{id:guid}", async (Guid id, CreateJobChangeCommand body, ICommandHandler<UpdateJobChangeCommand, JobChangeDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateJobChangeCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateJobChange").RequirePermission(HrPermissions.JobsCreate);
        hr.MapDelete("/job-changes/{id:guid}", async (Guid id, ICommandHandler<DeleteJobChangeCommand, JobChangeDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteJobChangeCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteJobChange").RequirePermission(HrPermissions.JobsCreate);
        hr.MapPost("/job-changes/{id:guid}/discard", async (Guid id, ICommandHandler<JobChangeActionCommand, JobChangeDto> h, CancellationToken ct) =>
                (await h.Handle(new JobChangeActionCommand(id, "discard"), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DiscardJobChange").RequirePermission(HrPermissions.JobsCancel);
        hr.MapPost("/job-changes/{id:guid}/approve", async (Guid id, ICommandHandler<JobChangeActionCommand, JobChangeDto> h, CancellationToken ct) =>
                (await h.Handle(new JobChangeActionCommand(id, "approve"), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ApproveJobChange").RequirePermission(HrPermissions.JobsApprove);

        // Internal vacancies and promotion competitions; employees apply in self-service.
        hr.MapGet("/vacancies", async (Guid companyId, IQueryHandler<ListVacanciesQuery, IReadOnlyList<VacancyDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListVacanciesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListVacancies").RequirePermission(HrPermissions.VacanciesRead);
        hr.MapGet("/vacancies/{id:guid}", async (Guid id, IQueryHandler<GetVacancyQuery, VacancyDto> h, CancellationToken ct) =>
                (await h.Handle(new GetVacancyQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetVacancy").RequirePermission(HrPermissions.VacanciesRead);
        hr.MapPost("/vacancies", async (AnnounceVacancyCommand command, ICommandHandler<AnnounceVacancyCommand, VacancyDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("AnnounceVacancy").RequirePermission(HrPermissions.VacanciesCreate);
        hr.MapPut("/vacancies/{id:guid}", async (Guid id, AnnounceVacancyCommand body, ICommandHandler<UpdateVacancyCommand, VacancyDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateVacancyCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateVacancy").RequirePermission(HrPermissions.VacanciesCreate);
        hr.MapDelete("/vacancies/{id:guid}", async (Guid id, ICommandHandler<DeleteVacancyCommand, VacancyDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteVacancyCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteVacancy").RequirePermission(HrPermissions.VacanciesCreate);
        hr.MapPost("/vacancies/{id:guid}/{action:regex(^(open|close|cancel)$)}", async (Guid id, string action, ICommandHandler<VacancyActionCommand, VacancyDto> h, CancellationToken ct) =>
                (await h.Handle(new VacancyActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
            .WithName("VacancyAction").RequirePermissionByAction(HrPermissions.VacanciesEdit, ("cancel", HrPermissions.VacanciesCancel));
        hr.MapPost("/vacancies/{id:guid}/applicants", async (Guid id, ApplicantBody body, ICommandHandler<ApplyForVacancyCommand, VacancyDto> h, CancellationToken ct) =>
                (await h.Handle(new ApplyForVacancyCommand(id, body.EmployeeId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RegisterApplicant").RequirePermission(HrPermissions.VacanciesEdit);
        hr.MapPut("/vacancies/{id:guid}/applicants/{employeeId:guid}/scores", async (Guid id, Guid employeeId, ScoresBody body, ICommandHandler<ScoreApplicantCommand, VacancyDto> h,
                CancellationToken ct) =>
                (await h.Handle(new ScoreApplicantCommand(id, employeeId, body.Scores ?? []), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ScoreApplicant").RequirePermission(HrPermissions.VacanciesEdit);
        hr.MapPost("/vacancies/{id:guid}/applicants/{employeeId:guid}/reject", async (Guid id, Guid employeeId, ReasonBody body, ICommandHandler<RejectApplicantCommand, VacancyDto> h,
                CancellationToken ct) =>
                (await h.Handle(new RejectApplicantCommand(id, employeeId, body.Reason ?? string.Empty), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RejectApplicant").RequirePermission(HrPermissions.VacanciesEdit);
        hr.MapPost("/vacancies/{id:guid}/award", async (Guid id, AwardBody? body, ICommandHandler<AwardVacancyCommand, VacancyDto> h, CancellationToken ct) =>
                (await h.Handle(new AwardVacancyCommand(id, body?.EffectiveDate), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AwardVacancy").RequirePermission(HrPermissions.VacanciesEdit);
        hr.MapGet("/me/vacancies", async (IQueryHandler<MyVacanciesQuery, IReadOnlyList<VacancyDto>> h, CancellationToken ct) =>
                (await h.Handle(new MyVacanciesQuery(), ct).ConfigureAwait(false)).ToHttp())
            .WithName("MyVacancies").RequirePermission(HrPermissions.SelfRead);
        hr.MapPost("/me/vacancies/{id:guid}/apply", async (Guid id, ICommandHandler<ApplyMyselfCommand, VacancyDto> h, CancellationToken ct) =>
                (await h.Handle(new ApplyMyselfCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ApplyMyself").RequirePermission(HrPermissions.SelfApply);

        // Appraisals: templates and areas of improvement, appraisals opened by HR, self assessment, the reviewer's review.
        hr.MapGet("/appraisal-templates", async (Guid companyId, IQueryHandler<ListAppraisalTemplatesQuery, IReadOnlyList<AppraisalTemplateDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListAppraisalTemplatesQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListAppraisalTemplates").RequirePermission(HrPermissions.AppraisalsRead);
        hr.MapPost("/appraisal-templates", async (CreateAppraisalTemplateCommand command, ICommandHandler<CreateAppraisalTemplateCommand, AppraisalTemplateDto> h,
                CancellationToken ct) => (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateAppraisalTemplate").RequirePermission(HrPermissions.AppraisalsCreate);
        hr.MapPut("/appraisal-templates/{id:guid}", async (Guid id, AppraisalTemplateInput body, ICommandHandler<UpdateAppraisalTemplateCommand, AppraisalTemplateDto> h,
                CancellationToken ct) => (await h.Handle(new UpdateAppraisalTemplateCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateAppraisalTemplate").RequirePermission(HrPermissions.AppraisalsEdit);
        hr.MapGet("/improvement-areas", async (Guid companyId, IQueryHandler<ListImprovementAreasQuery, IReadOnlyList<ImprovementAreaDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListImprovementAreasQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListImprovementAreas").RequirePermission(HrPermissions.AppraisalsRead);
        hr.MapPost("/improvement-areas", async (CreateImprovementAreaCommand command, ICommandHandler<CreateImprovementAreaCommand, ImprovementAreaDto> h,
                CancellationToken ct) => (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateImprovementArea").RequirePermission(HrPermissions.AppraisalsCreate);
        hr.MapGet("/appraisals", async (Guid companyId, IQueryHandler<ListAppraisalsQuery, IReadOnlyList<AppraisalDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListAppraisalsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListAppraisals").RequirePermission(HrPermissions.AppraisalsRead);
        hr.MapGet("/appraisals/{id:guid}", async (Guid id, IQueryHandler<GetAppraisalQuery, AppraisalDto> h, CancellationToken ct) =>
                (await h.Handle(new GetAppraisalQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetAppraisal").RequirePermission(HrPermissions.AppraisalsRead);
        hr.MapPost("/appraisals", async (OpenAppraisalCommand command, ICommandHandler<OpenAppraisalCommand, AppraisalDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("OpenAppraisal").RequirePermission(HrPermissions.AppraisalsCreate);
        hr.MapPut("/appraisals/{id:guid}", async (Guid id, OpenAppraisalCommand body, ICommandHandler<UpdateAppraisalCommand, AppraisalDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateAppraisalCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateAppraisal").RequirePermission(HrPermissions.AppraisalsCreate);
        hr.MapDelete("/appraisals/{id:guid}", async (Guid id, ICommandHandler<DeleteAppraisalCommand, AppraisalDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteAppraisalCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteAppraisal").RequirePermission(HrPermissions.AppraisalsCreate);
        hr.MapPut("/appraisals/{id:guid}/self", async (Guid id, SelfAssessmentBody body, ICommandHandler<AssessSelfCommand, AppraisalDto> h, CancellationToken ct) =>
                (await h.Handle(new AssessSelfCommand(id, body.Scores ?? new Dictionary<string, decimal>(), body.Reflection), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AssessSelf").RequirePermission(HrPermissions.AppraisalsEdit);
        hr.MapPost("/appraisals/{id:guid}/review", async (Guid id, ReviewBody body, ICommandHandler<ReviewAppraisalCommand, AppraisalDto> h, CancellationToken ct) =>
                (await h.Handle(new ReviewAppraisalCommand(id, body.Scores ?? new Dictionary<string, decimal>(), body.ImprovementAreas, body.Comment), ct).ConfigureAwait(false))
                    .ToHttp())
            .WithName("ReviewAppraisal").RequirePermission(HrPermissions.AppraisalsReview);
        hr.MapPost("/appraisals/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelAppraisalCommand, AppraisalDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelAppraisalCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelAppraisal").RequirePermission(HrPermissions.AppraisalsCancel);
        hr.MapGet("/me/appraisals", async (IQueryHandler<MyAppraisalsQuery, IReadOnlyList<AppraisalDto>> h, CancellationToken ct) =>
                (await h.Handle(new MyAppraisalsQuery(), ct).ConfigureAwait(false)).ToHttp())
            .WithName("MyAppraisals").RequirePermission(HrPermissions.SelfRead);
        hr.MapPut("/me/appraisals/{id:guid}/self", async (Guid id, SelfAssessmentBody body, ICommandHandler<AssessMyselfCommand, AppraisalDto> h, CancellationToken ct) =>
                (await h.Handle(new AssessMyselfCommand(id, body.Scores ?? new Dictionary<string, decimal>(), body.Reflection), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AssessMyself").RequirePermission(HrPermissions.SelfApply);

        hr.MapGet("/leave-applications", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ListLeaveQuery, IReadOnlyList<LeaveApplicationDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListLeaveQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListLeave").RequirePermission(HrPermissions.LeaveRead);

        hr.MapPost("/leave-applications", async (ApplyLeaveCommand command, ICommandHandler<ApplyLeaveCommand, LeaveApplicationDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(command, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Created($"/api/hr/leave-applications/{result.Value.Id}", result.Value) : result.ToHttp();
            })
            .WithName("ApplyLeave").RequirePermission(HrPermissions.LeaveApply);
        hr.MapPut("/leave-applications/{id:guid}", async (Guid id, ApplyLeaveCommand body, ICommandHandler<UpdateLeaveCommand, LeaveApplicationDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateLeaveCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateLeave").RequirePermission(HrPermissions.LeaveApply);
        hr.MapDelete("/leave-applications/{id:guid}", async (Guid id, ICommandHandler<DeleteLeaveCommand, LeaveApplicationDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteLeaveCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteLeave").RequirePermission(HrPermissions.LeaveApply);

        hr.MapPost("/leave-applications/{id:guid}/approve", async (Guid id, ICommandHandler<ApproveLeaveCommand, LeaveApplicationDto> h, CancellationToken ct) =>
                (await h.Handle(new ApproveLeaveCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ApproveLeave").RequirePermission(HrPermissions.LeaveApprove);

        hr.MapPost("/leave-applications/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelLeaveCommand, LeaveApplicationDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelLeaveCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelLeave").RequirePermission(HrPermissions.LeaveCancel);

        hr.MapGet("/employees/{employeeId:guid}/leave-balance", async (Guid employeeId, IQueryHandler<LeaveBalanceQuery, IReadOnlyList<LeaveBalanceDto>> h, CancellationToken ct) =>
                (await h.Handle(new LeaveBalanceQuery(employeeId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("LeaveBalance").RequirePermission(HrPermissions.LeaveRead);

        // Self-service: always the signed-in employee's own leave.
        hr.MapGet("/my/leave", async (IQueryHandler<MyLeaveQuery, MyLeaveDto> h, CancellationToken ct) =>
                (await h.Handle(new MyLeaveQuery(), ct).ConfigureAwait(false)).ToHttp())
            .WithName("MyLeave").RequirePermission(HrPermissions.SelfRead);

        hr.MapPost("/my/leave-applications", async (ApplyMyLeaveCommand command, ICommandHandler<ApplyMyLeaveCommand, LeaveApplicationDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(command, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Created($"/api/hr/leave-applications/{result.Value.Id}", result.Value) : result.ToHttp();
            })
            .WithName("ApplyMyLeave").RequirePermission(HrPermissions.SelfApply);

        hr.MapPost("/leave-allocations", async (AllocateAnnualLeaveCommand command, ICommandHandler<AllocateAnnualLeaveCommand, AllocationResultDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("AllocateAnnualLeave").RequirePermission(HrPermissions.LeaveAllocate);

        // Annual leave plans (at most two parts in the fiscal year; approved parts become leave applications) and the lapse of leave postponed too long.
        hr.MapGet("/leave-plans", async (Guid companyId, int fiscalYear, IQueryHandler<ListLeavePlansQuery, IReadOnlyList<LeavePlanDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListLeavePlansQuery(companyId, fiscalYear), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListLeavePlans").RequirePermission(HrPermissions.LeavePlansRead);
        hr.MapPost("/leave-plans", async (ProposeLeavePlanCommand command, ICommandHandler<ProposeLeavePlanCommand, LeavePlanDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("ProposeLeavePlan").RequirePermission(HrPermissions.LeavePlansCreate);
        hr.MapPut("/leave-plans/{id:guid}", async (Guid id, LeavePlanPartsBody body, ICommandHandler<ChangeLeavePlanCommand, LeavePlanDto> h, CancellationToken ct) =>
                (await h.Handle(new ChangeLeavePlanCommand(id, body.Parts ?? []), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ChangeLeavePlan").RequirePermission(HrPermissions.LeavePlansEdit);
        hr.MapPost("/leave-plans/{id:guid}/{action:regex(^(approve|reject|cancel)$)}", async (Guid id, string action, ReasonBody? body,
                ICommandHandler<LeavePlanActionCommand, LeavePlanDto> h, CancellationToken ct) =>
                (await h.Handle(new LeavePlanActionCommand(id, action, body?.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("LeavePlanAction").RequirePermissionByAction(HrPermissions.LeavePlansApprove, ("cancel", HrPermissions.LeavePlansCancel));
        hr.MapPost("/leave-plans/{id:guid}/parts/{index:int}/apply", async (Guid id, int index, ICommandHandler<TakeLeavePlanPartCommand, LeavePlanDto> h, CancellationToken ct) =>
                (await h.Handle(new TakeLeavePlanPartCommand(id, index), ct).ConfigureAwait(false)).ToHttp())
            .WithName("TakeLeavePlanPart").RequirePermission(HrPermissions.LeaveApply);
        hr.MapGet("/leave-expiry", async (Guid companyId, int fiscalYear, IQueryHandler<LeaveExpiryPreviewQuery, LeaveExpiryDto> h, CancellationToken ct) =>
                (await h.Handle(new LeaveExpiryPreviewQuery(companyId, fiscalYear), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PreviewLeaveExpiry").RequirePermission(HrPermissions.LeaveAllocate);
        hr.MapPost("/leave-expiry", async (ExpireLeaveCommand command, ICommandHandler<ExpireLeaveCommand, LeaveExpiryDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("ExpireLeave").RequirePermission(HrPermissions.LeaveAllocate);
        hr.MapGet("/me/leave-plans", async (IQueryHandler<MyLeavePlansQuery, IReadOnlyList<LeavePlanDto>> h, CancellationToken ct) =>
                (await h.Handle(new MyLeavePlansQuery(), ct).ConfigureAwait(false)).ToHttp())
            .WithName("MyLeavePlans").RequirePermission(HrPermissions.SelfRead);
        hr.MapPost("/me/leave-plans", async (ProposeMyLeavePlanCommand command, ICommandHandler<ProposeMyLeavePlanCommand, LeavePlanDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("ProposeMyLeavePlan").RequirePermission(HrPermissions.SelfApply);

        // Personal records: birth and identity, contacts, children, education (verified), earlier work; employees keep their contacts up to date.
        hr.MapGet("/employee-records", async (Guid companyId, IQueryHandler<ListEmployeeRecordsQuery, IReadOnlyList<EmployeeRecordSummaryDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListEmployeeRecordsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListEmployeeRecords").RequirePermission(HrPermissions.RecordsRead);
        hr.MapGet("/employees/{employeeId:guid}/record", async (Guid employeeId, IQueryHandler<GetEmployeeRecordQuery, EmployeeRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new GetEmployeeRecordQuery(employeeId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetEmployeeRecord").RequirePermission(HrPermissions.RecordsRead);
        hr.MapPut("/employees/{employeeId:guid}/record/personal", async (Guid employeeId, PersonalBody b, ICommandHandler<ChangePersonalCommand, EmployeeRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new ChangePersonalCommand(employeeId, b.DateOfBirth, b.BirthPlace, b.Nationality, b.MaritalStatus, b.MotherName, b.SpouseName, b.FaydaNumber, b.PensionNumber), ct)
                    .ConfigureAwait(false)).ToHttp())
            .WithName("ChangePersonal").RequirePermission(HrPermissions.RecordsEdit);
        hr.MapPut("/employees/{employeeId:guid}/record/contact", async (Guid employeeId, ContactBody b, ICommandHandler<ChangeContactCommand, EmployeeRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new ChangeContactCommand(employeeId, b.Phone, b.PersonalEmail, b.Address, b.Emergency), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ChangeContact").RequirePermission(HrPermissions.RecordsEdit);
        hr.MapPut("/employees/{employeeId:guid}/record/children", async (Guid employeeId, IReadOnlyList<ChildDto> children, ICommandHandler<ReplaceChildrenCommand, EmployeeRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new ReplaceChildrenCommand(employeeId, children), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReplaceChildren").RequirePermission(HrPermissions.RecordsEdit);
        hr.MapPut("/employees/{employeeId:guid}/record/education", async (Guid employeeId, IReadOnlyList<EducationDto> education, ICommandHandler<ReplaceEducationCommand, EmployeeRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new ReplaceEducationCommand(employeeId, education), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReplaceEducation").RequirePermission(HrPermissions.RecordsEdit);
        hr.MapPost("/employees/{employeeId:guid}/record/education/{index:int}/verify", async (Guid employeeId, int index, ICommandHandler<VerifyEducationCommand, EmployeeRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new VerifyEducationCommand(employeeId, index), ct).ConfigureAwait(false)).ToHttp())
            .WithName("VerifyEducation").RequirePermission(HrPermissions.RecordsEdit);
        hr.MapPut("/employees/{employeeId:guid}/record/experience", async (Guid employeeId, IReadOnlyList<ExperienceDto> experience, ICommandHandler<ReplaceExperienceCommand, EmployeeRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new ReplaceExperienceCommand(employeeId, experience), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReplaceExperience").RequirePermission(HrPermissions.RecordsEdit);
        hr.MapGet("/me/record", async (IQueryHandler<MyRecordQuery, EmployeeRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new MyRecordQuery(), ct).ConfigureAwait(false)).ToHttp())
            .WithName("MyRecord").RequirePermission(HrPermissions.SelfRead);
        hr.MapPut("/me/record/contact", async (ContactBody b, ICommandHandler<ChangeMyContactCommand, EmployeeRecordDto> h, CancellationToken ct) =>
                (await h.Handle(new ChangeMyContactCommand(b.Phone, b.PersonalEmail, b.Address, b.Emergency), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ChangeMyContact").RequirePermission(HrPermissions.SelfApply);

        // Training: the annual plan, trainings delivered (participants, results, evaluation, impact) and education commitments.
        hr.MapGet("/training-plans", async (Guid companyId, int fiscalYear, IQueryHandler<ListTrainingPlansQuery, IReadOnlyList<TrainingPlanDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListTrainingPlansQuery(companyId, fiscalYear), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListTrainingPlans").RequirePermission(HrPermissions.TrainingRead);
        hr.MapPost("/training-plans", async (CreateTrainingPlanCommand command, ICommandHandler<CreateTrainingPlanCommand, TrainingPlanDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateTrainingPlan").RequirePermission(HrPermissions.TrainingCreate);
        hr.MapPut("/training-plans/{id:guid}", async (Guid id, TrainingPlanInput plan, ICommandHandler<ChangeTrainingPlanCommand, TrainingPlanDto> h, CancellationToken ct) =>
                (await h.Handle(new ChangeTrainingPlanCommand(id, plan), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ChangeTrainingPlan").RequirePermission(HrPermissions.TrainingEdit);
        hr.MapPost("/training-plans/{id:guid}/{action:regex(^(approve|cancel)$)}", async (Guid id, string action, ICommandHandler<TrainingPlanActionCommand, TrainingPlanDto> h, CancellationToken ct) =>
                (await h.Handle(new TrainingPlanActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
            .WithName("TrainingPlanAction").RequirePermissionByAction(HrPermissions.TrainingApprove, ("cancel", HrPermissions.TrainingCancel));
        hr.MapGet("/trainings", async (Guid companyId, IQueryHandler<ListTrainingEventsQuery, IReadOnlyList<TrainingEventDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListTrainingEventsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListTrainings").RequirePermission(HrPermissions.TrainingRead);
        hr.MapGet("/trainings/{id:guid}", async (Guid id, IQueryHandler<GetTrainingEventQuery, TrainingEventDto> h, CancellationToken ct) =>
                (await h.Handle(new GetTrainingEventQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetTraining").RequirePermission(HrPermissions.TrainingRead);
        hr.MapPost("/trainings", async (ScheduleTrainingCommand command, ICommandHandler<ScheduleTrainingCommand, TrainingEventDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("ScheduleTraining").RequirePermission(HrPermissions.TrainingCreate);
        hr.MapPut("/trainings/{id:guid}", async (Guid id, ScheduleTrainingCommand body, ICommandHandler<UpdateTrainingCommand, TrainingEventDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateTrainingCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateTraining").RequirePermission(HrPermissions.TrainingCreate);
        hr.MapDelete("/trainings/{id:guid}", async (Guid id, ICommandHandler<DeleteTrainingCommand, TrainingEventDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteTrainingCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteTraining").RequirePermission(HrPermissions.TrainingCreate);
        hr.MapPost("/trainings/{id:guid}/trainees", async (Guid id, TraineesBody body, ICommandHandler<AddTraineesCommand, TrainingEventDto> h, CancellationToken ct) =>
                (await h.Handle(new AddTraineesCommand(id, body.EmployeeIds ?? []), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AddTrainees").RequirePermission(HrPermissions.TrainingEdit);
        hr.MapDelete("/trainings/{id:guid}/trainees/{employeeId:guid}", async (Guid id, Guid employeeId, ICommandHandler<RemoveTraineeCommand, TrainingEventDto> h, CancellationToken ct) =>
                (await h.Handle(new RemoveTraineeCommand(id, employeeId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RemoveTrainee").RequirePermission(HrPermissions.TrainingEdit);
        hr.MapPut("/trainings/{id:guid}/trainees/{employeeId:guid}/result", async (Guid id, Guid employeeId, TrainingResultBody body,
                ICommandHandler<RecordTrainingResultCommand, TrainingEventDto> h, CancellationToken ct) =>
                (await h.Handle(new RecordTrainingResultCommand(id, employeeId, body.DaysPresent, body.Result, body.Score, body.Certificate), ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordTrainingResult").RequirePermission(HrPermissions.TrainingEdit);
        hr.MapPost("/trainings/{id:guid}/{action:regex(^(complete|cancel)$)}", async (Guid id, string action, ICommandHandler<TrainingEventActionCommand, TrainingEventDto> h, CancellationToken ct) =>
                (await h.Handle(new TrainingEventActionCommand(id, action), ct).ConfigureAwait(false)).ToHttp())
            .WithName("TrainingAction").RequirePermissionByAction(HrPermissions.TrainingEdit, ("cancel", HrPermissions.TrainingCancel));
        hr.MapPut("/trainings/{id:guid}/trainees/{employeeId:guid}/evaluation", async (Guid id, Guid employeeId, RatingBody body,
                ICommandHandler<EvaluateTrainingCommand, TrainingEventDto> h, CancellationToken ct) =>
                (await h.Handle(new EvaluateTrainingCommand(id, employeeId, body.Rating, body.Note), ct).ConfigureAwait(false)).ToHttp())
            .WithName("EvaluateTraining").RequirePermission(HrPermissions.TrainingEdit);
        hr.MapPut("/trainings/{id:guid}/trainees/{employeeId:guid}/impact", async (Guid id, Guid employeeId, RatingBody body,
                ICommandHandler<AssessTrainingImpactCommand, TrainingEventDto> h, CancellationToken ct) =>
                (await h.Handle(new AssessTrainingImpactCommand(id, employeeId, body.Rating, body.Note), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AssessTrainingImpact").RequirePermission(HrPermissions.TrainingEdit);
        hr.MapGet("/training-commitments", async (Guid companyId, IQueryHandler<ListCommitmentsQuery, IReadOnlyList<TrainingCommitmentDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListCommitmentsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListTrainingCommitments").RequirePermission(HrPermissions.TrainingRead);
        hr.MapGet("/training-commitments/{id:guid}", async (Guid id, IQueryHandler<GetCommitmentQuery, TrainingCommitmentDto> h, CancellationToken ct) =>
                (await h.Handle(new GetCommitmentQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetTrainingCommitment").RequirePermission(HrPermissions.TrainingRead);
        hr.MapPost("/training-commitments", async (ProposeCommitmentCommand command, ICommandHandler<ProposeCommitmentCommand, TrainingCommitmentDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("ProposeTrainingCommitment").RequirePermission(HrPermissions.TrainingCreate);
        hr.MapPost("/training-commitments/{id:guid}/{action:regex(^(approve|reject)$)}", async (Guid id, string action, ReasonBody? body,
                ICommandHandler<CommitmentActionCommand, TrainingCommitmentDto> h, CancellationToken ct) =>
                (await h.Handle(new CommitmentActionCommand(id, action, body?.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("TrainingCommitmentAction").RequirePermission(HrPermissions.TrainingApprove);
        hr.MapGet("/employees/{employeeId:guid}/training", async (Guid employeeId, IQueryHandler<EmployeeTrainingQuery, EmployeeTrainingDto> h, CancellationToken ct) =>
                (await h.Handle(new EmployeeTrainingQuery(employeeId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("EmployeeTraining").RequirePermission(HrPermissions.TrainingRead);
        hr.MapGet("/me/training", async (IQueryHandler<MyTrainingQuery, EmployeeTrainingDto> h, CancellationToken ct) =>
                (await h.Handle(new MyTrainingQuery(), ct).ConfigureAwait(false)).ToHttp())
            .WithName("MyTraining").RequirePermission(HrPermissions.SelfRead);
        hr.MapPut("/me/training/{id:guid}/evaluation", async (Guid id, RatingBody body, ICommandHandler<EvaluateMyTrainingCommand, TrainingEventDto> h, CancellationToken ct) =>
                (await h.Handle(new EvaluateMyTrainingCommand(id, body.Rating, body.Note), ct).ConfigureAwait(false)).ToHttp())
            .WithName("EvaluateMyTraining").RequirePermission(HrPermissions.SelfApply);

        // Attendance devices: the working time punches are read against, device logs imported, punches by hand, days read, absences recorded for Payroll.
        hr.MapGet("/attendance-policy", async (Guid companyId, IQueryHandler<GetAttendancePolicyQuery, AttendancePolicyDto> h, CancellationToken ct) =>
                (await h.Handle(new GetAttendancePolicyQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetAttendancePolicy").RequirePermission(HrPermissions.AttendanceRead);
        hr.MapPut("/attendance-policy", async (SetAttendancePolicyCommand command, ICommandHandler<SetAttendancePolicyCommand, AttendancePolicyDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetAttendancePolicy").RequirePermission(HrPermissions.AttendanceEdit);
        hr.MapPost("/checkins/import", async (ImportPunchesCommand command, ICommandHandler<ImportPunchesCommand, PunchImportDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("ImportPunches").RequirePermission(HrPermissions.AttendanceCreate);
        hr.MapPost("/checkins", async (RecordPunchesCommand command, ICommandHandler<RecordPunchesCommand, int> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("RecordPunches").RequirePermission(HrPermissions.AttendanceCreate);
        hr.MapDelete("/checkins/{id:guid}", async (Guid id, ICommandHandler<DeletePunchCommand, bool> h, CancellationToken ct) =>
                (await h.Handle(new DeletePunchCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DeletePunch").RequirePermission(HrPermissions.AttendanceDelete);
        hr.MapGet("/attendance-days", async (Guid companyId, DateOnly from, DateOnly to, Guid? employeeId, IQueryHandler<AttendanceDaysQuery, AttendanceDaysDto> h, CancellationToken ct) =>
                (await h.Handle(new AttendanceDaysQuery(companyId, from, to, employeeId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AttendanceDays").RequirePermission(HrPermissions.AttendanceRead);
        hr.MapPost("/attendance-days/process", async (ProcessAttendanceCommand command, ICommandHandler<ProcessAttendanceCommand, AttendanceProcessDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("ProcessAttendance").RequirePermission(HrPermissions.AttendanceEdit);

        hr.MapGet("/attendance", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ListAttendanceQuery, IReadOnlyList<AttendanceDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListAttendanceQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListAttendance").RequirePermission(HrPermissions.AttendanceRead);

        hr.MapPut("/attendance", async (MarkAttendanceCommand command, ICommandHandler<MarkAttendanceCommand, AttendanceDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("MarkAttendance").RequirePermission(HrPermissions.AttendanceEdit);

        hr.MapGet("/leave-rules", () => TypedResults.Ok(EthiopianLeaveRules.Rules.Values.Select(r => new
            {
                Type = r.Type.ToString(), r.IsPaid, Counting = r.Counting.ToString(), r.MaximumDays, r.UsesBalance, r.LegalBasis,
            })))
            .WithName("LeaveRules").RequirePermission(HrPermissions.LeaveRead);
    }
}

public sealed record EmployeeGradeBody(Guid GradeId);

public sealed record RejectClaimBody(string? Reason);

public sealed record PayClaimBody(DateOnly Date, string? FromAccountCode, string? Reference, Guid? AdvanceId = null, bool WithSalary = false);

public sealed record ExpenseCategoryBody(string Name, string AccountCode, bool IsActive = true);

public sealed record ReturnCashBody(DateOnly Date, decimal Amount, string? ToAccountCode, string? Reference);

public sealed record RecoverBody(DateOnly Date, decimal Instalment, DateOnly StartMonth);

public sealed record ClearanceTemplateBody(string Name, IReadOnlyList<string>? Departments);

public sealed record ClearBody(string? Department, string? Remark);

public sealed record ReleaseBody(DateOnly? Date, string? Reason);

public sealed record SelfAssessmentBody(Dictionary<string, decimal>? Scores, string? Reflection);

public sealed record ReviewBody(Dictionary<string, decimal>? Scores, IReadOnlyList<string>? ImprovementAreas, string? Comment);

public sealed record CompleteSeparationBody(bool PayThroughPayroll, bool SeveranceTaxable = true);

public sealed record JobBody(DateOnly FromDate, string? Designation, string? Department, string? Location, Gebeta.Hr.Domain.Jobs.JobChangeReason? Reason, string? Remark);

public sealed record ApplicantBody(Guid EmployeeId);

public sealed record ScoresBody(Dictionary<string, decimal>? Scores);

public sealed record AwardBody(DateOnly? EffectiveDate);

public sealed record ReasonBody(string? Reason);

public sealed record LeavePlanPartsBody(IReadOnlyList<LeavePlanPartInput>? Parts);

public sealed record TraineesBody(IReadOnlyList<Guid>? EmployeeIds);

public sealed record TrainingResultBody(int DaysPresent, TrainingResult Result, decimal? Score, string? Certificate);

public sealed record RatingBody(int Rating, string? Note);

public sealed record PersonalBody(DateOnly? DateOfBirth, AddressDto? BirthPlace, string? Nationality, Gebeta.Hr.Domain.Records.MaritalStatus? MaritalStatus, string? MotherName,
    string? SpouseName, string? FaydaNumber, string? PensionNumber);

public sealed record ContactBody(string? Phone, string? PersonalEmail, AddressDto? Address, EmergencyContactDto? Emergency);

