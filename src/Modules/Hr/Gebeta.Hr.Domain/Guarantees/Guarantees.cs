using Gebeta.SharedKernel;

namespace Gebeta.Hr.Domain.Guarantees;

/// <summary>A kind of collateral a guarantor pledges (replaces <c>collateral_type</c>): a house title deed, a vehicle libre, a salary.</summary>
public sealed class CollateralType : Entity, IAudited
{
    private CollateralType()
    {
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static CollateralType Create(Guid companyId, string name)
    {
        var type = new CollateralType { CompanyId = companyId };
        type.Update(name, true);
        return type;
    }

    public void Update(string name, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            throw new DomainException("hr.collateral_type", "Name the collateral (at most 140 characters).");
        }

        (Name, IsActive) = (name.Trim(), isActive);
    }
}

public enum GuaranteeKind
{
    /// <summary>The employee stands as guarantor (ዋስ) for someone else, to an outside organisation such as a bank or another employer; the company confirms the salary.</summary>
    ForOthers,

    /// <summary>Someone stands as guarantor for the employee, who handles cash or goods: the guarantor answers for a loss the employee causes.</summary>
    OfEmployee,
}

/// <summary>An employee who witnessed the guarantor sign.</summary>
public sealed record GuaranteeWitness(Guid EmployeeId, string EmployeeName, DateOnly Date);

/// <summary>The person standing as guarantor for the employee, and how they can answer for a loss.</summary>
public sealed record Guarantor(string FullName, DateOnly DateOfBirth, string? SubCity, string? Woreda, string? Kebele, string? HouseNumber, string? Phone,
    string? PlaceOfWork, decimal? MonthlyIncome);

/// <summary>
/// An employee guarantee (ዋስትና; replaces <c>warranty_request</c>, <c>warranty_wintess</c> and <c>witness_employee_detail</c>). Either the employee stands as
/// guarantor for someone else and the company confirms it (at most <see cref="MaxActiveForOthers"/> at a time), or a guarantor of full age (18, Civil Code)
/// stands for the employee, with any collateral and the employees who witnessed it. Draft → active (submit) → released; a mistake is cancelled.
/// </summary>
public sealed class EmployeeGuarantee : DocumentBase
{
    /// <summary>Guarantees an employee may stand at once for others (the old app's rule).</summary>
    public const int MaxActiveForOthers = 2;

    /// <summary>Full age under the Civil Code: a minor cannot bind themselves as a guarantor.</summary>
    public const int GuarantorMinimumAge = 18;

    private List<GuaranteeWitness> _witnesses = [];

    private EmployeeGuarantee()
    {
        EmployeeName = string.Empty;
    }

    private EmployeeGuarantee(Guid companyId, DateOnly date)
        : base(companyId, date)
    {
        EmployeeName = string.Empty;
    }

    public override string DocumentType => "Employee Guarantee";

    public GuaranteeKind Kind { get; private set; }
    public Guid EmployeeId { get; private set; }
    public string EmployeeName { get; private set; }

    // For others: who is guaranteed, to whom, for how much.
    public string? Beneficiary { get; private set; }
    public string? BeneficiaryAddress { get; private set; }
    public string? GuaranteedPerson { get; private set; }
    public decimal? Amount { get; private set; }

    // Of the employee: the guarantor and the collateral.
    public Guarantor? Guarantor { get; private set; }
    public Guid? CollateralTypeId { get; private set; }
    public string? CollateralTypeName { get; private set; }
    public decimal? CollateralValue { get; private set; }
    public string? CollateralDescription { get; private set; }

    public IReadOnlyList<GuaranteeWitness> Witnesses => _witnesses;

    public string? Remark { get; private set; }
    public DateOnly? ReleasedOn { get; private set; }
    public string? ReleaseReason { get; private set; }
    public string? ReleasedBy { get; private set; }

    public bool IsActive => DocStatus == DocStatus.Submitted && ReleasedOn is null;

    /// <summary>The employee stands as guarantor for <paramref name="guaranteedPerson"/> to <paramref name="beneficiary"/>.</summary>
    public static EmployeeGuarantee ForOthers(Guid companyId, Guid employeeId, string employeeName, DateOnly date, string beneficiary, string? beneficiaryAddress,
        string guaranteedPerson, decimal? amount, string? remark)
    {
        if (string.IsNullOrWhiteSpace(beneficiary) || beneficiary.Trim().Length > 200)
        {
            throw new DomainException("hr.guarantee_beneficiary", "Name the organisation the guarantee is given to (at most 200 characters).");
        }

        if (string.IsNullOrWhiteSpace(guaranteedPerson) || guaranteedPerson.Trim().Length > 200)
        {
            throw new DomainException("hr.guarantee_person", "Name the person the employee guarantees (at most 200 characters).");
        }

        if (amount is <= 0)
        {
            throw new DomainException("hr.guarantee_amount", "The amount guaranteed is more than zero, or left out.");
        }

        return new EmployeeGuarantee(companyId, date)
        {
            Kind = GuaranteeKind.ForOthers, EmployeeId = employeeId, EmployeeName = employeeName, Beneficiary = beneficiary.Trim(),
            BeneficiaryAddress = Clean(beneficiaryAddress, 300), GuaranteedPerson = guaranteedPerson.Trim(), Amount = amount, Remark = Clean(remark, 1000),
        };
    }

