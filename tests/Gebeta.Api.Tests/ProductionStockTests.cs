using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Accounting.Application;
using Gebeta.Application;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Manufacturing.Infrastructure.Persistence;
using Gebeta.Messaging;
using Gebeta.Persistence;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Api.Tests;

/// <summary>A work order through Stock and Accounting: materials into work in progress, operating cost absorbed, production out at cost, variance on closing.</summary>
public class ProductionStockTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>Hands Stock's and Manufacturing's pending journals for the company to Accounting, as RabbitMQ would.</summary>
    private async Task DeliverJournalsAsync(Guid companyId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var stockDb = scope.ServiceProvider.GetRequiredService<StockDbContext>();
        var mfgDb = scope.ServiceProvider.GetRequiredService<ManufacturingDbContext>();
        async Task Post<TEvent, TConsumer>(DbContext db, Func<TEvent, Guid> company) where TConsumer : IIntegrationEventConsumer<TEvent> where TEvent : class
        {
            var name = typeof(TEvent).Name;
            foreach (var message in await db.Set<OutboxMessage>().Where(m => m.ClrType.Contains(name) && m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct))
            {
                var e = JsonSerializer.Deserialize<TEvent>(message.Payload, MessagingModel.Json)!;
                if (company(e) != companyId)
                {
                    continue;
                }

                await using var inner = factory.Services.CreateAsyncScope();
                var unitOfWork = inner.ServiceProvider.GetRequiredService<IAccountingUnitOfWork>();
                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<TConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
                message.ProcessedAt = DateTimeOffset.UtcNow;
            }

            await db.SaveChangesAsync(Ct);
        }

        await Post<StockJournalRequested, StockJournalRequestedConsumer>(stockDb, e => e.CompanyId);
        await Post<StockJournalAdjusted, StockJournalAdjustedConsumer>(stockDb, e => e.CompanyId);
        await Post<ManufacturingJournalRequested, ManufacturingJournalRequestedConsumer>(mfgDb, e => e.CompanyId);
    }

    [Fact]
    public async Task Two_receipts_of_the_whole_order_at_the_same_moment_make_it_once_and_stock_receives_it_once()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Same Moment Production PLC", Ct);
        var id = company.Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);
        async Task<ItemDto> Item(string code, string uom) => await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code, name = code, uom, isStockItem = true }, Ct));
        var cane = await Item("CANE", "t");
        var sugar = await Item("SUGAR", "qt");
        var yard = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "YARD", name = "Yard" }, Ct));
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "FG", name = "Finished goods" }, Ct));
        var receipt = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-11-02", lines = new object[] { new { itemId = cane.Id, qty = 100m, rate = 600m, targetWarehouseId = yard.Id } },
        }, Ct));
        await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{receipt.Id}/submit"), null, Ct));
        var pan = await OkAsync<WorkstationDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/workstations"), new
        {
            companyId = id, code = "PAN", name = "Pan", machines = 1, components = new object[] { new { name = "Operators", kind = "Labour", quantityPerHour = 1m, rate = 100m } },
        }, Ct));
        var bom = await OkAsync<BomDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/boms"), new
        {
            companyId = id, itemId = sugar.Id, quantity = 10m, materials = new[] { new { itemId = cane.Id, qty = 12m } },
            operations = new[] { new { sequence = 10, name = "Boiling", workstationId = pan.Id, minutes = 60m } },
        }, Ct));
        await OkAsync<BomDto>(await admin.PostAsync(U($"/api/manufacturing/boms/{bom.Id}/submit"), null, Ct));
        var order = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"), new { companyId = id, bomId = bom.Id, quantity = 10m, plannedStart = "2026-11-10" }, Ct));
        await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{order.Id}/submit"), null, Ct));
        await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{order.Id}/issue"),
            new { date = "2026-11-10", lines = new[] { new { itemId = cane.Id, qty = 12m, warehouseId = yard.Id } } }, Ct));

        // Two people receive all ten quintals at once: the second waits for the first, then finds nothing left to make.
        Task<HttpResponseMessage> Receive() => admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{order.Id}/receive"), new { date = "2026-11-11", qty = 10m, warehouseId = store.Id }, Ct);
        var results = await Task.WhenAll(Receive(), Receive());
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.BadRequest], results.Select(r => r.StatusCode).Order());

        order = (await admin.GetFromJsonAsync<WorkOrderDto>(U($"/api/manufacturing/work-orders/{order.Id}"), Ct))!;
        Assert.Equal(("Completed", 10m), (order.State, order.ProducedQty));
        Assert.Single(order.Movements!, m => m.Kind == "Receipt");
        var balance = (await admin.GetFromJsonAsync<StockBalanceDto>(U($"/api/stock/reports/balance?companyId={id}&asOf=2026-11-30"), Ct))!.Rows;
        Assert.Equal(10m, balance.Single(r => r.ItemId == sugar.Id).Qty);
    }

    [Fact]
    public async Task Sugar_is_received_at_materials_plus_operating_cost_less_molasses_and_work_in_progress_comes_back_to_zero()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Production Stock PLC", Ct);
        var id = company.Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);
        async Task<ItemDto> Item(string code, string uom) => await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code, name = code, uom, isStockItem = true }, Ct));
        var cane = await Item("CANE", "t");
        var lime = await Item("LIME", "kg");
        var sugar = await Item("SUGAR", "qt");
        var molasses = await Item("MOL", "qt");
        async Task<WarehouseDto> Warehouse(string code) => await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code, name = code }, Ct));
        var yard = await Warehouse("YARD");
        var store = await Warehouse("FG");
        var receipt = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-11-02",
            lines = new object[] { new { itemId = cane.Id, qty = 500m, rate = 600m, targetWarehouseId = yard.Id }, new { itemId = lime.Id, qty = 1_000m, rate = 18m, targetWarehouseId = yard.Id } },
        }, Ct));
        await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{receipt.Id}/submit"), null, Ct));
        // The pan's electricity (600 an hour) is credited back to Utilities on the factory's cost centre; its operators (300) to Overhead Absorbed.
        var factoryCentre = await OkAsync<CostCenterDto>(await admin.PostAsJsonAsync(U("/api/core/cost-centers"), new { companyId = id, code = "FACTORY", name = "Factory" }, Ct));
        var pan = await OkAsync<WorkstationDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/workstations"), new
        {
            companyId = id, code = "PAN", name = "Pan", machines = 1,
            components = new object[]
            {
                new { name = "Electricity", kind = "Electricity", quantityPerHour = 400m, rate = 1.5m, unit = "kWh", accountCode = "6300", costCenterId = factoryCentre.Id },
                new { name = "Operators", kind = "Labour", quantityPerHour = 2m, rate = 150m },
            },
        }, Ct));
        Assert.Equal((900m, "6300", factoryCentre.Id), (pan.HourRate, pan.Components[0].AccountCode, pan.Components[0].CostCenterId));
        var bom = await OkAsync<BomDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/boms"), new
        {
            companyId = id, itemId = sugar.Id, quantity = 10m,
            materials = new[] { new { itemId = cane.Id, qty = 12m }, new { itemId = lime.Id, qty = 20m } },
            operations = new[] { new { sequence = 10, name = "Boiling", workstationId = pan.Id, minutes = 60m } },
            outputs = new[] { new { itemId = molasses.Id, qty = 3m, kind = "ByProduct", rate = 500m } },
        }, Ct));
        await OkAsync<BomDto>(await admin.PostAsync(U($"/api/manufacturing/boms/{bom.Id}/submit"), null, Ct));

        var order = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"), new { companyId = id, bomId = bom.Id, quantity = 100m, plannedStart = "2026-11-10" }, Ct));
        order = await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{order.Id}/submit"), null, Ct));
        Assert.True(order.StockTracked);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{order.Id}/production"), new { qty = 1m }, Ct)).StatusCode); // Stock records it

        // More lime than the yard has: refused, and no draft is left in Stock.
        var before = (await admin.GetFromJsonAsync<List<StockEntryDto>>(U($"/api/stock/entries?companyId={id}&from=2026-11-01&to=2026-11-30"), Ct))!.Count;
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{order.Id}/issue"),
            new { date = "2026-11-10", lines = new[] { new { itemId = lime.Id, qty = 5_000m, warehouseId = yard.Id } } }, Ct)).StatusCode);
        Assert.Equal(before, (await admin.GetFromJsonAsync<List<StockEntryDto>>(U($"/api/stock/entries?companyId={id}&from=2026-11-01&to=2026-11-30"), Ct))!.Count);

        order = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{order.Id}/issue"), new
        {
            date = "2026-11-10", lines = new[] { new { itemId = cane.Id, qty = 120m, warehouseId = yard.Id }, new { itemId = lime.Id, qty = 200m, warehouseId = yard.Id } },
        }, Ct));
        Assert.Equal(75_600m, order.IssuedValue); // 120 t × 600 + 200 kg × 18

        var boiling = order.JobCards.Single();
        var shift = new DateTimeOffset(2026, 11, 10, 6, 0, 0, TimeSpan.FromHours(3));
        await OkAsync<JobCardDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/job-cards/{boiling.Id}/time-logs"),
            new { @operator = "Shift A", from = shift, to = shift.AddHours(10), completedQty = 100m }, Ct));

        order = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{order.Id}/receive"),
            new { date = "2026-11-11", qty = 60m, warehouseId = store.Id }, Ct));
        Assert.Equal((9_000m, 50_760m, 33_840m), (order.AbsorbedOperatingCost, order.ReceivedValue, order.WipBalance)); // 10 h × 900 absorbed; 60% out
        order = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{order.Id}/receive"),
            new { date = "2026-11-12", qty = 40m, warehouseId = store.Id }, Ct));
        Assert.Equal(("Completed", 0m, 0m), (order.State, order.WipBalance, order.VarianceValue));
        Assert.Equal(["Issue", "Overhead", "Overhead", "Receipt", "Receipt"], order.Movements!.Select(m => m.Kind)); // one per account credited

        var balance = (await admin.GetFromJsonAsync<StockBalanceDto>(U($"/api/stock/reports/balance?companyId={id}&asOf=2026-11-30"), Ct))!.Rows;
        var sugarRow = balance.Single(r => r.ItemId == sugar.Id);
        Assert.Equal((100m, 69_600m), (sugarRow.Qty, sugarRow.Value)); // 41,760 + 27,840: 696 a quintal
        Assert.Equal((30m, 15_000m), (balance.Single(r => r.ItemId == molasses.Id).Qty, balance.Single(r => r.ItemId == molasses.Id).Value));

        // A second order closed short: what it did not make is written off as variance.
        var small = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U("/api/manufacturing/work-orders"), new { companyId = id, bomId = bom.Id, quantity = 10m, plannedStart = "2026-11-13" }, Ct));
        await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{small.Id}/submit"), null, Ct));
        await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{small.Id}/issue"),
            new { date = "2026-11-13", lines = new[] { new { itemId = cane.Id, qty = 12m, warehouseId = yard.Id } } }, Ct));
        small = await OkAsync<WorkOrderDto>(await admin.PostAsJsonAsync(U($"/api/manufacturing/work-orders/{small.Id}/receive"),
            new { date = "2026-11-13", qty = 5m, warehouseId = store.Id }, Ct));
        Assert.Equal(3_600m, small.ReceivedValue);
        small = await OkAsync<WorkOrderDto>(await admin.PostAsync(U($"/api/manufacturing/work-orders/{small.Id}/close"), null, Ct));
        Assert.Equal((3_600m, 0m), (small.VarianceValue, small.WipBalance));

        // The general ledger: work in progress back to zero; operating cost absorbed and the variance where they belong. Read as of a
        // far date: closing the order posts on the day the test runs.
        await DeliverJournalsAsync(id);
        var tb = await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2099-12-31"), Ct);
        decimal Balance(string code) => tb!.Rows.SingleOrDefault(r => r.Code == code)?.Balance ?? 0m;
        Assert.Equal(0m, Balance(ProductionAccounts.WorkInProgress));
        Assert.Equal((-3_000m, -6_000m), (Balance(ProductionAccounts.OverheadAbsorbed), Balance("6300"))); // 10 h × 300 operators, 10 h × 600 electricity
        var factoryPl = (await admin.GetFromJsonAsync<ProfitAndLossDto>(
            U($"/api/accounting/reports/profit-and-loss?companyId={id}&from=2026-11-01&to=2026-12-31&costCenterId={factoryCentre.Id}"), Ct))!;
        Assert.Equal(-6_000m, factoryPl.Expenses.Single(r => r.Code == "6300").Amount);
        Assert.Equal(3_600m, Balance(ProductionAccounts.Variance));
        Assert.Equal(318_000m - 75_600m + 84_600m - 7_200m + 3_600m, Balance("1300")); // stock in, materials out, sugar and molasses in
    }
}
