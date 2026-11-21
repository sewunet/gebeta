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

    /// <summary>The preventive plan this request was raised from, if any.</summary>
    public Guid? PlanId { get; private set; }

    /// <summary>When it was completed (the plan counts from here).</summary>
    public DateTimeOffset? CompletedAt { get; private set; }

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

    public void FromPlan(Guid planId) => PlanId = planId;

    public void Complete(DateTimeOffset? downTo, string? note, DateTimeOffset? completedAt = null)
    {
        EnsureOpen();
        var end = downTo?.ToUniversalTime() ?? DownTo;
        if (DownFrom is { } from && end is { } to && to < from)
        {
            throw new DomainException("manufacturing.mr_downtime", "The machine cannot run again before it stopped.");
        }

        DownTo = end;
        CompletionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        CompletedAt = completedAt?.ToUniversalTime();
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
    Task<IReadOnlyList<MaintenancePlan>> PlansAsync(Guid companyId, CancellationToken cancellationToken);
    Task<MaintenancePlan?> GetPlanAsync(Guid id, CancellationToken cancellationToken);
    void Add(MaintenancePlan plan);
}

/// <summary>
/// A preventive maintenance plan for a machine: serviced every <see cref="EveryDays"/> days, every <see cref="EveryRunningHours"/> hours it has run (from
/// job-card time on its workstation), or whichever comes first. A due plan raises a maintenance request; completing that request restarts the count.
/// The off-crop overhaul is a plan every 365 days.
/// </summary>
public sealed class MaintenancePlan : Entity, IAudited
{
    private MaintenancePlan()
    {
        Name = string.Empty;
        Equipment = string.Empty;
        Work = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public Guid? WorkstationId { get; private set; }
    public string Equipment { get; private set; }
    public Guid? DepartmentId { get; private set; }
    public MaintenanceType Type { get; private set; }
    public MaintenancePriority Priority { get; private set; }

    /// <summary>What is to be done (the checklist the request carries).</summary>
    public string Work { get; private set; }

    public int? EveryDays { get; private set; }
    public decimal? EveryRunningHours { get; private set; }
    public DateOnly StartDate { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>When the last request raised from the plan was completed; the count runs from here (or from <see cref="StartDate"/>).</summary>
    public DateTimeOffset? LastDoneAt { get; private set; }

    /// <summary>The request raised and not yet completed or cancelled: no second one is raised meanwhile.</summary>
    public Guid? OpenRequestId { get; private set; }

    public string? OpenRequestNumber { get; private set; }

    public static MaintenancePlan Create(Guid companyId, string name, Guid? workstationId, string equipment, Guid? departmentId, MaintenanceType type,
        MaintenancePriority priority, string work, int? everyDays, decimal? everyRunningHours, DateOnly startDate)
    {
        var plan = new MaintenancePlan { CompanyId = companyId, IsActive = true };
        plan.Define(name, workstationId, equipment, departmentId, type, priority, work, everyDays, everyRunningHours, startDate, true);
        return plan;
    }

    public void Define(string name, Guid? workstationId, string equipment, Guid? departmentId, MaintenanceType type, MaintenancePriority priority, string work,
        int? everyDays, decimal? everyRunningHours, DateOnly startDate, bool active)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140 || string.IsNullOrWhiteSpace(work) || work.Trim().Length > 2000)
        {
            throw new DomainException("manufacturing.plan_name", "A plan needs a name (at most 140 characters) and the work to do (at most 2,000).");
        }

        if (string.IsNullOrWhiteSpace(equipment) || equipment.Trim().Length > 140)
        {
            throw new DomainException("manufacturing.plan_equipment", "Name the machine or equipment (at most 140 characters).");
        }

        if (everyDays is null && everyRunningHours is null || everyDays is < 1 or > 3650 || everyRunningHours is <= 0m)
        {
            throw new DomainException("manufacturing.plan_interval", "Give how often: every 1 to 3,650 days, every so many running hours, or both.");
        }

        if (everyRunningHours is not null && workstationId is null)
        {
            throw new DomainException("manufacturing.plan_hours", "Running hours come from a workstation's job cards: choose the workstation.");
        }

        Name = name.Trim();
        WorkstationId = workstationId;
        Equipment = equipment.Trim();
        DepartmentId = departmentId;
        Type = type;
        Priority = priority;
        Work = work.Trim();
        EveryDays = everyDays;
        EveryRunningHours = everyRunningHours;
        StartDate = startDate;
        IsActive = active;
    }

    /// <summary>
    /// Whether it is due on <paramref name="today"/> given the hours run since the count started, and how far along it is (1 = due): the further of the days
    /// and the hours.
    /// </summary>
    public (bool Due, decimal Progress, DateOnly? NextDate) Status(DateOnly today, decimal runningHoursSince)
    {
        var from = LastDoneAt is { } done ? DateOnly.FromDateTime(done.ToOffset(TimeSpan.FromHours(3)).DateTime) : StartDate;
        DateOnly? next = EveryDays is { } days ? from.AddDays(days) : null;
        var byDays = EveryDays is { } d ? (decimal)(today.DayNumber - from.DayNumber) / d : 0m;
        var byHours = EveryRunningHours is { } h ? runningHoursSince / h : 0m;
        var progress = Math.Round(Math.Max(byDays, byHours), 2);
        return (IsActive && OpenRequestId is null && progress >= 1m, progress, next);
    }

