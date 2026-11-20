using Gebeta.SharedKernel;

namespace Gebeta.Manufacturing.Domain.Maintenance;

/// <summary>A maintenance department: mechanical, electrical, instrumentation, civil… (replaces the custom maintenance_department).</summary>
public sealed class MaintenanceDepartment : Entity, IAudited
{
    private MaintenanceDepartment()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public bool IsActive { get; private set; }

    public static MaintenanceDepartment Create(Guid companyId, string code, string name)
    {
        var d = new MaintenanceDepartment { CompanyId = companyId };
        d.Define(code, name, true);
        return d;
    }

    public void Define(string code, string name, bool active)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Trim().Length > 20 || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            throw new DomainException("manufacturing.department_name", "A code (at most 20 characters) and a name (at most 140) are required.");
        }

        (Code, Name, IsActive) = (code.Trim().ToUpperInvariant(), name.Trim(), active);
    }
}

public enum MaintenanceType
{
    /// <summary>Something broke: during the crushing season every hour of downtime counts.</summary>
    Breakdown,

    /// <summary>Planned servicing before it breaks.</summary>
    Preventive,

    /// <summary>The annual off-crop overhaul in the rainy season, when the factory does not crush.</summary>
    Overhaul,

    Improvement,
}

public enum MaintenancePriority
{
    Low,
    Normal,
    High,
    Urgent,
}

public enum MaintenanceStatus
{
    Open,
    InProgress,
    Completed,
    Cancelled,
}

/// <summary>Hours a technician worked on a request (replaces the custom maintenance_employee).</summary>
public sealed record MaintenanceLabour(Guid EmployeeId, string EmployeeName, DateOnly Date, decimal Hours, string? Note);

/// <summary>A spare part used (replaces the custom maintenance_material_table): issued from stock when Stock is installed, then with its value.</summary>
public sealed record MaintenancePart(Guid ItemId, string ItemCode, string ItemName, string Uom, decimal Qty, decimal Value, string? StockEntryNumber, Guid? StockEntryId);

/// <summary>
/// A request to repair or service a machine (replaces the custom maintenance_request): what, where, how urgent, who worked on it, the spare parts used, and how
/// long the machine was down. Numbered MR-&lt;FY&gt;-#####.
/// </summary>
public sealed class MaintenanceRequest : Entity, IAudited
{
    private List<MaintenanceLabour> _labour = [];
    private List<MaintenancePart> _parts = [];

