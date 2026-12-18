using Gebeta.Restaurant.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Restaurant.Tests;

public class RecipeTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly (Guid Wot, Guid Sauce, Guid Onion, Guid Box, Guid Water) I = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    private static RecipeBook Book() => new(
    [
        Recipe.Create(Company, I.Wot, 20m, [new(I.Sauce, 4m), new(I.Onion, 2m), new(I.Box, 20m, TakeawayOnly: true)]),
        Recipe.Create(Company, I.Sauce, 10m, [new(I.Onion, 15m), new(I.Box, 1m, TakeawayOnly: true)]),
    ]);

    [Fact]
    public void A_dish_takes_its_ingredients_and_those_of_its_sauces()
    {
        Assert.Equal(new Dictionary<Guid, decimal> { [I.Onion] = 0.8m }, Book().Uses(I.Wot, 2m, takenAway: false)); // 0.4 of sauce at 1.5, and 0.2 itself
        Assert.Equal(new Dictionary<Guid, decimal> { [I.Onion] = 0.2m, [I.Box] = 1m }, Book().Uses(I.Wot, 0.5m, takenAway: true)); // half a portion still takes a box
        Assert.Equal(new Dictionary<Guid, decimal> { [I.Water] = 3m }, Book().Uses(I.Water, 3m, takenAway: true)); // sold as it is bought
    }

    [Fact]
    public void Nothing_is_made_from_itself()
    {
        Assert.False(Book().IsCircular(I.Wot));
        var circular = new RecipeBook([Recipe.Create(Company, I.Wot, 1m, [new(I.Sauce, 1m)]), Recipe.Create(Company, I.Sauce, 1m, [new(I.Wot, 1m)])]);
        Assert.True(circular.IsCircular(I.Sauce));
        Assert.NotEmpty(circular.Uses(I.Wot, 1m, false)); // and it would still come to an end
        Assert.Throws<DomainException>(() => Recipe.Create(Company, I.Wot, 1m, [new(I.Wot, 1m)]));
        Assert.Throws<DomainException>(() => Recipe.Create(Company, I.Wot, 0m, [new(I.Onion, 1m)]));
        Assert.Throws<DomainException>(() => Recipe.Create(Company, I.Wot, 1m, []));
    }
}
