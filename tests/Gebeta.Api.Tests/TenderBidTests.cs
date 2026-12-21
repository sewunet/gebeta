using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Gebeta.Core.Contracts;
using Gebeta.Selling.Contracts;
using Gebeta.Stock.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>
/// A tender bid priced against live stock: cost and margin come from Stock, a price under the product line's minimum margin is blocked until a manager
/// (not the salesperson) approves it, and the bid goes only with a bid bond that runs until the tender closes. A rejected quotation is revised and sent.
/// </summary>
public class TenderBidTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task<string> RefusedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    [Fact]
    public async Task A_low_margin_bid_is_sent_only_after_a_manager_approves_and_with_its_bid_bond()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Tender Trading PLC", Ct);
        var id = company.Id;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);
        var closing = today.AddDays(10);
        async Task<ItemDto> Item(string code, string? group, bool stock) =>
            await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code, name = code, uom = "pcs", group, isStockItem = stock }, Ct));
        var cement = await Item("CEMENT", "Building materials", true);
        var rebar = await Item("REBAR12", "Steel", true); // nothing in stock: cost not known
        var install = await Item("INSTALL", null, false); // a service: no stock cost, never checked
        var store = await OkAsync<WarehouseDto>(await admin.PostAsJsonAsync(U("/api/stock/warehouses"), new { companyId = id, code = "MAIN", name = "Main store" }, Ct));
        var receipt = await OkAsync<StockEntryDto>(await admin.PostAsJsonAsync(U("/api/stock/entries"), new
        {
            companyId = id, purpose = "Receipt", postingDate = Iso(today.AddDays(-1)), lines = new[] { new { itemId = cement.Id, qty = 200m, rate = 800m, targetWarehouseId = store.Id } },
        }, Ct));
        await OkAsync<StockEntryDto>(await admin.PostAsync(U($"/api/stock/entries/{receipt.Id}/submit"), null, Ct));
        var ministry = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Ethiopian Roads Administration", type = "Customer" }, Ct));

        var (sales, _, _) = await factory.UserWithAsync(admin, "tender.sales", id, SellingPermissions.QuotationsRead, SellingPermissions.QuotationsCreate, SellingPermissions.QuotationsEdit, SellingPermissions.QuotationsCancel,
            SellingPermissions.GuaranteesRead, SellingPermissions.GuaranteesCreate, SellingPermissions.GuaranteesEdit, CorePermissions.PartiesRead, CorePermissions.ItemsRead);
        var (manager, _, _) = await factory.UserWithAsync(admin, "tender.manager", id, SellingPermissions.QuotationsRead, SellingPermissions.MarginsApprove);

        // Minimum margins: the salesperson cannot set them; 15% on building materials, 8% on steel, 10% on anything else.
        object Policy = new { companyId = id, defaultMinPercent = 10m, rules = new[] { new { itemGroup = "Building materials", minMarginPercent = 15m }, new { itemGroup = "steel", minMarginPercent = 8m } } };
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.PutAsJsonAsync(U("/api/selling/margin-policy"), Policy, Ct)).StatusCode);
        var policy = await OkAsync<MarginPolicyDto>(await admin.PutAsJsonAsync(U("/api/selling/margin-policy"), Policy, Ct));
        Assert.Equal(["Building materials", "Steel"], policy.ItemGroups);
        await RefusedAsync(await admin.PutAsJsonAsync(U("/api/selling/margin-policy"), new { companyId = id, rules = new[] { new { itemGroup = "Steel", minMarginPercent = 5m }, new { itemGroup = "STEEL", minMarginPercent = 6m } } }, Ct));

        // Live stock while pricing.
        var stock = await OkAsync<List<AvailabilityDto>>(await sales.GetAsync(U($"/api/selling/availability?companyId={id}&itemIds={cement.Id},{rebar.Id}"), Ct));
        Assert.Equal((200m, 0m, 200m, 800m, 15m), stock.Where(a => a.ItemId == cement.Id && a.WarehouseId is null)
            .Select(a => (a.OnHand, a.Held, a.Available, a.UnitCost!.Value, a.MinMarginPercent!.Value)).Single());
        Assert.Equal(((decimal?)null, 8m), stock.Where(a => a.ItemId == rebar.Id).Select(a => (a.UnitCost, a.MinMarginPercent!.Value)).Single());
        Assert.Equal(store.Id, stock.Single(a => a.ItemId == cement.Id && a.WarehouseId is not null).WarehouseId);

        // A tender bid: no closing date, or valid for less time than the tender runs, is refused.
        object Bid(DateOnly? closes, DateOnly? validUntil = null) => new
        {
            companyId = id, customerId = ministry.Id, tenderReference = "ERA/NCB/045/2026", tenderClosingDate = closes is { } c ? Iso(c) : null, bidBondRequired = 20_000m,
            validUntil = validUntil is { } v ? Iso(v) : null,
            lines = new object[] { new { itemId = cement.Id, qty = 100m, rate = 900m, warehouseId = store.Id }, new { itemId = install.Id, qty = 1m, rate = 5_000m } },
        };
        await RefusedAsync(await sales.PostAsJsonAsync(U("/api/selling/quotations"), Bid(null), Ct));
        await RefusedAsync(await sales.PostAsJsonAsync(U("/api/selling/quotations"), Bid(closing, closing.AddDays(-1)), Ct));
        var bid = await OkAsync<SalesQuotationDto>(await sales.PostAsJsonAsync(U("/api/selling/quotations"), Bid(closing), Ct));
        Assert.Equal(("ERA/NCB/045/2026", closing, closing.AddDays(90), "tender.sales"), (bid.TenderReference, bid.TenderClosingDate, bid.ValidUntil, bid.SalesOwner));
        var line = bid.Lines.Single(l => l.ItemId == cement.Id);
        Assert.Equal((800m, 11.11m, 15m, true), (line.UnitCost, line.MarginPercent, line.MinMarginPercent, line.BelowMinimum)); // (900 − 800) ÷ 900
        var service = bid.Lines.Single(l => l.ItemId == install.Id);
        Assert.Equal(((decimal?)null, (decimal?)null, false), (service.UnitCost, service.MinMarginPercent, service.BelowMinimum));
        Assert.Equal((80_000m, 11.11m, true, "NotRequired"), (bid.CostTotal, bid.MarginPercent, bid.NeedsApproval, bid.Approval)); // margin of the costed lines

        // Blocked: under the minimum, the salesperson cannot send it nor approve it.
        Assert.Contains("minimum margin", await RefusedAsync(await sales.PostAsync(U($"/api/selling/quotations/{bid.Id}/send"), null, Ct)), StringComparison.OrdinalIgnoreCase);
        bid = await OkAsync<SalesQuotationDto>(await sales.PostAsync(U($"/api/selling/quotations/{bid.Id}/request-approval"), null, Ct));
        Assert.Equal("Pending", bid.Approval);
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.PostAsJsonAsync(U($"/api/selling/quotations/{bid.Id}/approve"), new { }, Ct)).StatusCode);
        await RefusedAsync(await sales.PostAsync(U($"/api/selling/quotations/{bid.Id}/send"), null, Ct)); // still waiting
        bid = await OkAsync<SalesQuotationDto>(await manager.PostAsJsonAsync(U($"/api/selling/quotations/{bid.Id}/approve"), new { comment = "Strategic customer; matches last year's price" }, Ct));
        Assert.Equal(("Approved", "tender.manager"), (bid.Approval, bid.ApprovedBy));
        Assert.Equal(["Requested", "Approved"], bid.Approvals!.Select(a => a.Action));

        // The tender asks for a bid bond of 20,000: one expiring before the closing date does not cover it; extended, it does.
        Assert.Contains("bid bond", await RefusedAsync(await sales.PostAsync(U($"/api/selling/quotations/{bid.Id}/send"), null, Ct)), StringComparison.OrdinalIgnoreCase);
        var bond = await OkAsync<SalesGuaranteeDto>(await sales.PostAsJsonAsync(U("/api/selling/guarantees"), new
        {
            companyId = id, kind = "BidBond", form = "Cpo", quotationId = bid.Id, amount = 20_000m, issuer = "Commercial Bank of Ethiopia", reference = "CPO 778812",
            issueDate = Iso(today), expiryDate = Iso(closing.AddDays(-1)),
        }, Ct));
        Assert.Equal(("Ethiopian Roads Administration", bid.Number, "Active"), (bond.Beneficiary, bond.QuotationNumber, bond.State));
        await RefusedAsync(await sales.PostAsync(U($"/api/selling/quotations/{bid.Id}/send"), null, Ct));
        await RefusedAsync(await sales.PostAsJsonAsync(U($"/api/selling/guarantees/{bond.Id}/extend"), new { date = Iso(closing.AddDays(-2)) }, Ct)); // not later
        bond = await OkAsync<SalesGuaranteeDto>(await sales.PostAsJsonAsync(U($"/api/selling/guarantees/{bond.Id}/extend"), new { date = Iso(closing.AddDays(28)) }, Ct));
        bid = await OkAsync<SalesQuotationDto>(await sales.PostAsync(U($"/api/selling/quotations/{bid.Id}/send"), null, Ct));
        Assert.Equal(("Sent", 20_000m), (bid.State, bid.BidBondHeld));
        Assert.Single(bid.Guarantees!);
        await RefusedAsync(await sales.PostAsJsonAsync(U($"/api/selling/guarantees/{bond.Id}/forfeit"), new { }, Ct)); // why it was kept
        bond = await OkAsync<SalesGuaranteeDto>(await sales.PostAsJsonAsync(U($"/api/selling/guarantees/{bond.Id}/return"), new { remark = "Bid lost; CPO collected" }, Ct));
        Assert.Equal("Returned", bond.State);

        // A plain quotation under the minimum, rejected, revised at a better price and sent without approval; the history keeps every step.
        var q = await OkAsync<SalesQuotationDto>(await sales.PostAsJsonAsync(U("/api/selling/quotations"), new
        {
            companyId = id, customerId = ministry.Id, lines = new[] { new { itemId = cement.Id, qty = 10m, rate = 850m } },
        }, Ct));
        q = await OkAsync<SalesQuotationDto>(await sales.PostAsync(U($"/api/selling/quotations/{q.Id}/request-approval"), null, Ct));
        await RefusedAsync(await manager.PostAsJsonAsync(U($"/api/selling/quotations/{q.Id}/reject"), new { comment = "" }, Ct));
        q = await OkAsync<SalesQuotationDto>(await manager.PostAsJsonAsync(U($"/api/selling/quotations/{q.Id}/reject"), new { comment = "Not below 15% for a one-off order" }, Ct));
        Assert.Equal("Rejected", q.Approval);
        q = await OkAsync<SalesQuotationDto>(await sales.PutAsJsonAsync(U($"/api/selling/quotations/{q.Id}"), new { lines = new[] { new { itemId = cement.Id, qty = 10m, rate = 1_000m } } }, Ct));
        Assert.Equal((1, "NotRequired", false, 20m), (q.Revision, q.Approval, q.NeedsApproval, q.MarginPercent));
        Assert.Equal(["Requested", "Rejected", "Revised"], q.Approvals!.Select(a => a.Action));
        q = await OkAsync<SalesQuotationDto>(await sales.PostAsync(U($"/api/selling/quotations/{q.Id}/send"), null, Ct));
        Assert.Equal("Sent", q.State);
        await RefusedAsync(await sales.PutAsJsonAsync(U($"/api/selling/quotations/{q.Id}"), new { lines = new[] { new { itemId = cement.Id, qty = 10m, rate = 700m } } }, Ct)); // sent

        // An item Stock cannot cost needs approval, since its margin cannot be checked; a quotation at or above every minimum has nothing to approve.
        var steel = await OkAsync<SalesQuotationDto>(await sales.PostAsJsonAsync(U("/api/selling/quotations"), new
        {
            companyId = id, customerId = ministry.Id, lines = new[] { new { itemId = rebar.Id, qty = 5m, rate = 100m } },
        }, Ct));
        Assert.Equal(((decimal?)null, 8m, true, "Steel"), (steel.Lines[0].UnitCost, steel.Lines[0].MinMarginPercent, steel.NeedsApproval, steel.ProductLine));
        Assert.Contains("cost not known", await RefusedAsync(await sales.PostAsync(U($"/api/selling/quotations/{steel.Id}/send"), null, Ct)), StringComparison.OrdinalIgnoreCase);

        var guarantees = await OkAsync<List<SalesGuaranteeDto>>(await sales.GetAsync(U($"/api/selling/guarantees?companyId={id}"), Ct));
        Assert.Single(guarantees);
    }
}
