using Gebeta.Application;
using Gebeta.Hr.Contracts;
using Gebeta.Hr.Domain.Jobs;
using Gebeta.Hr.Domain.Records;
using Gebeta.SharedKernel;

namespace Gebeta.Hr.Application;

public sealed record GetEmployeeRecordQuery(Guid EmployeeId) : IQuery<EmployeeRecordDto>;

public sealed record ChangePersonalCommand(Guid EmployeeId, DateOnly? DateOfBirth, AddressDto? BirthPlace, string? Nationality, MaritalStatus? MaritalStatus, string? MotherName,
    string? SpouseName, string? FaydaNumber, string? PensionNumber) : ICommand<EmployeeRecordDto>;

public sealed record ChangeContactCommand(Guid EmployeeId, string? Phone, string? PersonalEmail, AddressDto? Address, EmergencyContactDto? Emergency) : ICommand<EmployeeRecordDto>;

public sealed record ChangeMyContactCommand(string? Phone, string? PersonalEmail, AddressDto? Address, EmergencyContactDto? Emergency) : ICommand<EmployeeRecordDto>;

public sealed record ReplaceChildrenCommand(Guid EmployeeId, IReadOnlyList<ChildDto> Children) : ICommand<EmployeeRecordDto>;

public sealed record ReplaceEducationCommand(Guid EmployeeId, IReadOnlyList<EducationDto> Education) : ICommand<EmployeeRecordDto>;

public sealed record VerifyEducationCommand(Guid EmployeeId, int Index) : ICommand<EmployeeRecordDto>;

public sealed record ReplaceExperienceCommand(Guid EmployeeId, IReadOnlyList<ExperienceDto> Experience) : ICommand<EmployeeRecordDto>;

public sealed record MyRecordQuery : IQuery<EmployeeRecordDto>;

/// <summary>Every active employee's record in brief, with what is missing; for HR's follow-up and the education and age profile.</summary>
public sealed record ListEmployeeRecordsQuery(Guid CompanyId) : IQuery<IReadOnlyList<EmployeeRecordSummaryDto>>;

