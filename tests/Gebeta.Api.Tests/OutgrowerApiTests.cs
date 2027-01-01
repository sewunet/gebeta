using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Accounting.Application;
using Gebeta.Accounting.Contracts;
using Gebeta.Application;
using Gebeta.Core.Contracts;
using Gebeta.Messaging;
using Gebeta.Persistence;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Api.Tests;

/// <summary>
/// Outgrowers (docs/modules/sugar.md): a cooperative and a member farmer with a plot, the factory's tractor work on the plot charged back, a cash advance, two
/// loads with the laboratory's pol, the cutting and haulage, a cane payment run that takes off the services, the levy and the advance, the general ledger,
/// the payment from the bank, the grower's statement, and the run cancelled with everything put back.
/// </summary>
public class OutgrowerApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>Hands the company's pending sugar journals to Accounting, as RabbitMQ would.</summary>
    private async Task DeliverJournalsAsync(Guid companyId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SugarDbContext>();
        foreach (var message in await db.Set<OutboxMessage>().Where(m => m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            var unitOfWork = inner.ServiceProvider.GetRequiredService<IAccountingUnitOfWork>();
            if (message.ClrType.Contains(nameof(SugarJournalRequested), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<SugarJournalRequested>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<SugarJournalRequestedConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else if (message.ClrType.Contains(nameof(SugarJournalCancelled), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<SugarJournalCancelled>(message.Payload, MessagingModel.Json)!;
                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<SugarJournalCancelledConsumer>().HandleAsync(e, Ct);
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
    public async Task A_cooperative_member_is_paid_for_cane_less_services_levy_and_advance_and_the_run_is_posted_paid_and_cancelled()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var id = (await admin.NewCompanyAsync("Wonji Outgrowers Test", Ct)).Id;
        async Task<decimal> Balance(string code) =>
            (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2027-02-28"), Ct))!
                .Rows.SingleOrDefault(r => r.Code == code)?.Balance ?? 0m;

        // The estate, its price for outgrower cane, and the suppliers.
        var campaign = await OkAsync<CampaignDto>(await admin.PostAsJsonAsync(U("/api/sugar/campaigns"),
            new { companyId = id, name = "2019/20", startsOn = "2026-09-11", endsOn = "2027-09-10", isCurrent = true }, Ct));
        var section = await OkAsync<FarmSectionDto>(await admin.PostAsJsonAsync(U("/api/sugar/sections"), new { companyId = id, code = "OG", name = "Outgrower block" }, Ct));
        var variety = await OkAsync<VarietyDto>(await admin.PostAsJsonAsync(U("/api/sugar/varieties"), new { companyId = id, code = "N14", name = "N14" }, Ct));
        var ploughing = await OkAsync<FieldOperationDto>(await admin.PostAsJsonAsync(U("/api/sugar/operations"),
            new { companyId = id, code = "RIP", name = "Ripping", stage = "Cultivation", unit = "Hectare", isMachineWork = true, standardRate = 1_250m }, Ct));
        var tractor = await OkAsync<MachineDto>(await admin.PostAsJsonAsync(U("/api/sugar/machines"),
            new { companyId = id, code = "TR-09", name = "Case Magnum", kind = "Tractor", ratePerHour = 1_250m }, Ct));
        var coopParty = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = id, name = "Wonji Outgrowers Cooperative", type = "Supplier", tin = "0012345678", transactionType = "B2B" }, Ct));
        var farmerParty = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = id, name = "Ayele Bekele", type = "Supplier", transactionType = "B2C" }, Ct));
        var customer = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "A customer", type = "Customer" }, Ct));

        // The growers.
        var coop = await OkAsync<GrowerDto>(await admin.PostAsJsonAsync(U("/api/sugar/growers"), new
        {
            companyId = id, partyId = coopParty.Id, code = "coop", kind = "Cooperative", levyPerTonne = 20m, bankName = "CBE", bankAccount = "1000123456789",
        }, Ct));
        Assert.Equal(("COOP", "0012345678", true), (coop.Code, coop.Tin, coop.IsSubjectToWithholding));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/sugar/growers"),
            new { companyId = id, partyId = customer.Id, code = "C1", kind = "Individual" }, Ct)).StatusCode); // a customer is not paid
        var farmer = await OkAsync<GrowerDto>(await admin.PostAsJsonAsync(U("/api/sugar/growers"), new
        {
            companyId = id, partyId = farmerParty.Id, code = "OG-014", kind = "Individual", cooperativeId = coop.Id, contractNumber = "OG-2019-014", landHa = 4.5m,
            village = "Wonji Gefersa", bankName = "CBE", bankAccount = "1000987654321",
        }, Ct));
        Assert.Equal(("Wonji Outgrowers Cooperative", false), (farmer.CooperativeName, farmer.IsSubjectToWithholding)); // a farmer (B2C): not withheld on
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/sugar/growers"),
            new { companyId = id, partyId = farmerParty.Id, code = "OG-015", kind = "Individual" }, Ct)).StatusCode); // already a grower

        // The farmer's plot, planted.
        var plot = await OkAsync<CaneFieldDto>(await admin.PostAsJsonAsync(U("/api/sugar/fields"), new
        {
            companyId = id, field = new { number = "og-7", sectionId = section.Id, grossHa = 5m, netHa = 4.5m, irrigation = "Furrow", village = "Wonji Gefersa", growerId = farmer.Id },
        }, Ct));
        plot = await OkAsync<CaneFieldDto>(await admin.PostAsJsonAsync(U($"/api/sugar/fields/{plot.Id}/plant"),
            new { varietyId = variety.Id, plantedOn = "2025-03-01", estimatedTch = 120m }, Ct));
        Assert.Equal(("Ayele Bekele", 1), (plot.GrowerName, (await admin.GetFromJsonAsync<GrowerDto>(U($"/api/sugar/growers/{farmer.Id}"), Ct))!.Plots));

        // The factory's tractor rips the plot: 4 hours at 1,250, charged to the farmer.
        var card = await OkAsync<FieldJobCardDto>(await admin.PostAsJsonAsync(U("/api/sugar/job-cards"), new
        {
            companyId = id, fieldId = plot.Id, operationId = ploughing.Id, date = "2026-10-05", quantity = 4m, machineId = tractor.Id, meterStart = 100m, meterEnd = 104m,
            fuelLitres = 0m,
        }, Ct));
        card = await OkAsync<FieldJobCardDto>(await admin.PostAsync(U($"/api/sugar/job-cards/{card.Id}/submit"), null, Ct));
        Assert.Equal((farmer.Id, true, 5_000m), (card.GrowerId, card.ChargeToGrower, card.TotalCost));

        // A cash advance before the harvest.
        var advance = await OkAsync<GrowerAdvanceDto>(await admin.PostAsJsonAsync(U("/api/sugar/advances"), new
        {
            companyId = id, growerId = farmer.Id, date = "2026-10-01", kind = "Cash", description = "Advance for weeding", amount = 10_000m, paidFromAccount = "1110",
        }, Ct));
        Assert.StartsWith("GAD-", advance.Number, StringComparison.Ordinal);
        advance = await OkAsync<GrowerAdvanceDto>(await admin.PostAsync(U($"/api/sugar/advances/{advance.Id}/submit"), null, Ct));

        // Two loads: the first cut and hauled by the factory at 13.5 pol, the second only hauled at 11 pol (given later by the laboratory).
        async Task<WeighbridgeTicketDto> Weigh(object body)
        {
            var draft = await OkAsync<WeighbridgeTicketDto>(await admin.PostAsJsonAsync(U("/api/sugar/tickets"), body, Ct));
            return await OkAsync<WeighbridgeTicketDto>(await admin.PostAsync(U($"/api/sugar/tickets/{draft.Id}/submit"), null, Ct));
        }

        var first = await Weigh(new
        {
            companyId = id, fieldId = plot.Id, weighedAt = "2026-12-20T09:00:00+03:00", method = "BurntManual", burntAt = "2026-12-20T00:00:00+03:00", truckPlate = "3-A5555",
            grossKg = 32_400m, tareKg = 12_150m, factoryCut = true, factoryHauled = true, pol = 13.5m,
        });
        var second = await Weigh(new
        {
            companyId = id, fieldId = plot.Id, weighedAt = "2026-12-21T09:00:00+03:00", method = "GreenManual", truckPlate = "3-A5555", grossKg = 30_000m, tareKg = 12_000m,
            factoryHauled = true,
        });
        Assert.Equal((farmer.Id, 20.25m, true), (first.GrowerId, first.NetTonnes, first.FactoryCut));
        second = await OkAsync<WeighbridgeTicketDto>(await admin.PostAsJsonAsync(U($"/api/sugar/tickets/{second.Id}/pol"), new { pol = 11m }, Ct));
        Assert.Equal(11m, second.Pol);

        // A run needs the campaign's cane price.
        var runBody = new { companyId = id, campaignId = campaign.Id, periodTo = "2026-12-31", date = "2027-01-05" };
        var refused = await admin.PostAsJsonAsync(U("/api/sugar/payment-runs"), runBody, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("no cane price", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await OkAsync<CanePriceDto>(await admin.PostAsJsonAsync(U("/api/sugar/prices"), new
        {
            companyId = id, campaignId = campaign.Id, effectiveFrom = "2026-09-11", pricePerTonne = 1_200m, basePol = 12m, premiumPerPoint = 30m, deductionPerPoint = 40m,
            cuttingPerTonne = 150m, haulagePerTonne = 100m,
        }, Ct));

        var run = await OkAsync<CanePaymentRunDto>(await admin.PostAsJsonAsync(U("/api/sugar/payment-runs"), runBody, Ct));
        var line = Assert.Single(run.Lines);
        Assert.Equal((38.25m, 45_900m, 191.25m, 46_091.25m), (line.Tonnes, line.CaneValue, line.Quality, line.Gross));
        Assert.Equal((3_037.50m, 3_825m, 5_000m, 765m, 0m), (line.Cutting, line.Haulage, line.Services, line.Levy, line.Withholding));
        Assert.Equal((10_000m, 23_463.75m, "Ayele Bekele"), (line.AdvancesRecovered, line.Net, line.PayTo));
        run = await OkAsync<CanePaymentRunDto>(await admin.PostAsync(U($"/api/sugar/payment-runs/{run.Id}/submit"), null, Ct));
        Assert.StartsWith("CPR-", run.Number, StringComparison.Ordinal);

        // Paid loads and charged services stay until the run is cancelled; a second run finds nothing to pay.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/sugar/tickets/{first.Id}/cancel"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/sugar/job-cards/{card.Id}/cancel"), null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/sugar/tickets/{second.Id}/pol"), new { pol = 12m }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/sugar/payment-runs"), runBody, Ct)).StatusCode);
        farmer = (await admin.GetFromJsonAsync<GrowerDto>(U($"/api/sugar/growers/{farmer.Id}"), Ct))!;
        Assert.Equal((0m, 23_463.75m), (farmer.AdvanceBalance, farmer.Unpaid));

        // The ledger: the cane to production, the services and the levy, the advance recovered, the net payable.
        await DeliverJournalsAsync(id);
        Assert.Equal(46_091.25m, await Balance("1350"));
        Assert.Equal(0m, await Balance("1200"));      // the advance paid out and recovered
        Assert.Equal(-10_000m, await Balance("1110"));
        Assert.Equal(11_862.50m, await Balance("4200")); // income and liabilities show on their credit side
        Assert.Equal(24_228.75m, await Balance("2100")); // the net and the levy

        // The money leaves the bank.
        run = await OkAsync<CanePaymentRunDto>(await admin.PostAsJsonAsync(U($"/api/sugar/payment-runs/{run.Id}/pay"),
            new { paidOn = "2027-01-06", account = "1120", reference = "CBE batch 7781" }, Ct));
        Assert.Equal("2027-01-06", run.PaidOn!.Value.ToString("yyyy-MM-dd", null));
        await DeliverJournalsAsync(id);
        Assert.Equal((765m, -23_463.75m), (await Balance("2100"), await Balance("1120")));

        // The farmer's statement: the advance, the loads, the run and the payment.
        var statement = (await admin.GetFromJsonAsync<GrowerStatementDto>(U($"/api/sugar/growers/{farmer.Id}/statement?from=2026-09-11&to=2027-01-31"), Ct))!;
        Assert.Equal(["Advance", "Cane", "Cane", "Payment", "Paid"], statement.Lines.Select(l => l.Kind));
        Assert.Equal([-10_000m, -10_000m, -10_000m, 23_463.75m, 0m], statement.Lines.Select(l => l.Owed));
        Assert.Equal((38.25m, 46_091.25m, 12_627.50m, 23_463.75m, 0m), (statement.Tonnes, statement.Gross, statement.Deductions, statement.Paid, statement.Owed));

        // Cancelled: the loads are unpaid again, the advance is owed again and both journals are reversed.
        run = await OkAsync<CanePaymentRunDto>(await admin.PostAsync(U($"/api/sugar/payment-runs/{run.Id}/cancel"), null, Ct));
        Assert.Equal("Cancelled", run.Status);
        Assert.Null((await admin.GetFromJsonAsync<WeighbridgeTicketDto>(U($"/api/sugar/tickets/{first.Id}"), Ct))!.PaymentRunId);
        Assert.Equal(10_000m, (await admin.GetFromJsonAsync<GrowerAdvanceDto>(U($"/api/sugar/advances/{advance.Id}"), Ct))!.Balance);
        await DeliverJournalsAsync(id);
        Assert.Equal((0m, 0m, 0m, 10_000m), (await Balance("1350"), await Balance("2100"), await Balance("1120"), await Balance("1200")));
    }
}
