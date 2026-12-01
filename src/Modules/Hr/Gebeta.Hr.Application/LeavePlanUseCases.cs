using Gebeta.Application;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Jobs;
using Gebeta.Hr.Domain.Leave;
using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Hr.Application;

public sealed record LeavePlanPartInput(DateOnly From, DateOnly To);

public sealed record ProposeLeavePlanCommand(Guid EmployeeId, int FiscalYear, IReadOnlyList<LeavePlanPartInput> Parts) : ICommand<LeavePlanDto>;

public sealed record ProposeMyLeavePlanCommand(int FiscalYear, IReadOnlyList<LeavePlanPartInput> Parts) : ICommand<LeavePlanDto>;

public sealed record ChangeLeavePlanCommand(Guid Id, IReadOnlyList<LeavePlanPartInput> Parts) : ICommand<LeavePlanDto>;

/// <param name="Action">approve, reject (with a reason) or cancel.</param>
public sealed record LeavePlanActionCommand(Guid Id, string Action, string? Reason) : ICommand<LeavePlanDto>;

/// <summary>Makes a leave application from part <paramref name="PartIndex"/> of an approved plan.</summary>
public sealed record TakeLeavePlanPartCommand(Guid Id, int PartIndex) : ICommand<LeavePlanDto>;

public sealed record ListLeavePlansQuery(Guid CompanyId, int FiscalYear) : IQuery<IReadOnlyList<LeavePlanDto>>;

public sealed record MyLeavePlansQuery : IQuery<IReadOnlyList<LeavePlanDto>>;

/// <summary>Annual leave that would lapse if fiscal year <paramref name="FiscalYear"/> and earlier were expired now.</summary>
public sealed record LeaveExpiryPreviewQuery(Guid CompanyId, int FiscalYear) : IQuery<LeaveExpiryDto>;

public sealed record ExpireLeaveCommand(Guid CompanyId, int FiscalYear) : ICommand<LeaveExpiryDto>;