    public void Raised(Guid requestId, string number)
    {
        if (OpenRequestId is not null)
        {
            throw new DomainException("manufacturing.plan_open", $"{Name} already has {OpenRequestNumber} open.");
        }

        (OpenRequestId, OpenRequestNumber) = (requestId, number);
    }

    /// <summary>The request raised from the plan was completed (the count restarts) or cancelled (it does not).</summary>
    public void RequestClosed(Guid requestId, DateTimeOffset? completedAt)
    {
        if (OpenRequestId != requestId)
        {
            return;
        }

        (OpenRequestId, OpenRequestNumber) = (null, null);
        if (completedAt is { } at)
        {
            LastDoneAt = at.ToUniversalTime();
        }
    }
}

/// <summary>One machine's downtime in a period.</summary>
/// <param name="StillDown">Requests whose machine had not run again by the end of the period (counted to the end).</param>
public sealed record MachineDowntime(Guid? WorkstationId, string Equipment, int Breakdowns, decimal BreakdownHours, decimal PlannedHours, decimal RunningHours, int Requests,
    decimal LabourHours, decimal PartsValue, int StillDown)
{
    public decimal DowntimeHours => BreakdownHours + PlannedHours;

    /// <summary>Mean time to repair: breakdown hours per breakdown.</summary>
    public decimal? Mttr => Breakdowns > 0 ? Math.Round(BreakdownHours / Breakdowns, 2) : null;

    /// <summary>Mean time between failures: running hours (job-card time) per breakdown.</summary>
    public decimal? Mtbf => Breakdowns > 0 && RunningHours > 0m ? Math.Round(RunningHours / Breakdowns, 2) : null;

    /// <summary>Running hours as a share of running plus breakdown hours (planned stops are not counted against it).</summary>
    public decimal? Availability => RunningHours + BreakdownHours > 0m && RunningHours > 0m ? Math.Round(RunningHours / (RunningHours + BreakdownHours), 4) : null;
}

/// <summary>
/// Downtime per machine over a period (a month, the crushing season, the fiscal year): stops clipped to the period, breakdowns apart from planned work
/// (preventive, overhaul, improvement), with the running hours from job cards for MTBF and availability. Labour and parts count for requests dated in the period.
/// </summary>
public static class DowntimeAnalysis
{
    public static IReadOnlyList<MachineDowntime> Build(IEnumerable<MaintenanceRequest> requests, IReadOnlyDictionary<Guid, decimal> runningHours,
        IReadOnlyDictionary<Guid, string> machineNames, DateTimeOffset from, DateTimeOffset to, DateOnly firstDay, DateOnly lastDay)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(runningHours);
        ArgumentNullException.ThrowIfNull(machineNames);
        var rows = new Dictionary<string, Acc>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in requests.Where(r => r.Status != MaintenanceStatus.Cancelled))
        {
            var key = r.WorkstationId?.ToString() ?? r.Equipment.Trim();
            if (!rows.TryGetValue(key, out var row))
            {
                var name = r.WorkstationId is { } ws && machineNames.TryGetValue(ws, out var n) ? n : r.Equipment;
                rows[key] = row = new Acc(r.WorkstationId, name);
            }

            if (r.DownFrom is { } down && down < to && (r.DownTo ?? to) > from)
            {
                var up = r.DownTo ?? to; // not running again yet: down to the end of the period
                var hours = Math.Max(0, ((up < to ? up : to) - (down > from ? down : from)).TotalHours);
                if (r.Type == MaintenanceType.Breakdown)
                {
                    row.Breakdown += hours;
                    if (down >= from)
                    {
                        row.Breakdowns++;
                    }
                }
                else
                {
                    row.Planned += hours;
                }

                if (r.DownTo is null || r.DownTo > to)
                {
                    row.StillDown++;
                }
            }

            if (r.RequestDate >= firstDay && r.RequestDate <= lastDay)
            {
                row.Requests++;
                row.Labour += r.LabourHours;
                row.Parts += r.PartsValue;
            }
        }

        // Machines that ran without any request still show, with their running hours.
        foreach (var (ws, _) in runningHours.Where(kv => kv.Value > 0m && !rows.ContainsKey(kv.Key.ToString())))
        {
            rows[ws.ToString()] = new Acc(ws, machineNames.GetValueOrDefault(ws, "?"));
        }

        return rows.Values
            .Where(r => r.Requests > 0 || r.Breakdown > 0 || r.Planned > 0 || r.StillDown > 0 || (r.Ws is { } w && runningHours.GetValueOrDefault(w) > 0m))
            .Select(r => new MachineDowntime(r.Ws, r.Name, r.Breakdowns, Math.Round((decimal)r.Breakdown, 2), Math.Round((decimal)r.Planned, 2),
                r.Ws is { } w ? runningHours.GetValueOrDefault(w) : 0m, r.Requests, r.Labour, r.Parts, r.StillDown))
            .OrderByDescending(r => r.BreakdownHours).ThenByDescending(r => r.PlannedHours).ThenBy(r => r.Equipment, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private sealed class Acc(Guid? ws, string name)
    {
        public Guid? Ws { get; } = ws;
        public string Name { get; } = name;
        public int Breakdowns { get; set; }
        public double Breakdown { get; set; }
        public double Planned { get; set; }
        public int Requests { get; set; }
        public decimal Labour { get; set; }
        public decimal Parts { get; set; }
        public int StillDown { get; set; }
    }
}
