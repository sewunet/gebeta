using Gebeta.Application;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Application;

/// <summary>Stock when it is installed (the capability, given in Infrastructure).</summary>
public interface IStore : IRestaurantStock;

/// <summary>Writes an item's recipe, replacing the one it has.</summary>
public sealed record SetRecipeCommand(Guid CompanyId, Guid ItemId, decimal Yield, IReadOnlyList<Ingredient>? Ingredients) : ICommand<RecipeDto>;

public sealed record RemoveRecipeCommand(Guid CompanyId, Guid ItemId) : ICommand<bool>;

public sealed record ListRecipesQuery(Guid CompanyId) : IQuery<IReadOnlyList<RecipeDto>>;

/// <summary>What every dish of an outlet's menus costs to make, against its price.</summary>
public sealed record DishCostsQuery(Guid OutletId) : IQuery<IReadOnlyList<DishCostDto>>;

/// <summary>What an outlet sold and what it took from the store for it, over some business days.</summary>
public sealed record FoodCostQuery(Guid OutletId, DateOnly From, DateOnly To) : IQuery<FoodCostDto>;

public sealed record ListStoresQuery(Guid CompanyId) : IQuery<IReadOnlyList<RestaurantWarehouse>>;

/// <summary>The warehouse the outlet's ingredients come from; none: the outlet does not track them.</summary>
public sealed record SetOutletStoreCommand(Guid Id, Guid? WarehouseId) : ICommand<OutletDto>;

