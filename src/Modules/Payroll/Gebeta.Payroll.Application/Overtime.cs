using Gebeta.Application;
using Gebeta.Payroll.Contracts;
using Gebeta.Payroll.Domain.Overtime;
using Gebeta.Payroll.Domain.Salary;
using Gebeta.SharedKernel;

namespace Gebeta.Payroll.Application;

/// <summary>Shop-floor time from Manufacturing (its capability), or none without it.</summary>
public interface IShopFloorTime
{
    bool Available { get; }

    Task<IReadOnlyList<ShopFloorTime>> TimeAsync(Guid companyId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}

/// <summary>Extra hours from HR's time clock (its capability), or none without HR.</summary>
public interface IAttendanceOvertime
{
    bool Available { get; }

    Task<IReadOnlyList<AttendanceExtraHours>> ExtraHoursAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

/// <summary>Where suggested overtime comes from: job-card time on the shop floor, or the time clock's extra hours.</summary>
public enum OvertimeSource
{
    JobCards,
    Attendance,
}

public sealed record OvertimeLineInput(Guid EmployeeId, DateOnly Date, OvertimeKind Kind, decimal Hours, string? Source);

public sealed record CreateOvertimeSheetCommand(Guid CompanyId, DateOnly PayrollDate, IReadOnlyList<OvertimeLineInput> Lines, string? Remark,
    Guid? AmendedFromId = null) : ICommand<OvertimeSheetDto>;

/// <summary>Deletes a draft sheet, never submitted, so nothing was paid.</summary>
public sealed record DeleteOvertimeSheetCommand(Guid Id) : ICommand<OvertimeSheetDto>;

public sealed record UpdateOvertimeSheetCommand(Guid Id, DateOnly PayrollDate, IReadOnlyList<OvertimeLineInput> Lines, string? Remark) : ICommand<OvertimeSheetDto>;

public sealed record SubmitOvertimeSheetCommand(Guid Id) : ICommand<OvertimeSheetDto>;

public sealed record CancelOvertimeSheetCommand(Guid Id) : ICommand<OvertimeSheetDto>;

public sealed record GetOvertimeSheetQuery(Guid Id) : IQuery<OvertimeSheetDto>;

public sealed record ListOvertimeSheetsQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<OvertimeSheetDto>>;

/// <summary>
/// Overtime worked out from shop-floor time or the time clock between two dates (not saved): the lines to start a sheet from. Hours already on another sheet
/// that is not cancelled are left out (<paramref name="ExceptSheetId"/> is the sheet being edited).
/// </summary>
public sealed record SuggestOvertimeQuery(Guid CompanyId, DateOnly From, DateOnly To, OvertimeSource Source = OvertimeSource.JobCards, Guid? ExceptSheetId = null)
    : IQuery<IReadOnlyList<OvertimeLineDto>>;

/// <summary>
/// Overtime (Labour Proclamation 1156/2019, Art. 68): sheets of hours per employee, priced at the hourly rate of the salary in force that day × the legal
/// multiplier, paid as a taxable additional salary with the month's slip. Hours can be suggested from job-card time on the shop floor or HR's time clock.
/// </summary>
public sealed class OvertimeHandler(
    IOvertimeRepository sheets,
    ISalaryStructureAssignmentRepository assignments,
    IEmployeeDirectory employees,
    IShopFloorTime shopFloor,
    IAttendanceOvertime timeClock,
    IHolidayCalendar holidays,
    ICommandHandler<CreateAdditionalSalaryCommand, AdditionalSalaryDto> createPay,
    ICommandHandler<SubmitAdditionalSalaryCommand, AdditionalSalaryDto> submitPay,
    ICommandHandler<CancelAdditionalSalaryCommand, AdditionalSalaryDto> cancelPay,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IPayrollNumbers numbers,
    IPayrollUnitOfWork unitOfWork,
    PayrollOptions options,
    TimeProvider clock)
    : ICommandHandler<CreateOvertimeSheetCommand, OvertimeSheetDto>, ICommandHandler<UpdateOvertimeSheetCommand, OvertimeSheetDto>,
      ICommandHandler<SubmitOvertimeSheetCommand, OvertimeSheetDto>, ICommandHandler<CancelOvertimeSheetCommand, OvertimeSheetDto>, ICommandHandler<DeleteOvertimeSheetCommand, OvertimeSheetDto>,
      IQueryHandler<GetOvertimeSheetQuery, OvertimeSheetDto>, IQueryHandler<ListOvertimeSheetsQuery, IReadOnlyList<OvertimeSheetDto>>,
      IQueryHandler<SuggestOvertimeQuery, IReadOnlyList<OvertimeLineDto>>
{
    public const string Pattern = "OT-.FY.-.#####";
    public const string Component = "Overtime";
    public const string Abbreviation = "OT";
    private static readonly TimeSpan Addis = TimeSpan.FromHours(3);

    public async Task<Result<OvertimeSheetDto>> Handle(CreateOvertimeSheetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var lines = await LinesAsync(command.CompanyId, command.Lines, cancellationToken).ConfigureAwait(false);
        if (lines.IsFailure)
        {
            return lines.Error!;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        OvertimeSheet sheet;
        try
        {
            sheet = OvertimeSheet.Create(command.CompanyId, command.PayrollDate, lines.Value, command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await DocumentLifecycle.AmendAsync(unitOfWork, sheet, command.AmendedFromId, AccessibleAsync, cancellationToken).ConfigureAwait(false) is { } amendRefused)
        {
            return amendRefused;
        }

        sheet.AssignName(await numbers.NextAsync(command.CompanyId, OvertimeSheet.Type, Pattern, command.PayrollDate, cancellationToken).ConfigureAwait(false));
        sheet.CreatedAt = clock.GetUtcNow();
        sheet.CreatedBy = currentUser.Username;
        sheets.Add(sheet);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<OvertimeSheetDto>> Handle(DeleteOvertimeSheetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Overtime sheet", command.Id);
        }

        var shown = await ToDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DocumentLifecycle.DeleteAsync(unitOfWork, draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    public async Task<Result<OvertimeSheetDto>> Handle(UpdateOvertimeSheetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var sheet = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (sheet is null)
        {
            return Error.NotFound("Overtime sheet", command.Id);
        }

        var lines = await LinesAsync(sheet.CompanyId, command.Lines, cancellationToken).ConfigureAwait(false);
        if (lines.IsFailure)
        {
            return lines.Error!;
        }

        try
        {
            sheet.SetLines(lines.Value, command.PayrollDate, command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await SaveAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<OvertimeSheetDto>> Handle(SubmitOvertimeSheetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var sheet = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (sheet is null)
        {
            return Error.NotFound("Overtime sheet", command.Id);
        }

        if (sheet.DocStatus != DocStatus.Draft)
        {
            return Error.Validation($"{sheet.Name} is already {sheet.DocStatus.ToString().ToLowerInvariant()}.");
        }

        // Paid as an additional salary, so the slip of the month takes it into income tax and pension like any other earning.
        var draft = await createPay.Handle(new CreateAdditionalSalaryCommand(sheet.CompanyId, sheet.PostingDate, Component, Abbreviation, nameof(ComponentType.Earning), true,
            sheet.Totals().Select(t => new AdditionalSalaryLineInput(t.EmployeeId, t.Amount, $"{t.Hours:0.##} h overtime ({sheet.Name})")).ToList(),
            $"Overtime {sheet.Name}"), cancellationToken).ConfigureAwait(false);
        if (draft.IsFailure)
        {
            return draft.Error!;
        }

        var paid = await submitPay.Handle(new SubmitAdditionalSalaryCommand(draft.Value.Id), cancellationToken).ConfigureAwait(false);
        if (paid.IsFailure)
        {
            return paid.Error!;
        }

        sheet.Submit();
        sheet.PaidBy(paid.Value.Id, paid.Value.Number ?? string.Empty);
        return await SaveAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<OvertimeSheetDto>> Handle(CancelOvertimeSheetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var sheet = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (sheet is null)
        {
            return Error.NotFound("Overtime sheet", command.Id);
        }

        if (sheet.DocStatus != DocStatus.Submitted)
        {
            return Error.Validation($"Only a submitted overtime sheet can be cancelled.");
        }

        if (sheet.AdditionalSalaryId is { } pay)
        {
            var cancelled = await cancelPay.Handle(new CancelAdditionalSalaryCommand(pay), cancellationToken).ConfigureAwait(false);
            if (cancelled.IsFailure)
            {
                return cancelled.Error!; // a slip already pays it
            }
        }

        sheet.Cancel();
        return await SaveAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<OvertimeSheetDto>> Handle(GetOvertimeSheetQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var sheet = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return sheet is null ? Error.NotFound("Overtime sheet", query.Id) : await ToDtoAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<OvertimeSheetDto>>> Handle(ListOvertimeSheetsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = new List<OvertimeSheetDto>();
        var found = await sheets.ListAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        var links = await DocumentLifecycle.LinksAsync(unitOfWork, found, cancellationToken).ConfigureAwait(false);
        foreach (var sheet in found.OrderByDescending(s => s.PostingDate).ThenByDescending(s => s.Name, StringComparer.Ordinal))
        {
            list.Add(ToDto(sheet, links.GetValueOrDefault(sheet.Id)));
        }

        return list;
    }

    public async Task<Result<IReadOnlyList<OvertimeLineDto>>> Handle(SuggestOvertimeQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.To < query.From || query.To.DayNumber - query.From.DayNumber > 62)
        {
            return Error.Validation("Choose a period of at most two months.");
        }

        IReadOnlyList<OvertimeHours> hours;
        string source;
        if (query.Source == OvertimeSource.Attendance)
        {
            if (!timeClock.Available)
            {
                return Error.Validation("HR is not installed: there is no time clock to suggest overtime from; enter the hours by hand.");
            }

            source = "Time clock";
            hours = (await timeClock.ExtraHoursAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false))
                .Where(h => h.Hours > 0m && Enum.TryParse<OvertimeKind>(h.Kind, out _))
                .Select(h => new OvertimeHours(h.EmployeeId, h.Date, Enum.Parse<OvertimeKind>(h.Kind), Math.Min(24m, decimal.Round(h.Hours, 2)))).ToList();
        }
        else
        {
            if (!shopFloor.Available)
            {
                return Error.Validation("Manufacturing is not installed: there is no shop-floor time to suggest overtime from; enter the hours by hand.");
            }

            source = "Job cards";
            var from = new DateTimeOffset(query.From.ToDateTime(TimeOnly.MinValue), Addis);
            var to = new DateTimeOffset(query.To.AddDays(1).ToDateTime(TimeOnly.MinValue), Addis);
            var time = await shopFloor.TimeAsync(query.CompanyId, from, to, cancellationToken).ConfigureAwait(false);
            var days = await holidays.HolidaysAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false);
            // Clipped to the period, in the factory's local time.
            var periods = time.Select(t => new WorkPeriod(t.EmployeeId, (t.From < from ? from : t.From).ToOffset(Addis).DateTime, (t.To > to ? to : t.To).ToOffset(Addis).DateTime)).ToList();
            hours = OvertimeCalculator.FromWork(periods, days.Contains);
        }

        // Hours already on a sheet (draft or paid) are not suggested again, so the same day is not paid twice.
        var taken = (await sheets.WithLinesBetweenAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false))
            .Where(s => s.Id != query.ExceptSheetId).SelectMany(s => s.Lines).Select(l => (l.EmployeeId, l.Date, l.Kind)).ToHashSet();
        var lines = await LinesAsync(query.CompanyId, hours.Where(h => !taken.Contains((h.EmployeeId, h.Date, h.Kind)))
            .Select(h => new OvertimeLineInput(h.EmployeeId, h.Date, h.Kind, h.Hours, source)).ToList(), cancellationToken).ConfigureAwait(false);
        return lines.IsFailure ? lines.Error! : Result.Success<IReadOnlyList<OvertimeLineDto>>(lines.Value.Select(ToLineDto).ToList());
    }

    /// <summary>Lines priced at each employee's hourly rate on the day: the base salary in force then over the hours of a month.</summary>
    private async Task<Result<List<OvertimeLine>>> LinesAsync(Guid companyId, IReadOnlyList<OvertimeLineInput>? inputs, CancellationToken cancellationToken)
    {
        var lines = new List<OvertimeLine>();
        var people = new Dictionary<Guid, EmployeeInfo?>();
        foreach (var input in inputs ?? [])
        {
            if (!people.TryGetValue(input.EmployeeId, out var employee))
            {
                people[input.EmployeeId] = employee = await employees.GetAsync(input.EmployeeId, cancellationToken).ConfigureAwait(false);
            }

            if (employee is null || employee.CompanyId != companyId)
            {
                return Error.Validation("Every line needs an employee of this company.");
            }

            var assignment = await assignments.InForceOnAsync(employee.Id, input.Date, cancellationToken).ConfigureAwait(false);
            if (assignment is null)
            {
                return Error.Validation($"{employee.FullName} has no salary on {input.Date:yyyy-MM-dd} to work out the hourly rate from.");
            }

            lines.Add(new OvertimeLine(employee.Id, employee.Number, employee.FullName, input.Date, input.Kind, input.Hours,
                Rounding.ToCurrency(assignment.Base / options.OvertimeHoursPerMonth), string.IsNullOrWhiteSpace(input.Source) ? null : input.Source.Trim()));
        }

        return lines;
    }

    private async Task<Result<OvertimeSheetDto>> SaveAsync(OvertimeSheet sheet, CancellationToken cancellationToken)
    {
        sheet.ModifiedAt = clock.GetUtcNow();
        sheet.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(sheet, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OvertimeSheetDto> ToDtoAsync(OvertimeSheet sheet, CancellationToken cancellationToken) =>
        ToDto(sheet, await DocumentLifecycle.LinksAsync(unitOfWork, sheet, cancellationToken).ConfigureAwait(false));

    private async Task<OvertimeSheet?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var sheet = await sheets.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return sheet is not null && await access.CanAccessAsync(sheet.CompanyId, cancellationToken).ConfigureAwait(false) ? sheet : null;
    }

    private static OvertimeSheetDto ToDto(OvertimeSheet s, (DocumentLink? AmendedFrom, DocumentLink? AmendedBy) links)
    {
        var names = s.Lines.GroupBy(l => l.EmployeeId).ToDictionary(g => g.Key, g => g.First().EmployeeName);
        var warnings = OvertimeRules.OverLimits(s.Lines.Select(l => (l.EmployeeId, l.Date, l.Hours)))
            .Select(w => new OvertimeWarningDto(w.EmployeeId, names.GetValueOrDefault(w.EmployeeId, "?"), w.Date, w.Hours, w.Weekly)).ToList();
        return new OvertimeSheetDto(s.Id, s.Name, s.CompanyId, s.PostingDate, s.DocStatus.ToString(), s.Remark, s.Lines.Select(ToLineDto).ToList(), s.Total,
            s.Lines.Sum(l => l.Hours), warnings, s.AdditionalSalaryId, s.AdditionalSalaryNumber, s.AmendedFromId, links.AmendedFrom?.Number, links.AmendedBy?.Id, links.AmendedBy?.Number);
    }

    private static OvertimeLineDto ToLineDto(OvertimeLine l) => new(l.EmployeeId, l.EmployeeNumber, l.EmployeeName, l.Date, l.Kind.ToString(), l.Hours, l.HourlyRate,
        OvertimeRules.Multiplier(l.Kind), l.Amount, l.Source);
}
