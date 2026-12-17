using Gebeta.SharedKernel;

namespace Gebeta.Selling.Domain.Margins;

/// <summary>The lowest margin allowed on an item group (a product line), in percent of the selling price.</summary>
public sealed record MarginRule(string ItemGroup, decimal MinMarginPercent);

/// <summary>
/// A company's minimum margins (replaces the e-mail asking a manager whether a low price is all right): a default for every item and, for item groups
/// (product lines), their own minimum instead. A quotation or tender bid with a stock item priced under its minimum, or whose cost Stock does not know,
/// is sent only once a manager has approved it. A company without a policy (no default and no rules) checks nothing.
/// </summary>
public sealed class MarginPolicy : Entity
{
    private List<MarginRule> _rules = [];

    private MarginPolicy()
    {
    }

    public Guid CompanyId { get; private set; }

    /// <summary>The minimum for items in no group with a rule; null: those items are not checked.</summary>
    public decimal? DefaultMinPercent { get; private set; }

    public IReadOnlyList<MarginRule> Rules => _rules;

    public static MarginPolicy For(Guid companyId) => new() { CompanyId = companyId };

    public void Set(decimal? defaultMinPercent, IReadOnlyList<MarginRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (defaultMinPercent is < 0m or >= 100m || rules.Any(r => r.MinMarginPercent is < 0m or >= 100m))
        {
            throw new DomainException("selling.margin_percent", "A minimum margin is from 0 up to (not including) 100%.");
        }

        if (rules.Any(r => string.IsNullOrWhiteSpace(r.ItemGroup))
            || rules.Select(r => r.ItemGroup.Trim().ToUpperInvariant()).Distinct().Count() != rules.Count)
        {
            throw new DomainException("selling.margin_groups", "Each item group has one minimum.");
        }

        DefaultMinPercent = defaultMinPercent;
        _rules = rules.Select(r => new MarginRule(r.ItemGroup.Trim()[..Math.Min(r.ItemGroup.Trim().Length, 60)], r.MinMarginPercent)).OrderBy(r => r.ItemGroup).ToList();
    }

    /// <summary>The minimum for an item of this group: its group's rule (case and spaces ignored), else the default; null when nothing applies.</summary>
    public decimal? MinimumFor(string? itemGroup) =>
        itemGroup is not null && _rules.FirstOrDefault(r => string.Equals(r.ItemGroup, itemGroup.Trim(), StringComparison.OrdinalIgnoreCase)) is { } rule
            ? rule.MinMarginPercent
            : DefaultMinPercent;
}

public interface IMarginPolicyRepository
{
    Task<MarginPolicy?> GetAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(MarginPolicy policy);
}
