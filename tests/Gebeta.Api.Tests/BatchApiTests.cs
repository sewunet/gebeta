using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Milk kept in batches: received with expiry dates, sold earliest expiry first, expired milk only written off; stock from before batches still sells.</summary>
public class BatchApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Uri U(string path) => new(path, UriKind.Relative);
    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Milk_in_batches_from_receipt_to_write_off()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = (await admin.NewCompanyAsync("Dairy", Ct)).Id;
        (await admin.PostAsync(U($"/api/accounting/companies/{company}/chart"), null, Ct)).EnsureSuccessStatusCode();
        var supplier = await OkAsync<PartyDto>(admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company, name = "Holland Dairy", type = "Supplier" }, Ct));
        var customer = await OkAsync<PartyDto>(admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company, name = "Bole Cafe", type = "Customer" }, Ct));
        var milk = await OkAsync<ItemDto>(admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = company, code = "MILK", name = "Milk", uom = "l", isStockItem = true }, Ct));
        var store = await OkAsync<WarehouseDto>(admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = company, code = "COLD", name = "Cold room" }, Ct));

        async Task<StockEntryDto> PostAsync(object body)
        {
            var draft = await OkAsync<StockEntryDto>(admin.PostAsJsonAsync(U("/api/stock/entries"), body, Ct));
            return await OkAsync<StockEntryDto>(admin.PostAsync(U($"/api/stock/entries/{draft.Id}/submit"), null, Ct));
        }

        async Task<HttpResponseMessage> TryAsync(object body)
        {
            var draft = await OkAsync<StockEntryDto>(admin.PostAsJsonAsync(U("/api/stock/entries"), body, Ct));
            return await admin.PostAsync(U($"/api/stock/entries/{draft.Id}/submit"), null, Ct);
        }

        object Sale(decimal qty, object[]? batches = null) => new
        {
            companyId = company, purpose = "Issue", postingDate = D(Today), partyId = customer.Id, lines = new[] { new { itemId = milk.Id, qty, sourceWarehouseId = store.Id, batches } },
        };

        // 10 l there before batches were turned on.
        await PostAsync(new { companyId = company, purpose = "Receipt", postingDate = D(Today.AddDays(-5)), lines = new[] { new { itemId = milk.Id, qty = 10m, rate = 40m, targetWarehouseId = store.Id } } });
        var kept = await OkAsync<ItemDto>(admin.PutAsJsonAsync(U($"/api/core/items/{milk.Id}"), new { name = "Milk", uom = "l", isStockItem = true, tracksBatches = true, shelfLifeDays = 7 }, Ct));
        Assert.Equal((true, 7), (kept.TracksBatches, kept.ShelfLifeDays));

        // Received in two batches; one already past its date (it came back from a customer, say), the other with the shelf life from today.
        Assert.Equal(HttpStatusCode.BadRequest, (await TryAsync(new
        {
            companyId = company, purpose = "Receipt", postingDate = D(Today), partyId = supplier.Id, lines = new[] { new { itemId = milk.Id, qty = 30m, rate = 40m, targetWarehouseId = store.Id } },
        })).StatusCode);
        var received = await PostAsync(new
        {
            companyId = company, purpose = "Receipt", postingDate = D(Today), partyId = supplier.Id, reference = "HD-55",
            lines = new[] { new { itemId = milk.Id, qty = 30m, rate = 40m, targetWarehouseId = store.Id, batches = new object[] { new { number = "OLD-1", qty = 12m, expiry = D(Today.AddDays(-1)) }, new { number = "NEW-2", qty = 18m } } } },
        });
        Assert.Equal([("OLD-1", 12m, (DateOnly?)Today.AddDays(-1)), ("NEW-2", 18m, Today.AddDays(7))], received.Lines[0].Batches!.Select(b => (b.Number, b.Qty, b.Expiry)).ToList());

        // A sale takes the 10 without a batch first, then NEW-2; the expired batch is never sold, not even when chosen.
        var sold = await PostAsync(Sale(15m));
        Assert.Equal([("NEW-2", 5m)], sold.Lines[0].Batches!.Select(b => (b.Number, b.Qty)).ToList());
        var refused = await TryAsync(Sale(14m));
        var said = await refused.Content.ReadAsStringAsync(Ct);
        Assert.True(said.Contains("12 more have expired", StringComparison.Ordinal), said);
        Assert.Contains("expired on", await (await TryAsync(Sale(1m, [new { number = "OLD-1", qty = 1m }]))).Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // The receipt cannot be cancelled once part of a batch has been sold.
        Assert.Contains("has gone out", await (await admin.PostAsync(U($"/api/stock/entries/{received.Id}/cancel"), null, Ct)).Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // Expired milk is written off; what the item page shows after.
        var writeOff = await PostAsync(new { companyId = company, purpose = "Issue", postingDate = D(Today), writeOff = true, remark = "Expired", lines = new[] { new { itemId = milk.Id, qty = 12m, sourceWarehouseId = store.Id } } });
        Assert.Equal((true, "OLD-1"), (writeOff.IsWriteOff, writeOff.Lines[0].Batches!.Single().Number));
        var batches = await admin.GetFromJsonAsync<ItemBatchesDto>(U($"/api/stock/items/{milk.Id}/batches"), Ct);
        Assert.Equal([("NEW-2", 13m, false), ("OLD-1", 0m, true)], batches!.Batches.Select(b => (b.Number, b.Qty, b.IsExpired)).ToList());
        Assert.Empty(batches.NoBatch);

        // Stock found without a batch (a count with more than there was is not needed: receive 4 into stock before batches? No: assign what has none).
        await OkAsync<ItemDto>(admin.PutAsJsonAsync(U($"/api/core/items/{milk.Id}"), new { name = "Milk", uom = "l", isStockItem = true, tracksBatches = false }, Ct));
        await PostAsync(new { companyId = company, purpose = "Receipt", postingDate = D(Today), lines = new[] { new { itemId = milk.Id, qty = 4m, rate = 40m, targetWarehouseId = store.Id } } });
        await OkAsync<ItemDto>(admin.PutAsJsonAsync(U($"/api/core/items/{milk.Id}"), new { name = "Milk", uom = "l", isStockItem = true, tracksBatches = true, shelfLifeDays = 7 }, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/stock/items/{milk.Id}/batches/assign"), new { warehouseId = store.Id, number = "FOUND", qty = 5m }, Ct)).StatusCode);
        var assigned = await OkAsync<ItemBatchesDto>(admin.PostAsJsonAsync(U($"/api/stock/items/{milk.Id}/batches/assign"),
            new { warehouseId = store.Id, number = "FOUND", qty = 4m, expiry = D(Today.AddDays(3)) }, Ct));
        Assert.Equal(4m, assigned.Batches.Single(b => b.Number == "FOUND").Qty);
        var found = assigned.Batches.Single(b => b.Number == "FOUND");
        var corrected = await OkAsync<ItemBatchesDto>(admin.PutAsJsonAsync(U($"/api/stock/batches/{found.Id}"), new { expiry = D(Today.AddDays(1)), madeOn = (string?)null }, Ct));
        Assert.Equal(Today.AddDays(1), corrected.Batches.Single(b => b.Number == "FOUND").Expiry);

        // FOUND expires first, so it goes first.
        Assert.Equal([("FOUND", 4m), ("NEW-2", 2m)], (await PostAsync(Sale(6m))).Lines[0].Batches!.Select(b => (b.Number, b.Qty)).ToList());
    }
}
