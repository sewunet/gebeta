using System.Net;
using System.Net.Http.Json;
using Gebeta.Buying.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Item specification templates through the API: kept per item, they fill a tender's technical criteria.</summary>
public class SpecificationTemplateApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task Templates_fill_the_criteria_of_a_tender_and_the_tender_accepts_them()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var id = (await admin.NewCompanyAsync("Specs PLC", Ct)).Id;
        async Task<ItemDto> Item(string code, string name) => (await (await admin.PostAsJsonAsync(U("/api/core/items"),
            new { companyId = id, code, name, uom = "pcs", isStockItem = true }, Ct)).Content.ReadFromJsonAsync<ItemDto>(Ct))!;
        var (bag, carton, bolt) = (await Item("PP-BAG-50", "Woven PP bag, 50 kg"), await Item("CARTON", "Pasta carton"), await Item("BOLT", "Bolt M12"));

        async Task<List<SpecificationTemplateDto>> Set(Guid itemId, params object[] components)
        {
            var response = await admin.PutAsJsonAsync(U("/api/buying/specifications"), new { companyId = id, itemId, components }, Ct);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
            return (await response.Content.ReadFromJsonAsync<List<SpecificationTemplateDto>>(Ct))!;
        }

        await Set(bag.Id, new { component = "Fabric weight", recommendedSpec = "At least 80 g/m²", meritPoints = 40m }, new { component = "Printing", meritPoints = 20m });
        await Set(carton.Id, new { component = "Board", recommendedSpec = "Five-ply", meritPoints = 50m });
        var list = await Set(bag.Id, new { component = "Fabric weight", recommendedSpec = "At least 90 g/m²", meritPoints = 40m }, new { component = "Printing", meritPoints = 30m });
        Assert.Equal([("CARTON", 50m), ("PP-BAG-50", 70m)], list.Select(t => (t.ItemCode, t.TotalPoints)));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U("/api/buying/specifications"),
            new { companyId = id, itemId = bolt.Id, components = new[] { new { component = "Grade", meritPoints = 0m } } }, Ct)).StatusCode);

        // One item: the components as they are. Several: named by item; an item without a template adds nothing.
        Assert.Equal(["Fabric weight", "Printing"], (await admin.GetFromJsonAsync<List<TenderCriterionDto>>(
            U($"/api/buying/specifications/criteria?companyId={id}&itemIds={bag.Id}"), Ct))!.Select(c => c.Name));
        var criteria = (await admin.GetFromJsonAsync<List<TenderCriterionDto>>(
            U($"/api/buying/specifications/criteria?companyId={id}&itemIds={bag.Id}&itemIds={carton.Id}&itemIds={bolt.Id}"), Ct))!;
        Assert.Equal(["PP-BAG-50: Fabric weight", "PP-BAG-50: Printing", "CARTON: Board"], criteria.Select(c => c.Name));
        Assert.Equal("At least 90 g/m²", criteria[0].RecommendedSpec);

        var tender = await admin.PostAsJsonAsync(U("/api/buying/tenders"), new
        {
            companyId = id, title = "Packaging", date = "2026-11-01", closingDate = "2026-11-15", technicalWeight = 70m, priceWeight = 30m, minimumTechnicalScore = 60m,
            twoEnvelope = false, lines = new[] { new { itemId = bag.Id, qty = 1000m }, new { itemId = carton.Id, qty = 500m }, new { itemId = bolt.Id, qty = 10m } }, criteria,
        }, Ct);
        Assert.True(tender.IsSuccessStatusCode, await tender.Content.ReadAsStringAsync(Ct));
        Assert.Equal(120m, (await tender.Content.ReadFromJsonAsync<TenderDto>(Ct))!.Criteria.Sum(c => c.MeritPoints));

        // No components: the template is removed.
        Assert.Single(await Set(carton.Id));
    }
}
