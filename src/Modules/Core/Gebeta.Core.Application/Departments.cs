using Gebeta.Application;
using Gebeta.Core.Contracts;
using Gebeta.Core.Domain.Departments;
using Gebeta.Core.Domain.Security;
using Gebeta.SharedKernel;

namespace Gebeta.Core.Application.Departments;

public sealed record CreateDepartmentCommand(Guid CompanyId, string Code, string Name, string? NameAmharic, Guid? ManagerId, Guid? DeputyId) : ICommand<DepartmentDto>;

public sealed record UpdateDepartmentCommand(Guid Id, string Name, string? NameAmharic, Guid? ManagerId, Guid? DeputyId, bool IsActive) : ICommand<DepartmentDto>;

public sealed record ListDepartmentsQuery(Guid CompanyId) : IQuery<IReadOnlyList<DepartmentDto>>;

/// <summary>The users who can be named as a department's manager or deputy.</summary>
public sealed record ListLeadersQuery(Guid CompanyId) : IQuery<IReadOnlyList<CompanyUser>>;

/// <summary>Departments and who leads them; other modules read them through <see cref="IDepartmentDirectory"/>.</summary>
public sealed class DepartmentHandler(IDepartmentRepository departments, CompanyUsers people, ICompanyAccess access, Companies.ICoreUnitOfWork unitOfWork, ICurrentUser currentUser,
    TimeProvider clock)
    : ICommandHandler<CreateDepartmentCommand, DepartmentDto>, ICommandHandler<UpdateDepartmentCommand, DepartmentDto>,
      IQueryHandler<ListDepartmentsQuery, IReadOnlyList<DepartmentDto>>, IQueryHandler<ListLeadersQuery, IReadOnlyList<CompanyUser>>, IDepartmentDirectory
{
    public async Task<Result<DepartmentDto>> Handle(CreateDepartmentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var created = Department.Create(command.CompanyId, command.Code, command.Name, command.NameAmharic, command.ManagerId, command.DeputyId);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        var users = await people.InCompanyAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        if (Stranger(users, command.ManagerId, command.DeputyId) is { } error)
        {
            return error;
        }

        if (await departments.CodeExistsAsync(command.CompanyId, created.Value.Code, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"Department {created.Value.Code} already exists.");
        }

        created.Value.CreatedAt = clock.GetUtcNow();
        created.Value.CreatedBy = currentUser.Username;
        departments.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(created.Value, users);
    }

    public async Task<Result<DepartmentDto>> Handle(UpdateDepartmentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var department = await departments.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (department is null || !await access.CanAccessAsync(department.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Department", command.Id);
        }

        // Someone who left stays named until replaced, so a rename is not refused for them; only a newly named person must be able to work here.
        var users = await people.InCompanyAsync(department.CompanyId, cancellationToken).ConfigureAwait(false);
        if (Stranger(users, command.ManagerId == department.ManagerId ? null : command.ManagerId, command.DeputyId == department.DeputyId ? null : command.DeputyId) is { } error)
        {
            return error;
        }

        var updated = department.Update(command.Name, command.NameAmharic, command.ManagerId, command.DeputyId, command.IsActive);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        department.ModifiedAt = clock.GetUtcNow();
        department.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(department, users);
    }

    public async Task<Result<IReadOnlyList<DepartmentDto>>> Handle(ListDepartmentsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var users = await people.InCompanyAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<DepartmentDto>>(
            (await departments.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(d => ToDto(d, users)).ToList());
    }

    public async Task<Result<IReadOnlyList<CompanyUser>>> Handle(ListLeadersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)
            ? Result.Success(await people.InCompanyAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            : Error.NotFound("Company", query.CompanyId);
    }

    async Task<IReadOnlyList<DepartmentInfo>> IDepartmentDirectory.ListAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await departments.ListAsync(companyId, cancellationToken).ConfigureAwait(false))
            .Select(d => new DepartmentInfo(d.Id, d.CompanyId, d.Code, d.Name, d.NameAmharic, d.ManagerId, d.DeputyId, d.IsActive)).ToList();

    private static Error? Stranger(IReadOnlyList<CompanyUser> users, params Guid?[] named) =>
        named.Any(id => id is not null && users.All(u => u.Id != id)) ? Error.Validation("The manager and the deputy must be active users of this company.") : null;

    private static DepartmentDto ToDto(Department d, IReadOnlyList<CompanyUser> users)
    {
        string? NameOf(Guid? id) => id is null ? null : users.FirstOrDefault(u => u.Id == id)?.Name ?? "?";
        return new DepartmentDto(d.Id, d.CompanyId, d.Code, d.Name, d.NameAmharic, d.ManagerId, NameOf(d.ManagerId), d.DeputyId, NameOf(d.DeputyId), d.IsActive);
    }
}

/// <summary>Who may work in a company (see <see cref="ICompanyUsers"/>).</summary>
public sealed class CompanyUsers(IUserRepository users, IRoleRepository roles, Security.UserContext current) : ICompanyUsers
{
    public async Task<CompanyUser?> CurrentAsync(CancellationToken cancellationToken) =>
        await current.GetAsync(cancellationToken).ConfigureAwait(false) is { } me && me.User.IsActive ? ToInfo(me.User) : null;

    public Task<IReadOnlyList<CompanyUser>> ListAsync(Guid companyId, string permission, CancellationToken cancellationToken) => ListAsync(companyId, [permission], cancellationToken);

    public Task<IReadOnlyList<CompanyUser>> InCompanyAsync(Guid companyId, CancellationToken cancellationToken) => ListAsync(companyId, [], cancellationToken);

    private async Task<IReadOnlyList<CompanyUser>> ListAsync(Guid companyId, string[] permissions, CancellationToken cancellationToken)
    {
        // Users and roles are few (hundreds at most), so they are matched here.
        var held = (await roles.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.Id);
        bool Allows(User u, string permission) => u.RoleIds.Any(id => held.TryGetValue(id, out var role) && role.Allows(permission));
        return (await users.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(u => u.IsActive && (u.CompanyIds.Contains(companyId) || Allows(u, CorePermissions.CompaniesAccessAll)) && permissions.All(p => Allows(u, p)))
            .Select(ToInfo).OrderBy(u => u.Name, StringComparer.Ordinal).ToList();
    }

    private static CompanyUser ToInfo(User u) => new(u.Id, u.Username, string.IsNullOrWhiteSpace(u.FullName) ? u.Username : u.FullName);
}
