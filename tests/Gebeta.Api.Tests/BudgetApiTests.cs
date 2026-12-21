using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Api.Tests;

/// <summary>An annual budget by Ethiopian fiscal month against what was posted (docs/requirements/competitive-features.md #11).</summary>
public class BudgetApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static string Eth(int year, int month, int day) => new EthiopianDate(year, month, day).ToGregorian().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Budget_against_actual_by_ethiopian_month_and_year_to_date_with_unbudgeted_spending()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Budget PLC", Ct);
        var id = company.Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);
        var plant = await OkAsync<CostCenterDto>(await admin.PostAsJsonAsync(U("/api/core/cost-centers"), new { companyId = id, code = "PLANT", name = "Factory" }, Ct));

        async Task Post(string date, string account, decimal amount, Guid? centre = null)
        {
            var income = account.StartsWith('4');
            var journal = await OkAsync<JournalEntryDto>(await admin.PostAsJsonAsync(U("/api/accounting/journals"), new
            {
                companyId = id, postingDate = date, remark = "Budget test",
                lines = new object[]
                {
                    new { accountCode = income ? "1120" : account, debit = amount, credit = 0m, costCenterId = income ? null : centre },
                    new { accountCode = income ? account : "1120", debit = 0m, credit = amount, costCenterId = income ? centre : null },
                },
            }, Ct));
            await OkAsync<JournalEntryDto>(await admin.PostAsync(U($"/api/accounting/journals/{journal.Id}/submit"), null, Ct));
        }

        // FY 2019 runs Hamle 2018 – Sene 2019; its 4th month is Tikimt.
        var budget = await OkAsync<BudgetDto>(await admin.PostAsJsonAsync(U("/api/accounting/budgets"), new { companyId = id, name = "Approved budget", inYear = Eth(2019, 2, 1) }, Ct));
        Assert.Equal(("FY 2019 E.C.", "Hamle 2018", "Tikimt 2019", "Sene 2019"), (budget.FiscalYear, budget.Periods[0].Label, budget.Periods[3].Label, budget.Periods[11].Label));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/accounting/budgets"), new { companyId = id, name = "Approved budget", inYear = Eth(2019, 5, 1) }, Ct)).StatusCode);

        // Refused: a group account, and an account both company-wide and by cost centre.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/accounting/budgets/{budget.Id}/lines"),
            new { lines = new[] { new { accountCode = "6000", annual = 1m } } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/accounting/budgets/{budget.Id}/lines"), new
        {
            lines = new object[] { new { accountCode = "6300", annual = 12m }, new { accountCode = "6300", costCenterId = plant.Id, annual = 12m } },
        }, Ct)).StatusCode);

        // Rent 540,000 a year (45,000 a month); the factory's electricity by month; sales 1,200,000.
        var electricity = new decimal[] { 10_000, 10_000, 12_000, 12_000, 12_000, 12_000, 12_000, 12_000, 12_000, 12_000, 10_000, 10_000 };
        budget = await OkAsync<BudgetDto>(await admin.PutAsJsonAsync(U($"/api/accounting/budgets/{budget.Id}/lines"), new
        {
            lines = new object[]
            {
                new { accountCode = "6200", annual = 540_000m },
                new { accountCode = "6300", costCenterId = plant.Id, months = electricity },
                new { accountCode = "4100", annual = 1_200_000m },
            },
        }, Ct));
        Assert.Equal(1_876_000m, budget.Total);

        await Post(Eth(2019, 1, 10), "6200", 45_000m);                // Meskerem rent
        await Post(Eth(2019, 2, 5), "6200", 60_000m);                 // Tikimt rent, raised
        await Post(Eth(2019, 2, 6), "6300", 13_000m, plant.Id);       // factory electricity
        await Post(Eth(2019, 2, 7), "6300", 2_000m);                  // office electricity (Main): not the factory's line
        await Post(Eth(2019, 2, 8), "6900", 7_500m);                  // spent with no budget
        await Post(Eth(2019, 2, 9), "4100", 90_000m);

        var report = await OkAsync<BudgetReportDto>(await admin.GetAsync(U($"/api/accounting/budgets/{budget.Id}/report?period=4"), Ct));
        Assert.Equal("Tikimt 2019", report.Period.Label);
        var rent = report.Sections.Single(s => s.Name == "Expenses").Rows.Single(r => r.AccountCode == "6200");
        Assert.Equal((45_000m, 60_000m, 180_000m, 105_000m, -75_000m, 19.4m, false), (rent.BudgetMonth, rent.ActualMonth, rent.BudgetToDate, rent.ActualToDate, rent.Variance, rent.PercentUsed, rent.Over));
        var power = report.Sections.Single(s => s.Name == "Expenses").Rows.Single(r => r.AccountCode == "6300" && !r.Unbudgeted);
        Assert.Equal(("PLANT", 12_000m, 13_000m, 44_000m, 13_000m), (power.CostCenterCode, power.BudgetMonth, power.ActualMonth, power.BudgetToDate, power.ActualToDate));
        var unbudgeted = report.Sections.Single(s => s.Name == "Expenses").Rows.Where(r => r.Unbudgeted).Select(r => (r.AccountCode, r.ActualToDate));
        Assert.Equal([("6300", 2_000m), ("6900", 7_500m)], unbudgeted.OrderBy(r => r.AccountCode)); // office electricity has no company-wide line; 6900 none at all
        var sales = report.Sections.Single(s => s.Name == "Income").Rows.Single();
        Assert.Equal((400_000m, 90_000m, true), (sales.BudgetToDate, sales.ActualToDate, sales.Over)); // income behind budget

        var factoryOnly = await OkAsync<BudgetReportDto>(await admin.GetAsync(U($"/api/accounting/budgets/{budget.Id}/report?period=4&costCenterId={plant.Id}"), Ct));
        Assert.Equal(["6300"], factoryOnly.Sections.SelectMany(s => s.Rows).Where(r => !r.Unbudgeted).Select(r => r.AccountCode));

        // Approval locks the lines until reopened; someone without the approval right cannot approve.
        var (keeper, _, _) = await factory.UserWithAsync(admin, "budget.keeper", id, BudgetPermissions.Read, BudgetPermissions.Create, BudgetPermissions.Edit, BudgetPermissions.Delete);
        using var keeperClient = keeper;
        Assert.Equal(HttpStatusCode.Forbidden, (await keeperClient.PostAsync(U($"/api/accounting/budgets/{budget.Id}/approve"), null, Ct)).StatusCode);
        var approved = await OkAsync<BudgetDto>(await admin.PostAsync(U($"/api/accounting/budgets/{budget.Id}/approve"), null, Ct));
        Assert.Equal(("Approved", GebetaApiFactory.AdminUser), (approved.Status, approved.ApprovedBy));
        Assert.Equal(HttpStatusCode.BadRequest, (await keeperClient.PutAsJsonAsync(U($"/api/accounting/budgets/{budget.Id}/lines"),
            new { lines = new[] { new { accountCode = "6200", annual = 1m } } }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync(U($"/api/accounting/budgets/{budget.Id}"), Ct)).StatusCode);
        Assert.Equal("Draft", (await OkAsync<BudgetDto>(await admin.PostAsync(U($"/api/accounting/budgets/{budget.Id}/reopen"), null, Ct))).Status);
    }
}
