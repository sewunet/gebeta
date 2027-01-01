using System.Net;
using System.Net.Http.Json;
using Gebeta.Buying.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>
/// The document life cycle in Buying (step 137): a draft order, agreement, request for quotation, tender or transport order is edited (it keeps its
/// number) or deleted; a submitted one is cancelled; a cancelled one is amended into a new draft with the next number that shows what it replaces.
/// </summary>
public class BuyingLifecycleApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Uri U(string path) => new(path, UriKind.Relative);
    private static readonly string Today = DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    private static readonly string Later = DateTime.UtcNow.AddHours(3).AddDays(20).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task<string> RefusedAsync(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    [Fact]
    public async Task Buying_documents_are_edited_deleted_cancelled_and_amended()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = (await admin.NewCompanyAsync("Buying Life", Ct)).Id;
        (await admin.PostAsync(U($"/api/accounting/companies/{company}/chart"), null, Ct)).EnsureSuccessStatusCode();
        var supplier = await OkAsync<PartyDto>(admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company, name = "Mugher Cement", type = "Supplier" }, Ct));
        var cement = await OkAsync<ItemDto>(admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = company, code = "CEM", name = "Cement", uom = "qt", isStockItem = true }, Ct));
        var store = await OkAsync<WarehouseDto>(admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = company, code = "MAIN", name = "Main store" }, Ct));
        var site = await OkAsync<WarehouseDto>(admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = company, code = "SITE", name = "Site store" }, Ct));

        // Purchase order: edited as a draft (the same number, the new quantity), a second draft deleted, submitted, cancelled and amended.
        object Order(decimal qty, Guid? amendedFromId = null) => new
        {
            companyId = company, supplierId = supplier.Id, orderDate = Today, remark = "For the warehouse", amendedFromId,
            lines = new[] { new { itemId = cement.Id, qty, rate = 950m, warehouseId = store.Id } },
        };
        var order = await OkAsync<PurchaseOrderDto>(admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), Order(100m), Ct));
        var edited = await OkAsync<PurchaseOrderDto>(admin.PutAsJsonAsync(U($"/api/buying/purchase-orders/{order.Id}"), Order(120m), Ct));
        Assert.Equal((order.Number, 114_000m, "Draft"), (edited.Number, edited.NetTotal, edited.Status));
        var unwanted = await OkAsync<PurchaseOrderDto>(admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), Order(1m), Ct));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U($"/api/buying/purchase-orders/{unwanted.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(U($"/api/buying/purchase-orders/{unwanted.Id}"), Ct)).StatusCode);
        await OkAsync<PurchaseOrderDto>(admin.PostAsync(U($"/api/buying/purchase-orders/{order.Id}/submit"), null, Ct));
        Assert.Contains("only a draft is edited", await RefusedAsync(admin.PutAsJsonAsync(U($"/api/buying/purchase-orders/{order.Id}"), Order(130m), Ct)), StringComparison.Ordinal);
        Assert.Contains("Cancel it instead", await RefusedAsync(admin.DeleteAsync(U($"/api/buying/purchase-orders/{order.Id}"), Ct)), StringComparison.Ordinal);
        Assert.Contains("only a cancelled", await RefusedAsync(admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), Order(5m, order.Id), Ct)),
            StringComparison.OrdinalIgnoreCase);
        await OkAsync<PurchaseOrderDto>(admin.PostAsync(U($"/api/buying/purchase-orders/{order.Id}/cancel"), null, Ct));
        var amended = await OkAsync<PurchaseOrderDto>(admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), Order(110m, order.Id), Ct));
        Assert.NotEqual(order.Number, amended.Number);
        Assert.Equal((order.Id, order.Number), (amended.AmendedFromId, amended.AmendedFromNumber));
        var old = await OkAsync<PurchaseOrderDto>(admin.GetAsync(U($"/api/buying/purchase-orders/{order.Id}"), Ct));
        Assert.Equal((amended.Id, amended.Number), (old.AmendedById, old.AmendedByNumber));
        Assert.Contains("already replaced by", await RefusedAsync(admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), Order(110m, order.Id), Ct)), StringComparison.Ordinal);
        var listed = (await admin.GetFromJsonAsync<List<PurchaseOrderDto>>(U($"/api/buying/purchase-orders?companyId={company}&from={Today}&to={Today}"), Ct))!;
        Assert.Equal(amended.Number, listed.Single(o => o.Id == order.Id).AmendedByNumber);

        // An order sent for approval goes back to a plain draft when it is edited.
        (await admin.PutAsJsonAsync(U("/api/buying/approval-policy"), new { companyId = company, threshold = 50_000m }, Ct)).EnsureSuccessStatusCode();
        var waiting = await OkAsync<PurchaseOrderDto>(admin.PostAsync(U($"/api/buying/purchase-orders/{amended.Id}/submit"), null, Ct));
        Assert.Equal(("Draft", "Pending"), (waiting.Status, waiting.Approval));
        var reworked = await OkAsync<PurchaseOrderDto>(admin.PutAsJsonAsync(U($"/api/buying/purchase-orders/{amended.Id}"), Order(40m), Ct));
        Assert.Equal(("Draft", "NotRequired", 38_000m), (reworked.Status, reworked.Approval, reworked.NetTotal));

        // Blanket agreement.
        object Agreement(decimal rate, Guid? amendedFromId = null) => new
        {
            companyId = company, supplierId = supplier.Id, agreementDate = Today, validFrom = Today, validTo = Later, amountLimit = 500_000m, remark = "Yearly cement",
            amendedFromId, lines = new[] { new { itemId = cement.Id, rate, plannedQty = (decimal?)null } },
        };
        var agreement = await OkAsync<BlanketAgreementDto>(admin.PostAsJsonAsync(U("/api/buying/agreements"), Agreement(900m), Ct));
        var agreementEdited = await OkAsync<BlanketAgreementDto>(admin.PutAsJsonAsync(U($"/api/buying/agreements/{agreement.Id}"), Agreement(920m), Ct));
        Assert.Equal((agreement.Number, 920m), (agreementEdited.Number, agreementEdited.Lines.Single().Rate));
        await OkAsync<BlanketAgreementDto>(admin.PostAsync(U($"/api/buying/agreements/{agreement.Id}/submit"), null, Ct));
        await OkAsync<BlanketAgreementDto>(admin.PostAsync(U($"/api/buying/agreements/{agreement.Id}/cancel"), null, Ct));
        var agreementAmended = await OkAsync<BlanketAgreementDto>(admin.PostAsJsonAsync(U("/api/buying/agreements"), Agreement(910m, agreement.Id), Ct));
        Assert.Equal(agreement.Number, agreementAmended.AmendedFromNumber);
        Assert.Equal(agreementAmended.Number, (await OkAsync<BlanketAgreementDto>(admin.GetAsync(U($"/api/buying/agreements/{agreement.Id}"), Ct))).AmendedByNumber);

        // Request for quotation: edited while a draft (the suppliers invited come from the form), refused once sent, amended after cancelling.
        object Rfq(decimal qty, Guid? amendedFromId = null) => new
        {
            companyId = company, closingDate = Later, requiredBy = Later, supplierIds = new[] { supplier.Id }, terms = "Delivered to the main store", amendedFromId,
            lines = new[] { new { itemId = cement.Id, qty, warehouseId = store.Id } },
        };
        var rfq = await OkAsync<RfqDto>(admin.PostAsJsonAsync(U("/api/buying/rfqs"), Rfq(50m), Ct));
        var rfqEdited = await OkAsync<RfqDto>(admin.PutAsJsonAsync(U($"/api/buying/rfqs/{rfq.Id}"), Rfq(60m), Ct));
        Assert.Equal((rfq.Number, 60m, 1), (rfqEdited.Number, rfqEdited.Lines.Single().Qty, rfqEdited.Invited.Count));
        await OkAsync<RfqDto>(admin.PostAsync(U($"/api/buying/rfqs/{rfq.Id}/open"), null, Ct));
        Assert.Contains("only a draft is edited", await RefusedAsync(admin.PutAsJsonAsync(U($"/api/buying/rfqs/{rfq.Id}"), Rfq(70m), Ct)), StringComparison.Ordinal);
        await OkAsync<RfqDto>(admin.PostAsync(U($"/api/buying/rfqs/{rfq.Id}/cancel"), null, Ct));
        var rfqAmended = await OkAsync<RfqDto>(admin.PostAsJsonAsync(U("/api/buying/rfqs"), Rfq(65m, rfq.Id), Ct));
        Assert.Equal((rfq.Number, "Draft"), (rfqAmended.AmendedFromNumber, rfqAmended.State));
        var rfqs = (await admin.GetFromJsonAsync<List<RfqDto>>(U($"/api/buying/rfqs?companyId={company}"), Ct))!;
        Assert.Equal(rfqAmended.Number, rfqs.Single(r => r.Id == rfq.Id).AmendedByNumber);

        // Tender: edited as a draft, published, cancelled and amended.
        object Tender(string title, Guid? amendedFromId = null) => new
        {
            companyId = company, title, closingDate = Later, technicalWeight = 70m, priceWeight = 30m, minimumTechnicalScore = 60m, twoEnvelope = true,
            committee = new[] { "admin" }, amendedFromId, lines = new[] { new { itemId = cement.Id, qty = 1_000m } },
            criteria = new[] { new { name = "Strength", recommendedSpec = "42.5 R", meritPoints = 100m } },
        };
        var tender = await OkAsync<TenderDto>(admin.PostAsJsonAsync(U("/api/buying/tenders"), Tender("Cement for the year"), Ct));
        var tenderEdited = await OkAsync<TenderDto>(admin.PutAsJsonAsync(U($"/api/buying/tenders/{tender.Id}"), Tender("Cement for 2019 E.C."), Ct));
        Assert.Equal((tender.Number, "Cement for 2019 E.C."), (tenderEdited.Number, tenderEdited.Title));
        await OkAsync<TenderDto>(admin.PostAsync(U($"/api/buying/tenders/{tender.Id}/publish"), null, Ct));
        await OkAsync<TenderDto>(admin.PostAsync(U($"/api/buying/tenders/{tender.Id}/cancel"), null, Ct));
        var tenderAmended = await OkAsync<TenderDto>(admin.PostAsJsonAsync(U("/api/buying/tenders"), Tender("Cement for 2019 E.C., again", tender.Id), Ct));
        Assert.Equal((tender.Number, "Draft"), (tenderAmended.AmendedFromNumber, tenderAmended.Stage));
        var tenders = (await admin.GetFromJsonAsync<List<TenderDto>>(U($"/api/buying/tenders?companyId={company}"), Ct))!;
        Assert.Equal(tenderAmended.Number, tenders.Single(x => x.Id == tender.Id).AmendedByNumber);

        // Transport order: sent, cancelled before delivery, and ordered again under a new number that shows the one it replaces.
        object Transport(decimal rate, Guid? amendedFromId = null) => new
        {
            companyId = company, date = Today, transporterId = supplier.Id, fromWarehouseId = store.Id, toWarehouseId = site.Id, distanceKm = 120m, ratePerQuintalKm = rate,
            quintals = 200m, plateNumber = "3-A24517", amendedFromId,
        };
        var trip = await OkAsync<TransportOrderDto>(admin.PostAsJsonAsync(U("/api/buying/transport/orders"), Transport(1.5m), Ct));
        var tripEdited = await OkAsync<TransportOrderDto>(admin.PutAsJsonAsync(U($"/api/buying/transport/orders/{trip.Id}"), Transport(1.6m), Ct));
        Assert.Equal((trip.Number, 1.6m), (tripEdited.Number, tripEdited.RatePerQuintalKm));
        await OkAsync<TransportOrderDto>(admin.PostAsync(U($"/api/buying/transport/orders/{trip.Id}/submit"), null, Ct));
        await OkAsync<TransportOrderDto>(admin.PostAsync(U($"/api/buying/transport/orders/{trip.Id}/cancel"), null, Ct));
        var tripAmended = await OkAsync<TransportOrderDto>(admin.PostAsJsonAsync(U("/api/buying/transport/orders"), Transport(1.6m, trip.Id), Ct));
        Assert.Equal(trip.Number, tripAmended.AmendedFromNumber);
        var trips = (await admin.GetFromJsonAsync<List<TransportOrderDto>>(U($"/api/buying/transport/orders?companyId={company}"), Ct))!;
        Assert.Equal(tripAmended.Number, trips.Single(x => x.Id == trip.Id).AmendedByNumber);
    }
}