/// <summary>Employees' personal records (docs/modules/hr.md).</summary>
public sealed class RecordHandler(
    IEmployeeRecordRepository records,
    IJobRepository jobs,
    IEmployeeDirectory employees,
    IEmployeeList employeeList,
    ICurrentEmployee me,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IHrUnitOfWork unitOfWork,
    TimeProvider clock)
    : IQueryHandler<GetEmployeeRecordQuery, EmployeeRecordDto>,
      ICommandHandler<ChangePersonalCommand, EmployeeRecordDto>,
      ICommandHandler<ChangeContactCommand, EmployeeRecordDto>,
      ICommandHandler<ChangeMyContactCommand, EmployeeRecordDto>,
      ICommandHandler<ReplaceChildrenCommand, EmployeeRecordDto>,
      ICommandHandler<ReplaceEducationCommand, EmployeeRecordDto>,
      ICommandHandler<VerifyEducationCommand, EmployeeRecordDto>,
      ICommandHandler<ReplaceExperienceCommand, EmployeeRecordDto>,
      IQueryHandler<MyRecordQuery, EmployeeRecordDto>,
      IQueryHandler<ListEmployeeRecordsQuery, IReadOnlyList<EmployeeRecordSummaryDto>>
{
    public async Task<Result<EmployeeRecordDto>> Handle(GetEmployeeRecordQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var employee = await AccessibleAsync(query.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null)
        {
            return Error.NotFound("Employee", query.EmployeeId);
        }

        var record = await records.GetAsync(employee.Id, cancellationToken).ConfigureAwait(false) ?? EmployeeRecord.For(employee.CompanyId, employee.Id);
        return ToDto(record, employee, Today());
    }

    public Task<Result<EmployeeRecordDto>> Handle(ChangePersonalCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.EmployeeId, (r, e) => r.ChangePersonal(command.DateOfBirth, e.DateOfJoining, Address(command.BirthPlace), command.Nationality, command.MaritalStatus,
            command.MotherName, command.SpouseName, command.FaydaNumber, command.PensionNumber, Today()), cancellationToken);
    }

    public Task<Result<EmployeeRecordDto>> Handle(ChangeContactCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.EmployeeId, (r, _) => r.ChangeContact(command.Phone, command.PersonalEmail, Address(command.Address), Contact(command.Emergency)), cancellationToken);
    }

    public async Task<Result<EmployeeRecordDto>> Handle(ChangeMyContactCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await me.EmployeeIdAsync(cancellationToken).ConfigureAwait(false) is not { } employeeId)
        {
            return Error.Validation("Your user is not linked to an employee record; ask HR.");
        }

        return await ChangeAsync(employeeId, (r, _) => r.ChangeContact(command.Phone, command.PersonalEmail, Address(command.Address), Contact(command.Emergency)), cancellationToken,
            checkAccess: false).ConfigureAwait(false);
    }

    public Task<Result<EmployeeRecordDto>> Handle(ReplaceChildrenCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.EmployeeId, (r, _) => r.ReplaceChildren((command.Children ?? []).Select(c => new Child(c.Name ?? string.Empty, c.Sex ?? string.Empty, c.DateOfBirth)).ToList(),
            Today()), cancellationToken);
    }

    public Task<Result<EmployeeRecordDto>> Handle(ReplaceEducationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.EmployeeId, (r, _) => r.ReplaceEducation((command.Education ?? [])
            .Select(e => new Education(e.Level ?? string.Empty, e.Field ?? string.Empty, e.Institution ?? string.Empty, e.YearCompleted, e.Cgpa, false, null, null)).ToList(), Today()),
            cancellationToken);
    }

    public Task<Result<EmployeeRecordDto>> Handle(VerifyEducationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.EmployeeId, (r, _) => r.Verify(command.Index, currentUser.Username ?? "unknown", Today()), cancellationToken);
    }

    public Task<Result<EmployeeRecordDto>> Handle(ReplaceExperienceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.EmployeeId, (r, e) => r.ReplaceExperience((command.Experience ?? [])
            .Select(x => new Experience(x.Employer ?? string.Empty, x.Position ?? string.Empty, x.From, x.To)).ToList(), e.DateOfJoining), cancellationToken);
    }

    public async Task<Result<EmployeeRecordDto>> Handle(MyRecordQuery query, CancellationToken cancellationToken)
    {
        if (await me.EmployeeIdAsync(cancellationToken).ConfigureAwait(false) is not { } employeeId
            || await employees.GetAsync(employeeId, cancellationToken).ConfigureAwait(false) is not { } employee)
        {
            return Error.Validation("Your user is not linked to an employee record; ask HR.");
        }

        var record = await records.GetAsync(employee.Id, cancellationToken).ConfigureAwait(false) ?? EmployeeRecord.For(employee.CompanyId, employee.Id);
        return ToDto(record, employee, Today());
    }

    public async Task<Result<IReadOnlyList<EmployeeRecordSummaryDto>>> Handle(ListEmployeeRecordsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var today = Today();
        var byEmployee = (await records.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.EmployeeId);
        var departments = (await jobs.InForceAsync(query.CompanyId, today, cancellationToken).ConfigureAwait(false)).ToDictionary(j => j.EmployeeId, j => j.Department);
        return (await employeeList.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Where(e => e.Status == "Active").OrderBy(e => e.Number, StringComparer.Ordinal)
            .Select(e =>
            {
                var r = byEmployee.GetValueOrDefault(e.Id) ?? EmployeeRecord.For(e.CompanyId, e.Id);
                var missing = new List<string>();
                if (r.DateOfBirth is null) missing.Add("DateOfBirth");
                if (r.FaydaNumber is null) missing.Add("Fayda");
                if (r.PensionNumber is null) missing.Add("Pension");
                if (r.Phone is null) missing.Add("Phone");
                if (r.Emergency is null) missing.Add("Emergency");
                if (r.EducationHistory.Count == 0) missing.Add("Education");
                return new EmployeeRecordSummaryDto(e.Id, e.Number, e.FullName, departments.GetValueOrDefault(e.Id), Age(r.DateOfBirth, today), r.RetiresOn, r.HighestEducation,
                    r.EducationHistory.Count(x => !x.Verified), r.PriorYears(), ServiceYears(e.DateOfJoining, today), r.Children.Count, missing);
            }).ToList();
    }

    private async Task<Result<EmployeeRecordDto>> ChangeAsync(Guid employeeId, Action<EmployeeRecord, EmployeeInfo> change, CancellationToken cancellationToken, bool checkAccess = true)
    {
        var employee = checkAccess ? await AccessibleAsync(employeeId, cancellationToken).ConfigureAwait(false) : await employees.GetAsync(employeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null)
        {
            return Error.NotFound("Employee", employeeId);
        }

        var record = await records.GetAsync(employee.Id, cancellationToken).ConfigureAwait(false);
        var isNew = record is null;
        record ??= EmployeeRecord.For(employee.CompanyId, employee.Id);
        try
        {
            change(record, employee);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (isNew)
        {
            record.CreatedAt = clock.GetUtcNow();
            record.CreatedBy = currentUser.Username;
            records.Add(record);
        }
        else
        {
            record.ModifiedAt = clock.GetUtcNow();
            record.ModifiedBy = currentUser.Username;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(record, employee, Today());
    }

    private async Task<EmployeeInfo?> AccessibleAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        var employee = await employees.GetAsync(employeeId, cancellationToken).ConfigureAwait(false);
        return employee is not null && await access.CanAccessAsync(employee.CompanyId, cancellationToken).ConfigureAwait(false) ? employee : null;
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private static int? Age(DateOnly? dob, DateOnly today) => dob is { } d ? today.Year - d.Year - (today < d.AddYears(today.Year - d.Year) ? 1 : 0) : null;

    private static decimal ServiceYears(DateOnly joined, DateOnly today) => Math.Round(Math.Max(0, today.DayNumber - joined.DayNumber) / 365.25m, 1);

    private static EthiopianAddress? Address(AddressDto? a) => a is null ? null : new EthiopianAddress(a.Region, a.SubCity, a.Woreda, a.Kebele, a.HouseNumber, a.Town);

    private static EmergencyContact? Contact(EmergencyContactDto? c) => c is null ? null : new EmergencyContact(c.Name ?? string.Empty, c.Relationship ?? string.Empty, c.Phone ?? string.Empty);

    private static AddressDto ToDto(EthiopianAddress a) => new(a.Region, a.SubCity, a.Woreda, a.Kebele, a.HouseNumber, a.Town);

    private static EmployeeRecordDto ToDto(EmployeeRecord r, EmployeeInfo e, DateOnly today) => new(e.Id, e.Number, e.FullName, e.DateOfJoining, r.DateOfBirth, Age(r.DateOfBirth, today),
        r.RetiresOn, ToDto(r.BirthPlace), r.Nationality, r.MaritalStatus?.ToString(), r.MotherName, r.SpouseName, r.FaydaNumber, r.PensionNumber, r.Phone, r.PersonalEmail, ToDto(r.Address),
        r.Emergency is { } c ? new EmergencyContactDto(c.Name, c.Relationship, c.Phone) : null,
        r.Children.Select(c => new ChildDto(c.Name, c.Sex, c.DateOfBirth, Age(c.DateOfBirth, today))).ToList(),
        r.EducationHistory.Select(x => new EducationDto(x.Level, x.Field, x.Institution, x.YearCompleted, x.Cgpa, x.Verified, x.VerifiedBy, x.VerifiedOn)).ToList(),
        r.ExperienceHistory.Select(x => new ExperienceDto(x.Employer, x.Position, x.From, x.To)).ToList(),
        r.PriorYears(), ServiceYears(e.DateOfJoining, today), r.HighestEducation);
}
