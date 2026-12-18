using System.Net;
using System.Net.Http.Json;
using Gebeta.Restaurant.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Guests who order with the QR code on their table, without an account, and the waiter who accepts it.</summary>
public class RestaurantGuestApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task A_guest_orders_from_the_table_and_the_kitchen_hears_of_it_when_a_waiter_accepts()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        using var guest = factory.ClientFor(null);
        var p = await RestaurantOrderApiTests.PlaceAsync(admin);
        async Task<List<TableCodeDto>> Codes(Guid? renew = null) => await OkAsync<List<TableCodeDto>>(await admin.PostAsync(U($"/api/restaurant/outlets/{p.Outlet.Id}/table-codes{(renew is null ? "" : $"?renew={renew}")}"), null, Ct));
        var codes = await Codes();
        Assert.Equal((4, 4), (codes.Count, codes.Select(c => c.Code).Distinct().Count()));
        Assert.Equal(codes, await Codes());
        string Page(string table, string rest = "") => $"/api/restaurant/guest/{codes.Single(c => c.Table == table).Code}{rest}";
        async Task<GuestAnswerDto> Ask(string table, object body) => await OkAsync<GuestAnswerDto>(await guest.PostAsJsonAsync(U(Page(table, "/requests")), body, Ct));
        object Dishes(Guid id, decimal quantity = 1m, string? addOn = null) => new { id, kind = "Order", guests = 3, dishes = new[] { new { itemId = p.Shiro, quantity, addOns = addOn is null ? [] : new[] { addOn }, note = "No salt" } } };

        // Nothing is to be seen until the outlet allows it, and then only with a code of a table.
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(U(Page("1")), Ct)).StatusCode);
        Assert.True((await OkAsync<OutletDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{p.Outlet.Id}/guest-ordering"), new { enabled = true }, Ct))).GuestOrdering);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(U($"/api/restaurant/guest/{new string('A', 22)}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(U($"/api/restaurant/outlets/{p.Outlet.Id}/guest-requests"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(U($"/api/restaurant/outlets/{p.Outlet.Id}/orders"), Ct)).StatusCode);
        var menu = (await guest.GetFromJsonAsync<GuestMenuDto>(U(Page("1")), Ct))!;
        Assert.Equal(("Bole", "1", false), (menu.Outlet, menu.Table, menu.IsOpen));
        Assert.Equal([("SHIRO", 220m), ("BUNA", 44m)], menu.Dishes.Select(d => (d.Name, d.Pays))); // with 10% service charge
        Assert.Equal(22m, menu.Sections[0].AddOns[0].Pays);
        Assert.Equal("Closed", (await Ask("1", Dishes(Guid.NewGuid()))).Status);

        var shift = await OkAsync<ShiftDto>(await admin.PostAsJsonAsync(U("/api/restaurant/shifts"), new { outletId = p.Outlet.Id, openingFloat = 0m }, Ct));
        async Task<List<GuestRequestDto>> Waiting() => (await admin.GetFromJsonAsync<List<GuestRequestDto>>(U($"/api/restaurant/outlets/{p.Outlet.Id}/guest-requests"), Ct))!;
        async Task<List<OrderDto>> Orders() => (await admin.GetFromJsonAsync<List<OrderDto>>(U($"/api/restaurant/outlets/{p.Outlet.Id}/orders"), Ct))!;
        Task<HttpResponseMessage> Accept(Guid id) => admin.PostAsync(U($"/api/restaurant/guest-requests/{id}/accept"), null, Ct);
        async Task<string> StatusOf(string table, Guid id) => Assert.Single((await guest.GetFromJsonAsync<List<GuestAnswerDto>>(U(Page(table, $"/requests?ids={id}")), Ct))!).Status;

        // Sent twice on a slow connection it is there once; the kitchen has nothing yet.
        var first = Guid.NewGuid();
        Assert.Equal("Waiting", (await Ask("1", Dishes(first, 2m, "Extra injera"))).Status);
        Assert.Equal("Waiting", (await Ask("1", Dishes(first, 2m, "Extra injera"))).Status);
        var waiting = Assert.Single(await Waiting());
        Assert.Equal(("1", "Order", 3, 484m, "No salt"), (waiting.Table, waiting.Kind, waiting.Guests, waiting.Total, waiting.Dishes[0].Note));
        Assert.Empty(await Orders());
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync(U(Page("1", "/requests")), Dishes(Guid.NewGuid(), 500m), Ct)).StatusCode);
        Assert.Equal("Changed", (await Ask("1", Dishes(Guid.NewGuid(), 1m, "Caviar"))).Status);

        // Two waiters accept at the same moment.
        Assert.All(await Task.WhenAll(Accept(first), Accept(first)), r => Assert.True(r.IsSuccessStatusCode));
        var order = Assert.Single(await Orders());
        Assert.Equal((first, 3, 484m, 1), (order.Id, order.Guests, order.Total, order.Lines.Count));
        Assert.Equal("Accepted", await StatusOf("1", first));
        Assert.Empty((await guest.GetFromJsonAsync<List<GuestAnswerDto>>(U(Page("2", $"/requests?ids={first}")), Ct))!); // another table's phone learns nothing

        // More from the same table goes on its order; the next one is refused with a reason.
        var (second, third) = (Guid.NewGuid(), Guid.NewGuid());
        await Ask("1", Dishes(second));
        await Ask("1", Dishes(third));
        Assert.True((await Accept(second)).IsSuccessStatusCode);
        Assert.Equal(2, Assert.Single(await Orders()).Rounds.Count);
        await OkAsync<bool>(await admin.PostAsJsonAsync(U($"/api/restaurant/guest-requests/{third}/refuse"), new { reason = "The kitchen is closing" }, Ct));
        Assert.Equal(HttpStatusCode.Conflict, (await Accept(third)).StatusCode);
        Assert.Equal("Refused", await StatusOf("1", third));

        // Calling the waiter twice is one call; a joker with a photograph of the code is stopped.
        var call = await Ask("2", new { id = Guid.NewGuid(), kind = "Waiter", guests = 1 });
        Assert.Equal(call.Id, (await Ask("2", new { id = Guid.NewGuid(), kind = "Waiter", guests = 1 })).Id);
        var answers = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            answers.Add((await Ask("2", Dishes(Guid.NewGuid()))).Status);
        }

        Assert.Equal(["Waiting", "Waiting", "Waiting", "TooMany", "TooMany"], answers);
        Assert.Equal("Waiting", (await Ask("3", new { id = Guid.NewGuid(), kind = "Bill", guests = 1 })).Status);

        // A cashier who takes no orders does not answer guests; a new code ends the old card.
        var (client, _, _) = await factory.UserWithAsync(admin, "restaurant.guest.cashier", p.CompanyId, RestaurantPermissions.BillsTake);
        using var cashier = client;
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsync(U($"/api/restaurant/guest-requests/{call.Id}/accept"), null, Ct)).StatusCode);
        var old = Page("4");
        codes = await Codes(p.Table("4"));
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.OK), ((await guest.GetAsync(U(old), Ct)).StatusCode, (await guest.GetAsync(U(Page("4")), Ct)).StatusCode));
        Assert.NotNull(shift);
    }
}
