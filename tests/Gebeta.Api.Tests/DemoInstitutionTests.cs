using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Assets.Contracts;
using Gebeta.Demo;
using Gebeta.Microfinance.Contracts;
using Gebeta.Payroll.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>
/// The SACCO and MFI demo (src/Tools/Gebeta.Demo --institution) still loads through today's API. Each is loaded into its own database in real use;
/// here both go into the test database, as two more companies, which their own abbreviations keep apart.
/// </summary>
public class DemoInstitutionTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("sacco", "STS", 6, 3, 0, 3, 36, 0)]
    [InlineData("mfi", "KMF", 10, 5, 4, 4, 60, 1)]
    public async Task A_demo_institution_loads_with_members_loans_staff_payroll_assets_fleet_and_letters(string key, string abbreviation, int staff, int assets, int vehicles,
        int letters, int members, int writtenOff)
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var api = new Gebeta.Demo.Api(admin);
        var summary = await DemoInstitution.LoadAsync(api, TextWriter.Null, key);
        Assert.StartsWith("Loaded ", summary, StringComparison.Ordinal);

        var companies = await admin.GetFromJsonAsync<JsonElement>(new Uri("/api/core/companies", UriKind.Relative), Ct);
        var id = companies.EnumerateArray().Single(c => c.GetProperty("abbreviation").GetString() == abbreviation).GetProperty("id").GetGuid();
        Uri U(string path) => new(path.Replace("{id}", id.ToString(), StringComparison.Ordinal), UriKind.Relative);

        var runs = await admin.GetFromJsonAsync<List<PayrollRunDto>>(U("/api/payroll/runs?companyId={id}"), Ct);
        Assert.NotNull(runs);
        Assert.Equal(["Submitted", "Submitted", "Submitted"], runs.Select(r => r.Status));
        Assert.All(runs, r => Assert.Equal(staff, r.SlipCount));

        var register = await admin.GetFromJsonAsync<AssetRegisterDto>(U("/api/assets/register?companyId={id}"), Ct);
        Assert.Equal(assets, register!.Rows.Sum(r => r.Count));

        var fleet = await admin.GetFromJsonAsync<JsonElement>(U("/api/fleet/vehicles?companyId={id}"), Ct);
        Assert.Equal(vehicles, fleet.GetArrayLength());
        var incoming = await admin.GetFromJsonAsync<JsonElement>(U("/api/letters/incoming?companyId={id}"), Ct);
        Assert.Equal(letters, incoming.GetProperty("total").GetInt32());

        // Rent by month and branch, as journals; everything else comes from the modules.
        var journals = await admin.GetFromJsonAsync<JsonElement>(U("/api/accounting/journals?companyId={id}&from=2026-07-01&to=2026-12-31"), Ct);
        Assert.True(journals.GetArrayLength() >= 5);

        // Members with savings, loans in every state, interest on savings for the first quarter, and the provision.
        var people = await admin.GetFromJsonAsync<List<MemberDto>>(U("/api/microfinance/members?companyId={id}"), Ct);
        Assert.Equal(members, people!.Count);
        Assert.All(people, m => Assert.True(m.Savings > 0));
        var loans = (await admin.GetFromJsonAsync<List<LoanDto>>(U("/api/microfinance/loans?companyId={id}"), Ct))!;
        var states = loans.GroupBy(l => l.Status).ToDictionary(g => g.Key, g => g.Count());
        Assert.True(states["Active"] > members / 3, string.Join(", ", states));
        Assert.Equal((0, 1, 1, 1, 1), (states.GetValueOrDefault("Applied"), states["Appraised"], states["Approved"], states["Cancelled"], states["Rejected"]));
        Assert.All(loans.Where(l => l.Status is "Active" or "Closed" && !l.TakenOn), l => Assert.True(l.AgreementSignedOn is not null && l.ApprovedOn <= l.AgreementSignedOn,
            $"{l.Number} was signed after its approval"));
        Assert.Contains(loans, l => l.CommitteeReference is not null);
        var collections = (await admin.GetFromJsonAsync<CollectionsDto>(U("/api/microfinance/collections?companyId={id}"), Ct))!;
        Assert.True(collections.Due > 0 && collections.Rows.Any(r => r.Reason == "NextDue"), string.Join(", ", collections.Rows.Select(r => r.Reason)));
        Assert.Equal(writtenOff, states.GetValueOrDefault("WrittenOff"));
        Assert.Contains(loans, l => l.AmendedFromId is not null);
        Assert.Contains(loans, l => l.Status == "Active" && l.DaysInArrears > 30);
        var portfolio = await admin.GetFromJsonAsync<PortfolioDto>(U("/api/microfinance/portfolio?companyId={id}"), Ct);
        Assert.True(portfolio!.Outstanding > 0 && portfolio.Required > 0);
        var interest = await admin.GetFromJsonAsync<List<InterestRunDto>>(U("/api/microfinance/interest-runs?companyId={id}"), Ct);
        Assert.Equal(2, interest!.Count);
        Assert.All(interest, r => Assert.InRange(r.Tax, r.Gross * 0.05m - 1m, r.Gross * 0.05m + 1m)); // 5% of each credit, rounded line by line

        // The SACCO's share register taken on, with two purchases since; at the MFI weekly group loans, penalties, a reschedule, a recovery and a fixed deposit.
        var shares = await admin.GetFromJsonAsync<SharesDto>(U("/api/microfinance/shares?companyId={id}"), Ct);
        Assert.Equal(key == "sacco" ? 3_210_000m : 0m, shares!.Capital);
        if (key == "mfi")
        {
            Assert.Contains(loans, l => l.Frequency == "Weekly" && l.Status == "Active");
            Assert.Contains(loans, l => l.PenaltyRepaid > 0);
            Assert.Equal(1, loans.Count(l => l.Reschedules > 0));
            Assert.True(portfolio.Recovered > 0 && portfolio.Rescheduled > 0);
        }

        var texts = await admin.GetFromJsonAsync<List<SmsMessageDto>>(U("/api/microfinance/sms-messages?companyId={id}"), Ct);
        Assert.NotEmpty(texts!);

        var again = await Assert.ThrowsAsync<InvalidOperationException>(() => DemoInstitution.LoadAsync(api, TextWriter.Null, key));
        Assert.Contains("already in this database", again.Message, StringComparison.Ordinal);
    }
}
