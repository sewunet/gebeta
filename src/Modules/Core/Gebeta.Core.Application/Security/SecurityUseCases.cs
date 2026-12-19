using Gebeta.Application;
using Gebeta.Core.Application.Companies;
using Gebeta.Core.Contracts;
using Gebeta.Core.Domain.Alerts;
using Gebeta.Core.Domain.Companies;
using Gebeta.Core.Domain.Security;
using Gebeta.SharedKernel;

namespace Gebeta.Core.Application.Security;

// ---- The signed-in user ----

public sealed record GetMeQuery : IQuery<MeDto>;

public sealed class GetMeHandler(UserContext context) : IQueryHandler<GetMeQuery, MeDto>
{
    public async Task<Result<MeDto>> Handle(GetMeQuery query, CancellationToken cancellationToken)
    {
        var loaded = await context.GetAsync(cancellationToken).ConfigureAwait(false);
        if (loaded is not { } l)
        {
            return Error.NotFound("User", "current");
        }

        var permissions = l.Roles.SelectMany(r => r.Permissions).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var accessible = await context.GetAccessibleCompanyIdsAsync(cancellationToken).ConfigureAwait(false);
        return new MeDto(l.User.Id, l.User.Username, l.User.Email, l.User.FullName, l.User.Language, l.User.Calendar.ToString(),
            l.User.DefaultCompanyId, l.Roles.Select(r => r.Name).Order(StringComparer.Ordinal).ToList(), permissions,
            AccessAllCompanies: accessible is null, CompanyIds: l.User.CompanyIds.ToList(), EmployeeId: l.User.EmployeeId);
    }
}

public sealed record UpdateMyPreferencesCommand(string Language, CalendarPreference Calendar, Guid? DefaultCompanyId) : ICommand<MeDto>;

public sealed class UpdateMyPreferencesHandler(UserContext context, ICoreUnitOfWork unitOfWork, GetMeHandler me, TimeProvider clock)
    : ICommandHandler<UpdateMyPreferencesCommand, MeDto>
{
    public async Task<Result<MeDto>> Handle(UpdateMyPreferencesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await context.GetAsync(cancellationToken).ConfigureAwait(false) is not { } l)
        {
            return Error.NotFound("User", "current");
        }

        if (command.DefaultCompanyId is { } companyId && !await context.CanAccessAsync(companyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.Validation("The default company must be one you have access to.");
        }

        var result = l.User.SetPreferences(command.Language, command.Calendar, command.DefaultCompanyId);
        if (result.IsFailure)
        {
            return result.Error!;
        }

        l.User.ModifiedAt = clock.GetUtcNow();
        l.User.ModifiedBy = l.User.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await me.Handle(new GetMeQuery(), cancellationToken).ConfigureAwait(false);
    }
}

// ---- Users ----

public sealed record ListUsersQuery : IQuery<IReadOnlyList<UserDto>>;

public sealed class ListUsersHandler(IUserRepository users, IRoleRepository roles) : IQueryHandler<ListUsersQuery, IReadOnlyList<UserDto>>
{
    public async Task<Result<IReadOnlyList<UserDto>>> Handle(ListUsersQuery query, CancellationToken cancellationToken)
    {
        var allRoles = (await roles.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.Id, r => r.Name);
        var all = await users.ListAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<UserDto>>(all.Select(u => new UserDto(u.Id, u.Username, u.Email, u.FullName, u.IsActive,
            u.RoleIds.Where(allRoles.ContainsKey).Select(id => allRoles[id]).Order(StringComparer.Ordinal).ToList(), u.CompanyIds.ToList(), u.IsInvited, u.EmployeeId)).ToList());
    }
}

public sealed record AssignRoleCommand(Guid UserId, Guid RoleId) : ICommand<UserDto>;

/// <summary>Stops (or restores) a user's access; their history stays. Nobody can deactivate themselves.</summary>
public sealed record SetUserActiveCommand(Guid UserId, bool Active) : ICommand<UserDto>;

