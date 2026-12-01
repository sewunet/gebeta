using System.Net;
using System.Net.Http.Json;
using Gebeta.Assets.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>
/// Moving an asset between locations and custodians with history, and lending it to a sister company (it stays on the owner's register) or to an
/// outside party, then taking it back.
/// </summary>
public class AssetMovementsTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task An_asset_moves_with_history_and_is_lent_to_a_sister_company_and_returned()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var owner = await admin.NewCompanyAsync("Lending Mill PLC", Ct);
        var sister = await admin.NewCompanyAsync("Sister Bakery PLC", Ct);
        var id = owner.Id;
        var category = await OkAsync<AssetCategoryDto>(await admin.PostAsJsonAsync(U("/api/assets/categories"), new
        {
            companyId = id, category = new { code = "mach", name = "Machinery", method = "StraightLine", usefulLifeMonths = 120, taxClass = "OtherBusinessAssets" },
        }, Ct));
        var draft = await OkAsync<AssetDto>(await admin.PostAsJsonAsync(U("/api/assets/assets"), new
        {
            companyId = id, description = "Dough mixer 200 kg", categoryId = category.Id, availableForUse = "2026-07-08", cost = 360_000m, residualValue = 0m,
            openingAccumulatedDepreciation = 0m, location = "Bakery line 1", custodian = "Ato Kebede (production)",
        }, Ct));
        var mixer = await OkAsync<AssetDto>(await admin.PostAsync(U($"/api/assets/assets/{draft.Id}/submit"), null, Ct));

        // A move to the store, kept as history; moving it nowhere new is refused.
        mixer = await OkAsync<AssetDto>(await admin.PostAsJsonAsync(U($"/api/assets/assets/{mixer.Id}/transfer"),
            new { date = "2026-09-01", location = "Spare parts store", custodian = "W/ro Selam (store)", reason = "Line 1 rebuilt" }, Ct));
        Assert.Equal(("Spare parts store", "W/ro Selam (store)"), (mixer.Location, mixer.Custodian));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/assets/assets/{mixer.Id}/transfer"),
            new { date = "2026-09-02", location = "Spare parts store", custodian = "W/ro Selam (store)" }, Ct)).StatusCode);

        // Lent to the sister company: it stays on the owner's register, cannot be moved or disposed of, and cannot be lent twice.
        var loan = await OkAsync<AssetLoanDto>(await admin.PostAsJsonAsync(U("/api/assets/loans"),
            new { assetId = mixer.Id, borrowerCompanyId = sister.Id, startDate = "2026-10-01", expectedReturnDate = "2026-10-31", remark = "Their mixer is under repair" }, Ct));
        Assert.Equal(("ALN-2019-00001", sister.Name, "OnLoan", "Out"), (loan.Number, loan.BorrowerName, loan.Status, loan.Direction));
        Assert.True(loan.Overdue); // expected back 31 October; today in the tests is later
        mixer = (await admin.GetFromJsonAsync<AssetDto>(U($"/api/assets/assets/{mixer.Id}"), Ct))!;
        Assert.Equal((loan.Id, id), (mixer.OnLoanId, mixer.CompanyId));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/assets/assets/{mixer.Id}/transfer"),
            new { date = "2026-10-05", location = "Elsewhere" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/assets/assets/{mixer.Id}/dispose"),
            new { date = "2026-10-05", method = "Scrap" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/assets/loans"),
            new { assetId = mixer.Id, borrowerName = "Someone else", startDate = "2026-10-02" }, Ct)).StatusCode);

        // The sister company sees it as borrowed in.
        var borrowed = Assert.Single((await admin.GetFromJsonAsync<List<AssetLoanDto>>(U($"/api/assets/loans?companyId={sister.Id}"), Ct))!);
        Assert.Equal(("In", owner.Name, "Dough mixer 200 kg"), (borrowed.Direction, borrowed.OwnerName, borrowed.AssetDescription));

        // Returned: free again, and lent next to an outside party.
        loan = await OkAsync<AssetLoanDto>(await admin.PostAsJsonAsync(U($"/api/assets/loans/{loan.Id}/return"), new { date = "2026-11-04", condition = "Good, belt replaced" }, Ct));
        Assert.Equal(("Returned", false), (loan.Status, loan.Overdue));
        var outside = await OkAsync<AssetLoanDto>(await admin.PostAsJsonAsync(U("/api/assets/loans"),
            new { assetId = mixer.Id, borrowerName = "Adama Bakers' Association", startDate = "2026-11-10" }, Ct));
        Assert.Equal((null, "ALN-2019-00002"), (outside.BorrowerCompanyId, outside.Number));
        await OkAsync<AssetLoanDto>(await admin.PostAsJsonAsync(U($"/api/assets/loans/{outside.Id}/cancel"), new { reason = "Entered for the wrong mixer" }, Ct));

        var history = (await admin.GetFromJsonAsync<AssetMovementsDto>(U($"/api/assets/assets/{mixer.Id}/movements"), Ct))!;
        var move = Assert.Single(history.Transfers);
        Assert.Equal(("Bakery line 1", "Spare parts store", "Line 1 rebuilt"), (move.FromLocation, move.ToLocation, move.Reason));
        Assert.Equal(["Cancelled", "Returned"], history.Loans.Select(l => l.Status));
        Assert.Null((await admin.GetFromJsonAsync<AssetDto>(U($"/api/assets/assets/{mixer.Id}"), Ct))!.OnLoanId);
    }
}
