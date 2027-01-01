using Gebeta.Application;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Guarantees;
using Gebeta.Hr.Domain.Leave;
using Gebeta.Hr.Domain.Leaving;
using Gebeta.Hr.Domain.Travel;
using Gebeta.Payroll.Contracts;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Application;

public sealed record CreateClearanceTemplateCommand(Guid CompanyId, string Name, IReadOnlyList<string> Departments) : ICommand<ClearanceTemplateDto>;

public sealed record UpdateClearanceTemplateCommand(Guid Id, string Name, IReadOnlyList<string> Departments) : ICommand<ClearanceTemplateDto>;

public sealed record ListClearanceTemplatesQuery(Guid CompanyId) : IQuery<IReadOnlyList<ClearanceTemplateDto>>;

/// <param name="TemplateId">The departments that clear the employee; without one, the standard list.</param>
/// <param name="SeverancePayable">Leave out to follow the law's default for the reason; give it with <paramref name="OverrideNote"/> to decide otherwise.</param>
public sealed record StartSeparationCommand(Guid EmployeeId, DateOnly? NoticeDate, SeparationReason Reason, DateOnly LastWorkingDay, decimal MonthlyWage,
    Guid? TemplateId, bool? SeverancePayable, string? OverrideNote, string? Remark, Guid? AmendedFromId = null) : ICommand<SeparationDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateSeparationCommand(Guid Id, StartSeparationCommand Body) : ICommand<SeparationDto>;

public sealed record DeleteSeparationCommand(Guid Id) : ICommand<SeparationDto>;

public sealed record GetSeparationQuery(Guid Id) : IQuery<SeparationDto>;

public sealed record ListSeparationsQuery(Guid CompanyId) : IQuery<IReadOnlyList<SeparationDto>>;

/// <param name="Action">submit, complete, cancel.</param>
/// <param name="PayThroughPayroll">On completing: severance and leave pay go on the final salary slip, and advances not accounted for are deducted there.</param>
/// <param name="SeveranceTaxable">On completing through payroll: whether severance is taxed with the slip (VERIFY under the income tax proclamation).</param>
public sealed record SeparationActionCommand(Guid Id, string Action, bool PayThroughPayroll = false, bool SeveranceTaxable = true) : ICommand<SeparationDto>;

public sealed record ClearSeparationCommand(Guid Id, string Department, string? Remark) : ICommand<SeparationDto>;

