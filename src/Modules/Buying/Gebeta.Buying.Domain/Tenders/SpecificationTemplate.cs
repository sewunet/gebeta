using Gebeta.SharedKernel;

namespace Gebeta.Buying.Domain.Tenders;

/// <summary>One thing the item is judged on: the component (size, material, strength), the specification we want, and its merit points.</summary>
public sealed record SpecificationComponent(string Component, string? RecommendedSpec, decimal MeritPoints);

/// <summary>
/// The standard specification of an item (replaces <c>item_specification_template</c>): what a tender for the item asks for and how many points each
/// component is worth. A tender's technical criteria are filled from the templates of its items (docs/modules/buying.md, "Specification templates").
/// </summary>
public sealed class SpecificationTemplate : Entity
{
    public const int MaxComponentLength = 150;

    private List<SpecificationComponent> _components = [];

    private SpecificationTemplate()
    {
        ItemCode = ItemName = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public Guid ItemId { get; private set; }
    public string ItemCode { get; private set; }
    public string ItemName { get; private set; }

    public IReadOnlyList<SpecificationComponent> Components => _components;

    public decimal TotalPoints => _components.Sum(c => c.MeritPoints);

    public static SpecificationTemplate Create(Guid companyId, Guid itemId, string itemCode, string itemName, IReadOnlyList<SpecificationComponent> components)
    {
        var template = new SpecificationTemplate { CompanyId = companyId, ItemId = itemId, ItemCode = itemCode, ItemName = itemName };
        template.Change(components);
        return template;
    }

    /// <summary>Replaces the components (the same rules as a tender's criteria: unique names, positive points).</summary>
    public void Change(IReadOnlyList<SpecificationComponent> components)
    {
        ArgumentNullException.ThrowIfNull(components);
        var list = components.Select(c => c with
        {
            Component = c.Component?.Trim() ?? string.Empty,
            RecommendedSpec = string.IsNullOrWhiteSpace(c.RecommendedSpec) ? null : c.RecommendedSpec.Trim(),
        }).ToList();
        if (list.Count == 0)
        {
            throw new DomainException("buying.specification", "List at least one component the item is judged on.");
        }

        if (list.Any(c => c.Component.Length is 0 or > MaxComponentLength || c.RecommendedSpec?.Length > 500 || c.MeritPoints is <= 0m or > 1_000m
                || decimal.Round(c.MeritPoints, 2) != c.MeritPoints)
            || list.Select(c => c.Component).Distinct(StringComparer.OrdinalIgnoreCase).Count() != list.Count)
        {
            throw new DomainException("buying.specification",
                $"Each component has a unique name (at most {MaxComponentLength} characters), a specification of at most 500 and positive merit points.");
        }

        _components = list;
    }

    /// <summary>
    /// The tender criteria for these components. With several items in one tender, the item code goes before each component so the names stay
    /// unique ("PP-BAG-50: Tensile strength").
    /// </summary>
    public IEnumerable<TenderCriterion> Criteria(bool prefixWithItem) =>
        _components.Select(c => new TenderCriterion(prefixWithItem ? $"{ItemCode}: {c.Component}" : c.Component, c.RecommendedSpec, c.MeritPoints));
}

public interface ISpecificationTemplateRepository
{
    Task<IReadOnlyList<SpecificationTemplate>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(SpecificationTemplate template);
    void Remove(SpecificationTemplate template);
}
