using Gebeta.Application;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Travel;
using Gebeta.Payroll.Contracts;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Application;

/// <param name="Basis">FixedRate (<paramref name="DailyRate"/> a day) or SalaryPercent (<paramref name="SalaryPercent"/> of a day's salary).</param>
/// <param name="Components">Shares of the daily per diem adding up to 100%; none pays it whole.</param>
/// <param name="DepartureAfter">Leaving later than this, no breakfast component on the first day.</param>
/// <param name="ReturnBefore">Back earlier than this, no dinner component on the last day.</param>
public sealed record GradeInput(string Code, string Name, decimal DailyRate, decimal? BedLimitPerNight, decimal? MonthlyExpenseLimit, bool IsActive = true,
    PerDiemBasis Basis = PerDiemBasis.FixedRate, decimal? SalaryPercent = null, IReadOnlyList<PerDiemComponent>? Components = null, TimeOnly? DepartureAfter = null,
    TimeOnly? ReturnBefore = null, IReadOnlyList<CategoryLimit>? CategoryLimits = null)
{
    public PerDiemRules Rules => new(Basis, SalaryPercent, Components ?? [], DepartureAfter, ReturnBefore, CategoryLimits ?? []);
}

public sealed record CreateExpenseCategoryCommand(Guid CompanyId, string Name, string AccountCode) : ICommand<ExpenseCategoryDto>;

public sealed record UpdateExpenseCategoryCommand(Guid Id, string Name, string AccountCode, bool IsActive) : ICommand<ExpenseCategoryDto>;

public sealed record ListExpenseCategoriesQuery(Guid CompanyId) : IQuery<IReadOnlyList<ExpenseCategoryDto>>;

public sealed record CreateGradeCommand(Guid CompanyId, GradeInput Grade) : ICommand<PerDiemGradeDto>;

public sealed record UpdateGradeCommand(Guid Id, GradeInput Grade) : ICommand<PerDiemGradeDto>;

public sealed record ListGradesQuery(Guid CompanyId) : IQuery<IReadOnlyList<PerDiemGradeDto>>;

public sealed record SetEmployeeGradeCommand(Guid EmployeeId, Guid GradeId) : ICommand<EmployeeGradeDto>;

public sealed record ListEmployeeGradesQuery(Guid CompanyId) : IQuery<IReadOnlyList<EmployeeGradeDto>>;

/// <param name="Kind">PerDiem: <paramref name="FromDate"/>, <paramref name="ToDate"/>, <paramref name="HotelReceipts"/>, the departure and return times and
/// the days each component was provided free. Expense: <paramref name="Amount"/>, the category and optionally <paramref name="AccountCode"/>.</param>
/// <param name="Date">The claim date (per diem) or the day the money was spent (expense); today when left out.</param>
public sealed record CreateClaimCommand(Guid EmployeeId, ClaimKind Kind, DateOnly? Date, string Purpose, string? Destination, DateOnly? FromDate, DateOnly? ToDate,
    decimal HotelReceipts, decimal Amount, string? AccountCode, TimeOnly? DepartureTime = null, TimeOnly? ReturnTime = null,
    IReadOnlyDictionary<string, int>? ProvidedFree = null, Guid? CategoryId = null, Guid? AmendedFromId = null) : ICommand<PerDiemClaimDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateClaimCommand(Guid Id, CreateClaimCommand Body) : ICommand<PerDiemClaimDto>;

public sealed record DeleteClaimCommand(Guid Id) : ICommand<PerDiemClaimDto>;

public sealed record GetClaimQuery(Guid Id) : IQuery<PerDiemClaimDto>;

public sealed record ListClaimsQuery(Guid CompanyId) : IQuery<IReadOnlyList<PerDiemClaimDto>>;

/// <param name="Action">submit, approve, cancel.</param>
public sealed record ClaimActionCommand(Guid Id, string Action) : ICommand<PerDiemClaimDto>;

public sealed record RejectClaimCommand(Guid Id, string Reason) : ICommand<PerDiemClaimDto>;

/// <param name="AdvanceId">Pay out of this employee advance first (the rest from <paramref name="FromAccountCode"/>).</param>
/// <param name="WithSalary">Pay with the salary of the payroll month containing <paramref name="Date"/> instead (through Payroll).</param>
public sealed record PayClaimCommand(Guid Id, DateOnly Date, string? FromAccountCode, string? Reference, Guid? AdvanceId = null, bool WithSalary = false)
    : ICommand<PerDiemClaimDto>;

public sealed record RequestAdvanceCommand(Guid EmployeeId, DateOnly? Date, string Purpose, decimal Amount, DateOnly SettleBy, Guid? AmendedFromId = null)
    : ICommand<EmployeeAdvanceDto>;