/// <summary>Recipes and the cost of dishes.</summary>
public sealed class RecipesHandler(
    IRestaurantRepository restaurant,
    IItemDirectory items,
    IStore store,
    IQueryHandler<GetOutletQuery, OutletDto> outlets,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IRestaurantUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<SetRecipeCommand, RecipeDto>,
      ICommandHandler<RemoveRecipeCommand, bool>,
      IQueryHandler<ListRecipesQuery, IReadOnlyList<RecipeDto>>,
      IQueryHandler<DishCostsQuery, IReadOnlyList<DishCostDto>>,
      IQueryHandler<FoodCostQuery, FoodCostDto>,
      IQueryHandler<ListStoresQuery, IReadOnlyList<RestaurantWarehouse>>
{
    public async Task<Result<RecipeDto>> Handle(SetRecipeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var catalogue = await CatalogueAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        if (!catalogue.TryGetValue(command.ItemId, out var item))
        {
            return Error.NotFound("Item", command.ItemId);
        }

        var all = (await restaurant.ListRecipesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToList();
        var recipe = all.FirstOrDefault(r => r.ItemId == command.ItemId);
        var known = all.Select(r => r.ItemId).ToHashSet();
        foreach (var i in command.Ingredients ?? [])
        {
            if (!catalogue.TryGetValue(i.ItemId, out var ingredient) || !ingredient.IsActive)
            {
                return Error.Validation("Choose active items of this company as ingredients.");
            }

            if (!ingredient.IsStockItem && !known.Contains(i.ItemId))
            {
                return Error.Validation($"{ingredient.Name} is neither kept in stock nor made from a recipe.");
            }
        }

        try
        {
            if (recipe is null)
            {
                recipe = Recipe.Create(command.CompanyId, command.ItemId, command.Yield, command.Ingredients ?? []);
                recipe.CreatedAt = clock.GetUtcNow();
                recipe.CreatedBy = currentUser.Username;
                restaurant.Add(recipe);
                all.Add(recipe);
            }
            else
            {
                recipe.Change(command.Yield, command.Ingredients ?? []);
                recipe.ModifiedAt = clock.GetUtcNow();
                recipe.ModifiedBy = currentUser.Username;
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (new RecipeBook(all).IsCircular(command.ItemId))
        {
            return Error.Validation($"{item.Name} would be made from itself: one of its ingredients already needs it.");
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(recipe, catalogue);
    }

    public async Task<Result<bool>> Handle(RemoveRecipeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var all = await restaurant.ListRecipesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        if (all.FirstOrDefault(r => r.ItemId == command.ItemId) is not { } recipe)
        {
            return Error.NotFound("Recipe", command.ItemId);
        }

        var catalogue = await CatalogueAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        if (catalogue.GetValueOrDefault(command.ItemId)?.IsStockItem != true && all.FirstOrDefault(r => r.Ingredients.Any(i => i.ItemId == command.ItemId)) is { } user)
        {
            return Error.Conflict($"The recipe of {catalogue.GetValueOrDefault(user.ItemId)?.Name} uses it; change that first.");
        }

        restaurant.Remove(recipe);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<Result<IReadOnlyList<RecipeDto>>> Handle(ListRecipesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var catalogue = await CatalogueAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        return (await restaurant.ListRecipesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(r => ToDto(r, catalogue)).OrderBy(r => r.ItemName, StringComparer.Ordinal).ToList();
    }

    public async Task<Result<IReadOnlyList<DishCostDto>>> Handle(DishCostsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var found = await outlets.Handle(new GetOutletQuery(query.OutletId), cancellationToken).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var outlet = found.Value;
        var used = outlet.ServiceMenus.Select(m => (Guid?)m.MenuId).Concat(outlet.Rooms.Select(r => r.MenuId)).Prepend(outlet.MenuId).OfType<Guid>().Distinct().ToList();
        var menus = (await restaurant.ListMenusAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(m => m.Id);
        var dishes = used.Where(menus.ContainsKey).SelectMany(id => menus[id].Lines.Select(l => (Menu: menus[id].Name, Line: l))).ToList();
        var recipes = await restaurant.ListRecipesAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false);
        var book = new RecipeBook(recipes);
        var catalogue = await CatalogueAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false);
        var uses = dishes.Select(d => d.Line.ItemId).Concat(recipes.Select(r => r.ItemId)).Distinct().ToDictionary(id => id, id => book.Uses(id, 1m, false));
        var costs = await store.UnitCostsAsync(outlet.CompanyId, uses.Values.SelectMany(u => u.Keys).Distinct().ToList(), cancellationToken).ConfigureAwait(false);

        DishCostDto Cost(Guid itemId, string name, string? amharic, string? menu, string? section, decimal? price)
        {
            var isMade = book.Has(itemId);
            var isBought = !isMade && catalogue.GetValueOrDefault(itemId)?.IsStockItem == true;
            var missing = isMade || isBought ? uses[itemId].Keys.Where(i => !costs.ContainsKey(i)).Select(i => catalogue.GetValueOrDefault(i)?.Name ?? "?").ToList() : [];
            decimal? cost = (isMade || isBought) && missing.Count == 0 ? Rounding.ToCurrency(uses[itemId].Sum(u => u.Value * costs[u.Key])) : null;
            return new DishCostDto(itemId, name, amharic, menu, section, price, isMade, isBought, cost, cost is { } c && price > 0m ? Math.Round(100m * c / price.Value, 1) : null, missing);
        }

        var result = dishes.Select(d => Cost(d.Line.ItemId, d.Line.Name, d.Line.AmharicName, d.Menu, d.Line.Section,
            GuestPrice.For(d.Line.Price, outlet.PricesIncludeCharges, outlet.ServiceChargePercent, outlet.TaxPercent).Net)).ToList();
        var onMenu = dishes.Select(d => d.Line.ItemId).ToHashSet();
        result.AddRange(recipes.Where(r => !onMenu.Contains(r.ItemId)).Select(r => Cost(r.ItemId, catalogue.GetValueOrDefault(r.ItemId)?.Name ?? "?", null, null, null, null)));
        return result;
    }

    public async Task<Result<FoodCostDto>> Handle(FoodCostQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var outlet = await restaurant.GetOutletAsync(query.OutletId, cancellationToken).ConfigureAwait(false);
        if (outlet is null || !await access.CanAccessAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Outlet", query.OutletId);
        }

        if (query.From > query.To || query.To.DayNumber - query.From.DayNumber > 366)
        {
            return Error.Validation("Choose a period of at most a year.");
        }

        var sales = Rounding.ToCurrency(await restaurant.NetSalesAsync(outlet.Id, query.From, query.To, cancellationToken).ConfigureAwait(false));
        var used = await store.SummaryAsync(outlet.CompanyId, outlet.Id, query.From, query.To, cancellationToken).ConfigureAwait(false);
        return new FoodCostDto(query.From, query.To, sales, used.Ingredients, used.Waste, sales > 0m ? Math.Round(100m * (used.Ingredients + used.Waste) / sales, 1) : null, used.Shortages);
    }

    public async Task<Result<IReadOnlyList<RestaurantWarehouse>>> Handle(ListStoresQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)
            ? Result.Success(await store.WarehousesAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)) : Error.NotFound("Company", query.CompanyId);
    }

    private async Task<Dictionary<Guid, ItemInfo>> CatalogueAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await items.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);

    private static RecipeDto ToDto(Recipe r, Dictionary<Guid, ItemInfo> catalogue)
    {
        var item = catalogue.GetValueOrDefault(r.ItemId);
        return new(r.ItemId, item?.Code ?? "?", item?.Name ?? "?", item?.Uom ?? string.Empty, r.Yield, r.Ingredients.Select(i =>
        {
            var used = catalogue.GetValueOrDefault(i.ItemId);
            return new IngredientDto(i.ItemId, used?.Code ?? "?", used?.Name ?? "?", used?.Uom ?? string.Empty, i.Quantity, i.TakeawayOnly);
        }).ToList());
    }
}

/// <summary>
/// Tells Stock what paid dishes, and cooked dishes that were cancelled, took from the outlet's store. It never holds up the till: the message goes with the
/// payment, and Stock deals with a store that shows too little.
/// </summary>
public sealed class IngredientUse(IRestaurantRepository restaurant, IItemDirectory items, IRestaurantUnitOfWork unitOfWork, TimeProvider clock)
{
    /// <param name="id">The same for the same use, so that Stock takes it once.</param>
    public async Task PublishAsync(Outlet outlet, GuestOrder order, Guid id, string reference, bool isWaste, IReadOnlyList<(OrderLine Line, decimal Quantity)> dishes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outlet);
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(dishes);
        if (outlet.WarehouseId is not { } warehouseId || dishes.Count == 0)
        {
            return;
        }

        var book = new RecipeBook(await restaurant.ListRecipesAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false));
        var catalogue = (await items.ListAsync(outlet.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var away = order.Service != ServiceType.DineIn;
        var lines = dishes.SelectMany(d => book.Uses(d.Line.ItemId, d.Quantity, away)
                .Concat(d.Line.AddOns.Where(a => a.ItemId is not null).SelectMany(a => book.Uses(a.ItemId!.Value, a.Quantity * d.Quantity, false))))
            .GroupBy(u => u.Key)
            .Select(g => (Item: catalogue.GetValueOrDefault(g.Key), Quantity: decimal.Round(g.Sum(u => u.Value), 3, MidpointRounding.AwayFromZero)))
            .Where(u => u.Item is { IsStockItem: true } && u.Quantity > 0m)
            .Select(u => new RestaurantIngredient(u.Item!.Id, u.Item.Code, u.Item.Name, u.Item.Uom, u.Quantity)).ToList();
        if (lines.Count > 0)
        {
            unitOfWork.Publish(new RestaurantIngredientsUsed(id, outlet.CompanyId, outlet.Id, warehouseId, reference, isWaste, outlet.BusinessDay(RestaurantClock.Local(clock)),
                isWaste ? outlet.Accounts.Waste : outlet.Accounts.Ingredients, lines, clock.GetUtcNow()));
        }
    }
}