public sealed record RemoveRoleCommand(Guid UserId, Guid RoleId) : ICommand<UserDto>;

public sealed class UserRoleHandler(IUserRepository users, IRoleRepository roles, ICoreUnitOfWork unitOfWork, UserContext context, UserLimits limits, TimeProvider clock)
    : ICommandHandler<AssignRoleCommand, UserDto>, ICommandHandler<RemoveRoleCommand, UserDto>, ICommandHandler<SetUserActiveCommand, UserDto>
{
    public async Task<Result<UserDto>> Handle(SetUserActiveCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var user = await users.GetForUpdateAsync(command.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Error.NotFound("User", command.UserId);
        }

        if (!command.Active && (await context.GetAsync(cancellationToken).ConfigureAwait(false))?.User.Id == user.Id)
        {
            return Error.Conflict("You cannot deactivate yourself.");
        }

        if (!command.Active && await RoleRules.RefuseFullAccessAsync(context, await roles.GetManyAsync(user.RoleIds.ToList(), cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false) is { } notYours)
        {
            return notYours;
        }

        if (command.Active)
        {
            if (!user.IsActive && await limits.CheckAsync(user, user.CompanyIds, cancellationToken).ConfigureAwait(false) is { } full)
            {
                return full;
            }

            user.Activate();
        }
        else
        {
            user.Deactivate();
        }

        return await SaveUserAsync(user, transaction, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<UserDto>> Handle(AssignRoleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var user = await users.GetForUpdateAsync(command.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Error.NotFound("User", command.UserId);
        }

        var role = await roles.GetAsync(command.RoleId, cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            return Error.NotFound("Role", command.RoleId);
        }

        if (await RoleRules.RefuseFullAccessAsync(context, [role], cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        if ((await context.GetAsync(cancellationToken).ConfigureAwait(false))?.User.Id == user.Id && !await context.HasFullAccessAsync(cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict("You cannot give yourself a role. Ask another administrator.");
        }

        user.AssignRole(role);
        return await SaveUserAsync(user, transaction, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<UserDto>> Handle(RemoveRoleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var user = await users.GetForUpdateAsync(command.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Error.NotFound("User", command.UserId);
        }

        var role = await roles.GetAsync(command.RoleId, cancellationToken).ConfigureAwait(false);
        if (role?.Name == Role.SystemManager && (await context.GetAsync(cancellationToken).ConfigureAwait(false))?.User.Id == user.Id)
        {
            return Error.Conflict("You cannot remove your own System Manager role.");
        }

        if (role is not null && await RoleRules.RefuseFullAccessAsync(context, [role], cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        user.RemoveRole(command.RoleId);
        return await SaveUserAsync(user, transaction, cancellationToken).ConfigureAwait(false);
    }

    internal async Task<Result<UserDto>> SaveUserAsync(User user, ITransactionScope transaction, CancellationToken cancellationToken)
    {
        user.ModifiedAt = clock.GetUtcNow();
        user.ModifiedBy = (await context.GetAsync(cancellationToken).ConfigureAwait(false))?.User.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        var names = (await roles.GetManyAsync(user.RoleIds.ToList(), cancellationToken).ConfigureAwait(false)).Select(r => r.Name).Order(StringComparer.Ordinal).ToList();
        return new UserDto(user.Id, user.Username, user.Email, user.FullName, user.IsActive, names, user.CompanyIds.ToList(), user.IsInvited, user.EmployeeId);
    }
}

/// <summary>
/// Sets up a user before their first sign-in, with roles (by name) and the companies they may work in. Their Keycloak account is made
/// separately (by an administrator); the first sign-in with this username and email links it.
/// </summary>
public sealed record InviteUserCommand(string Username, string Email, string? FullName, IReadOnlyList<string>? Roles, IReadOnlyList<Guid>? CompanyIds) : ICommand<UserDto>;

public sealed class InviteUserHandler(IUserRepository users, IRoleRepository roles, ICompanyRepository companies, UserLimits limits, ICoreUnitOfWork unitOfWork, UserRoleHandler saver,
    UserContext context)
    : ICommandHandler<InviteUserCommand, UserDto>
{
    public async Task<Result<UserDto>> Handle(InviteUserCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var created = User.Invite(command.Username ?? string.Empty, command.Email, command.FullName);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        var user = created.Value;
        if (await users.UsernameExistsAsync(user.Username, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"There is already a user {user.Username}.");
        }

        foreach (var name in command.Roles ?? [])
        {
            if (await roles.GetByNameAsync(name, cancellationToken).ConfigureAwait(false) is not { } role)
            {
                return Error.Validation($"There is no role named {name}.");
            }

            if (await RoleRules.RefuseFullAccessAsync(context, [role], cancellationToken).ConfigureAwait(false) is { } refused)
            {
                return refused;
            }

            user.AssignRole(role);
        }

        foreach (var companyId in command.CompanyIds ?? [])
        {
            if (await companies.GetAsync(companyId, cancellationToken).ConfigureAwait(false) is null)
            {
                return Error.NotFound("Company", companyId);
            }

            user.GrantCompany(companyId);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (await limits.CheckAsync(user, user.CompanyIds, cancellationToken).ConfigureAwait(false) is { } full)
        {
            return full;
        }

        users.Add(user);
        return await saver.SaveUserAsync(user, transaction, cancellationToken).ConfigureAwait(false);
    }
}

public sealed record GrantCompanyAccessCommand(Guid UserId, Guid CompanyId) : ICommand<UserDto>;

public sealed record RevokeCompanyAccessCommand(Guid UserId, Guid CompanyId) : ICommand<UserDto>;

public sealed class CompanyAccessHandler(IUserRepository users, ICompanyRepository companies, UserLimits limits, ICoreUnitOfWork unitOfWork, UserRoleHandler roleHandler)
    : ICommandHandler<GrantCompanyAccessCommand, UserDto>, ICommandHandler<RevokeCompanyAccessCommand, UserDto>
{
    public async Task<Result<UserDto>> Handle(GrantCompanyAccessCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var user = await users.GetForUpdateAsync(command.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Error.NotFound("User", command.UserId);
        }

        if (await companies.GetAsync(command.CompanyId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        if (user.IsActive && !user.CompanyIds.Contains(command.CompanyId)
            && await limits.CheckAsync(user, [command.CompanyId], cancellationToken).ConfigureAwait(false) is { } full)
        {
            return full;
        }

        user.GrantCompany(command.CompanyId);
        return await roleHandler.SaveUserAsync(user, transaction, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<UserDto>> Handle(RevokeCompanyAccessCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var user = await users.GetForUpdateAsync(command.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Error.NotFound("User", command.UserId);
        }

        user.RevokeCompany(command.CompanyId);
        return await roleHandler.SaveUserAsync(user, transaction, cancellationToken).ConfigureAwait(false);
    }
}

// ---- Roles ----

public sealed record ListRolesQuery : IQuery<IReadOnlyList<RoleDto>>;

public sealed class ListRolesHandler(IRoleRepository roles) : IQueryHandler<ListRolesQuery, IReadOnlyList<RoleDto>>
{
    public async Task<Result<IReadOnlyList<RoleDto>>> Handle(ListRolesQuery query, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<RoleDto>>((await roles.ListAsync(cancellationToken).ConfigureAwait(false)).Select(RoleMapping.ToDto).ToList());
}

/// <summary>Every permission that exists here, for the role editor.</summary>
public sealed record ListPermissionsQuery : IQuery<IReadOnlyList<string>>;

public sealed class ListPermissionsHandler(IPermissionCatalogue catalogue) : IQueryHandler<ListPermissionsQuery, IReadOnlyList<string>>
{
    public Task<Result<IReadOnlyList<string>>> Handle(ListPermissionsQuery query, CancellationToken cancellationToken) => Task.FromResult(Result.Success(catalogue.Permissions));
}

public sealed record CreateRoleCommand(string Name, string? Description, IReadOnlyList<string> Permissions) : ICommand<RoleDto>;

public sealed record UpdateRoleCommand(Guid Id, string Name, string? Description, IReadOnlyList<string> Permissions) : ICommand<RoleDto>;

public sealed record DeleteRoleCommand(Guid Id) : ICommand<bool>;

/// <summary>What keeps the right to manage roles from becoming the right to everything.</summary>
internal static class RoleRules
{
    /// <summary>Only someone with full access may give, take away or make a role with full access.</summary>
    public static async Task<Error?> RefuseFullAccessAsync(UserContext context, IEnumerable<Role> roles, CancellationToken cancellationToken) =>
        roles.Any(r => r.IsFullAccess) && !await context.HasFullAccessAsync(cancellationToken).ConfigureAwait(false)
            ? Error.Conflict("Only a System Manager can give or take away full access.")
            : null;

    /// <summary>Permissions no installed module knows are refused, except those the role already had (their module may be switched off for now).</summary>
    public static Error? RefuseUnknown(IPermissionCatalogue catalogue, IEnumerable<string> asked, IReadOnlyCollection<string> had) =>
        asked.Select(p => p?.Trim().ToLowerInvariant() ?? string.Empty)
            .FirstOrDefault(p => !had.Contains(p, StringComparer.Ordinal) && !catalogue.Permissions.Any(known => PermissionPattern.Matches(p, known))) is { } unknown
            ? Error.Validation($"There is no permission '{unknown}'.")
            : null;
}

public sealed class RoleHandler(IRoleRepository roles, IUserRepository users, IAlertRuleRepository alerts, IPermissionCatalogue catalogue, UserContext context, ICoreUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<CreateRoleCommand, RoleDto>, ICommandHandler<UpdateRoleCommand, RoleDto>, ICommandHandler<DeleteRoleCommand, bool>
{
    public async Task<Result<RoleDto>> Handle(CreateRoleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var created = Role.Create(command.Name, command.Description);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        var role = created.Value;
        if (role.Change(command.Name, command.Description, command.Permissions ?? []) is { IsFailure: true } refused)
        {
            return refused.Error!;
        }

        if (RoleRules.RefuseUnknown(catalogue, role.Permissions, []) is { } unknown)
        {
            return unknown;
        }

        if (await RoleRules.RefuseFullAccessAsync(context, [role], cancellationToken).ConfigureAwait(false) is { } full)
        {
            return full;
        }

        if (await roles.GetByNameAsync(role.Name, cancellationToken).ConfigureAwait(false) is not null)
        {
            return Error.Conflict($"A role named '{role.Name}' already exists.");
        }

        role.CreatedAt = clock.GetUtcNow();
        role.CreatedBy = await UsernameAsync(cancellationToken).ConfigureAwait(false);
        roles.Add(role);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return RoleMapping.ToDto(role);
    }

    public async Task<Result<RoleDto>> Handle(UpdateRoleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (await roles.GetForUpdateAsync(command.Id, cancellationToken).ConfigureAwait(false) is not { } role)
        {
            return Error.NotFound("Role", command.Id);
        }

        if (await RoleRules.RefuseFullAccessAsync(context, [role], cancellationToken).ConfigureAwait(false) is { } notYours)
        {
            return notYours;
        }

        if (await IsMineAsync(role, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict("You hold this role, so you cannot change it yourself. Ask another administrator.");
        }

        var oldName = role.Name;
        var had = role.Permissions.ToList();
        if (role.Change(command.Name, command.Description, command.Permissions ?? []) is { IsFailure: true } refused)
        {
            return refused.Error!;
        }

        if (RoleRules.RefuseUnknown(catalogue, role.Permissions, had) is { } unknown)
        {
            return unknown;
        }

        if (await RoleRules.RefuseFullAccessAsync(context, [role], cancellationToken).ConfigureAwait(false) is { } full)
        {
            return full;
        }

        if (role.Name != oldName)
        {
            if (await roles.GetByNameAsync(role.Name, cancellationToken).ConfigureAwait(false) is { } other && other.Id != role.Id)
            {
                return Error.Conflict($"A role named '{role.Name}' already exists.");
            }

            foreach (var rule in await alerts.ListTellingRoleAsync(oldName, cancellationToken).ConfigureAwait(false)) // alert rules know a role by its name
            {
                rule.RoleRenamed(oldName, role.Name);
            }
        }

        role.ModifiedAt = clock.GetUtcNow();
        role.ModifiedBy = await UsernameAsync(cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return RoleMapping.ToDto(role);
    }

    public async Task<Result<bool>> Handle(DeleteRoleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (await roles.GetForUpdateAsync(command.Id, cancellationToken).ConfigureAwait(false) is not { } role)
        {
            return Error.NotFound("Role", command.Id);
        }

        if (role.IsSystem)
        {
            return Error.Conflict($"{role.Name} comes with Gebeta and cannot be deleted.");
        }

        var holders = (await users.ListAsync(cancellationToken).ConfigureAwait(false)).Count(u => u.RoleIds.Contains(role.Id));
        if (holders > 0)
        {
            return Error.Conflict($"{role.Name} is still given to {holders} user(s). Take it away from them first.");
        }

        if ((await alerts.ListTellingRoleAsync(role.Name, cancellationToken).ConfigureAwait(false)).Count > 0)
        {
            return Error.Conflict($"An alert tells the users with {role.Name}. Change that alert first.");
        }

        roles.Remove(role);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task<string?> UsernameAsync(CancellationToken cancellationToken) => (await context.GetAsync(cancellationToken).ConfigureAwait(false))?.User.Username;

    private async Task<bool> IsMineAsync(Role role, CancellationToken cancellationToken) =>
        !await context.HasFullAccessAsync(cancellationToken).ConfigureAwait(false)
        && (await context.GetAsync(cancellationToken).ConfigureAwait(false))?.User.RoleIds.Contains(role.Id) == true;
}

internal static class RoleMapping
{
    public static RoleDto ToDto(Role r) => new(r.Id, r.Name, r.Description, r.IsSystem, r.Permissions.ToList());
}

/// <summary>Links a user to the employee they are (or unlinks, with no employee), for self-service. They get the employee's company too.</summary>
public sealed record LinkUserEmployeeCommand(Guid UserId, Guid? EmployeeId) : ICommand<UserDto>;

public sealed class LinkUserEmployeeHandler(IUserRepository users, Domain.Employees.IEmployeeRepository employees, UserLimits limits, ICoreUnitOfWork unitOfWork, UserRoleHandler saver)
    : ICommandHandler<LinkUserEmployeeCommand, UserDto>
{
    public async Task<Result<UserDto>> Handle(LinkUserEmployeeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var user = await users.GetForUpdateAsync(command.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return Error.NotFound("User", command.UserId);
        }

        if (command.EmployeeId is { } employeeId)
        {
            var employee = await employees.GetAsync(employeeId, cancellationToken).ConfigureAwait(false);
            if (employee is null)
            {
                return Error.NotFound("Employee", employeeId);
            }

            if (await users.GetByEmployeeAsync(employeeId, cancellationToken).ConfigureAwait(false) is { } other && other.Id != user.Id)
            {
                return Error.Conflict($"{employee.FullName} is already linked to user {other.Username}.");
            }

            if (user.IsActive && !user.CompanyIds.Contains(employee.CompanyId)
                && await limits.CheckAsync(user, [employee.CompanyId], cancellationToken).ConfigureAwait(false) is { } full)
            {
                return full;
            }

            user.GrantCompany(employee.CompanyId);
        }

        user.LinkEmployee(command.EmployeeId);
        return await saver.SaveUserAsync(user, transaction, cancellationToken).ConfigureAwait(false);
    }
}