    /// <summary>A guarantor stands for the employee, with any collateral, witnessed by other employees.</summary>
    public static EmployeeGuarantee OfEmployee(Guid companyId, Guid employeeId, string employeeName, DateOnly date, Guarantor guarantor, CollateralType? collateral,
        decimal? collateralValue, string? collateralDescription, IReadOnlyList<GuaranteeWitness> witnesses, string? remark)
    {
        ArgumentNullException.ThrowIfNull(guarantor);
        ArgumentNullException.ThrowIfNull(witnesses);
        if (string.IsNullOrWhiteSpace(guarantor.FullName) || guarantor.FullName.Trim().Length > 200)
        {
            throw new DomainException("hr.guarantor_name", "Give the guarantor's full name (at most 200 characters).");
        }

        if (guarantor.DateOfBirth.AddYears(GuarantorMinimumAge) > date)
        {
            throw new DomainException("hr.guarantor_age", $"The guarantor must be at least {GuarantorMinimumAge} years old on the day of the guarantee.");
        }

        if (guarantor.MonthlyIncome is < 0)
        {
            throw new DomainException("hr.guarantor_income", "The guarantor's monthly income cannot be negative.");
        }

        if (collateral is not null && (!collateral.IsActive || collateral.CompanyId != companyId))
        {
            throw new DomainException("hr.collateral_type", $"{collateral.Name} is not an active collateral type of this company.");
        }

        if (collateralValue is < 0 || (collateral is null && (collateralValue is not null || !string.IsNullOrWhiteSpace(collateralDescription))))
        {
            throw new DomainException("hr.collateral_value", "Choose the collateral type before its value or description; the value cannot be negative.");
        }

        if (witnesses.Any(w => w.EmployeeId == employeeId))
        {
            throw new DomainException("hr.guarantee_witness", "The employee cannot witness their own guarantee.");
        }

        if (witnesses.Select(w => w.EmployeeId).Distinct().Count() != witnesses.Count)
        {
            throw new DomainException("hr.guarantee_witness", "Each witness appears once.");
        }

        var cleaned = guarantor with
        {
            FullName = guarantor.FullName.Trim(), SubCity = Clean(guarantor.SubCity, 100), Woreda = Clean(guarantor.Woreda, 50), Kebele = Clean(guarantor.Kebele, 50),
            HouseNumber = Clean(guarantor.HouseNumber, 50), Phone = Clean(guarantor.Phone, 30), PlaceOfWork = Clean(guarantor.PlaceOfWork, 200),
        };
        return new EmployeeGuarantee(companyId, date)
        {
            Kind = GuaranteeKind.OfEmployee, EmployeeId = employeeId, EmployeeName = employeeName, Guarantor = cleaned, CollateralTypeId = collateral?.Id,
            CollateralTypeName = collateral?.Name, CollateralValue = collateralValue, CollateralDescription = Clean(collateralDescription, 300),
            _witnesses = [.. witnesses], Remark = Clean(remark, 1000),
        };
    }

    /// <summary>The guarantee ends: the loan is repaid, the employee is cleared on leaving, the beneficiary was told the company no longer confirms it.</summary>
    public void Release(DateOnly date, string reason, string by)
    {
        if (!IsActive)
        {
            throw new DomainException("hr.guarantee_not_active", $"Only an active guarantee can be released; {Name} is {(ReleasedOn is null ? DocStatus.ToString() : "released")}.");
        }

        if (date < PostingDate)
        {
            throw new DomainException("hr.guarantee_release_date", "A guarantee is released on or after the day it was given.");
        }

        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
        {
            throw new DomainException("hr.guarantee_release_reason", "Say why the guarantee is released (at most 500 characters).");
        }

        (ReleasedOn, ReleaseReason, ReleasedBy) = (date, reason.Trim(), by);
    }

    protected override void OnCancel()
    {
        if (ReleasedOn is not null)
        {
            throw new DomainException("hr.guarantee_released", "A released guarantee stays on record; it cannot be cancelled.");
        }
    }

    private static string? Clean(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : throw new DomainException("hr.guarantee_text", $"\"{trimmed[..20]}…\" is longer than {max} characters.");
    }
}

public interface IGuaranteeRepository
{
    Task<CollateralType?> GetCollateralTypeAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<CollateralType>> ListCollateralTypesAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(CollateralType type);

    Task<EmployeeGuarantee?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<EmployeeGuarantee>> ListAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>The employee's submitted guarantees not yet released, tracked so they can be released.</summary>
    Task<IReadOnlyList<EmployeeGuarantee>> ActiveOfEmployeeAsync(Guid employeeId, CancellationToken cancellationToken);

    void Add(EmployeeGuarantee guarantee);
}
