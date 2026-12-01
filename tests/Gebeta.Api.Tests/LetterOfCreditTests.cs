using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Accounting.Application;
using Gebeta.Accounting.Contracts;
using Gebeta.Buying.Contracts;
using Gebeta.Buying.Infrastructure.Persistence;
using Gebeta.Core.Contracts;
using Gebeta.Messaging;
using Gebeta.Persistence;
using Gebeta.Stock.Application;
using Gebeta.Stock.Contracts;
using Gebeta.Stock.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Api.Tests;

/// <summary>
/// An import through a letter of credit: costs posted as they are paid (duty, freight and the rest into Goods in Transit; import VAT and the customs withholding
/// as taxes to claim; the margin as a deposit), the CIF value worked out, and closing the LC on the goods received moves the costs into their stock value.
/// </summary>
public class LetterOfCreditTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>Hands Buying's messages to Accounting (journals) and Stock (the landed cost), as RabbitMQ would.</summary>
    private async Task DeliverAsync(Guid companyId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BuyingDbContext>();
        foreach (var message in await db.Set<OutboxMessage>().Where(m => m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            if (message.ClrType.Contains(nameof(BuyingJournalRequested), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<BuyingJournalRequested>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                var accounting = inner.ServiceProvider.GetRequiredService<IAccountingUnitOfWork>();
                await using var transaction = await accounting.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<BuyingJournalRequestedConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else if (message.ClrType.Contains(nameof(BuyingJournalCancelled), StringComparison.Ordinal))
            {
                var accounting = inner.ServiceProvider.GetRequiredService<IAccountingUnitOfWork>();
                await using var transaction = await accounting.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<BuyingJournalCancelledConsumer>()
                    .HandleAsync(JsonSerializer.Deserialize<BuyingJournalCancelled>(message.Payload, MessagingModel.Json)!, Ct);
                await transaction.CommitAsync(Ct);
            }
            else if (message.ClrType.Contains(nameof(ImportLandedCostRequested), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<ImportLandedCostRequested>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                var stock = inner.ServiceProvider.GetRequiredService<IStockUnitOfWork>();
                await using var transaction = await stock.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<ImportLandedCostRequestedConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else
            {
                continue;
            }

            message.ProcessedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(Ct);

        // Stock's own journals (the receipt and the landed cost) go to Accounting as well.
        var stockDb = scope.ServiceProvider.GetRequiredService<Gebeta.Stock.Infrastructure.Persistence.StockDbContext>();
        foreach (var message in await stockDb.Set<OutboxMessage>().Where(m => m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            var accounting = inner.ServiceProvider.GetRequiredService<IAccountingUnitOfWork>();
            if (message.ClrType.Contains(nameof(StockJournalRequested), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<StockJournalRequested>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                await using var transaction = await accounting.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<StockJournalRequestedConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else if (message.ClrType.Contains(nameof(StockJournalAdjusted), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<StockJournalAdjusted>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                await using var transaction = await accounting.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<StockJournalAdjustedConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else
            {
                continue;
            }

            message.ProcessedAt = DateTimeOffset.UtcNow;
        }

        await stockDb.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task Import_costs_wait_in_goods_in_transit_and_closing_the_lc_puts_them_into_the_stock_value()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Importer PLC", Ct);
        var id = company.Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);
        var supplier = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Shandong Machinery Co.", type = "Supplier" }, Ct));
        var pump = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "PUMP", name = "Water pump", uom = "pcs", isStockItem = true }, Ct));
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "STORE", name = "Store" }, Ct));

        // 10 pumps at 57,500 birr: USD 10,000 at 57.5.
        var order = await OkAsync<PurchaseOrderDto>(await admin.PostAsJsonAsync(U("/api/buying/purchase-orders"), new
        {
            companyId = id, supplierId = supplier.Id, orderDate = "2026-10-01", requiredBy = "2026-11-30",
            lines = new[] { new { itemId = pump.Id, qty = 10m, rate = 57_500m, warehouseId = store.Id } },
        }, Ct));
        order = await OkAsync<PurchaseOrderDto>(await admin.PostAsync(U($"/api/buying/purchase-orders/{order.Id}/submit"), null, Ct));

        // Only a company set up as an importer opens letters of credit.
        var notYet = await admin.PostAsJsonAsync(U("/api/buying/letters-of-credit"), new
        {
            number = "CBE/LC/2019/0458", orderId = order.Id, bank = "Commercial Bank of Ethiopia", openingDate = "2026-10-02", currency = "USD", foreignAmount = 10_000m, exchangeRate = 57.5m,
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, notYet.StatusCode);
        Assert.Contains("importer", await notYet.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.True((await OkAsync<CompanyDto>(await admin.PutAsJsonAsync(U($"/api/core/companies/{id}"), new { name = company.Name, isImporter = true }, Ct))).IsImporter);

        var lc = await OkAsync<LetterOfCreditDto>(await admin.PostAsJsonAsync(U("/api/buying/letters-of-credit"), new
        {
            number = "CBE/LC/2019/0458", orderId = order.Id, bank = "Commercial Bank of Ethiopia", openingDate = "2026-10-02", expiryDate = "2027-01-31",
            currency = "usd", foreignAmount = 10_000m, exchangeRate = 57.5m,
        }, Ct));
        Assert.Equal(("USD", 575_000m, "Open"), (lc.Currency, lc.FobValue, lc.Status));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/buying/letters-of-credit"), new
        {
            number = "CBE/LC/2019/0459", orderId = order.Id, bank = "Commercial Bank of Ethiopia", openingDate = "2026-10-02", currency = "USD", foreignAmount = 1m, exchangeRate = 1m,
        }, Ct)).StatusCode); // one LC pays one order

        async Task<LetterOfCreditDto> Cost(string kind, decimal amount, string date = "2026-10-20") =>
            await OkAsync<LetterOfCreditDto>(await admin.PostAsJsonAsync(U($"/api/buying/letters-of-credit/{lc.Id}/costs"),
                new { date, kind, amount, paidFromAccountCode = "1120", reference = $"{kind} receipt" }, Ct));
        await Cost("Margin", 100_000m, "2026-10-02");
        await Cost("BankCharges", 2_000m, "2026-10-02");
        await Cost("Freight", 50_000m);
        await Cost("Insurance", 5_000m);
        await Cost("CustomsDuty", 31_500m, "2026-11-10");   // 5% of CIF 630,000
        await Cost("ImportVat", 40_000m, "2026-11-10");
        await Cost("CustomsWithholding", 18_900m, "2026-11-10"); // 3% of CIF
        var wrong = await Cost("InlandTransport", 99_999m, "2026-11-11");
        lc = await OkAsync<LetterOfCreditDto>(await admin.DeleteAsync(U($"/api/buying/letters-of-credit/{lc.Id}/costs/{wrong.Costs.Single(c => c.Amount == 99_999m).Id}"), Ct));
        lc = await Cost("InlandTransport", 12_000m, "2026-11-11");
        Assert.Equal((630_000m, 100_500m, 675_500m, 58_900m, 100_000m), (lc.CifValue, lc.LandedCosts, lc.LandedValue, lc.RecoverableTaxes, lc.MarginDeposited));

        // The pumps arrive; closing the LC on that receipt puts 100,500 of costs onto it.
        var receipt = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = "2026-11-12", partyId = supplier.Id, reference = order.Number,
            lines = new[] { new { itemId = pump.Id, qty = 10m, rate = 57_500m, targetWarehouseId = store.Id } },
        }, Ct));
        await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{receipt.Id}/submit"), null, Ct));
        lc = await OkAsync<LetterOfCreditDto>(await admin.PostAsJsonAsync(U($"/api/buying/letters-of-credit/{lc.Id}/close"), new { receiptId = receipt.Id, date = "2026-11-12" }, Ct));
        Assert.Equal("Closed", lc.Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/buying/letters-of-credit/{lc.Id}/costs"),
            new { date = "2026-11-13", kind = "Other", amount = 1m, paidFromAccountCode = "1120" }, Ct)).StatusCode);

        await DeliverAsync(id);
        Assert.Equal(675_500m, (await admin.GetFromJsonAsync<StockEntryDto>(U($"/api/stock/entries/{receipt.Id}"), Ct))!.TotalValue);

        var tb = (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2026-12-31"), Ct))!;
        decimal Balance(string code) => tb.Rows.SingleOrDefault(r => r.Code == code)?.Balance ?? 0m;
        Assert.Equal((0m, 40_000m, 18_900m, 100_000m), (Balance("1360"), Balance("1250"), Balance("1260"), Balance("1365")));
        Assert.Equal(-259_400m, Balance("1120")); // every cost paid from the bank
    }
}
