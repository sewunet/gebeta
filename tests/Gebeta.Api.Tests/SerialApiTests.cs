using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Water pumps by serial number: received one by one, delivered with the warranty starting, found by number with their history, cancelled back.</summary>
public class SerialApiTests(GebetaApiFactory factory)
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
    public async Task Pumps_by_serial_number_from_receipt_to_the_customer_and_back()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = (await admin.NewCompanyAsync("Pumps", Ct)).Id;
        (await admin.PostAsync(U($"/api/accounting/companies/{company}/chart"), null, Ct)).EnsureSuccessStatusCode();
        var supplier = await OkAsync<PartyDto>(admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company, name = "Abay Pumps", type = "Supplier" }, Ct));
        var customer = await OkAsync<PartyDto>(admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company, name = "Tana Farm", type = "Customer" }, Ct));
        var pump = await OkAsync<ItemDto>(admin.PostAsJsonAsync(U("/api/core/items"),
            new { companyId = company, code = "PUMP", name = "Water pump", uom = "pcs", isStockItem = true, tracksSerials = true, warrantyDays = 365 }, Ct));
        Assert.Equal((true, (int?)365), (pump.TracksSerials, pump.WarrantyDays));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/core/items/{pump.Id}"),
            new { name = "Water pump", uom = "pcs", isStockItem = true, tracksBatches = true }, Ct)).StatusCode);
        var store = await OkAsync<WarehouseDto>(admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = company, code = "MAIN", name = "Main store" }, Ct));

        async Task<HttpResponseMessage> TryAsync(object body)
        {
            var draft = await OkAsync<StockEntryDto>(admin.PostAsJsonAsync(U("/api/stock/entries"), body, Ct));
            return await admin.PostAsync(U($"/api/stock/entries/{draft.Id}/submit"), null, Ct);
        }

        async Task<StockEntryDto> PostAsync(object body) => await OkAsync<StockEntryDto>(TryAsync(body));

        // Three received: each needs its serial number.
        Assert.Equal(HttpStatusCode.BadRequest, (await TryAsync(new
        {
            companyId = company, purpose = "Receipt", postingDate = D(Today), partyId = supplier.Id,
            lines = new[] { new { itemId = pump.Id, qty = 3m, rate = 9000m, targetWarehouseId = store.Id, serials = new[] { "AP-1" } } },
        })).StatusCode);
        var received = await PostAsync(new
        {
            companyId = company, purpose = "Receipt", postingDate = D(Today), partyId = supplier.Id,
            lines = new[] { new { itemId = pump.Id, qty = 3m, rate = 9000m, targetWarehouseId = store.Id, serials = new[] { "AP-1", "AP-2", "AP-3" } } },
        });
        Assert.Equal(["AP-1", "AP-2", "AP-3"], received.Lines[0].Serials!);

        // A sale to a customer names the pump; its warranty starts today.
        object Sale(string[]? serials) => new
        {
            companyId = company, purpose = "Issue", postingDate = D(Today), partyId = customer.Id, lines = new[] { new { itemId = pump.Id, qty = 1m, sourceWarehouseId = store.Id, serials } },
        };
        Assert.Contains("say which serial numbers", await (await TryAsync(Sale(null))).Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var sold = await PostAsync(Sale(["ap-2"]));
        Assert.Equal(["AP-2"], sold.Lines[0].Serials!);

        var found = await admin.GetFromJsonAsync<List<SerialDto>>(U($"/api/stock/serials?companyId={company}&search=ap-2"), Ct);
        var ap2 = Assert.Single(found!);
        Assert.Equal(("Delivered", "Tana Farm", (DateOnly?)Today.AddDays(365), true), (ap2.State, ap2.PartyName, ap2.WarrantyUntil, ap2.UnderWarranty));
        var inStock = await admin.GetFromJsonAsync<List<SerialDto>>(U($"/api/stock/serials?companyId={company}&itemId={pump.Id}&warehouseId={store.Id}&state=InStock"), Ct);
        Assert.Equal(["AP-1", "AP-3"], inStock!.Select(s => s.Number));

        var history = await admin.GetFromJsonAsync<SerialDetailDto>(U($"/api/stock/serials/{ap2.Id}"), Ct);
        Assert.Equal([(received.Number, "InStock"), (sold.Number, "Delivered")], history!.History.Select(h => (h.Voucher, h.State)).ToList());

        // The receipt cannot be cancelled while a pump it brought in is with the customer; the sale can, and the pump is back in stock.
        Assert.Contains("has moved since", await (await admin.PostAsync(U($"/api/stock/entries/{received.Id}/cancel"), null, Ct)).Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await OkAsync<StockEntryDto>(admin.PostAsync(U($"/api/stock/entries/{sold.Id}/cancel"), null, Ct));
        var back = await admin.GetFromJsonAsync<SerialDetailDto>(U($"/api/stock/serials/{ap2.Id}"), Ct);
        Assert.Equal(("InStock", "MAIN", (DateOnly?)null), (back!.Serial.State, back.Serial.Warehouse, back.Serial.WarrantyUntil));
        Assert.True(back.History[^1].Cancelled);

        // Now the receipt can be cancelled too, and its serial numbers are gone.
        await OkAsync<StockEntryDto>(admin.PostAsync(U($"/api/stock/entries/{received.Id}/cancel"), null, Ct));
        Assert.Empty((await admin.GetFromJsonAsync<List<SerialDto>>(U($"/api/stock/serials?companyId={company}"), Ct))!);
    }
}