/// <summary>Annual leave plans and the lapse of leave postponed too long (docs/modules/hr.md).</summary>
public sealed class LeavePlanHandler(
    ILeavePlanRepository plans,
    ILeaveRepository leave,
    IJobRepository jobs,
    LeaveHandler applications,
    IEmployeeDirectory employees,
    IEmployeeList employeeList,
    IHolidayCalendar holidays,
    ICurrentEmployee me,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IHrUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<ProposeLeavePlanCommand, LeavePlanDto>,
      ICommandHandler<ProposeMyLeavePlanCommand, LeavePlanDto>,
      ICommandHandler<ChangeLeavePlanCommand, LeavePlanDto>,
      ICommandHandler<LeavePlanActionCommand, LeavePlanDto>,
      ICommandHandler<TakeLeavePlanPartCommand, LeavePlanDto>,
      IQueryHandler<ListLeavePlansQuery, IReadOnlyList<LeavePlanDto>>,
      IQueryHandler<MyLeavePlansQuery, IReadOnlyList<LeavePlanDto>>,
      IQueryHandler<LeaveExpiryPreviewQuery, LeaveExpiryDto>,
      ICommandHandler<ExpireLeaveCommand, LeaveExpiryDto>
{
    public async Task<Result<LeavePlanDto>> Handle(ProposeLeavePlanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.GetAsync(command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", command.EmployeeId);
        }

        return await ProposeAsync(employee, command.FiscalYear, command.Parts, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LeavePlanDto>> Handle(ProposeMyLeavePlanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await me.EmployeeIdAsync(cancellationToken).ConfigureAwait(false) is not { } employeeId
            || await employees.GetAsync(employeeId, cancellationToken).ConfigureAwait(false) is not { } employee)
        {
            return Error.Validation("Your user is not linked to an employee record; ask HR.");
        }

        return await ProposeAsync(employee, command.FiscalYear, command.Parts, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LeavePlanDto>> Handle(ChangeLeavePlanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var plan = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (plan is null || await employees.GetAsync(plan.EmployeeId, cancellationToken).ConfigureAwait(false) is not { } employee)
        {
            return Error.NotFound("Leave plan", command.Id);
        }

        var year = new EthiopianFiscalYear(plan.FiscalYear);
        var (days, available) = await CountersAsync(employee, year, cancellationToken).ConfigureAwait(false);
        try
        {
            plan.Change(year, (command.Parts ?? []).Select(p => (p.From, p.To)).ToList(), days, available);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await SaveAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LeavePlanDto>> Handle(LeavePlanActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var plan = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            return Error.NotFound("Leave plan", command.Id);
        }

        try
        {
            switch (command.Action)
            {
                case "approve": plan.Approve(currentUser.Username ?? "unknown"); break;
                case "reject": plan.Reject(currentUser.Username ?? "unknown", command.Reason ?? string.Empty); break;
                case "cancel": plan.Cancel(); break;
                default: return Error.Validation($"Unknown action {command.Action}.");
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await SaveAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LeavePlanDto>> Handle(TakeLeavePlanPartCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var plan = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            return Error.NotFound("Leave plan", command.Id);
        }

        if (plan.Status != LeavePlanStatus.Approved || command.PartIndex < 0 || command.PartIndex >= plan.Parts.Count || plan.Parts[command.PartIndex].ApplicationId is not null)
        {
            return Error.Validation("Leave is applied for from a part of an approved plan not yet applied for.");
        }

        var part = plan.Parts[command.PartIndex];
        var application = await applications.Handle(new ApplyLeaveCommand(plan.EmployeeId, LeaveType.Annual, part.From, part.To, $"Annual leave plan {plan.FiscalYear}"),
            cancellationToken).ConfigureAwait(false);
        if (application.IsFailure)
        {
            return application.Error!;
        }

        plan.Take(command.PartIndex, application.Value.Id);
        return await SaveAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<LeavePlanDto>>> Handle(ListLeavePlansQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var departments = (await jobs.InForceAsync(query.CompanyId, Today(), cancellationToken).ConfigureAwait(false)).ToDictionary(j => j.EmployeeId, j => j.Department);
        return (await plans.ListAsync(query.CompanyId, query.FiscalYear, cancellationToken).ConfigureAwait(false))
            .Select(p => ToDto(p, departments.GetValueOrDefault(p.EmployeeId))).ToList();
    }

    public async Task<Result<IReadOnlyList<LeavePlanDto>>> Handle(MyLeavePlansQuery query, CancellationToken cancellationToken)
    {
        if (await me.EmployeeIdAsync(cancellationToken).ConfigureAwait(false) is not { } employeeId
            || await employees.GetAsync(employeeId, cancellationToken).ConfigureAwait(false) is not { } employee)
        {
            return Error.Validation("Your user is not linked to an employee record; ask HR.");
        }

        var year = EthiopianFiscalYear.Containing(Today()).Year;
        var list = new List<LeavePlanDto>();
        foreach (var fy in new[] { year, year + 1 })
        {
            if (await plans.LiveForAsync(employee.Id, fy, cancellationToken).ConfigureAwait(false) is { } plan)
            {
                list.Add(ToDto(plan, null));
            }
        }

        return list;
    }

    public async Task<Result<LeaveExpiryDto>> Handle(LeaveExpiryPreviewQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await ExpiryAsync(query.CompanyId, query.FiscalYear, apply: false, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LeaveExpiryDto>> Handle(ExpireLeaveCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await ExpiryAsync(command.CompanyId, command.FiscalYear, apply: true, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<LeaveExpiryDto>> ExpiryAsync(Guid companyId, int fiscalYear, bool apply, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(companyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", companyId);
        }

        var current = EthiopianFiscalYear.Containing(Today()).Year;
        var latest = LeaveExpiry.LatestExpirable(current);
        if (fiscalYear > latest)
        {
            return Error.Validation($"Leave of fiscal year {fiscalYear} can still be taken until the end of {fiscalYear + LeaveExpiry.PostponeYears}; in {current} leave of {latest} and earlier lapses.");
        }

        var names = (await employeeList.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(e => e.Id, e => (e.FullName, e.Number));
        var rows = new List<LeaveExpiryRowDto>();
        foreach (var group in (await leave.CompanyLedgerAsync(companyId, LeaveType.Annual, cancellationToken).ConfigureAwait(false)).GroupBy(e => e.EmployeeId))
        {
            var unused = LeaveExpiry.UnusedThrough(group, fiscalYear);
            if (unused <= 0)
            {
                continue;
            }

            var (name, number) = names.GetValueOrDefault(group.Key, (group.Key.ToString(), string.Empty));
            rows.Add(new LeaveExpiryRowDto(group.Key, number, name, unused));
            if (apply)
            {
                leave.Add(LeaveLedgerEntry.Create(companyId, group.Key, LeaveType.Annual, Today(), -unused, LeaveLedgerSource.Expiry, null, fiscalYear));
            }
        }

        if (apply && rows.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new LeaveExpiryDto(fiscalYear, apply, rows.OrderBy(r => r.EmployeeNumber, StringComparer.Ordinal).ToList(), rows.Sum(r => r.Days));
    }

    private async Task<Result<LeavePlanDto>> ProposeAsync(EmployeeInfo employee, int fiscalYear, IReadOnlyList<LeavePlanPartInput>? parts, CancellationToken cancellationToken)
    {
        if (fiscalYear < EthiopianFiscalYear.Containing(Today()).Year)
        {
            return Error.Validation("Plan this year's leave or next year's.");
        }

        if (await plans.LiveForAsync(employee.Id, fiscalYear, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            return Error.Conflict($"{employee.FullName} already has a plan for {fiscalYear} ({existing.Status}); change or cancel it.");
        }

        var year = new EthiopianFiscalYear(fiscalYear);
        var (days, available) = await CountersAsync(employee, year, cancellationToken).ConfigureAwait(false);
        LeavePlan plan;
        try
        {
            plan = LeavePlan.Propose(employee.CompanyId, employee.Id, employee.FullName, year, (parts ?? []).Select(p => (p.From, p.To)).ToList(), days, available);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        plan.CreatedAt = clock.GetUtcNow();
        plan.CreatedBy = currentUser.Username;
        plans.Add(plan);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(plan, null);
    }

    /// <summary>How a part's working days are counted, and the annual leave available for the year (the balance, plus the year's days if not yet given).</summary>
    private async Task<(Func<DateOnly, DateOnly, decimal> Days, decimal Available)> CountersAsync(EmployeeInfo employee, EthiopianFiscalYear year, CancellationToken cancellationToken)
    {
        var daysOff = await holidays.HolidaysAsync(employee.CompanyId, year.StartDate, year.EndDate, cancellationToken).ConfigureAwait(false);
        var balance = await leave.BalanceAsync(employee.Id, LeaveType.Annual, cancellationToken).ConfigureAwait(false);
        var allocated = await leave.AllocatedAsync(employee.Id, LeaveType.Annual, year.Year, cancellationToken).ConfigureAwait(false);
        var available = allocated ? balance : balance + EthiopianLeaveRules.AnnualEntitlement(employee.DateOfJoining, year.StartDate);
        return ((from, to) => EthiopianLeaveRules.WorkingDays(from, to, daysOff), available);
    }

    private async Task<Result<LeavePlanDto>> SaveAsync(LeavePlan plan, CancellationToken cancellationToken)
    {
        plan.ModifiedAt = clock.GetUtcNow();
        plan.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(plan, null);
    }

    private async Task<LeavePlan?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var plan = await plans.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return plan is not null && await access.CanAccessAsync(plan.CompanyId, cancellationToken).ConfigureAwait(false) ? plan : null;
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private static LeavePlanDto ToDto(LeavePlan p, string? department) => new(p.Id, p.CompanyId, p.EmployeeId, p.EmployeeName, department, p.FiscalYear, p.Status.ToString(),
        p.Parts.Select(x => new LeavePlanPartDto(x.From, x.To, x.Days, x.ApplicationId)).ToList(), p.TotalDays, p.DecidedBy, p.RejectReason);
}
