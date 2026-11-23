using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Accounting.Application;
using Gebeta.Accounting.Contracts;
using Gebeta.Application;
using Gebeta.Assets.Contracts;
using Gebeta.Assets.Infrastructure.Persistence;
using Gebeta.Core.Contracts;
using Gebeta.Messaging;
using Gebeta.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Api.Tests;

/// <summary>Fixed assets through the general ledger: monthly depreciation by Ethiopian month, a run cancelled and posted again, a sale at a loss.</summary>
public class AssetsApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>Hands the company's pending asset journals to Accounting, as RabbitMQ would.</summary>
    private async Task DeliverJournalsAsync(Guid companyId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AssetsDbContext>();
        foreach (var message in await db.Set<OutboxMessage>().Where(m => m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            var unitOfWork = inner.ServiceProvider.GetRequiredService<IAccountingUnitOfWork>();
            if (message.ClrType.Contains(nameof(AssetJournalRequested), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<AssetJournalRequested>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<AssetJournalRequestedConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else if (message.ClrType.Contains(nameof(AssetJournalCancelled), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<AssetJournalCancelled>(message.Payload, MessagingModel.Json)!;
                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<AssetJournalCancelledConsumer>().HandleAsync(e, Ct);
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
    public async Task Assets_are_depreciated_month_by_month_into_the_ledger_and_a_sale_takes_them_out_with_the_loss()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Asset Register PLC", Ct);
        var id = company.Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);

        // At cut-over (Sene 30, 2018) the old books held the truck at cost and the generator at cost less 50,000 depreciation.
        var opening = await OkAsync<JournalEntryDto>(await admin.PostAsJsonAsync(U("/api/accounting/opening-balances"), new
        {
            companyId = id, date = "2026-07-07",
            lines = new object[]
            {
                new { accountCode = "1500", debit = 1_320_000m, credit = 0m }, new { accountCode = "1590", debit = 0m, credit = 50_000m },
                new { accountCode = "3100", debit = 0m, credit = 1_270_000m },
            },
        }, Ct));
        Assert.Equal("Opening", opening.Source);

        var vehicles = await OkAsync<AssetCategoryDto>(await admin.PostAsJsonAsync(U("/api/assets/categories"), new
        {
            companyId = id, category = new { code = "veh", name = "Vehicles and generators", method = "StraightLine", usefulLifeMonths = 60, taxClass = "OtherBusinessAssets" },
        }, Ct));
        Assert.Equal(("VEH", "1500", "1590", "6600"), (vehicles.Code, vehicles.AssetAccountCode, vehicles.AccumulatedDepreciationAccountCode, vehicles.DepreciationExpenseAccountCode));

        async Task<AssetDto> Register(object body)
        {
            var draft = await OkAsync<AssetDto>(await admin.PostAsJsonAsync(U("/api/assets/assets"), body, Ct));
            Assert.Equal("Draft", draft.State);
            return await OkAsync<AssetDto>(await admin.PostAsync(U($"/api/assets/assets/{draft.Id}/submit"), null, Ct));
        }

        // A truck in use from Hamle 1, 2018 (20,000 a month), and a generator bought Hamle 2015 with 50,000 already depreciated (70,000 over the 24 months left).
        var truck = await Register(new
        {
            companyId = id, description = "Isuzu FSR truck", categoryId = vehicles.Id, availableForUse = "2026-07-08", cost = 1_200_000m, residualValue = 0m,
            openingAccumulatedDepreciation = 0m, tagNumber = "3-45678 AA", location = "Main depot", custodian = "Transport section",
        });
        var generator = await Register(new
        {
            companyId = id, description = "Perkins 250 kVA generator", categoryId = vehicles.Id, availableForUse = "2023-07-08", cost = 120_000m, residualValue = 0m,
            openingAccumulatedDepreciation = 50_000m, purchaseReference = "OLD-FA-0042",
        });
        // Attachments (invoices, title deeds, photos) can be kept on an asset.
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(U($"/api/attachments?companyId={id}&entityId={truck.Id}"), Ct)).StatusCode);

        var engine = await OkAsync<AssetDto>(await admin.PostAsJsonAsync(U("/api/assets/assets"), new
        {
            companyId = id, description = "Spare engine", categoryId = vehicles.Id, availableForUse = "2026-07-08", cost = 10_000m, residualValue = 0m,
            openingAccumulatedDepreciation = 0m, parentAssetId = truck.Id,
        }, Ct));
        Assert.Equal(truck.Number, engine.ParentAssetNumber);

        var preview = await admin.GetFromJsonAsync<DepreciationRunDto>(U($"/api/assets/depreciation/preview?companyId={id}&date=2026-07-20"), Ct);
        Assert.Equal(("Preview", "Hamle 2018", 22_916.67m), (preview!.Status, preview.Label, preview.Total));
        Assert.Equal([2_916.67m, 20_000m], preview.Lines.Select(l => l.Amount).Order()); // the draft engine is not charged

        Task<HttpResponseMessage> Post(string date) => admin.PostAsJsonAsync(U("/api/assets/depreciation"), new { companyId = id, date }, Ct);
        var hamle = await OkAsync<DepreciationRunDto>(await Post("2026-07-20"));
        Assert.Equal(HttpStatusCode.Conflict, (await Post("2026-07-10")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("2026-09-20")).StatusCode); // Meskerem before Nehase
        var nehase = await OkAsync<DepreciationRunDto>(await Post("2026-09-08"));     // Pagume falls in Nehase
        Assert.Equal(("Nehase 2018", new DateOnly(2026, 9, 10)), (nehase.Label, nehase.End));

        using var stranger = factory.ClientFor("assets.stranger");
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.PostAsJsonAsync(U("/api/assets/depreciation"), new { companyId = id, date = "2026-09-20" }, Ct)).StatusCode);

        // Only the latest month can be cancelled; cancelling reverses its journal.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/assets/depreciation/{hamle.Id}/cancel"), new { reason = "Wrong" }, Ct)).StatusCode);
        await OkAsync<DepreciationRunDto>(await admin.PostAsJsonAsync(U($"/api/assets/depreciation/{nehase.Id}/cancel"), new { reason = "Truck life is 60 months, entered right" }, Ct));
        await DeliverJournalsAsync(id);
        async Task<decimal> Balance(string code) =>
            (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2026-12-31"), Ct))!.Rows.SingleOrDefault(r => r.Code == code)?.Balance ?? 0m;
        Assert.Equal(22_916.67m, await Balance("6600"));

        // Disposing of the truck in Meskerem waits for Nehase's depreciation.
        var sale = new { date = "2026-09-25", method = "Sale", proceeds = 1_100_000m, proceedsAccountCode = "1120", reason = "Sold to Awash Transport" };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/assets/assets/{truck.Id}/dispose"), sale, Ct)).StatusCode);
        await OkAsync<DepreciationRunDto>(await Post("2026-09-08"));
        truck = await OkAsync<AssetDto>(await admin.PostAsJsonAsync(U($"/api/assets/assets/{truck.Id}/dispose"), sale, Ct));
        Assert.Equal(("Disposed", 40_000m, 1_160_000m), (truck.State, truck.AccumulatedDepreciation, truck.BookValue));

        await DeliverJournalsAsync(id);
        Assert.Equal(45_833.34m, await Balance("6600"));
        Assert.Equal(60_000m, await Balance("6950"));                  // sold 1,100,000 against a book value of 1,160,000
        Assert.Equal(120_000m, await Balance("1500"));                 // only the generator is left at cost
        Assert.Equal(-(50_000m + 2 * 2_916.67m), await Balance("1590")); // its depreciation (a credit on the contra account)

        // The generator's schedule: two months posted, then the 22 left, ending at nil.
        generator = (await admin.GetFromJsonAsync<AssetDto>(U($"/api/assets/assets/{generator.Id}"), Ct))!;
        Assert.Equal(2, generator.Schedule!.Count(r => r.Posted));
        Assert.Equal(22, generator.Schedule!.Count(r => !r.Posted));
        Assert.Equal(0m, generator.Schedule![^1].BookValueAfter);

        var register = await admin.GetFromJsonAsync<AssetRegisterDto>(U($"/api/assets/register?companyId={id}"), Ct);
        Assert.Equal((1, 120_000m, 64_166.66m), (register!.Rows.Single().Count, register.Cost, register.BookValue));

        // A depreciated asset cannot be cancelled; a disposed one cannot be disposed of again.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/assets/assets/{generator.Id}/cancel"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/assets/assets/{truck.Id}/dispose"), sale, Ct)).StatusCode);
    }
}
