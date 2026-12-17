using Gebeta.SharedKernel;

namespace Gebeta.Hr.Domain.Jobs;

/// <summary>
/// A place a company's employees work: the head office, a factory, a regional branch (replaces <c>branch_office</c> and the employee's custom branch
/// field). Once a company lists its branches, the work location of a job, a transfer or a vacancy is one of them.
/// </summary>
public sealed class BranchOffice : Entity, IAudited
{
    private BranchOffice()
    {
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public string? Address { get; private set; }
    public string? Phone { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static BranchOffice Create(Guid companyId, string name, string? address, string? phone)
    {
        var branch = new BranchOffice { CompanyId = companyId };
        branch.Update(name, address, phone, true);
        return branch;
    }

    public void Update(string name, string? address, string? phone, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            throw new DomainException("hr.branch_name", "A branch needs a name of at most 140 characters.");
        }

        static string? Clean(string? v, int max) => string.IsNullOrWhiteSpace(v) ? null
            : v.Trim().Length <= max ? v.Trim() : throw new DomainException("hr.branch_length", $"At most {max} characters.");
        (Name, Address, Phone, IsActive) = (name.Trim(), Clean(address, 300), Clean(phone, 30), isActive);
    }

    /// <summary>
    /// The work location as one of the company's branches (in the branch's own spelling); any text when the company lists none. Empty stays empty.
    /// </summary>
    public static string? Location(IReadOnlyList<BranchOffice> branches, string? location)
    {
        ArgumentNullException.ThrowIfNull(branches);
        if (string.IsNullOrWhiteSpace(location) || branches.Count == 0)
        {
            return string.IsNullOrWhiteSpace(location) ? null : location.Trim();
        }

        return branches.FirstOrDefault(b => b.IsActive && string.Equals(b.Name, location.Trim(), StringComparison.OrdinalIgnoreCase))?.Name
            ?? throw new DomainException("hr.branch_unknown", $"{location.Trim()} is not one of the company's active branch offices.");
    }
}
