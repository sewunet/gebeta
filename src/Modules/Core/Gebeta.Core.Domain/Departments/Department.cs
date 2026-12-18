using Gebeta.SharedKernel;

namespace Gebeta.Core.Domain.Departments;

/// <summary>
/// A department of the company and the users who lead it. What is sent to the department reaches its manager, and the deputy who stands in. The name
/// is kept in English and, when given, in Amharic. Codes are unique per company.
/// </summary>
public sealed class Department : Entity, IAudited
{
    private Department()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public string? NameAmharic { get; private set; }

    /// <summary>The user who leads the department; nothing can be sent to a department without one.</summary>
    public Guid? ManagerId { get; private set; }

    /// <summary>The user who acts for the manager.</summary>
    public Guid? DeputyId { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static Result<Department> Create(Guid companyId, string code, string name, string? nameAmharic, Guid? managerId, Guid? deputyId)
    {
        code = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (code.Length is < 1 or > 20 || !code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            return Error.Validation("A department code is 1 to 20 letters, digits, - or _ (e.g. FIN).");
        }

        var department = new Department { CompanyId = companyId, Code = code };
        var set = department.Update(name, nameAmharic, managerId, deputyId, true);
        return set.IsFailure ? set.Error! : department;
    }

    public Result Update(string name, string? nameAmharic, Guid? managerId, Guid? deputyId, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140 || nameAmharic?.Trim().Length > 140)
        {
            return Result.Failure(Error.Validation("A department needs a name (at most 140 characters)."));
        }

        if (deputyId is not null && (managerId is null || deputyId == managerId))
        {
            return Result.Failure(Error.Validation(managerId is null ? "Name the manager before the deputy." : "The deputy must be someone other than the manager."));
        }

        (Name, NameAmharic, ManagerId, DeputyId, IsActive) = (name.Trim(), string.IsNullOrWhiteSpace(nameAmharic) ? null : nameAmharic.Trim(), managerId, deputyId, isActive);
        return Result.Success();
    }
}

public interface IDepartmentRepository
{
    Task<Department?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Department>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    Task<bool> CodeExistsAsync(Guid companyId, string code, CancellationToken cancellationToken);
    void Add(Department department);
}
