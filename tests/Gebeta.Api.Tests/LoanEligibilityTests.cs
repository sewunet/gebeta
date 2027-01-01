using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Gebeta.Core.Contracts;
using Gebeta.Microfinance.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>
/// Who may borrow (docs/modules/savings-and-loans.md, "Who may borrow"): the member's particulars, months of membership for the product, the shares a
/// member keeps, no other loan late, and the most loans at once; checked when the application is entered or edited and again when it is approved.
/// </summary>
public class LoanEligibilityTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task RefusedAsync(HttpResponseMessage response, string saying)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{response.StatusCode}: {body}");
        Assert.Contains(saying, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_a_member_who_meets_the_by_laws_applies_and_is_approved()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Gondar Farmers Savings and Credit Cooperative", Ct, "Cooperative");
        var id = company.Id;
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)); // Addis Ababa
        await OkAsync<List<string>>(await admin.PostAsync(U($"/api/microfinance/companies/{id}/accounts"), null, Ct));
        var branch = await OkAsync<CostCenterDto>(await admin.PostAsJsonAsync(U("/api/core/cost-centers"), new { companyId = id, code = "GDR", name = "Gondar" }, Ct));

        // The rules start on: particulars recorded, the shares held, nothing late; no limit on the number of loans until one is set.
        var defaults = await OkAsync<MicrofinanceSettingsDto>(await admin.GetAsync(U($"/api/microfinance/settings?companyId={id}"), Ct));
        Assert.Equal((true, true, (int?)0, (int?)null), (defaults.RequireKyc, defaults.RequireMinimumShares, defaults.MaxDaysInArrears, defaults.MaxOpenLoans));
        var settings = (await admin.GetFromJsonAsync<JsonObject>(U($"/api/microfinance/settings?companyId={id}"), Ct))!;
        settings["shareValue"] = 100m;
        settings["minimumShares"] = 5;
        (await admin.PutAsJsonAsync(U("/api/microfinance/settings"), settings, Ct)).EnsureSuccessStatusCode();
        await admin.LoanRulesAsync(id, requireKyc: true, requireMinimumShares: true, maxDaysInArrears: 0, maxOpenLoans: 2);
        settings = (await admin.GetFromJsonAsync<JsonObject>(U($"/api/microfinance/settings?companyId={id}"), Ct))!;
        settings["eligibility"] = new JsonObject { ["requireKyc"] = true, ["requireMinimumShares"] = true, ["maxDaysInArrears"] = 0, ["maxOpenLoans"] = 0 };
        await RefusedAsync(await admin.PutAsJsonAsync(U("/api/microfinance/settings"), settings, Ct), "1 to 20 loans");

        // The general loan after six months of membership; the emergency loan from the day a member joins.
        async Task<LoanProductDto> Product(string code, int months) => await OkAsync<LoanProductDto>(await admin.PostAsJsonAsync(U("/api/microfinance/loan-products"), new
        {
            companyId = id, code, name = code, annualRate = 0.12m, method = "Flat", minAmount = 1_000m, maxAmount = 50_000m, maxTermMonths = 12, serviceFeeRate = 0m,
            requiredSavingsRate = 0m, guarantorsRequired = 0, minMembershipMonths = months,
        }, Ct));
        var general = await Product("GEN", 6);
        var emergency = await Product("EMG", 0);
        Assert.Equal(6, general.MinMembershipMonths);

        async Task<MemberDto> Member(string first, DateOnly joined, DateOnly? born, bool withId = true) =>
            await OkAsync<MemberDto>(await admin.PostAsJsonAsync(U("/api/microfinance/members"), new
            {
                companyId = id, firstName = first, fatherName = "Kassa", gender = "Female", dateOfBirth = born is { } b ? Iso(b) : null, phone = "0918111222",
                nationalId = withId ? $"FAN-{first.Length}{joined.DayNumber}" : null,
                address = "Gondar, kebele 12", branchId = branch.Id, joinedOn = Iso(joined),
            }, Ct));
        var tigist = await Member("Tigist", today.AddYears(-2), new DateOnly(1988, 3, 9));
        var newcomer = await Member("Meron", today.AddMonths(-3), new DateOnly(1995, 6, 1));
        var noId = await Member("Selam", today.AddYears(-1), null, withId: false);

        Task<HttpResponseMessage> Apply(MemberDto m, LoanProductDto p, DateOnly on, decimal amount = 5_000m) => admin.PostAsJsonAsync(U("/api/microfinance/loans"), new
        {
            memberId = m.Id, productId = p.Id, appliedOn = Iso(on), principal = amount, termMonths = 6, purpose = "Seed and fertiliser for the meher season",
        }, Ct);
        async Task<EligibilityDto> Eligibility(MemberDto m, LoanProductDto p, Guid? loan = null) => await OkAsync<EligibilityDto>(
            await admin.GetAsync(U($"/api/microfinance/members/{m.Id}/eligibility?productId={p.Id}{(loan is { } l ? $"&loanId={l}" : "")}"), Ct));
        async Task Buy(MemberDto m, int shares) => await OkAsync<ShareTransactionDto>(await admin.PostAsJsonAsync(U("/api/microfinance/share-transactions"), new
        {
            memberId = m.Id, kind = "Purchase", date = Iso(today.AddDays(-30)), shares, cashAccountCode = "1110", reference = $"SH-{m.FirstName}",
        }, Ct));

        // Tigist has no shares yet: the checklist says what to buy, and the application is refused until she buys them.
        var check = await Eligibility(tigist, general);
        Assert.False(check.Eligible);
        Assert.Equal(["member", "kyc", "membership", "shares", "arrears", "loans"], check.Checks.Select(c => c.Code));
        Assert.Equal(["shares"], check.Checks.Where(c => !c.Passed).Select(c => c.Code));
        await RefusedAsync(await Apply(tigist, general, today), "buy 5 more");
        await Buy(tigist, 5);
        Assert.True((await Eligibility(tigist, general)).Eligible);

        // Each of the others fails for a reason of their own.
        await Buy(newcomer, 5);
        await Buy(noId, 5);
        await RefusedAsync(await Apply(newcomer, general, today), "lends to members of 6 months");
        await OkAsync<LoanDto>(await Apply(newcomer, emergency, today)); // the emergency loan asks for no months of membership
        await RefusedAsync(await Apply(noId, emergency, today), "Record Selam Kassa's national ID, date of birth");
        Assert.Equal(["kyc"], (await Eligibility(noId, emergency)).Checks.Where(c => !c.Passed).Select(c => c.Code));

        // Tigist's first loan, paid out two months ago and nothing repaid: she is behind, so no second loan until she catches up.
        var first = await OkAsync<LoanDto>(await Apply(tigist, emergency, today.AddDays(-70)));
        await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{first.Id}/approve"), new { on = Iso(today.AddDays(-70)) }, Ct));
        first = await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{first.Id}/disburse"),
            new { on = Iso(today.AddDays(-65)), fromAccountCode = "1110" }, Ct));
        Assert.True(first.DaysInArrears > 30, $"{first.DaysInArrears}");
        await RefusedAsync(await Apply(tigist, general, today), $"{first.Number} is {first.DaysInArrears} days late");
        var late = (await Eligibility(tigist, general)).Checks.Single(c => c.Code == "arrears");
        Assert.False(late.Passed);

        // The committee allows up to 60 days late for now: the application goes in; with two loans open a third one does not.
        await admin.LoanRulesAsync(id, requireKyc: true, requireMinimumShares: true, maxDaysInArrears: 60, maxOpenLoans: 2);
        var second = await OkAsync<LoanDto>(await Apply(tigist, general, today));
        await RefusedAsync(await Apply(tigist, emergency, today, 2_000m), "at most 2 at once");
        Assert.True((await Eligibility(tigist, general, second.Id)).Checks.Single(c => c.Code == "loans").Passed); // the application itself is not counted

        // Editing the application counts the member's other loans only.
        var edited = await OkAsync<LoanDto>(await admin.PutAsJsonAsync(U($"/api/microfinance/loans/{second.Id}"), new
        {
            memberId = tigist.Id, productId = general.Id, appliedOn = Iso(today), principal = 6_000m, termMonths = 6, purpose = "Seed and fertiliser for the meher season",
        }, Ct));
        Assert.Equal(6_000m, edited.Principal);

        // Back to nothing late: the approval checks again, and refuses while the first loan is behind.
        await admin.LoanRulesAsync(id, requireKyc: true, requireMinimumShares: true, maxDaysInArrears: 0, maxOpenLoans: 2);
        await RefusedAsync(await admin.PostAsync(U($"/api/microfinance/loans/{second.Id}/approve"), null, Ct), "brings it up to date");

        // She repays what is overdue; the approval goes through.
        await OkAsync<LoanRepaymentDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{first.Id}/repayments"), new
        {
            on = Iso(today), amount = first.Overdue, cashAccountCode = "1110", reference = "Catch-up after the harvest",
        }, Ct));
        var approved = await OkAsync<LoanDto>(await admin.PostAsync(U($"/api/microfinance/loans/{second.Id}/approve"), null, Ct));
        Assert.Equal("Approved", approved.Status);

        // With the rules off, only an active member is asked for.
        await admin.LoanRulesAsync(id);
        Assert.Equal(["member", "membership"], (await Eligibility(noId, general)).Checks.Select(c => c.Code));
        await OkAsync<LoanDto>(await Apply(noId, emergency, today));
    }
}
