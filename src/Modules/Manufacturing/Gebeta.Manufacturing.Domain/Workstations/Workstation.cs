using Gebeta.SharedKernel;

namespace Gebeta.Manufacturing.Domain.Workstations;

public enum CostComponentKind
{
    Electricity,
    Labour,
    Depreciation,
    Maintenance,
    Fuel,
    Other,
}

/// <summary>
/// One part of a workstation's hourly cost: <see cref="QuantityPerHour"/> of something at <see cref="Rate"/> birr each, e.g. 250 kWh an hour at the EEU
/// industrial tariff, or 3 operators at 60 birr an hour.
/// </summary>
public sealed record WorkstationCostComponent(string Name, CostComponentKind Kind, decimal QuantityPerHour, decimal Rate, string? Unit)
{
    public decimal CostPerHour => Rounding.ToCurrency(QuantityPerHour * Rate);
}

/// <summary>
/// A machine or line where operations run (a mill tandem, a boiler, a centrifugal). <see cref="Machines"/> of the same kind may run one operation in
/// parallel; each machine accrues the operation's full time (docs/modules/manufacturing.md). Its hourly rate, per machine, is the sum of its cost components.
/// </summary>
public sealed class Workstation : Entity, IAudited
{
    private List<WorkstationCostComponent> _components = [];

    private Workstation()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public int Machines { get; private set; }
    public bool IsActive { get; private set; }
    public IReadOnlyList<WorkstationCostComponent> Components => _components;

    public decimal HourRate => _components.Sum(c => c.CostPerHour);

    public static Workstation Create(Guid companyId, string code, string name, int machines, IReadOnlyList<WorkstationCostComponent> components)
    {
        var w = new Workstation { CompanyId = companyId, IsActive = true };
        w.Define(code, name, machines, components, true);
        return w;
    }

    public void Define(string code, string name, int machines, IReadOnlyList<WorkstationCostComponent> components, bool active)
    {
        ArgumentNullException.ThrowIfNull(components);
        if (string.IsNullOrWhiteSpace(code) || code.Trim().Length > 20 || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            throw new DomainException("manufacturing.workstation_name", "A code (at most 20 characters) and a name (at most 140) are required.");
        }

        if (machines is < 1 or > 100)
        {
            throw new DomainException("manufacturing.workstation_machines", "A workstation has 1 to 100 machines.");
        }

        if (components.Any(c => string.IsNullOrWhiteSpace(c.Name) || c.QuantityPerHour < 0m || c.Rate < 0m))
        {
            throw new DomainException("manufacturing.workstation_component", "Each cost component needs a name, and a quantity per hour and a rate not below zero.");
        }

        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        Machines = machines;
        IsActive = active;
        _components = components.Select(c => c with { Name = c.Name.Trim(), Unit = string.IsNullOrWhiteSpace(c.Unit) ? null : c.Unit.Trim() }).ToList();
    }
}

public interface IWorkstationRepository
{
    Task<Workstation?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Workstation>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    Task<bool> CodeTakenAsync(Guid companyId, string code, Guid? exceptId, CancellationToken cancellationToken);
    void Add(Workstation workstation);
}
