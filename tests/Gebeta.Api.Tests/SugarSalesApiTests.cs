using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Accounting.Application;
using Gebeta.Accounting.Contracts;
using Gebeta.Application;
using Gebeta.Core.Contracts;
using Gebeta.Messaging;
using Gebeta.Persistence;
using Gebeta.Stock.Contracts;
using Gebeta.Sugar.Application;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Api.Tests;

/// <summary>
/// Sugar sales (docs/modules/sugar.md, step 4): a month's allocation to the trading corporation and a cooperative, a loading order paid by CPO with the buyer's
/// withholding, the paid sales invoice in the ledger, two trucks out of the store on gate passes, the balance of the allocation that cannot be passed, a
/// cancelled order and its credit note, the sales report, and corrections.
/// </summary>
public class SugarSalesApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>Hands the company's pending sugar sales to Accounting, as RabbitMQ would.</summary>
    private async Task DeliverSalesAsync(Guid companyId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SugarDbContext>();
        foreach (var message in await db.Set<OutboxMessage>().Where(m => m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            var unitOfWork = inner.ServiceProvider.GetRequiredService<IAccountingUnitOfWork>();
            if (message.ClrType.Contains(nameof(SugarSaleMade), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<SugarSaleMade>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<SugarSaleMadeConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else if (message.ClrType.Contains(nameof(SugarSaleCancelled), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<SugarSaleCancelled>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<SugarSaleCancelledConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else
            {
                continue;
            }

            message.ProcessedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task An_allocation_is_ordered_paid_invoiced_loaded_truck_by_truck_and_cancelled_with_a_credit_note()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var id = (await OkAsync<CompanyDto>(await admin.PostAsJsonAsync(U("/api/core/companies"), new
        {
            name = $"Metehara Sugar {TestData.Abbreviation()}", abbreviation = TestData.Abbreviation(), legalForm = "PrivateLimitedCompany", tin = TestData.Tin(),
            vatRegistrationNumber = "VAT-MS-1",
        }, Ct))).Id;
        // As of a far date: a cancellation posts on the day the test runs.
        async Task<decimal> Balance(string code) =>
            (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2099-12-31"), Ct))!
                .Rows.SingleOrDefault(r => r.Code == code)?.Balance ?? 0m;
        async Task<decimal> InStore() =>
            (await admin.GetFromJsonAsync<StockBalanceDto>(U($"/api/stock/reports/balance?companyId={id}&asOf=2026-12-31"), Ct))!.Rows
                .Where(r => r.ItemCode == "SUG-W50").Sum(r => r.Qty);

        // 500 bags in the sugar store, and the product the mill sells.
        var bag = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "SUG-W50", name = "White sugar 50 kg", uom = "bag", isStockItem = true }, Ct));
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "SUGAR", name = "Sugar store" }, Ct));
        var received = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-12-01", lines = new[] { new { itemId = bag.Id, qty = 500m, rate = 2_900m, targetWarehouseId = store.Id } },
        }, Ct));
        await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{received.Id}/submit"), null, Ct));
        var white = await OkAsync<MillProductDto>(await admin.PostAsJsonAsync(U("/api/sugar/products"),
            new { companyId = id, code = "PW50", name = "Plantation white, 50 kg", kind = "Sugar", unitKg = 50m, standardCost = 2_900m, itemId = bag.Id, warehouseId = store.Id }, Ct));

        // The buyers: the trading corporation withholds (B2B); the cooperative does not (B2C). A supplier is not allocated sugar.
        var etbc = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = id, name = "Ethiopian Trading Businesses Corporation", type = "Customer", tin = TestData.Tin(), transactionType = "B2B" }, Ct));
        var coop = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = id, name = "Adama Consumers Cooperative", type = "Customer", transactionType = "B2C" }, Ct));
        var supplier = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Bag maker", type = "Supplier" }, Ct));

        object Allocation(params object[] lines) => new { companyId = id, periodFrom = "2026-12-10", periodTo = "2027-01-08", title = "Tahsas 2019", lines };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/sugar/allocations"),
            Allocation(new { buyerId = supplier.Id, channel = "Other", region = "Addis Ababa", productId = white.Id, qty = 10m, price = 3_000m }), Ct)).StatusCode);
        var allocation = await OkAsync<SugarAllocationDto>(await admin.PostAsJsonAsync(U("/api/sugar/allocations"), Allocation(
            new { buyerId = etbc.Id, channel = "Trading", region = "Addis Ababa", productId = white.Id, qty = 300m, price = 3_000m },
            new { buyerId = coop.Id, channel = "Cooperative", region = "Oromia", productId = white.Id, qty = 100m, price = 3_000m }), Ct));
        Assert.StartsWith("ALC-", allocation.Number, StringComparison.Ordinal);
        Assert.Equal((400m, 20m, 1_200_000m), (allocation.Qty, allocation.Tonnes, allocation.Amount));
        var etbcLine = allocation.Lines.Single(l => l.BuyerId == etbc.Id);
        var coopLine = allocation.Lines.Single(l => l.BuyerId == coop.Id);

        object Order(Guid lineId, decimal qty, object payment, Guid? amends = null) => new
        {
            companyId = id, allocationId = allocation.Id, allocationLineId = lineId, date = "2026-12-15", qty, payment, truckPlate = "3-a12345", driver = "Getachew",
            amendedFromId = amends,
        };
        object Cpo(decimal amount, decimal withheld = 0m) => new
        {
            method = "Cpo", reference = "CPO-778812", bank = "CBE", paidOn = "2026-12-14", amount, depositAccount = "1120", withheld,
            withholdingReceipt = withheld > 0m ? "WH-0091" : null,
        };
        var refused = await admin.PostAsJsonAsync(U("/api/sugar/loading-orders"), Order(etbcLine.Id, 10m, Cpo(34_500m)), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode); // the allocation is still a draft
        allocation = await OkAsync<SugarAllocationDto>(await admin.PostAsync(U($"/api/sugar/allocations/{allocation.Id}/submit"), null, Ct));

        // What 200 bags come to: 600,000 before VAT, 90,000 VAT, and 18,000 the corporation withholds.
        var terms = await admin.GetFromJsonAsync<SaleTermsDto>(
            U($"/api/sugar/loading-orders/terms?companyId={id}&allocationId={allocation.Id}&lineId={etbcLine.Id}&qty=200"), Ct);
        Assert.Equal((300m, 15m, 600_000m, 90_000m, 690_000m, 18_000m), (terms!.Available, terms.VatPercent, terms.Net, terms.Vat, terms.Total, terms.SuggestedWithheld));

        // The CPO must come to the order exactly.
        var order = await OkAsync<LoadingOrderDto>(await admin.PostAsJsonAsync(U("/api/sugar/loading-orders"), Order(etbcLine.Id, 200m, Cpo(690_000m, 18_000m)), Ct));
        Assert.Equal((672_000m, false, "3-A12345"), (order.Payable, order.IsPaid, order.TruckPlate));
        var unpaid = await admin.PostAsync(U($"/api/sugar/loading-orders/{order.Id}/submit"), null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, unpaid.StatusCode);
        Assert.Contains("672,000.00", await unpaid.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        order = await OkAsync<LoadingOrderDto>(await admin.PutAsJsonAsync(U($"/api/sugar/loading-orders/{order.Id}"), Order(etbcLine.Id, 200m, Cpo(672_000m, 18_000m)), Ct));
        order = await OkAsync<LoadingOrderDto>(await admin.PostAsync(U($"/api/sugar/loading-orders/{order.Id}/submit"), null, Ct));
        Assert.Equal(("Submitted", true), (order.Status, order.IsPaid));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/sugar/loading-orders"),
            Order(etbcLine.Id, 150m, Cpo(517_500m)), Ct)).StatusCode); // 100 left

        // Accounting invoices it, paid: the bank, the withholding receivable, sales and VAT.
        await DeliverSalesAsync(id);
        order = (await admin.GetFromJsonAsync<LoadingOrderDto>(U($"/api/sugar/loading-orders/{order.Id}"), Ct))!;
        Assert.StartsWith("SINV-", order.InvoiceNumber, StringComparison.Ordinal);
        Assert.Equal((672_000m, 18_000m, 600_000m, 90_000m, 0m), (await Balance("1120"), await Balance("1260"), await Balance("4100"), await Balance("2300"), await Balance("1200")));

        // Two trucks; a third cannot take more than is left.
        object Pass(decimal qty, string truck) => new { companyId = id, loadingOrderId = order.Id, date = "2026-12-15", qty, truckPlate = truck, driver = "Getachew", checkedBy = "Gate 2" };
        var first = await OkAsync<GatePassDto>(await admin.PostAsJsonAsync(U("/api/sugar/gate-passes"), Pass(120m, "3-a12345"), Ct));
        first = await OkAsync<GatePassDto>(await admin.PostAsync(U($"/api/sugar/gate-passes/{first.Id}/submit"), null, Ct));
        Assert.StartsWith("GP-", first.Number, StringComparison.Ordinal);
        Assert.Equal(("3-A12345", 6m, 120m), (first.TruckPlate, first.Tonnes, first.OrderLoaded));
        Assert.NotNull(first.StockEntryNumber);
        Assert.Equal(380m, await InStore());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/sugar/gate-passes"), Pass(100m, "3-B777"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/sugar/loading-orders/{order.Id}/cancel"), null, Ct)).StatusCode); // loaded
        var second = await OkAsync<GatePassDto>(await admin.PostAsJsonAsync(U("/api/sugar/gate-passes"), Pass(80m, "3-B777"), Ct));
        await OkAsync<GatePassDto>(await admin.PostAsync(U($"/api/sugar/gate-passes/{second.Id}/submit"), null, Ct));
        order = (await admin.GetFromJsonAsync<LoadingOrderDto>(U($"/api/sugar/loading-orders/{order.Id}"), Ct))!;
        Assert.Equal((200m, 0m, 2), (order.Loaded, order.Remaining, order.GatePasses.Count));
        Assert.Equal(300m, await InStore());

        // The cooperative pays by transfer, nothing withheld; the order is cancelled before loading: a credit note, and the money is owed back.
        var coopTerms = await admin.GetFromJsonAsync<SaleTermsDto>(
            U($"/api/sugar/loading-orders/terms?companyId={id}&allocationId={allocation.Id}&lineId={coopLine.Id}&qty=50"), Ct);
        Assert.Equal((172_500m, 0m), (coopTerms!.Total, coopTerms.SuggestedWithheld));
        var transfer = new { method = "BankTransfer", reference = "TT-55102", bank = "Awash", paidOn = "2026-12-15", amount = 172_500m, depositAccount = "1120", withheld = 0m };
        var coopOrder = await OkAsync<LoadingOrderDto>(await admin.PostAsJsonAsync(U("/api/sugar/loading-orders"), Order(coopLine.Id, 50m, transfer), Ct));
        coopOrder = await OkAsync<LoadingOrderDto>(await admin.PostAsync(U($"/api/sugar/loading-orders/{coopOrder.Id}/submit"), null, Ct));
        await DeliverSalesAsync(id);
        coopOrder = await OkAsync<LoadingOrderDto>(await admin.PostAsync(U($"/api/sugar/loading-orders/{coopOrder.Id}/cancel"), null, Ct));
        Assert.Equal("Cancelled", coopOrder.Status);
        await DeliverSalesAsync(id);
        coopOrder = (await admin.GetFromJsonAsync<LoadingOrderDto>(U($"/api/sugar/loading-orders/{coopOrder.Id}"), Ct))!;
        Assert.StartsWith("CN-", coopOrder.CreditNoteNumber, StringComparison.Ordinal);
        Assert.Equal((844_500m, 600_000m, 90_000m, -172_500m), (await Balance("1120"), await Balance("4100"), await Balance("2300"), await Balance("1200")));

        // The allocation stands while an order does; the balance came back with the cancelled order.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/sugar/allocations/{allocation.Id}/cancel"), null, Ct)).StatusCode);
        allocation = (await admin.GetFromJsonAsync<SugarAllocationDto>(U($"/api/sugar/allocations/{allocation.Id}"), Ct))!;
        Assert.Equal((200m, 200m, 200m, 1), (allocation.Ordered, allocation.Loaded, allocation.Balance, allocation.Orders));

        // The month by buyer, region and channel.
        var report = (await admin.GetFromJsonAsync<SugarSalesReportDto>(U($"/api/sugar/reports/sugar-sales?companyId={id}&from=2026-12-01&to=2026-12-31"), Ct))!;
        Assert.Equal((10m, 600_000m, 90_000m, 10m), (report.Tonnes, report.Net, report.Vat, report.LoadedTonnes));
        var etbcRow = report.Rows.Single(r => r.BuyerId == etbc.Id);
        Assert.Equal((300m, 200m, 1), (etbcRow.Allocated, etbcRow.Qty, etbcRow.Orders));
        Assert.Equal((100m, 0m), (report.Rows.Single(r => r.BuyerId == coop.Id).Allocated, report.Rows.Single(r => r.BuyerId == coop.Id).Qty));
        Assert.Equal(("Addis Ababa", "Trading"), (report.ByRegion[0].Key, report.ByChannel[0].Key));

        // A truck that came back: the bags return to the store and to the order.
        await OkAsync<GatePassDto>(await admin.PostAsync(U($"/api/sugar/gate-passes/{second.Id}/cancel"), null, Ct));
        order = (await admin.GetFromJsonAsync<LoadingOrderDto>(U($"/api/sugar/loading-orders/{order.Id}"), Ct))!;
        Assert.Equal((120m, 80m, 380m), (order.Loaded, order.Remaining, await InStore()));

        // The cooperative's order corrected under a new number.
        var amended = await OkAsync<LoadingOrderDto>(await admin.PostAsJsonAsync(U("/api/sugar/loading-orders"), Order(coopLine.Id, 40m, transfer, coopOrder.Id), Ct));
        Assert.Equal(coopOrder.Number, amended.AmendedFromNumber);
        Assert.NotEqual(coopOrder.Number, amended.Number);
    }
}
