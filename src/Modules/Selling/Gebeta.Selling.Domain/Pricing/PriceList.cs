using Gebeta.SharedKernel;

namespace Gebeta.Selling.Domain.Pricing;

/// <summary>A price on a list: the rate (excluding VAT) for an item from a quantity on, optionally only between two dates (a promotion, a season).</summary>
public sealed record PriceRule(Guid ItemId, string ItemCode, decimal MinQty, decimal Rate, DateOnly? From, DateOnly? To);

/// <summary>
/// A price list (replaces item prices kept per customer group): the company's standard (default) list, and others such as agents' or wholesale prices,
/// each with prices per item that may fall with the quantity bought. Customers are put on a list; anyone not on one buys at the default list. Prices exclude
/// VAT. An order or quotation takes the price from the list when its line is entered; the rate can still be changed there.
/// </summary>
public sealed class PriceList : Entity, IAudited
{
    private List<PriceRule> _rules = [];
    private List<Guid> _customers = [];

    private PriceList()
    {
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public bool IsDefault { get; private set; }
    public bool IsActive { get; private set; } = true;
    public IReadOnlyList<PriceRule> Rules => _rules;
    public IReadOnlyList<Guid> Customers => _customers;

    public static PriceList Create(Guid companyId, string name, bool isDefault)
    {
        var list = new PriceList { CompanyId = companyId };
        list.Rename(name);
        list.IsDefault = isDefault;
        return list;
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        {
            throw new DomainException("selling.pricelist_name", "Name the price list (at most 100 characters).");
        }

        Name = name.Trim();
    }

    public void SetDefault(bool isDefault) => IsDefault = isDefault;

    public void SetActive(bool active)
    {
        if (!active && IsDefault)
        {
            throw new DomainException("selling.pricelist_default", "The default price list stays active; make another the default first.");
        }

        IsActive = active;
    }

    /// <summary>Replaces the prices; an item may have several, at different quantities or dates, but not two for the same quantity and dates.</summary>
    public void ReplaceRules(IReadOnlyList<PriceRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (rules.Count > 5000 || rules.Any(r => r.MinQty < 0 || r.Rate < 0 || (r.From is { } f && r.To is { } t && t < f)))
        {
            throw new DomainException("selling.pricelist_rules", "Each price has a rate and a quantity of zero or more, and ends on or after it starts (at most 5,000 prices).");
        }

        if (rules.GroupBy(r => (r.ItemId, r.MinQty, r.From, r.To)).Any(g => g.Count() > 1))
        {
            throw new DomainException("selling.pricelist_twice", "An item has one price for the same quantity and dates.");
        }

        _rules = rules.OrderBy(r => r.ItemCode, StringComparer.Ordinal).ThenBy(r => r.MinQty).ToList();
    }

    public void ReplaceCustomers(IReadOnlyList<Guid> customers) => _customers = (customers ?? []).Distinct().ToList();

    /// <summary>The price of the item for this quantity on the date: the rule with the highest quantity reached, a dated rule before an open one.</summary>
    public decimal? PriceFor(Guid itemId, decimal qty, DateOnly on) => _rules
        .Where(r => r.ItemId == itemId && r.MinQty <= qty && (r.From is null || r.From <= on) && (r.To is null || r.To >= on))
        .OrderByDescending(r => r.MinQty).ThenByDescending(r => r.From is not null || r.To is not null)
        .Select(r => (decimal?)r.Rate).FirstOrDefault();
}

public interface IPriceListRepository
{
    Task<PriceList?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<PriceList>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(PriceList list);
}
