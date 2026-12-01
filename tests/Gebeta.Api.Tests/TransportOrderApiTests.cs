using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Buying.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Transport orders through the API: the route distance prices the trip, the truck is redirected, delivered and billed by the transporter.</summary>
public class TransportOrderApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task A_trip_priced_from_the_route_distance_is_redirected_delivered_and_billed_with_withholding()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await (await admin.PostAsJsonAsync(U("/api/core/companies"),
            new { name = "Freight Foods PLC", abbreviation = "FRF", legalForm = "PrivateLimitedCompany", tin = "0800000181" }, Ct)).Content.ReadFromJsonAsync<CompanyDto>(Ct);
        var id = company!.Id;
        async Task<WarehouseDto> Store(string code) =>
            (await (await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code, name = code }, Ct)).Content.ReadFromJsonAsync<WarehouseDto>(Ct))!;
        var (adama, addis, hawassa) = (await Store("ADAMA"), await Store("ADDIS"), await Store("HAWASSA"));
        var trucker = await (await admin.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = id, name = "Selam Transport PLC", type = "Supplier", tin = "0040000301", vatRegistrationNumber = "VAT-0040000301" }, Ct)).Content.ReadFromJsonAsync<PartyDto>(Ct);
        var other = await (await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Another Supplier", type = "Supplier", tin = "0040000302" }, Ct))
            .Content.ReadFromJsonAsync<PartyDto>(Ct);

        // Route distances, either direction.
        await admin.PutAsJsonAsync(U("/api/buying/transport/routes"), new { companyId = id, fromWarehouseId = adama.Id, toWarehouseId = addis.Id, distanceKm = 99m }, Ct);
        var routes = await (await admin.PutAsJsonAsync(U("/api/buying/transport/routes"),
            new { companyId = id, fromWarehouseId = hawassa.Id, toWarehouseId = adama.Id, distanceKm = 125m }, Ct)).Content.ReadFromJsonAsync<List<RouteDistanceDto>>(Ct);
        Assert.Equal(2, routes!.Count);

        async Task<TransportOrderDto> Act(TransportOrderDto o, string path, object? body = null)
        {
            var response = await admin.PostAsJsonAsync(U($"/api/buying/transport/orders/{o.Id}/{path}"), body ?? new { }, Ct);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
            return (await response.Content.ReadFromJsonAsync<TransportOrderDto>(Ct))!;
        }

        var order = await (await admin.PostAsJsonAsync(U("/api/buying/transport/orders"), new
        {
            companyId = id, date = "2026-11-18", transporterId = trucker!.Id, fromWarehouseId = adama.Id, toWarehouseId = addis.Id, ratePerQuintalKm = 2.5m, quintals = 112m,
            dispatchReference = "STE-2019-00040", plateNumber = "3-A24517", driverName = "Kebede Alemu",
        }, Ct)).Content.ReadFromJsonAsync<TransportOrderDto>(Ct);
        Assert.Equal(("TO-2019-00001", 99m, 27_720m, "6450"), (order!.Number, order.DistanceKm, order.Amount, order.BillAccountCode));
        order = await Act(order, "submit");
        Assert.Equal("OnTheRoad", order.Stage);

        // Redirected to Hawassa: the 125 km route from Adama prices it now.
        order = await Act(order, "destination", new { warehouseId = hawassa.Id, reason = "Addis depot full" });
        Assert.Equal((125m, 35_000m), (order.DistanceKm, order.Amount));
        Assert.Equal(27_720m, Assert.Single(order.Changes).OldAmount);

        order = await Act(order, "deliver", new { date = "2026-11-19" });
        Assert.Equal("Delivered", order.Stage);

        // The transporter's bill: a service, so 3% is withheld; a bill from someone else is refused.
        async Task<InvoiceDto> Bill(PartyDto party) => (await (await admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
        {
            kind = "Purchase", companyId = id, partyId = party.Id, postingDate = "2026-11-20", supplierInvoiceNumber = $"ST-{party.Name.Length}",
            lines = new object[] { new { description = $"Freight {order.Number}", quantity = 1, rate = order.Amount, accountCode = order.BillAccountCode, isService = true } },
        }, Ct)).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PostAsJsonAsync(U($"/api/buying/transport/orders/{order.Id}/bill"), new { invoiceId = (await Bill(other!)).Id }, Ct)).StatusCode);
        var bill = await Bill(trucker);
        Assert.Equal(1_050m, bill.WithholdingAmount); // 3% of 35,000
        order = await Act(order, "bill", new { invoiceId = bill.Id });
        Assert.Equal(("Billed", "Draft"), (order.Stage, order.BillStatus));
        await admin.PostAsync(U($"/api/accounting/invoices/{bill.Id}/submit"), null, Ct);
        order = (await admin.GetFromJsonAsync<TransportOrderDto>(U($"/api/buying/transport/orders/{order.Id}"), Ct))!;
        Assert.Equal("Submitted", order.BillStatus);
        Assert.StartsWith("PINV-", order.InvoiceNumber, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/buying/transport/orders/{order.Id}/cancel"), null, Ct)).StatusCode);

        // A trip from a place we keep no route for needs its distance.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/buying/transport/orders"), new
        {
            companyId = id, date = "2026-11-18", transporterId = trucker.Id, fromPlace = "Asella, Arsi Union store", toWarehouseId = adama.Id, ratePerQuintalKm = 2.5m,
        }, Ct)).StatusCode);
    }
}
