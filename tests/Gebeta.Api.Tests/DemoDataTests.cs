using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Assets.Contracts;
using Gebeta.Demo;
using Gebeta.Payroll.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The demo loader (src/Tools/Gebeta.Demo) still loads end to end through today's API, and refuses a second time.</summary>
public class DemoDataTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_demo_company_loads_through_the_api_with_payroll_assets_requests_and_vat()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var api = new Gebeta.Demo.Api(admin);
        var summary = await DemoScript.RunAsync(api, TextWriter.Null);
        Assert.Contains("Abay Food Complex PLC", summary, StringComparison.Ordinal);

        var runs = await admin.GetFromJsonAsync<List<PayrollRunDto>>(new Uri($"/api/payroll/runs?companyId={DemoScript.CompanyId}", UriKind.Relative), Ct);
        Assert.NotNull(runs);
        Assert.Equal(["Submitted", "Submitted"], runs.Select(r => r.Status));
        Assert.All(runs, r => Assert.Equal(12, r.SlipCount));

        // The register agrees with the opening balances less the pickup sold; depreciation is posted Hamle–Tikimt.
        Uri U(string path) => new(path.Replace("{id}", DemoScript.CompanyId.ToString(), StringComparison.Ordinal), UriKind.Relative);
        var register = await admin.GetFromJsonAsync<AssetRegisterDto>(U("/api/assets/register?companyId={id}"), Ct);
        Assert.Equal((6, 21_300_000m), (register!.Rows.Sum(r => r.Count), register.Cost));
        var depreciation = await admin.GetFromJsonAsync<List<DepreciationRunDto>>(U("/api/assets/depreciation?companyId={id}"), Ct);
        Assert.Equal(["Tikimt 2019", "Meskerem 2019", "Nehase 2018", "Hamle 2018"], depreciation!.Select(r => r.Label));

        var requests = await admin.GetFromJsonAsync<List<MaterialRequestDto>>(U("/api/stock/material-requests?companyId={id}&from=2026-11-01&to=2026-11-30"), Ct);
        Assert.Equal(["AwaitingApproval", "ToFulfil", "PartlyFulfilled"], requests!.Select(r => r.State));
        var plan = Assert.Single((await admin.GetFromJsonAsync<List<SupplyPlanDto>>(U("/api/stock/supply-plans?companyId={id}"), Ct))!);
        Assert.Equal([(6m, false), (4m, true)], plan.Lines.Select(l => (l.RequestedQty, l.OverPlan))); // bearings 6 of 12; belts 4 of 3

        var vat = await admin.GetFromJsonAsync<List<VatClosingDto>>(U("/api/accounting/vat-closings?companyId={id}"), Ct);
        Assert.Equal(4, vat!.Count);
        Assert.Equal("Tikimt 2019", vat[0].Label);
        Assert.DoesNotContain(vat, v => v.Status == "Cancelled");

        var again = await Assert.ThrowsAsync<InvalidOperationException>(() => DemoScript.RunAsync(api, TextWriter.Null));
        Assert.Contains("already", again.Message, StringComparison.Ordinal);
    }
}