/// <summary>A draft changed: the form again, checked as a new one; it keeps its number.</summary>
public sealed record UpdateAdvanceCommand(Guid Id, RequestAdvanceCommand Body) : ICommand<EmployeeAdvanceDto>;

public sealed record DeleteAdvanceCommand(Guid Id) : ICommand<EmployeeAdvanceDto>;

public sealed record GetAdvanceQuery(Guid Id) : IQuery<EmployeeAdvanceDto>;

public sealed record ListAdvancesQuery(Guid CompanyId) : IQuery<IReadOnlyList<EmployeeAdvanceDto>>;

/// <param name="Action">submit, approve, cancel.</param>
public sealed record AdvanceActionCommand(Guid Id, string Action) : ICommand<EmployeeAdvanceDto>;

public sealed record RejectAdvanceCommand(Guid Id, string Reason) : ICommand<EmployeeAdvanceDto>;

public sealed record PayAdvanceCommand(Guid Id, DateOnly Date, string FromAccountCode, string? Reference) : ICommand<EmployeeAdvanceDto>;

public sealed record ReturnAdvanceCashCommand(Guid Id, DateOnly Date, decimal Amount, string ToAccountCode, string? Reference) : ICommand<EmployeeAdvanceDto>;

/// <param name="Instalment">Deducted each month from the payroll period containing <paramref name="StartMonth"/>.</param>
public sealed record RecoverAdvanceFromSalaryCommand(Guid Id, DateOnly Date, decimal Instalment, DateOnly StartMonth) : ICommand<EmployeeAdvanceDto>;

