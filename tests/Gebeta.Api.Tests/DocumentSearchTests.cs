using System.Net;
using System.Net.Http.Json;
using Gebeta.Application;
using Gebeta.Buying.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The shell's search finds a document by its number, for a user who may read that kind of document.</summary>
public class DocumentSearchTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task A_purchase_order_is_found_by_its_number_only_by_someone_who_may_read_orders()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Search PLC", Ct);
        var supplier = (await (await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company.Id, name = "Awash", type = "Supplier" }, Ct)).Content.ReadFromJsonAsync<PartyDto>(Ct))!;
        var item = (await (await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = company.Id, code = "BOLT", name = "Bolt", uom = "pcs", isStockItem = false }, Ct)).Content.ReadFromJsonAsync<ItemDto>(Ct))!;
        var order = (await (await admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), new
        {
            companyId = company.Id, supplierId = supplier.Id, orderDate = "2026-11-10", lines = new[] { new { itemId = item.Id, qty = 5m, rate = 10m } },
        }, Ct)).Content.ReadFromJsonAsync<PurchaseOrderDto>(Ct))!;

        var found = await admin.GetFromJsonAsync<RelatedDocument>(U($"/api/documents/find?companyId={company.Id}&number={order.Number}"), Ct);
        Assert.Equal(("PurchaseOrder", order.Id), (found!.Type, found.Id!.Value));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(U($"/api/documents/find?companyId={company.Id}&number=PO-0000-99999"), Ct)).StatusCode);

        var (clerk, _, _) = await factory.UserWithAsync(admin, "search.clerk", company.Id, CorePermissions.ItemsRead);
        using var clerkClient = clerk;
        Assert.Equal(HttpStatusCode.NotFound, (await clerkClient.GetAsync(U($"/api/documents/find?companyId={company.Id}&number={order.Number}"), Ct)).StatusCode);
    }
}
