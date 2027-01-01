using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Microfinance.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>
/// A loan's appraisal and decision (docs/modules/savings-and-loans.md, "Appraisal and approval"): the officer appraises the member's income and obligations,
/// someone else approves for at most the amount recommended, the committee's resolution from the threshold, rejection and amendment, and the signed agreement
/// before the payout.
/// </summary>
public class LoanApprovalTests(GebetaApiFactory factory)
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

    /// <summary>What an instalment of <paramref name="monthly"/> repays over <paramref name="months"/> at <paramref name="annualRate"/> on the declining balance.</summary>
    private static decimal Annuity(decimal monthly, decimal annualRate, int months) =>
        monthly * (decimal)((1d - Math.Pow(1d + (double)(annualRate / 12m), -months)) / (double)(annualRate / 12m));

    [Fact]
    public async Task An_application_is_appraised_then_decided_by_someone_else_and_signed_before_it_is_paid_out()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Tana Teachers Savings and Credit Cooperative", Ct, "Cooperative");
        var id = company.Id;
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)); // Addis Ababa
        var day0 = today.AddDays(-60);
        await OkAsync<List<string>>(await admin.PostAsync(U($"/api/microfinance/companies/{id}/accounts"), null, Ct));
        var branch = await OkAsync<CostCenterDto>(await admin.PostAsJsonAsync(U("/api/core/cost-centers"), new { companyId = id, code = "BDR", name = "Bahir Dar" }, Ct));

        // The rules start on: appraisal first, someone else decides, the agreement before the payout; no committee threshold until one is set.
        var defaults = await OkAsync<MicrofinanceSettingsDto>(await admin.GetAsync(U($"/api/microfinance/settings?companyId={id}"), Ct));
        Assert.Equal((true, false, (decimal?)null, true), (defaults.RequireAppraisal, defaults.AllowSelfApproval, defaults.CommitteeThreshold, defaults.RequireSignedAgreement));
        await admin.LoanRulesAsync(id, requireAppraisal: true, allowSelfApproval: false, committeeThreshold: 50_000m, requireSignedAgreement: true);
        var rules = await OkAsync<MicrofinanceSettingsDto>(await admin.GetAsync(U($"/api/microfinance/settings?companyId={id}"), Ct));
        Assert.Equal(50_000m, rules.CommitteeThreshold);

        var compulsory = await OkAsync<SavingsProductDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-products"), new
        {
            companyId = id, code = "CMP", name = "Compulsory savings", kind = "Compulsory", annualRate = 0.07m, minimumBalance = 0m,
        }, Ct));
        var product = await OkAsync<LoanProductDto>(await admin.PostAsJsonAsync(U("/api/microfinance/loan-products"), new
        {
            companyId = id, code = "GEN", name = "General loan", annualRate = 0.18m, method = "DecliningBalance", minAmount = 1_000m, maxAmount = 300_000m,
            maxTermMonths = 36, serviceFeeRate = 0.02m, requiredSavingsRate = 0.25m, guarantorsRequired = 0, maxDebtServiceRatio = 0.40m,
        }, Ct));
        Assert.Equal(0.40m, product.MaxDebtServiceRatio);

        async Task<MemberDto> Member(string first) => await OkAsync<MemberDto>(await admin.PostAsJsonAsync(U("/api/microfinance/members"), new
        {
            companyId = id, firstName = first, fatherName = "Alemu", gender = "Female", phone = "0918000222", branchId = branch.Id, joinedOn = Iso(day0),
            employer = "Bahir Dar Teachers College",
        }, Ct));
        var almaz = await Member("Almaz");
        var hana = await Member("Hana");
        var savings = await OkAsync<SavingsAccountDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-accounts"),
            new { memberId = almaz.Id, productId = compulsory.Id, openedOn = Iso(day0) }, Ct));
        await OkAsync<SavingsTransactionDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-transactions"), new
        {
            accountId = savings.Id, kind = "Deposit", date = Iso(day0.AddDays(1)), amount = 30_000m, cashAccountCode = "1110", reference = "R-1",
        }, Ct));

        // The loan officer applies and appraises; the credit manager decides and pays out.
        var (officer, officerMe, _) = await factory.UserWithAsync(admin, "tana.loan.officer", id, MicrofinancePermissions.LoansRead, MicrofinancePermissions.LoansCreate,
            MicrofinancePermissions.LoansAppraise);
        using var officerClient = officer;
        var (manager, _, _) = await factory.UserWithAsync(admin, "tana.credit.manager", id, MicrofinancePermissions.LoansRead, MicrofinancePermissions.LoansApprove,
            MicrofinancePermissions.LoansDisburse);
        using var managerClient = manager;
        Task<HttpResponseMessage> Apply(HttpClient by, MemberDto member, decimal amount, int months, Guid? amends = null) => by.PostAsJsonAsync(U("/api/microfinance/loans"), new
        {
            memberId = member.Id, productId = product.Id, appliedOn = Iso(today.AddDays(-2)), principal = amount, termMonths = months, purpose = "A roof for the house",
            amendedFromId = amends,
        }, Ct);
        Task<HttpResponseMessage> Appraise(HttpClient by, LoanDto loan, decimal income, decimal obligations, decimal? recommended = null) =>
            by.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/appraise"), new { monthlyIncome = income, otherObligations = obligations, recommendedAmount = recommended,
                notes = "Salary slip of the college seen" }, Ct);
        Task<HttpResponseMessage> Approve(HttpClient by, LoanDto loan, object? body = null) => body is null
            ? by.PostAsync(U($"/api/microfinance/loans/{loan.Id}/approve"), null, Ct)
            : by.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/approve"), body, Ct);

        // 1. The first loan. It is not decided before it is appraised.
        var first = await OkAsync<LoanDto>(await Apply(officerClient, almaz, 20_000m, 12));
        Assert.Equal(("Applied", 20_000m, officerMe.Username, true), (first.Status, first.RequestedAmount, first.EnteredBy, first.Rules.RequireAppraisal));
        await RefusedAsync(await Approve(managerClient, first), "not appraised");

        // The preview: income 15,000 and 1,000 of rent; 40% of the income may go to repayments, so 5,000 is left for this loan, which repays about 54,500
        // over 12 months at 18%; the savings cover 120,000 (a quarter of the loan) and the product lends up to 300,000.
        await RefusedAsync(await officerClient.GetAsync(U($"/api/microfinance/loans/{first.Id}/appraisal?income=0"), Ct), "monthly income");
        var preview = await OkAsync<AppraisalPreviewDto>(await officerClient.GetAsync(U($"/api/microfinance/loans/{first.Id}/appraisal?income=15000&obligations=1000"), Ct));
        Assert.Equal((0m, 5_000m, 120_000m, 300_000m), (preview.ExistingInstalments, preview.AffordableInstalment, preview.MaxBySavings, preview.MaxByProduct));
        Assert.Equal(Math.Floor(Annuity(5_000m, 0.18m, 12)), preview.MaxEligible);
        Assert.Equal(preview.MaxByAffordability, preview.MaxEligible);
        Assert.InRange(preview.ProposedInstalment, 1_833m, 1_834m); // 20,000 over 12 months at 1.5% a month
        Assert.Equal(Math.Round((1_000m + preview.ProposedInstalment) / 15_000m, 4), preview.DebtServiceRatio);

        first = await OkAsync<LoanDto>(await Appraise(officerClient, first, 15_000m, 1_000m));
        Assert.Equal(("Appraised", 20_000m, preview.MaxEligible, preview.DebtServiceRatio, officerMe.Username),
            (first.Status, first.Appraisal!.RecommendedAmount, first.Appraisal.MaxEligibleAmount, first.Appraisal.DebtServiceRatio, first.Appraisal.AppraisedBy));
        Assert.Equal(HttpStatusCode.Forbidden, (await Approve(officerClient, first)).StatusCode); // approving is another right

        // The manager approves no more than recommended, at an agreed rate; the payout waits for the signed agreement.
        await RefusedAsync(await Approve(managerClient, first, new { amount = 25_000m }), "20,000.00");
        first = await OkAsync<LoanDto>(await Approve(managerClient, first, new { annualRate = 0.17m, note = "Teacher with 12 years of service" }));
        Assert.Equal(("Approved", 20_000m, 0.17m, Iso(today), (string?)null), (first.Status, first.Principal, first.AnnualRate, Iso(first.ApprovedOn!.Value), first.CommitteeReference));
        await RefusedAsync(await managerClient.PostAsJsonAsync(U($"/api/microfinance/loans/{first.Id}/disburse"), new { on = Iso(today), fromAccountCode = "1110" }, Ct),
            "agreement");
        await RefusedAsync(await officerClient.PostAsJsonAsync(U($"/api/microfinance/loans/{first.Id}/agreement"), new { signedOn = Iso(today.AddDays(1)) }, Ct), "future");
        first = await OkAsync<LoanDto>(await officerClient.PostAsJsonAsync(U($"/api/microfinance/loans/{first.Id}/agreement"),
            new { signedOn = Iso(today), reference = "AGR-0001" }, Ct));
        Assert.Equal(("AGR-0001", Iso(today)), (first.AgreementReference, Iso(first.AgreementSignedOn!.Value)));
        first = await OkAsync<LoanDto>(await managerClient.PostAsJsonAsync(U($"/api/microfinance/loans/{first.Id}/disburse"), new { on = Iso(today), fromAccountCode = "1110" }, Ct));
        Assert.Equal("Active", first.Status);

        // 2. A second loan: the first one's instalment now counts against the income, and from 50,000 the committee decides.
        var second = await OkAsync<LoanDto>(await Apply(officerClient, almaz, 80_000m, 24));
        preview = await OkAsync<AppraisalPreviewDto>(await officerClient.GetAsync(U($"/api/microfinance/loans/{second.Id}/appraisal?income=15000&obligations=1000"), Ct));
        var instalment = first.Schedule[0].Total;
        Assert.Equal(instalment, preview.ExistingInstalments);
        Assert.Equal(first.Number, Assert.Single(preview.OtherLoans).Number);
        Assert.Equal(5_000m - instalment, preview.AffordableInstalment);
        Assert.True(preview.MaxEligible < 80_000m, $"{preview.MaxEligible}");
        await RefusedAsync(await Appraise(officerClient, second, 15_000m, 1_000m, 80_000m), "Recommend");
        second = await OkAsync<LoanDto>(await Appraise(officerClient, second, 15_000m, 1_000m, 60_000m));
        Assert.Equal((60_000m, instalment), (second.Appraisal!.RecommendedAmount, second.Appraisal.ExistingInstalments));
        await RefusedAsync(await Approve(managerClient, second), "credit committee");
        second = await OkAsync<LoanDto>(await Approve(managerClient, second, new { committeeReference = "CC 14/2019" }));
        Assert.Equal(("Approved", 60_000m, 1_200m, 80_000m, "CC 14/2019"), (second.Status, second.Principal, second.ServiceFee, second.RequestedAmount, second.CommitteeReference));

        // 3. Hana has no savings: she can borrow nothing, so the appraisal says to reject; rejected with the reason, then applied for again.
        var third = await OkAsync<LoanDto>(await Apply(officerClient, hana, 10_000m, 12));
        await RefusedAsync(await Appraise(officerClient, third, 12_000m, 0m), "reject the application");
        await RefusedAsync(await managerClient.PostAsJsonAsync(U($"/api/microfinance/loans/{third.Id}/reject"), new { reason = " " }, Ct), "why");
        third = await OkAsync<LoanDto>(await managerClient.PostAsJsonAsync(U($"/api/microfinance/loans/{third.Id}/reject"),
            new { reason = "No compulsory savings yet; save for three months first" }, Ct));
        Assert.Equal(("Rejected", "Cancelled", Iso(today)), (third.Status, third.DocStatus, Iso(third.RejectedOn!.Value)));
        await RefusedAsync(await Approve(managerClient, third), "Rejected");
        var again = await OkAsync<LoanDto>(await Apply(officerClient, hana, 10_000m, 12, third.Id));
        Assert.Equal((third.Number, "Applied"), (again.AmendedFromNumber, again.Status));

        // 4. Whoever entered or appraised an application does not approve it, even with every right; editing an appraised draft asks for a new appraisal.
        // (Almaz now carries two loans, so these small ones are appraised on a higher income.)
        var fourth = await OkAsync<LoanDto>(await Apply(admin, almaz, 5_000m, 6));
        fourth = await OkAsync<LoanDto>(await Appraise(admin, fourth, 40_000m, 1_000m));
        await RefusedAsync(await Approve(admin, fourth), "You entered");
        var (approver, _, _) = await factory.UserWithAsync(admin, "tana.appraiser.approver", id, MicrofinancePermissions.LoansRead, MicrofinancePermissions.LoansAppraise,
            MicrofinancePermissions.LoansApprove);
        using var approverClient = approver;
        var fifth = await OkAsync<LoanDto>(await Apply(officerClient, almaz, 4_000m, 6));
        fifth = await OkAsync<LoanDto>(await Appraise(approverClient, fifth, 40_000m, 1_000m));
        await RefusedAsync(await Approve(approverClient, fifth), "You appraised");
        var edited = await OkAsync<LoanDto>(await officerClient.PutAsJsonAsync(U($"/api/microfinance/loans/{fifth.Id}"), new
        {
            memberId = almaz.Id, productId = product.Id, appliedOn = Iso(today.AddDays(-2)), principal = 4_500m, termMonths = 6, purpose = "A roof for the house",
        }, Ct));
        Assert.Equal(("Applied", (LoanAppraisalDto?)null, 4_500m), (edited.Status, edited.Appraisal, edited.RequestedAmount));

        // With the rules off, the old way: approved straight away by whoever applied, paid out with no agreement.
        await admin.LoanRulesAsync(id);
        var quick = await OkAsync<LoanDto>(await Apply(admin, almaz, 2_000m, 6));
        quick = await OkAsync<LoanDto>(await Approve(admin, quick));
        quick = await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{quick.Id}/disburse"), new { on = Iso(today), fromAccountCode = "1110" }, Ct));
        Assert.Equal(("Active", (LoanAppraisalDto?)null), (quick.Status, quick.Appraisal));
    }
}