/// <summary>
/// Per diem and expense claims (docs/modules/hr.md): grades with their rates and limits, claims made for employees, approval, and payment, which posts the
/// expense through Accounting (<see cref="HrJournalRequested"/>) when it is installed.
/// </summary>
public sealed class PerDiemHandler(
    IPerDiemRepository perDiem,
    IEmployeeAdvanceRepository advances,
    IEmployeeDirectory employees,
    IHrPayScale payScale,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IHrNumbers numbers,
    IHrUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateGradeCommand, PerDiemGradeDto>,
      ICommandHandler<CreateExpenseCategoryCommand, ExpenseCategoryDto>,
      ICommandHandler<UpdateExpenseCategoryCommand, ExpenseCategoryDto>,
      IQueryHandler<ListExpenseCategoriesQuery, IReadOnlyList<ExpenseCategoryDto>>,
      ICommandHandler<UpdateGradeCommand, PerDiemGradeDto>,
      IQueryHandler<ListGradesQuery, IReadOnlyList<PerDiemGradeDto>>,
      ICommandHandler<SetEmployeeGradeCommand, EmployeeGradeDto>,
      IQueryHandler<ListEmployeeGradesQuery, IReadOnlyList<EmployeeGradeDto>>,
      ICommandHandler<CreateClaimCommand, PerDiemClaimDto>,
      ICommandHandler<UpdateClaimCommand, PerDiemClaimDto>,
      ICommandHandler<DeleteClaimCommand, PerDiemClaimDto>,
      IQueryHandler<GetClaimQuery, PerDiemClaimDto>,
      IQueryHandler<ListClaimsQuery, IReadOnlyList<PerDiemClaimDto>>,
      ICommandHandler<ClaimActionCommand, PerDiemClaimDto>,
      ICommandHandler<RejectClaimCommand, PerDiemClaimDto>,
      ICommandHandler<PayClaimCommand, PerDiemClaimDto>,
      ICommandHandler<RequestAdvanceCommand, EmployeeAdvanceDto>,
      ICommandHandler<UpdateAdvanceCommand, EmployeeAdvanceDto>,
      ICommandHandler<DeleteAdvanceCommand, EmployeeAdvanceDto>,
      IQueryHandler<GetAdvanceQuery, EmployeeAdvanceDto>,
      IQueryHandler<ListAdvancesQuery, IReadOnlyList<EmployeeAdvanceDto>>,
      ICommandHandler<AdvanceActionCommand, EmployeeAdvanceDto>,
      ICommandHandler<RejectAdvanceCommand, EmployeeAdvanceDto>,
      ICommandHandler<PayAdvanceCommand, EmployeeAdvanceDto>,
      ICommandHandler<ReturnAdvanceCashCommand, EmployeeAdvanceDto>,
      ICommandHandler<RecoverAdvanceFromSalaryCommand, EmployeeAdvanceDto>
{
    public const string AdvancePattern = "ADV-.FY.-.#####";

    public const string ClaimPattern = "PDE-.FY.-.#####";

    /// <summary>The salary components claims paid with salary are added under. Not taxable: VERIFY (docs/ethiopia.md, per diem and refunds).</summary>
    public const string PerDiemSalaryComponent = "Per Diem";

    public const string PerDiemAbbreviation = "PD";
    public const string RefundComponent = "Expense Refund";
    public const string RefundAbbreviation = "EXR";

    public async Task<Result<ExpenseCategoryDto>> Handle(CreateExpenseCategoryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        ExpenseCategory category;
        try
        {
            category = ExpenseCategory.Create(command.CompanyId, command.Name, command.AccountCode);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await perDiem.ListCategoriesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
            .Any(c => string.Equals(c.Name, category.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict($"Category {category.Name} already exists.");
        }

        category.CreatedAt = clock.GetUtcNow();
        category.CreatedBy = currentUser.Username;
        perDiem.Add(category);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(category);
    }

    public async Task<Result<ExpenseCategoryDto>> Handle(UpdateExpenseCategoryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var category = await perDiem.GetCategoryAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (category is null || !await access.CanAccessAsync(category.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Expense category", command.Id);
        }

        try
        {
            category.Update(command.Name, command.AccountCode, command.IsActive);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await perDiem.ListCategoriesAsync(category.CompanyId, cancellationToken).ConfigureAwait(false))
            .Any(c => c.Id != category.Id && string.Equals(c.Name, category.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict($"Category {category.Name} already exists.");
        }

        category.ModifiedAt = clock.GetUtcNow();
        category.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(category);
    }

    public async Task<Result<IReadOnlyList<ExpenseCategoryDto>>> Handle(ListExpenseCategoriesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await perDiem.ListCategoriesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    /// <summary>Category limits only for categories of the grade's company.</summary>
    private async Task<string?> CheckCategoriesAsync(Guid companyId, GradeInput grade, CancellationToken cancellationToken)
    {
        if (grade.CategoryLimits is not { Count: > 0 } limits)
        {
            return null;
        }

        var ids = (await perDiem.ListCategoriesAsync(companyId, cancellationToken).ConfigureAwait(false)).Select(c => c.Id).ToHashSet();
        return limits.All(l => ids.Contains(l.CategoryId)) ? null : "A category limit names a category that is not this company's.";
    }

    public async Task<Result<PerDiemGradeDto>> Handle(CreateGradeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var g = command.Grade;
        if (await CheckCategoriesAsync(command.CompanyId, g, cancellationToken).ConfigureAwait(false) is { } wrong)
        {
            return Error.Validation(wrong);
        }

        PerDiemGrade grade;
        try
        {
            grade = PerDiemGrade.Create(command.CompanyId, g.Code, g.Name, g.DailyRate, g.BedLimitPerNight, g.MonthlyExpenseLimit, g.Rules);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await perDiem.ListGradesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Any(x => x.Code == grade.Code))
        {
            return Error.Conflict($"Grade {grade.Code} already exists.");
        }

        grade.CreatedAt = clock.GetUtcNow();
        grade.CreatedBy = currentUser.Username;
        perDiem.Add(grade);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(grade);
    }

    public async Task<Result<PerDiemGradeDto>> Handle(UpdateGradeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var grade = await perDiem.GetGradeAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (grade is null || !await access.CanAccessAsync(grade.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Per diem grade", command.Id);
        }

        var g = command.Grade;
        if (await CheckCategoriesAsync(grade.CompanyId, g, cancellationToken).ConfigureAwait(false) is { } wrong)
        {
            return Error.Validation(wrong);
        }

        try
        {
            grade.Update(g.Code, g.Name, g.DailyRate, g.BedLimitPerNight, g.MonthlyExpenseLimit, g.IsActive, g.Rules);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if ((await perDiem.ListGradesAsync(grade.CompanyId, cancellationToken).ConfigureAwait(false)).Any(x => x.Code == grade.Code && x.Id != grade.Id))
        {
            return Error.Conflict($"Grade {grade.Code} already exists.");
        }

        grade.ModifiedAt = clock.GetUtcNow();
        grade.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(grade);
    }

    public async Task<Result<IReadOnlyList<PerDiemGradeDto>>> Handle(ListGradesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await perDiem.ListGradesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    public async Task<Result<EmployeeGradeDto>> Handle(SetEmployeeGradeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await employees.GetAsync(command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", command.EmployeeId);
        }

        var grade = await perDiem.GetGradeAsync(command.GradeId, cancellationToken).ConfigureAwait(false);
        if (grade is null || grade.CompanyId != employee.CompanyId || !grade.IsActive)
        {
            return Error.Validation("Choose an active grade of the employee's company.");
        }

        var assignment = await perDiem.GradeOfAsync(employee.Id, cancellationToken).ConfigureAwait(false);
        if (assignment is null)
        {
            assignment = EmployeePerDiemGrade.Create(employee.CompanyId, employee.Id, grade.Id);
            assignment.CreatedAt = clock.GetUtcNow();
            assignment.CreatedBy = currentUser.Username;
            perDiem.Add(assignment);
        }
        else
        {
            assignment.Change(grade.Id);
            assignment.ModifiedAt = clock.GetUtcNow();
            assignment.ModifiedBy = currentUser.Username;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new EmployeeGradeDto(employee.Id, grade.Id, grade.Code);
    }

    public async Task<Result<IReadOnlyList<EmployeeGradeDto>>> Handle(ListEmployeeGradesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var codes = (await perDiem.ListGradesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(g => g.Id, g => g.Code);
        return (await perDiem.AssignmentsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .Select(a => new EmployeeGradeDto(a.EmployeeId, a.GradeId, codes.GetValueOrDefault(a.GradeId, "?"))).ToList();
    }

    public async Task<Result<PerDiemClaimDto>> Handle(CreateClaimCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var claim = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, claim, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        claim.AssignName(await numbers.NextAsync(claim.CompanyId, claim.DocumentType, ClaimPattern, claim.PostingDate, cancellationToken).ConfigureAwait(false));
        claim.CreatedAt = clock.GetUtcNow();
        claim.CreatedBy = currentUser.Username;
        perDiem.Add(claim);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(claim, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PerDiemClaimDto>> Handle(UpdateClaimCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Claim", command.Id);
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

        return await DtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PerDiemClaimDto>> Handle(DeleteClaimCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Claim", command.Id);
        }

        var shown = await DtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The document the form describes, checked, not yet numbered or saved. <paramref name="replacing"/> is the draft being edited, which does not clash with itself.</summary>
    private async Task<Result<PerDiemClaim>> BuildAsync(CreateClaimCommand command, CancellationToken cancellationToken, Guid? replacing = null)
    {
        var employee = await employees.GetAsync(command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", command.EmployeeId);
        }

        var assignment = await perDiem.GradeOfAsync(employee.Id, cancellationToken).ConfigureAwait(false);
        var grade = assignment is null ? null : await perDiem.GetGradeAsync(assignment.GradeId, cancellationToken).ConfigureAwait(false);
        if (grade is null)
        {
            return Error.Validation($"{employee.FullName} has no per diem grade. Give them one under Per diem grades first.");
        }

        var date = command.Date ?? Today();
        ExpenseCategory? category = null;
        if (command.Kind == ClaimKind.Expense && command.CategoryId is { } categoryId)
        {
            category = await perDiem.GetCategoryAsync(categoryId, cancellationToken).ConfigureAwait(false);
            if (category is null || category.CompanyId != employee.CompanyId)
            {
                return Error.Validation("The expense category was not found in this company.");
            }
        }

        // A salary-percentage grade pays from the base salary in force on the trip's first day (Payroll's).
        decimal? salary = null;
        if (command.Kind == ClaimKind.PerDiem && grade.Basis == PerDiemBasis.SalaryPercent && command.FromDate is { } first)
        {
            salary = (await payScale.PlacementAsync(employee.Id, first, cancellationToken).ConfigureAwait(false))?.Base;
        }

        PerDiemClaim claim;
        try
        {
            claim = command.Kind == ClaimKind.PerDiem
                ? PerDiemClaim.ForTrip(employee.CompanyId, employee.Id, employee.FullName, grade, date, command.Purpose, command.Destination,
                    command.FromDate ?? throw new DomainException("hr.claim_dates", "Give the trip's first and last day."),
                    command.ToDate ?? throw new DomainException("hr.claim_dates", "Give the trip's first and last day."), command.HotelReceipts, salary,
                    command.DepartureTime, command.ReturnTime, command.ProvidedFree)
                : PerDiemClaim.ForExpense(employee.CompanyId, employee.Id, employee.FullName, grade, date, command.Purpose, command.Amount, command.AccountCode, category);
            var (used, inCategory) = await UsedThisMonthAsync(claim, cancellationToken, replacing).ConfigureAwait(false);
            claim.CheckMonthlyLimit(used, inCategory);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return claim;
    }

    public async Task<Result<PerDiemClaimDto>> Handle(GetClaimQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var claim = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return claim is null ? Error.NotFound("Claim", query.Id) : await DtoAsync(claim, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<PerDiemClaimDto>>> Handle(ListClaimsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await perDiem.ListClaimsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return list.Select(c => ToDto(c, null, links: links.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<Result<PerDiemClaimDto>> Handle(ClaimActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var claim = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (claim is null)
        {
            return Error.NotFound("Claim", command.Id);
        }

        var wasPaid = claim.IsPaid;
        try
        {
            switch (command.Action)
            {
                case "submit":
                    {
                        var (used, inCategory) = await UsedThisMonthAsync(claim, cancellationToken).ConfigureAwait(false);
                        claim.CheckMonthlyLimit(used, inCategory);
                        claim.Submit();
                        break;
                    }

                case "approve":
                    {
                        var (used, inCategory) = await UsedThisMonthAsync(claim, cancellationToken).ConfigureAwait(false);
                        claim.Approve(currentUser.Username ?? "unknown", clock.GetUtcNow(), used, inCategory);
                        break;
                    }

                case "cancel":
                    claim.Cancel();
                    break;
                default:
                    return Error.Validation($"Unknown action {command.Action}.");
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        claim.ModifiedAt = clock.GetUtcNow();
        claim.ModifiedBy = currentUser.Username;
        if (command.Action == "cancel" && wasPaid)
        {
            unitOfWork.Publish(new HrJournalCancelled(claim.PaymentId!.Value, claim.ModifiedAt.Value)); // the payment journal is reversed
            if (claim.AdvanceId is { } advanceId && await advances.GetAsync(advanceId, cancellationToken).ConfigureAwait(false) is { } advance)
            {
                advance.RemoveClaim(claim.Id); // the part paid out of the advance is outstanding on it again
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(claim, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PerDiemClaimDto>> Handle(RejectClaimCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var claim = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (claim is null)
        {
            return Error.NotFound("Claim", command.Id);
        }

        try
        {
            claim.Reject(currentUser.Username ?? "unknown", clock.GetUtcNow(), command.Reason);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        claim.ModifiedAt = clock.GetUtcNow();
        claim.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(claim, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PerDiemClaimDto>> Handle(PayClaimCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var claim = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (claim is null)
        {
            return Error.NotFound("Claim", command.Id);
        }

        if (command.WithSalary)
        {
            if (command.AdvanceId is not null)
            {
                return Error.Validation("A claim is paid either with salary or out of an advance, not both.");
            }

            try
            {
                claim.PayWithSalary(command.Date);
            }
            catch (DomainException ex)
            {
                return Error.Validation(ex.Message);
            }

            claim.ModifiedAt = clock.GetUtcNow();
            claim.ModifiedBy = currentUser.Username;
            var perDiemClaim = claim.Kind == ClaimKind.PerDiem;
            unitOfWork.Publish(new SalaryEarningRequested(claim.PaymentId!.Value, claim.Name!, claim.CompanyId, claim.EmployeeId, command.Date,
                perDiemClaim ? PerDiemSalaryComponent : RefundComponent, perDiemClaim ? PerDiemAbbreviation : RefundAbbreviation, claim.Total, false,
                $"{(perDiemClaim ? "Per diem" : "Expense")} {claim.Name}: {claim.Destination ?? claim.Purpose}", claim.ModifiedAt.Value));
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return await DtoAsync(claim, cancellationToken).ConfigureAwait(false);
        }

        EmployeeAdvance? advance = null;
        if (command.AdvanceId is { } advanceId)
        {
            advance = await advances.GetAsync(advanceId, cancellationToken).ConfigureAwait(false);
            if (advance is null || advance.CompanyId != claim.CompanyId)
            {
                return Error.Validation("The advance was not found in this company.");
            }
        }

        try
        {
            claim.Pay(command.Date, command.FromAccountCode, command.Reference, advance);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        claim.ModifiedAt = clock.GetUtcNow();
        claim.ModifiedBy = currentUser.Username;
        var what = claim.Kind == ClaimKind.PerDiem ? $"Per diem {claim.Destination ?? claim.Purpose}" : $"Expense: {claim.Purpose}";
        unitOfWork.Publish(new HrJournalRequested(claim.PaymentId!.Value, claim.Name!, claim.CompanyId, command.Date, $"{what} · {claim.EmployeeName} ({claim.Name})",
            claim.PaymentLines().Select(l => new HrJournalLine(l.AccountCode, l.Debit, l.Credit)).ToList(), claim.ModifiedAt.Value));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(claim, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<EmployeeAdvanceDto>> Handle(RequestAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var advance = built.Value;
        if (await DocumentLifecycle.AmendAsync(unitOfWork, advance, command.AmendedFromId, AccessibleAdvanceAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        advance.AssignName(await numbers.NextAsync(advance.CompanyId, advance.DocumentType, AdvancePattern, advance.PostingDate, cancellationToken).ConfigureAwait(false));
        advance.CreatedAt = clock.GetUtcNow();
        advance.CreatedBy = currentUser.Username;
        advances.Add(advance);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(advance, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<EmployeeAdvanceDto>> Handle(UpdateAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAdvanceAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Advance", command.Id);
        }

        if (DocumentLifecycle.EditRefusal(draft, draft.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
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

    public async Task<Result<EmployeeAdvanceDto>> Handle(DeleteAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAdvanceAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Advance", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>The document the form describes, checked, not yet numbered or saved.</summary>
    private async Task<Result<EmployeeAdvance>> BuildAsync(RequestAdvanceCommand command, CancellationToken cancellationToken)
    {
        var employee = await employees.GetAsync(command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || !await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Employee", command.EmployeeId);
        }

        var date = command.Date ?? Today();
        EmployeeAdvance advance;
        try
        {
            advance = EmployeeAdvance.Request(employee.CompanyId, employee.Id, employee.FullName, date, command.Purpose, command.Amount, command.SettleBy);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return advance;
    }

    public async Task<Result<EmployeeAdvanceDto>> Handle(GetAdvanceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var advance = await AccessibleAdvanceAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return advance is null ? Error.NotFound("Advance", query.Id) : await ToDtoAsync(advance, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<EmployeeAdvanceDto>>> Handle(ListAdvancesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await advances.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, list, cancellationToken).ConfigureAwait(false);
        return list.Select(a => ToDto(a, links.GetValueOrDefault(a.Id))).ToList();
    }

    public async Task<Result<EmployeeAdvanceDto>> Handle(AdvanceActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await OnAdvanceAsync(command.Id, async advance =>
        {
            switch (command.Action)
            {
                case "submit":
                    advance.Submit();
                    break;
                case "approve":
                    // No new advance while the employee has one overdue and not accounted for.
                    var overdue = (await advances.OfEmployeeAsync(advance.EmployeeId, cancellationToken).ConfigureAwait(false))
                        .FirstOrDefault(a => a.Id != advance.Id && a.IsOverdue(Today()));
                    advance.Approve(currentUser.Username ?? "unknown", clock.GetUtcNow(), overdue);
                    break;
                case "cancel":
                    var paymentId = advance.PaymentId;
                    advance.Cancel();
                    if (paymentId is { } id)
                    {
                        unitOfWork.Publish(new HrJournalCancelled(id, clock.GetUtcNow()));
                    }

                    break;
                default:
                    throw new DomainException("hr.advance_action", $"Unknown action {command.Action}.");
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<EmployeeAdvanceDto>> Handle(RejectAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await OnAdvanceAsync(command.Id, a =>
        {
            a.Reject(currentUser.Username ?? "unknown", clock.GetUtcNow(), command.Reason);
            return Task.CompletedTask;
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<EmployeeAdvanceDto>> Handle(PayAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await OnAdvanceAsync(command.Id, a =>
        {
            a.Pay(command.Date, command.FromAccountCode, command.Reference);
            unitOfWork.Publish(new HrJournalRequested(a.PaymentId!.Value, a.Name!, a.CompanyId, command.Date, $"Advance {a.Name} to {a.EmployeeName}: {a.Purpose}",
                a.PaymentLines().Select(l => new HrJournalLine(l.AccountCode, l.Debit, l.Credit)).ToList(), clock.GetUtcNow()));
            return Task.CompletedTask;
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<EmployeeAdvanceDto>> Handle(ReturnAdvanceCashCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await OnAdvanceAsync(command.Id, a =>
        {
            var s = a.ReturnCash(command.Date, command.Amount, command.ToAccountCode, command.Reference);
            unitOfWork.Publish(new HrJournalRequested(s.Id, a.Name!, a.CompanyId, command.Date, $"Unused advance {a.Name} returned by {a.EmployeeName}",
                [new HrJournalLine(s.AccountCode!, s.Amount, 0m), new HrJournalLine(EmployeeAdvance.AdvancesAccount, 0m, s.Amount)], clock.GetUtcNow()));
            return Task.CompletedTask;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>What is still outstanding is handed to Payroll as an employee loan (<see cref="SalaryDeductionRequested"/>).</summary>
    public async Task<Result<EmployeeAdvanceDto>> Handle(RecoverAdvanceFromSalaryCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await OnAdvanceAsync(command.Id, a =>
        {
            if (command.Instalment <= 0m || Rounding.ToCurrency(command.Instalment) != command.Instalment)
            {
                throw new DomainException("hr.advance_instalment", "The monthly instalment must be a positive amount in birr and cents.");
            }

            var s = a.RecoverFromSalary(command.Date);
            unitOfWork.Publish(new SalaryDeductionRequested(s.Id, a.Name!, a.CompanyId, a.EmployeeId, s.Amount, command.Instalment, command.StartMonth,
                "Advance recovery", $"{a.Name}: {a.Purpose}", clock.GetUtcNow()));
            return Task.CompletedTask;
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<EmployeeAdvanceDto>> OnAdvanceAsync(Guid id, Func<EmployeeAdvance, Task> change, CancellationToken cancellationToken)
    {
        var advance = await AccessibleAdvanceAsync(id, cancellationToken).ConfigureAwait(false);
        if (advance is null)
        {
            return Error.NotFound("Advance", id);
        }

        try
        {
            await change(advance).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        advance.ModifiedAt = clock.GetUtcNow();
        advance.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(advance);
    }

    private async Task<EmployeeAdvance?> AccessibleAdvanceAsync(Guid id, CancellationToken cancellationToken)
    {
        var advance = await advances.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return advance is not null && await access.CanAccessAsync(advance.CompanyId, cancellationToken).ConfigureAwait(false) ? advance : null;
    }

    private async Task<EmployeeAdvanceDto> ToDtoAsync(EmployeeAdvance advance, CancellationToken cancellationToken) =>
        ToDto(advance, await DocumentLifecycle.LinksAsync(unitOfWork, advance, cancellationToken).ConfigureAwait(false));

    private EmployeeAdvanceDto ToDto(EmployeeAdvance a) => ToDto(a, default);

    private EmployeeAdvanceDto ToDto(EmployeeAdvance a, (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links) => new(a.Id, a.Name, a.CompanyId, a.EmployeeId, a.EmployeeName, a.PostingDate, a.Purpose, a.Amount, a.SettleBy,
        a.DocStatus.ToString(), a.DocStatus switch
        {
            DocStatus.Draft => "Draft",
            DocStatus.Cancelled => "Cancelled",
            _ when a.IsSettled => "Settled",
            _ when a.IsPaid => "Outstanding",
            _ => a.Approval.ToString(),
        }, a.ApprovedBy, a.ApprovedAt, a.RejectReason, a.PaidOn, a.PaidFromAccountCode, a.PaymentReference, a.Settled, a.Outstanding, a.IsOverdue(Today()),
        a.Settlements.Select(s => new AdvanceSettlementDto(s.Id, s.Date, s.Kind.ToString(), s.Amount, s.Reference, s.SourceId, s.AccountCode)).ToList(),
        a.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id, links.AmendedBy?.Number);

    /// <summary>
    /// The employee's other expense claims in the same Ethiopian month that still count (not rejected or cancelled): all of them, and those of the claim's
    /// category.
    /// </summary>
    private async Task<(decimal All, decimal InCategory)> UsedThisMonthAsync(PerDiemClaim claim, CancellationToken cancellationToken, Guid? except = null)
    {
        if (claim.Kind != ClaimKind.Expense)
        {
            return (0m, 0m);
        }

        var (start, end) = PerDiemClaim.EthiopianMonthRange(claim.PostingDate);
        var others = (await perDiem.ExpenseClaimsAsync(claim.EmployeeId, start, end, cancellationToken).ConfigureAwait(false))
            .Where(c => c.Id != claim.Id && c.Id != except && c.DocStatus != DocStatus.Cancelled && c.Approval != ClaimApproval.Rejected).ToList();
        return (others.Sum(c => c.Total), claim.CategoryId is { } category ? others.Where(c => c.CategoryId == category).Sum(c => c.Total) : 0m);
    }

    private async Task<PerDiemClaim?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var claim = await perDiem.GetClaimAsync(id, cancellationToken).ConfigureAwait(false);
        return claim is not null && await access.CanAccessAsync(claim.CompanyId, cancellationToken).ConfigureAwait(false) ? claim : null;
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private async Task<PerDiemClaimDto> DtoAsync(PerDiemClaim claim, CancellationToken cancellationToken)
    {
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, claim, cancellationToken).ConfigureAwait(false);
        if (claim.Kind != ClaimKind.Expense)
        {
            return ToDto(claim, null, links: links);
        }

        var (used, inCategory) = await UsedThisMonthAsync(claim, cancellationToken).ConfigureAwait(false);
        return ToDto(claim, used, claim.CategoryId is null ? null : inCategory, links);
    }

    private static string StateOf(PerDiemClaim c) => c.DocStatus switch
    {
        DocStatus.Draft => "Draft",
        DocStatus.Cancelled => "Cancelled",
        _ when c.IsPaid => "Paid",
        _ => c.Approval.ToString(),
    };

    private static PerDiemGradeDto ToDto(PerDiemGrade g) => new(g.Id, g.CompanyId, g.Code, g.Name, g.DailyRate, g.BedLimitPerNight, g.MonthlyExpenseLimit, g.IsActive,
        g.Basis.ToString(), g.SalaryPercent, g.Components.Select(c => new PerDiemComponentDto(c.Name, c.SharePercent, c.TripRule.ToString())).ToList(), g.DepartureAfter,
        g.ReturnBefore, g.CategoryLimits.Select(l => new CategoryLimitDto(l.CategoryId, l.MonthlyLimit)).ToList());

    private static ExpenseCategoryDto ToDto(ExpenseCategory c) => new(c.Id, c.CompanyId, c.Name, c.AccountCode, c.IsActive);

    private static PerDiemClaimDto ToDto(PerDiemClaim c, decimal? usedThisMonth, decimal? usedInCategory = null,
        (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links = default) => new(c.Id, c.Name, c.CompanyId, c.Kind.ToString(), c.EmployeeId, c.EmployeeName,
        c.GradeCode, c.PostingDate, c.Purpose, c.Destination, c.FromDate, c.ToDate, c.Days, c.Nights, c.DailyRate, c.PerDiemAmount, c.HotelReceipts,
        c.BedLimitPerNight, c.HotelRefund, c.ExpenseAmount, c.MonthlyLimit, usedThisMonth, c.AccountCode, c.Total, c.DocStatus.ToString(), StateOf(c),
        c.ApprovedBy, c.ApprovedAt, c.RejectReason, c.PaidOn, c.PaidFromAccountCode, c.PaymentReference, c.AdvanceId, c.AdvanceNumber, c.FromAdvance,
        c.Basis.ToString(), c.SalaryBase, c.SalaryPercent, c.DepartureTime, c.ReturnTime,
        c.Lines.Select(l => new PerDiemLineDto(l.Name, l.SharePercent, l.Rate, l.Days, l.ProvidedFree, l.TripRuleOff, l.Amount)).ToList(),
        c.CategoryId, c.CategoryName, c.CategoryLimit, usedInCategory, c.PaidWithSalary, c.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id,
        links.AmendedBy?.Number);
}

/// <summary>Records a supplier's invoice Accounting paid out of an advance.</summary>
public sealed class AdvanceSpentOnInvoiceConsumer(IEmployeeAdvanceRepository advances, IHrUnitOfWork unitOfWork, TimeProvider clock) : IIntegrationEventConsumer<AdvanceSpentOnInvoice>
{
    public async Task HandleAsync(AdvanceSpentOnInvoice spent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spent);
        var advance = await advances.GetAsync(spent.AdvanceId, cancellationToken).ConfigureAwait(false)
            ?? throw new DomainException("hr.advance_missing", $"Advance {spent.AdvanceId} paid on by {spent.PaymentNumber} was not found.");
        advance.ApplyInvoice(spent.PaymentId, $"{spent.PaymentNumber} · {spent.InvoiceNumbers} · {spent.SupplierName}", spent.Date, spent.Amount);
        advance.ModifiedAt = clock.GetUtcNow();
        advance.ModifiedBy = "accounting";
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class AdvanceInvoicePaymentCancelledConsumer(IEmployeeAdvanceRepository advances, IHrUnitOfWork unitOfWork, TimeProvider clock)
    : IIntegrationEventConsumer<AdvanceInvoicePaymentCancelled>
{
    public async Task HandleAsync(AdvanceInvoicePaymentCancelled cancelled, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancelled);
        if (await advances.GetAsync(cancelled.AdvanceId, cancellationToken).ConfigureAwait(false) is { } advance)
        {
            advance.RemoveInvoice(cancelled.PaymentId);
            advance.ModifiedAt = clock.GetUtcNow();
            advance.ModifiedBy = "accounting";
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>HR's advances as the <see cref="IEmployeeAdvanceLookup"/> capability.</summary>
public sealed class HrEmployeeAdvances(IEmployeeAdvanceRepository advances) : IEmployeeAdvanceLookup
{
    public async Task<EmployeeAdvanceInfo?> GetAsync(Guid advanceId, CancellationToken cancellationToken) =>
        await advances.GetAsync(advanceId, cancellationToken).ConfigureAwait(false) is { } a ? Info(a) : null;

    public async Task<IReadOnlyList<EmployeeAdvanceInfo>> OpenAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await advances.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(a => a.Outstanding > 0m).Select(Info).ToList();

    private static EmployeeAdvanceInfo Info(EmployeeAdvance a) => new(a.Id, a.CompanyId, a.Name, a.EmployeeId, a.EmployeeName, a.Purpose, a.Outstanding);
}
