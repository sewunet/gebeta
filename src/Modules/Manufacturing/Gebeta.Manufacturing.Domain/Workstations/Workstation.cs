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
/// industrial tariff, or 3 operators at 60 birr an hour. Its share of the machine time absorbed into work in progress is credited to <see cref="AccountCode"/>
/// (the expense it recovers, e.g. electricity) and <see cref="CostCenterId"/>; without an account, to Manufacturing Overhead Absorbed (replaces
/// <c>component_expense_account</c>).
/// </summary>
public sealed record WorkstationCostComponent(string Name, CostComponentKind Kind, decimal QuantityPerHour, decimal Rate, string? Unit, string? AccountCode = null,
    Guid? CostCenterId = null)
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

        if (components.Any(c => c.AccountCode is { } a && !string.IsNullOrWhiteSpace(a) && (a.Trim().Length > 20 || !a.Trim().All(char.IsAsciiLetterOrDigit))))
        {
            throw new DomainException("manufacturing.workstation_account", "A cost component's account is an account code of letters and digits (at most 20).");
        }

        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        Machines = machines;
        IsActive = active;
        _components = components.Select(c => c with
        {
            Name = c.Name.Trim(), Unit = string.IsNullOrWhiteSpace(c.Unit) ? null : c.Unit.Trim(),
            AccountCode = string.IsNullOrWhiteSpace(c.AccountCode) ? null : c.AccountCode.Trim(),
        }).ToList();
    }
}

/// <summary>Where one part of the absorbed machine time is credited: an account (null: Manufacturing Overhead Absorbed) and a cost centre.</summary>
public sealed record AbsorptionAccount(string? AccountCode, Guid? CostCenterId);

public static class OperatingCostSplit
{
    /// <summary>
    /// Splits the cost of <paramref name="minutes"/> on a machine (rounded to the cent as a whole, minutes × hour rate) over the accounts its cost components
    /// are credited to, in proportion to their cost per hour; the largest share takes the rounding.
    /// </summary>
    public static IReadOnlyDictionary<AbsorptionAccount, decimal> Split(Workstation workstation, decimal minutes)
    {
        ArgumentNullException.ThrowIfNull(workstation);
        var total = Rounding.ToCurrency(minutes / 60m * workstation.HourRate);
        var byAccount = workstation.Components.GroupBy(c => new AbsorptionAccount(c.AccountCode, c.CostCenterId)).Select(g => (g.Key, Rate: g.Sum(c => c.CostPerHour)))
            .Where(x => x.Rate != 0m).ToList();
        var result = new Dictionary<AbsorptionAccount, decimal>();
        if (total == 0m || byAccount.Count == 0)
        {
            return result;
        }

        foreach (var (account, rate) in byAccount)
        {
            result[account] = Rounding.ToCurrency(total * rate / workstation.HourRate);
        }

        var largest = byAccount.MaxBy(x => x.Rate).Key;
        result[largest] += total - result.Values.Sum();
        return result;
    }
}

public interface IWorkstationRepository
{
    Task<Workstation?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Workstation>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    Task<bool> CodeTakenAsync(Guid companyId, string code, Guid? exceptId, CancellationToken cancellationToken);
    void Add(Workstation workstation);
}
