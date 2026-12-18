using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Domain;

/// <param name="Quantity">For the whole recipe, in the item's unit: 3 (kg) of shiro flour for 20 portions.</param>
/// <param name="TakeawayOnly">The box or cup: used only when the dish is taken away or delivered, and whole for part of a portion.</param>
public sealed record Ingredient(Guid ItemId, decimal Quantity, bool TakeawayOnly = false);

/// <summary>
/// What goes into a dish, or into something dishes are made with (berbere sauce, a litre of tea): an ingredient that has a recipe itself is taken apart
/// further. An item without a recipe, such as a bottle of water, is taken from the store as it is.
/// </summary>
public sealed class Recipe : Entity, IAudited
{
    private List<Ingredient> _ingredients = [];

    private Recipe()
    {
    }

    public Guid CompanyId { get; private set; }
    public Guid ItemId { get; private set; }

    /// <summary>How many portions (or how much, in the item's unit) the quantities make.</summary>
    public decimal Yield { get; private set; } = 1m;

    public IReadOnlyList<Ingredient> Ingredients => _ingredients;

    public static Recipe Create(Guid companyId, Guid itemId, decimal yield, IReadOnlyList<Ingredient> ingredients)
    {
        var recipe = new Recipe { CompanyId = companyId, ItemId = itemId };
        recipe.Change(yield, ingredients);
        return recipe;
    }

    public void Change(decimal yield, IReadOnlyList<Ingredient> ingredients)
    {
        ArgumentNullException.ThrowIfNull(ingredients);
        if (yield is <= 0m or > 100_000m || decimal.Round(yield, 3) != yield)
        {
            throw new DomainException("restaurant.recipe_yield", "Say how many portions the recipe makes: more than 0, to three decimals.");
        }

        if (ingredients.Count is 0 or > 100 || ingredients.Any(i => i.Quantity is <= 0m or > 100_000m || decimal.Round(i.Quantity, 4) != i.Quantity))
        {
            throw new DomainException("restaurant.recipe", "Give 1 to 100 ingredients, each with a quantity above 0, to four decimals.");
        }

        if (ingredients.Any(i => i.ItemId == ItemId) || ingredients.GroupBy(i => (i.ItemId, i.TakeawayOnly)).Any(g => g.Count() > 1))
        {
            throw new DomainException("restaurant.recipe_twice", "An ingredient is in a recipe once, and a dish is not its own ingredient.");
        }

        (Yield, _ingredients) = (yield, ingredients.ToList());
    }
}

/// <summary>A company's recipes together, to work out what leaves the store.</summary>
public sealed class RecipeBook(IEnumerable<Recipe> recipes)
{
    private readonly Dictionary<Guid, Recipe> _recipes = recipes.ToDictionary(r => r.ItemId);

    public bool Has(Guid itemId) => _recipes.ContainsKey(itemId);

    /// <summary>Whether making the item needs the item itself, somewhere down the line.</summary>
    public bool IsCircular(Guid itemId)
    {
        var (seen, open) = (new HashSet<Guid>(), new Stack<Guid>([itemId]));
        while (open.TryPop(out var id))
        {
            foreach (var next in _recipes.TryGetValue(id, out var recipe) ? recipe.Ingredients.Select(i => i.ItemId) : [])
            {
                if (next == itemId)
                {
                    return true;
                }

                if (seen.Add(next))
                {
                    open.Push(next);
                }
            }
        }

        return false;
    }

    /// <summary>The items and quantities that <paramref name="quantity"/> of an item takes, not rounded.</summary>
    /// <param name="takenAway">Adds what the dish's own recipe needs for taking away; that of its sauces does not count.</param>
    public IReadOnlyDictionary<Guid, decimal> Uses(Guid itemId, decimal quantity, bool takenAway)
    {
        var result = new Dictionary<Guid, decimal>();
        Add(itemId, quantity, takenAway, []);
        return result;

        void Add(Guid id, decimal amount, bool away, HashSet<Guid> above)
        {
            if (!_recipes.TryGetValue(id, out var recipe) || !above.Add(id))
            {
                result[id] = result.GetValueOrDefault(id) + amount;
                return;
            }

            foreach (var i in recipe.Ingredients.Where(i => away || !i.TakeawayOnly))
            {
                Add(i.ItemId, (i.TakeawayOnly ? Math.Ceiling(amount) : amount) * i.Quantity / recipe.Yield, false, above);
            }

            above.Remove(id);
        }
    }
}