/// <summary>
/// Separations (docs/modules/hr.md): severance under Ethiopian labour law, unused annual leave paid out, advances taken off, clearance by department; a
/// completed separation asks Core to record the employee's leaving date (<see cref="EmployeeLeavingRequested"/>).
/// </summary>
public sealed class SeparationHandler(
    ISeparationRepository separations,
    ILeaveRepository leave,
    IEmployeeAdvanceRepository advances,
    IGuaranteeRepository guarantees,
    IEmployeeDirectory employees,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IHrNumbers numbers,
    IHrUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateClearanceTemplateCommand, ClearanceTemplateDto>,
      ICommandHandler<UpdateClearanceTemplateCommand, ClearanceTemplateDto>,
      IQueryHandler<ListClearanceTemplatesQuery, IReadOnlyList<ClearanceTemplateDto>>,
      ICommandHandler<StartSeparationCommand, SeparationDto>,
      ICommandHandler<UpdateSeparationCommand, SeparationDto>,
      ICommandHandler<DeleteSeparationCommand, SeparationDto>,
      IQueryHandler<GetSeparationQuery, SeparationDto>,
      IQueryHandler<ListSeparationsQuery, IReadOnlyList<SeparationDto>>,
      ICommandHandler<SeparationActionCommand, SeparationDto>,
      ICommandHandler<ClearSeparationCommand, SeparationDto>
{
    public const string Pattern = "SEP-.FY.-.#####";

    public async Task<Result<ClearanceTemplateDto>> Handle(CreateClearanceTemplateCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        ClearanceTemplate template;
        try
        {
            template = ClearanceTemplate.Create(command.CompanyId, command.Name, command.Departments ?? []);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        template.CreatedAt = clock.GetUtcNow();
        template.CreatedBy = currentUser.Username;
        separations.Add(template);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(template);
    }

    public async Task<Result<ClearanceTemplateDto>> Handle(UpdateClearanceTemplateCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var template = await separations.GetTemplateAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (template is null || !await access.CanAccessAsync(template.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Clearance template", command.Id);
        }

        try
        {
            template.Update(command.Name, command.Departments ?? []);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        template.ModifiedAt = clock.GetUtcNow();
        template.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(template);
    }

    public async Task<Result<IReadOnlyList<ClearanceTemplateDto>>> Handle(ListClearanceTemplatesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await separations.ListTemplatesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    public async Task<Result<SeparationDto>> Handle(StartSeparationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var separation = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, separation, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        separation.AssignName(await numbers.NextAsync(separation.CompanyId, separation.DocumentType, Pattern, separation.PostingDate, cancellationToken).ConfigureAwait(false));
        separation.CreatedAt = clock.GetUtcNow();
        separation.CreatedBy = currentUser.Username;
        separations.Add(separation);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(separation, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SeparationDto>> Handle(UpdateSeparationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Separation", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, draft.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, cancellationToken, draft.Id).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (built.Value.CompanyId != draft.CompanyId)
        {
            return Error.Validation($"A {draft.DocumentType} stays with its company.");
        }

        if (await DocumentLifecycle.ReplaceAsync(unitOfWork, draft, built.Value, clock.GetUtcNow(), currentUser.Username, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<SeparationDto>> Handle(DeleteSeparationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Separation", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The separation the form starts, checked, not yet numbered or saved. <paramref name="replacing"/> is the draft being edited, which is not another open one.</summary>
    private async Task<Result<Separation>> BuildAsync(StartSeparationCommand command, CancellationToken cancellationToken, Guid? replacing = null)
    {
        var employee = await employees.GetAsync(command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", command.EmployeeId);
        }

        if (employee.Status == "Left")
        {
            return Error.Validation($"{employee.FullName} has already left.");
        }

        if (await separations.OpenForAsync(employee.Id, cancellationToken, replacing).ConfigureAwait(false) is { } open)
        {
            return Error.Conflict($"{employee.FullName} already has separation {open.Name}.");
        }

        IReadOnlyList<string> departments = ClearanceTemplate.Default;
        if (command.TemplateId is { } templateId)
        {
            var template = await separations.GetTemplateAsync(templateId, cancellationToken).ConfigureAwait(false);
            if (template is null || template.CompanyId != employee.CompanyId)
            {
                return Error.Validation("Choose a clearance template of this company.");
            }

            departments = template.Departments;
        }

        var noticeDate = command.NoticeDate ?? Today();
        Separation separation;
        try
        {
            separation = Separation.Start(employee.CompanyId, employee.Id, employee.FullName, employee.DateOfJoining, noticeDate, command.Reason, command.LastWorkingDay,
                command.MonthlyWage, departments, command.SeverancePayable, command.OverrideNote, command.Remark);
            await RecalculateAsync(separation, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return separation;
    }

    public async Task<Result<SeparationDto>> Handle(GetSeparationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var separation = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return separation is null ? Error.NotFound("Separation", query.Id) : await ToDtoAsync(separation, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<SeparationDto>>> Handle(ListSeparationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await separations.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return list.Select(s => ToDto(s, links.GetValueOrDefault(s.Id))).ToList();
    }

    public async Task<Result<SeparationDto>> Handle(SeparationActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var separation = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (separation is null)
        {
            return Error.NotFound("Separation", command.Id);
        }

        try
        {
            switch (command.Action)
            {
                case "submit":
                    await RecalculateAsync(separation, cancellationToken).ConfigureAwait(false);
                    separation.Submit();
                    break;
                case "complete":
                    // The settlement is worked out again with the leave balance and advances as they are on completion.
                    var (leaveDays, owed) = await BalancesAsync(separation.EmployeeId, cancellationToken).ConfigureAwait(false);

                    // Guarantees the employee gives for others are released by HR first, once the beneficiaries are told the company no longer confirms them;
                    // a guarantor standing for the employee is released by the completed clearance.
                    var open = await guarantees.ActiveOfEmployeeAsync(separation.EmployeeId, cancellationToken).ConfigureAwait(false);
                    var forOthers = open.Where(g => g.Kind == GuaranteeKind.ForOthers).ToList();
                    if (forOthers.Count > 0)
                    {
                        return Error.Validation($"{separation.EmployeeName} still stands as guarantor ({string.Join(", ", forOthers.Select(g => $"{g.Name} to {g.Beneficiary}"))}). "
                            + "Tell the beneficiaries and release the guarantees first.");
                    }

                    separation.Complete(currentUser.Username ?? "unknown", clock.GetUtcNow(), leaveDays, owed, command.PayThroughPayroll, command.SeveranceTaxable);
                    foreach (var guarantee in open)
                    {
                        guarantee.Release(guarantee.PostingDate > separation.LastWorkingDay ? guarantee.PostingDate : separation.LastWorkingDay,
                            $"Cleared on leaving ({separation.Name})", currentUser.Username ?? "unknown");
                    }

                    unitOfWork.Publish(new EmployeeLeavingRequested(separation.EmployeeId, separation.LastWorkingDay, separation.Name!, clock.GetUtcNow()));
                    if (command.PayThroughPayroll)
                    {
                        await SendToPayrollAsync(separation, cancellationToken).ConfigureAwait(false);
                    }
                    break;
                case "cancel":
                    separation.Cancel();
                    break;
                default:
                    return Error.Validation($"Unknown action {command.Action}.");
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        separation.ModifiedAt = clock.GetUtcNow();
        separation.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(separation);
    }

    public async Task<Result<SeparationDto>> Handle(ClearSeparationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var separation = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (separation is null)
        {
            return Error.NotFound("Separation", command.Id);
        }

        try
        {
            separation.Clear(command.Department, currentUser.Username ?? "unknown", clock.GetUtcNow(), command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        separation.ModifiedAt = clock.GetUtcNow();
        separation.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(separation);
    }

    /// <summary>
    /// The final salary slip: severance and leave pay as earnings of the last month (<see cref="FinalPayRequested"/>); every advance not accounted for
    /// is deducted there in one instalment (<see cref="SalaryDeductionRequested"/>, credited to Employee Advances).
    /// </summary>
    private async Task SendToPayrollAsync(Separation separation, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        unitOfWork.Publish(new FinalPayRequested(separation.Id, separation.Name!, separation.CompanyId, separation.EmployeeId, separation.LastWorkingDay,
            [new FinalPayItem("Severance pay", "SEVERANCE", separation.SeveranceAmount, separation.SeveranceTaxable),
             new FinalPayItem("Unused annual leave", "LEAVE_PAY", separation.LeavePay, true)], now));
        foreach (var advance in (await advances.OfEmployeeAsync(separation.EmployeeId, cancellationToken).ConfigureAwait(false)).Where(a => a.Outstanding > 0m))
        {
            var tracked = (await advances.GetAsync(advance.Id, cancellationToken).ConfigureAwait(false))!;
            var settlement = tracked.RecoverFromSalary(separation.LastWorkingDay);
            tracked.ModifiedAt = now;
            tracked.ModifiedBy = currentUser.Username;
            unitOfWork.Publish(new SalaryDeductionRequested(settlement.Id, tracked.Name!, tracked.CompanyId, tracked.EmployeeId, settlement.Amount, settlement.Amount,
                separation.LastWorkingDay, "Advance recovery", $"{tracked.Name}: deducted from final pay ({separation.Name})", now));
        }
    }

    private async Task RecalculateAsync(Separation separation, CancellationToken cancellationToken)
    {
        var (leaveDays, owed) = await BalancesAsync(separation.EmployeeId, cancellationToken).ConfigureAwait(false);
        separation.Calculate(leaveDays, owed);
    }

    /// <summary>The employee's annual leave balance and what they still have to account for on advances.</summary>
    private async Task<(decimal LeaveDays, decimal Advances)> BalancesAsync(Guid employeeId, CancellationToken cancellationToken) =>
        (await leave.BalanceAsync(employeeId, LeaveType.Annual, cancellationToken).ConfigureAwait(false),
            (await advances.OfEmployeeAsync(employeeId, cancellationToken).ConfigureAwait(false)).Sum(a => Math.Max(0m, a.Outstanding)));

    private async Task<Separation?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var separation = await separations.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return separation is not null && await access.CanAccessAsync(separation.CompanyId, cancellationToken).ConfigureAwait(false) ? separation : null;
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private static ClearanceTemplateDto ToDto(ClearanceTemplate t) => new(t.Id, t.CompanyId, t.Name, t.Departments);

    private async Task<SeparationDto> ToDtoAsync(Separation separation, CancellationToken cancellationToken) =>
        ToDto(separation, await DocumentLifecycle.LinksAsync(unitOfWork, separation, cancellationToken).ConfigureAwait(false));

    private static SeparationDto ToDto(Separation s) => ToDto(s, default);

    private static SeparationDto ToDto(Separation s, (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links) => new(s.Id, s.Name, s.CompanyId, s.EmployeeId, s.EmployeeName, s.DateOfJoining, s.PostingDate, s.Reason.ToString(),
        s.LastWorkingDay, s.MonthlyWage, s.DailyWage, s.ServiceYears, s.SeverancePayable, EthiopianSeverance.IsPayable(s.Reason, s.ServiceYears), s.SeveranceOverride,
        s.SeveranceDays, s.AdditionalDays, s.SeveranceAmount, s.LeaveDays, s.LeavePay, s.AdvancesOutstanding, s.NetSettlement, s.DocStatus.ToString(),
        s.DocStatus switch
        {
            DocStatus.Draft => "Draft",
            DocStatus.Cancelled => "Cancelled",
            _ when s.IsCompleted => "Completed",
            _ => "Clearance",
        },
        s.Clearance.Select(c => new ClearanceItemDto(c.Department, c.Cleared, c.ClearedBy, c.ClearedAt, c.Remark)).ToList(), s.Remark, s.CompletedAt, s.CompletedBy,
        s.PaidThroughPayroll, s.SeveranceTaxable, s.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id, links.AmendedBy?.Number);
}
