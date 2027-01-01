using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Microfinance.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>
/// Collections follow-up (docs/modules/savings-and-loans.md): the worklist of late loans, each call or visit recorded with what came of it, promises to pay
/// kept or broken as the repayments show, and what to follow up today first.
/// </summary>
public class CollectionsTests(GebetaApiFactory factory)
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
    public async Task Late_loans_are_followed_up_and_promises_are_kept_or_broken()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Hawassa Market Women Savings and Credit Cooperative", Ct, "Cooperative");
        var id = company.Id;
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)); // Addis Ababa
        await OkAsync<List<string>>(await admin.PostAsync(U($"/api/microfinance/companies/{id}/accounts"), null, Ct));
        var branch = await OkAsync<CostCenterDto>(await admin.PostAsJsonAsync(U("/api/core/cost-centers"), new { companyId = id, code = "HWS", name = "Hawassa" }, Ct));
        await admin.LoanRulesAsync(id);
        var product = await OkAsync<LoanProductDto>(await admin.PostAsJsonAsync(U("/api/microfinance/loan-products"), new
        {
            companyId = id, code = "TRD", name = "Trader loan", annualRate = 0.12m, method = "Flat", minAmount = 1_000m, maxAmount = 50_000m, maxTermMonths = 12,
            serviceFeeRate = 0m, requiredSavingsRate = 0m, guarantorsRequired = 0,
        }, Ct));

        async Task<LoanDto> PaidOut(string first, int daysAgo)
        {
            var member = await OkAsync<MemberDto>(await admin.PostAsJsonAsync(U("/api/microfinance/members"), new
            {
                companyId = id, firstName = first, fatherName = "Dukale", gender = "Female", phone = "0916000333", branchId = branch.Id, joinedOn = Iso(today.AddYears(-1)),
            }, Ct));
            var on = today.AddDays(-daysAgo);
            var loan = await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U("/api/microfinance/loans"), new
            {
                memberId = member.Id, productId = product.Id, appliedOn = Iso(on), principal = 12_000m, termMonths = 12, purpose = "Stock for the market stall",
            }, Ct));
            await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/approve"), new { on = Iso(on) }, Ct));
            return await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/disburse"), new { on = Iso(on), fromAccountCode = "1110" }, Ct));
        }

        var almaz = await PaidOut("Almaz", 100); // the first two instalments missed
        var bekelech = await PaidOut("Bekelech", 50); // the first one missed
        await PaidOut("Chaltu", 10); // nothing due yet
        Assert.True(almaz.DaysInArrears > 60 && bekelech.DaysInArrears > 15, $"{almaz.DaysInArrears}, {bekelech.DaysInArrears}");

        async Task<CollectionsDto> Worklist() => await OkAsync<CollectionsDto>(await admin.GetAsync(U($"/api/microfinance/collections?companyId={id}"), Ct));
        var list = await Worklist();
        Assert.Equal([(almaz.Number!, "NoFollowUp", true), (bekelech.Number!, "NoFollowUp", true)], list.Rows.Select(r => (r.Number, r.Reason, r.Due)));
        Assert.Equal((2, 2, 2), (list.Loans, list.Due, list.NotFollowedUp));
        Assert.Equal(almaz.Overdue + bekelech.Overdue, list.Overdue);
        Assert.Equal("0916000333", list.Rows[0].Phone);

        // The loan officer records follow-ups; a teller who only reads loans does not.
        var (officer, officerMe, _) = await factory.UserWithAsync(admin, "hawassa.collector", id, MicrofinancePermissions.LoansRead, MicrofinancePermissions.CollectionsRecord);
        using var officerClient = officer;
        var (teller, _, _) = await factory.UserWithAsync(admin, "hawassa.teller", id, MicrofinancePermissions.LoansRead);
        using var tellerClient = teller;
        Task<HttpResponseMessage> Record(HttpClient by, LoanDto loan, object body) => by.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/follow-ups"), body, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await Record(tellerClient, almaz, new { date = Iso(today), kind = "Call", outcome = "Reached" })).StatusCode);

        await RefusedAsync(await Record(officerClient, almaz, new { date = Iso(today.AddDays(1)), kind = "Call", outcome = "Reached" }), "not in the future");
        await RefusedAsync(await Record(officerClient, almaz, new { date = Iso(today), kind = "Call", outcome = "PromisedToPay", promisedOn = Iso(today.AddDays(3)) }), "amount promised");
        await RefusedAsync(await Record(officerClient, almaz, new { date = Iso(today), kind = "Call", outcome = "PromisedToPay", promisedAmount = 500m,
            promisedOn = Iso(today.AddDays(91)) }), "within 90 days");
        await RefusedAsync(await Record(officerClient, almaz, new { date = Iso(today), kind = "Call", outcome = "Refused" }), "what the member said");
        await RefusedAsync(await Record(officerClient, almaz, new { date = Iso(today), kind = "Fax", outcome = "Reached" }), "a call, a visit");

        // Almaz: not reached by phone this morning, to be visited today; at the visit she promises to pay what is overdue within five days.
        var call = await OkAsync<LoanFollowUpDto>(await Record(officerClient, almaz, new { date = Iso(today), kind = "Call", outcome = "NotReached", nextActionOn = Iso(today) }));
        Assert.Equal((officerMe.Username, almaz.DaysInArrears, almaz.Overdue), (call.RecordedBy, call.DaysLateThen, call.OverdueThen));
        Assert.Equal(("NextDue", true), (await Worklist()).Rows.Where(r => r.LoanId == almaz.Id).Select(r => (r.Reason, r.Due)).Single());
        var visit = await OkAsync<LoanFollowUpDto>(await Record(officerClient, almaz, new
        {
            date = Iso(today), kind = "Visit", outcome = "PromisedToPay", contact = "Almaz at her stall", promisedAmount = almaz.Overdue, promisedOn = Iso(today.AddDays(5)),
            notes = "Sales were slow during the fasting season", nextActionOn = Iso(today.AddDays(6)),
        }));
        Assert.Equal(("Pending", 0m), (visit.PromiseStatus, visit.PaidTowardsPromise));

        // Bekelech promised ten days ago to pay 1,000 three days ago, and did not: a broken promise, at the top of the list.
        var promise = await OkAsync<LoanFollowUpDto>(await Record(officerClient, bekelech, new
        {
            date = Iso(today.AddDays(-10)), kind = "Guarantor", outcome = "PromisedToPay", contact = "Her guarantor, Tsehay", promisedAmount = 1_000m,
            promisedOn = Iso(today.AddDays(-3)),
        }));
        Assert.Equal("Broken", promise.PromiseStatus);
        list = await Worklist();
        Assert.Equal([(bekelech.Number!, "Broken", true), (almaz.Number!, "Promised", false)], list.Rows.Select(r => (r.Number, r.Reason, r.Due)));
        Assert.Equal((1, 0, 0), (list.BrokenPromises, list.PromisesDue, list.NotFollowedUp));
        Assert.Equal(("Visit", "PromisedToPay", 2), list.Rows.Where(r => r.LoanId == almaz.Id).Select(r => (r.LastKind, r.LastOutcome, r.FollowUps)).Single());

        // Her payment four days ago was in time after all (entered late): the promise is kept; the loan is still behind, followed up.
        await OkAsync<LoanRepaymentDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{bekelech.Id}/repayments"), new
        {
            on = Iso(today.AddDays(-4)), amount = 1_000m, cashAccountCode = "1110", reference = "Receipt 0412",
        }, Ct));
        var log = await OkAsync<List<LoanFollowUpDto>>(await admin.GetAsync(U($"/api/microfinance/loans/{bekelech.Id}/follow-ups"), Ct));
        Assert.Equal(("Kept", 1_000m), (Assert.Single(log).PromiseStatus, log[0].PaidTowardsPromise));
        list = await Worklist();
        Assert.Equal(("FollowedUp", false, "Kept"), list.Rows.Where(r => r.LoanId == bekelech.Id).Select(r => (r.Reason, r.Due, r.PromiseStatus)).Single());
        Assert.Equal(1, list.PromisesKept);

        // A follow-up is a note: corrected, or deleted when entered on the wrong loan.
        var corrected = await OkAsync<LoanFollowUpDto>(await officerClient.PutAsJsonAsync(U($"/api/microfinance/follow-ups/{call.Id}"), new
        {
            date = Iso(today), kind = "Sms", outcome = "NotReached", notes = "Phone switched off; a text message sent", nextActionOn = Iso(today),
        }, Ct));
        Assert.Equal(("Sms", call.Id), (corrected.Kind, corrected.Id));
        Assert.Equal(HttpStatusCode.NoContent, (await officerClient.DeleteAsync(U($"/api/microfinance/follow-ups/{call.Id}"), Ct)).StatusCode);
        Assert.Single(await OkAsync<List<LoanFollowUpDto>>(await admin.GetAsync(U($"/api/microfinance/loans/{almaz.Id}/follow-ups"), Ct)));

        // An application not yet paid out is not followed up.
        var applied = await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U("/api/microfinance/loans"), new
        {
            memberId = almaz.MemberId, productId = product.Id, appliedOn = Iso(today), principal = 2_000m, termMonths = 6, purpose = "School fees",
        }, Ct));
        await RefusedAsync(await Record(officerClient, applied, new { date = Iso(today), kind = "Call", outcome = "Reached" }), "once it is paid out");
    }
}
