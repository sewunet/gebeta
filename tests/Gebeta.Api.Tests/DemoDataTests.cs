using System.Net.Http.Json;
using Gebeta.Demo;
using Gebeta.Payroll.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The demo loader (src/Tools/Gebeta.Demo) still loads end to end through today's API, and refuses a second time.</summary>
public class DemoDataTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_demo_company_loads_through_the_api_with_two_submitted_payroll_months()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var api = new Gebeta.Demo.Api(admin);
        var summary = await DemoScript.RunAsync(api, TextWriter.Null);
        Assert.Contains("Abay Food Complex PLC", summary, StringComparison.Ordinal);

        var runs = await admin.GetFromJsonAsync<List<PayrollRunDto>>(new Uri($"/api/payroll/runs?companyId={DemoScript.CompanyId}", UriKind.Relative), Ct);
        Assert.NotNull(runs);
        Assert.Equal(["Submitted", "Submitted"], runs.Select(r => r.Status));
        Assert.All(runs, r => Assert.Equal(12, r.SlipCount));

        var again = await Assert.ThrowsAsync<InvalidOperationException>(() => DemoScript.RunAsync(api, TextWriter.Null));
        Assert.Contains("already", again.Message, StringComparison.Ordinal);
    }
}