    private MaintenanceRequest()
    {
        Name = string.Empty;
        Equipment = string.Empty;
        Description = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public DateOnly RequestDate { get; private set; }
    public MaintenanceType Type { get; private set; }
    public MaintenancePriority Priority { get; private set; }

    /// <summary>The machine, when it is one of the workstations; otherwise only <see cref="Equipment"/> names it.</summary>
    public Guid? WorkstationId { get; private set; }

    public string Equipment { get; private set; }
    public Guid? DepartmentId { get; private set; }
    public string Description { get; private set; }
    public string? RequestedBy { get; private set; }
    public MaintenanceStatus Status { get; private set; }

    /// <summary>When the machine stopped and when it ran again; the difference is the downtime.</summary>
    public DateTimeOffset? DownFrom { get; private set; }

    public DateTimeOffset? DownTo { get; private set; }
    public string? CompletionNote { get; private set; }
    public IReadOnlyList<MaintenanceLabour> Labour => _labour;
    public IReadOnlyList<MaintenancePart> Parts => _parts;

    public decimal LabourHours => _labour.Sum(l => l.Hours);
    public decimal PartsValue => _parts.Sum(p => p.Value);
    public decimal? DowntimeHours => DownFrom is { } from && DownTo is { } to ? Math.Round((decimal)(to - from).TotalHours, 2) : null;

    public static MaintenanceRequest Create(Guid companyId, string name, DateOnly date, MaintenanceType type, MaintenancePriority priority, Guid? workstationId, string equipment,
        Guid? departmentId, string description, string? requestedBy, DateTimeOffset? downFrom)
    {
        if (string.IsNullOrWhiteSpace(equipment) || equipment.Trim().Length > 140)
        {
            throw new DomainException("manufacturing.mr_equipment", "Name the machine or equipment (at most 140 characters).");
        }

        if (string.IsNullOrWhiteSpace(description) || description.Trim().Length > 2000)
        {
            throw new DomainException("manufacturing.mr_description", "Describe the problem or the work (at most 2,000 characters).");
        }

        return new MaintenanceRequest
        {
            CompanyId = companyId, Name = name, RequestDate = date, Type = type, Priority = priority, WorkstationId = workstationId, Equipment = equipment.Trim(),
            DepartmentId = departmentId, Description = description.Trim(), RequestedBy = requestedBy, DownFrom = downFrom?.ToUniversalTime(), Status = MaintenanceStatus.Open, // stored in UTC; shown in Addis Ababa time
        };
    }

    public void LogLabour(MaintenanceLabour labour)
    {
        ArgumentNullException.ThrowIfNull(labour);
        EnsureOpen();
        if (labour.Hours <= 0m || labour.Hours > 24m || decimal.Round(labour.Hours, 2) != labour.Hours)
        {
            throw new DomainException("manufacturing.mr_hours", "Hours worked are above zero and at most 24 a day, with two decimals.");
        }

        if (HoursOn(labour.EmployeeId, labour.Date) + labour.Hours > 24m)
        {
            throw new DomainException("manufacturing.mr_day", $"{labour.EmployeeName} would have more than 24 hours on {Name} on {labour.Date:yyyy-MM-dd}.");
        }

        _labour = [.. _labour, labour];
        Status = MaintenanceStatus.InProgress;
    }

    public void UseParts(IReadOnlyList<MaintenancePart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        EnsureOpen();
        if (parts.Count == 0 || parts.Any(p => p.Qty <= 0m))
        {
            throw new DomainException("manufacturing.mr_parts", "Each spare part needs a quantity above zero.");
        }

        _parts = [.. _parts, .. parts];
        Status = MaintenanceStatus.InProgress;
    }

    public void Complete(DateTimeOffset? downTo, string? note)
    {
        EnsureOpen();
        var end = downTo?.ToUniversalTime() ?? DownTo;
        if (DownFrom is { } from && end is { } to && to < from)
        {
            throw new DomainException("manufacturing.mr_downtime", "The machine cannot run again before it stopped.");
        }

        DownTo = end;
        CompletionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        Status = MaintenanceStatus.Completed;
    }

    public void Cancel()
    {
        if (Status != MaintenanceStatus.Open || _labour.Count > 0 || _parts.Count > 0)
        {
            throw new DomainException("manufacturing.mr_cancel", $"{Name} has work recorded; complete it instead.");
        }

        Status = MaintenanceStatus.Cancelled;
    }

    private decimal HoursOn(Guid employeeId, DateOnly date) => _labour.Where(l => l.EmployeeId == employeeId && l.Date == date).Sum(l => l.Hours);

    private void EnsureOpen()
    {
        if (Status is MaintenanceStatus.Completed or MaintenanceStatus.Cancelled)
        {
            throw new DomainException("manufacturing.mr_closed", $"{Name} is {Status.ToString().ToLowerInvariant()}.");
        }
    }
}

public interface IMaintenanceRepository
{
    Task<MaintenanceRequest?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<MaintenanceRequest>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    void Add(MaintenanceRequest request);
    Task<IReadOnlyList<MaintenanceDepartment>> DepartmentsAsync(Guid companyId, CancellationToken cancellationToken);
    Task<MaintenanceDepartment?> GetDepartmentAsync(Guid id, CancellationToken cancellationToken);
    void Add(MaintenanceDepartment department);
}
