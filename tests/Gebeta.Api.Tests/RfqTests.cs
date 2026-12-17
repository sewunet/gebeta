using System.Net;
using System.Net.Http.Json;
using Gebeta.Buying.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Three quotations compared line by line, lines awarded (a reason where not the lowest or fewer than three), orders made; orders above the threshold approved by someone else.</summary>
public class RfqTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Quotations_are_compared_awarded_and_big_orders_approved_by_someone_else()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Quotes PLC", Ct);
        var id = company.Id;
        async Task<PartyDto> Supplier(string name) => await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name, type = "Supplier" }, Ct));
        async Task<ItemDto> Item(string code) => await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code, name = code, uom = "pcs", isStockItem = true }, Ct));
        var abay = await Supplier("Abay Trading");
        var bole = await Supplier("Bole Supplies");
        var chaka = await Supplier("Chaka Import");
        var bearing = await Item("BEARING");
        var belt = await Item("BELT");

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);
        string D(DateOnly d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var rfq = await OkAsync<RfqDto>(await admin.PostAsJsonAsync(U("/api/buying/rfqs"), new
        {
            companyId = id, closingDate = D(today.AddDays(7)), requiredBy = D(today.AddDays(30)), supplierIds = new[] { abay.Id, bole.Id },
            lines = new[] { new { itemId = bearing.Id, qty = 10m }, new { itemId = belt.Id, qty = 4m } }, terms = "Prices excluding VAT, delivered to Adama",
        }, Ct));
        Assert.StartsWith("RFQ-", rfq.Number);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/buying/rfqs/{rfq.Id}/quotations/{abay.Id}"), Quote(1000m, 500m), Ct)).StatusCode); // not sent yet
        await OkAsync<RfqDto>(await admin.PostAsync(U($"/api/buying/rfqs/{rfq.Id}/open"), null, Ct));

        object Quote(decimal? bearingRate, decimal? beltRate, int validDays = 30) => new
        {
            reference = "PF-1", quotedOn = D(today), validUntil = D(today.AddDays(validDays)), deliveryDays = 7, paymentTerms = "Cash on delivery",
            prices = new[] { new { itemId = bearing.Id, rate = bearingRate }, new { itemId = belt.Id, rate = beltRate } },
        };
        await OkAsync<RfqDto>(await admin.PutAsJsonAsync(U($"/api/buying/rfqs/{rfq.Id}/quotations/{abay.Id}"), Quote(1_000m, 520m), Ct));
        await OkAsync<RfqDto>(await admin.PutAsJsonAsync(U($"/api/buying/rfqs/{rfq.Id}/quotations/{bole.Id}"), Quote(950m, 560m), Ct));
        rfq = await OkAsync<RfqDto>(await admin.PutAsJsonAsync(U($"/api/buying/rfqs/{rfq.Id}/quotations/{chaka.Id}"), Quote(990m, null), Ct)); // a walk-in supplier, belts not quoted
        Assert.Equal(3, rfq.Invited.Count);
        Assert.Equal((bole.Id, abay.Id), (rfq.Lowest[bearing.Id], rfq.Lowest[belt.Id]));
        Assert.False(rfq.Quotations.Single(q => q.SupplierId == chaka.Id).Complete);

        await OkAsync<RfqDto>(await admin.PostAsync(U($"/api/buying/rfqs/{rfq.Id}/close"), null, Ct));
        // Belts have two quotations only: a reason is needed; bearings to Chaka (not the lowest) need one too.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/buying/rfqs/{rfq.Id}/award"), new { choices = Array.Empty<object>() }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/buying/rfqs/{rfq.Id}/award"), new
        {
            choices = new object[] { new { itemId = bearing.Id, supplierId = chaka.Id, reason = (string?)null }, new { itemId = belt.Id, supplierId = (Guid?)null, reason = "Only two suppliers stock this belt" } },
        }, Ct)).StatusCode);
        rfq = await OkAsync<RfqDto>(await admin.PostAsJsonAsync(U($"/api/buying/rfqs/{rfq.Id}/award"), new
        {
            choices = new object[] { new { itemId = belt.Id, supplierId = (Guid?)null, reason = "Only two suppliers stock this belt" } },
        }, Ct));
        Assert.Equal("Awarded", rfq.State);
        Assert.Equal([(bearing.Id, bole.Id, 9_500m), (belt.Id, abay.Id, 2_080m)], rfq.Awards.Select(a => (a.ItemId, a.SupplierId, a.Amount)));
        Assert.Equal(2, rfq.Orders.Count); // one order per supplier

        // Approval: orders of 5,000 or more are approved by someone other than whoever made or sent them.
        await OkAsync<ApprovalPolicyDto>(await admin.PutAsJsonAsync(U("/api/buying/approval-policy"), new { companyId = id, threshold = 5_000m }, Ct));
        var orders = await OkAsync<List<PurchaseOrderDto>>(await admin.GetAsync(U($"/api/buying/purchase-orders?companyId={id}&from={D(today.AddDays(-1))}&to={D(today.AddDays(1))}"), Ct));
        var big = orders.Single(o => o.SupplierId == bole.Id);
        var small = orders.Single(o => o.SupplierId == abay.Id);
        Assert.Equal(rfq.Number, big.RfqNumber);
        small = await OkAsync<PurchaseOrderDto>(await admin.PostAsync(U($"/api/buying/purchase-orders/{small.Id}/submit"), null, Ct));
        Assert.Equal(("Submitted", "NotRequired"), (small.Status, small.Approval)); // 2,080: under the threshold
        big = await OkAsync<PurchaseOrderDto>(await admin.PostAsync(U($"/api/buying/purchase-orders/{big.Id}/submit"), null, Ct));
        Assert.Equal(("Draft", "Pending"), (big.Status, big.Approval));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/buying/purchase-orders/{big.Id}/approve"), null, Ct)).StatusCode); // not by the one who sent it

        using var manager = factory.ClientFor("purchase-manager-rfq");
        var me = (await manager.GetFromJsonAsync<MeDto>(U("/api/me"), Ct))!;
        var roles = (await admin.GetFromJsonAsync<List<RoleDto>>(U("/api/core/roles"), Ct))!;
        await admin.PutAsync(U($"/api/core/users/{me.Id}/roles/{roles.Single(r => r.Name == "Purchaser").Id}"), null, Ct);
        (await admin.PutAsync(U($"/api/core/users/{me.Id}/companies/{id}"), null, Ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync(U($"/api/buying/purchase-orders/{big.Id}/reject"), new { reason = "" }, Ct)).StatusCode);
        big = await OkAsync<PurchaseOrderDto>(await manager.PostAsJsonAsync(U($"/api/buying/purchase-orders/{big.Id}/reject"), new { reason = "Ask Bole for a better price on 10 pieces" }, Ct));
        Assert.Equal(("Draft", "Rejected"), (big.Status, big.Approval));
        big = await OkAsync<PurchaseOrderDto>(await admin.PostAsync(U($"/api/buying/purchase-orders/{big.Id}/submit"), null, Ct)); // sent again
        big = await OkAsync<PurchaseOrderDto>(await manager.PostAsync(U($"/api/buying/purchase-orders/{big.Id}/approve"), null, Ct));
        Assert.Equal(("Submitted", "Approved", "purchase-manager-rfq"), (big.Status, big.Approval, big.ApprovedBy));
    }
}
