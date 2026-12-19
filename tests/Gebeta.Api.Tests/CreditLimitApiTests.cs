using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Application;
using Gebeta.Core.Contracts;
using Gebeta.Selling.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>The customer credit limit on sales orders and sales invoices (docs/requirements/competitive-features.md #7).</summary>
public class CreditLimitApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    [Fact]
    public async Task Orders_and_invoices_over_the_limit_need_a_credit_controller_and_billing_an_order_adds_nothing()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Credit PLC", Ct);
        var id = company.Id;
        var cement = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = id, code = "CEM", name = "Cement", uom = "bag", isStockItem = false }, Ct));
        var (clerk, _, _) = await factory.UserWithAsync(admin, "credit.clerk", id, SellingPermissions.OrdersRead, SellingPermissions.OrdersCreate, SellingPermissions.OrdersSubmit, SellingPermissions.OrdersCancel,
            InvoicingPermissions.InvoicesRead, InvoicingPermissions.InvoicesCreate, InvoicingPermissions.InvoicesEdit, InvoicingPermissions.InvoicesSubmit, InvoicingPermissions.InvoicesCancel, InvoicingPermissions.PaymentsCreate, InvoicingPermissions.PaymentsCancel,
            CorePermissions.PartiesRead, CorePermissions.PartiesCreate, CorePermissions.PartiesEdit);
        using var clerkClient = clerk;

        // Whoever sells may add customers but not give them a limit, nor change one.
        Assert.Equal(HttpStatusCode.BadRequest, (await clerkClient.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = id, name = "Self-approved", type = "Customer", creditLimit = 1_000_000m }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = id, name = "A supplier", type = "Supplier", creditLimit = 1m }, Ct)).StatusCode);
        var customer = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Bole Builders", type = "Customer", creditLimit = 100_000m }, Ct));
        Assert.Equal(100_000m, customer.CreditLimit);
        Assert.Equal(HttpStatusCode.BadRequest, (await clerkClient.PutAsJsonAsync(U($"/api/core/parties/{customer.Id}"),
            new { name = "Bole Builders", type = "Customer", creditLimit = 500_000m }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await clerkClient.PutAsJsonAsync(U($"/api/core/parties/{customer.Id}"), // leaving it out would remove it
            new { name = "Bole Builders", type = "Customer" }, Ct)).StatusCode);
        Assert.Equal("Bole Builders PLC", (await OkAsync<PartyDto>(await clerkClient.PutAsJsonAsync(U($"/api/core/parties/{customer.Id}"),
            new { name = "Bole Builders PLC", type = "Customer", creditLimit = 100_000m }, Ct))).Name);

        async Task<SalesOrderDto> Order(decimal bags) => await OkAsync<SalesOrderDto>(await clerkClient.PostAsJsonAsync(U("/api/selling/sales-orders"), new
        {
            companyId = id, customerId = customer.Id, orderDate = "2026-11-10", lines = new[] { new { itemId = cement.Id, qty = bags, rate = 1_500m } },
        }, Ct));
        async Task<InvoiceDto> Invoice(decimal bags, string? order) => await OkAsync<InvoiceDto>(await clerkClient.PostAsJsonAsync(U("/api/accounting/invoices"), new
        {
            kind = "Sales", companyId = id, partyId = customer.Id, postingDate = "2026-11-12", orderReference = order,
            lines = new object[] { new { itemId = cement.Id, description = "Cement", quantity = bags, rate = 1_500, accountCode = "4100", isService = false } },
        }, Ct));
        async Task<CreditCheck> Credit(HttpClient client, decimal amount = 0m) =>
            (await client.GetFromJsonAsync<CreditCheck>(U($"/api/core/parties/{customer.Id}/credit?companyId={id}&amount={amount}"), Ct))!;

        // Order A: 40 bags, 60,000. Within the limit.
        var a = await Order(40m);
        await OkAsync<SalesOrderDto>(await clerkClient.PostAsync(U($"/api/selling/sales-orders/{a.Id}/submit"), null, Ct));
        Assert.Equal((60_000m, 60_000m), ((await Credit(clerkClient)).Exposure, (await Credit(clerkClient)).Parts.Single(p => p.Source == "selling").Amount));

        // Order B: 51,000 more would make 111,000. The clerk is refused and told why; the form can ask beforehand.
        var b = await Order(34m);
        var check = await Credit(clerkClient, b.NetTotal);
        Assert.Equal((true, false, 111_000m), (check.OverLimit, check.CanOverride, check.After));
        var refused = await clerkClient.PostAsync(U($"/api/selling/sales-orders/{b.Id}/submit"), null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("credit limit of 100,000.00", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // Invoicing half of order A adds nothing: it was already counted as on order.
        var billsA = await Invoice(20m, a.Number);
        await OkAsync<InvoiceDto>(await clerkClient.PostAsync(U($"/api/accounting/invoices/{billsA.Id}/submit"), null, Ct));
        var afterBilling = await Credit(clerkClient);
        Assert.Equal((30_000m, 30_000m, 60_000m),
            (afterBilling.Parts.Single(p => p.Source == "accounting").Amount, afterBilling.Parts.Single(p => p.Source == "selling").Amount, afterBilling.Exposure));

        // An invoice of its own for 45,000 would make 105,000: refused for the clerk.
        var loose = await Invoice(30m, null);
        Assert.Equal(HttpStatusCode.BadRequest, (await clerkClient.PostAsync(U($"/api/accounting/invoices/{loose.Id}/submit"), null, Ct)).StatusCode);

        // A payment frees room: 10,000 received brings 60,000 down to 50,000, and the invoice now fits (95,000).
        await OkAsync<PaymentDto>(await clerkClient.PostAsJsonAsync(U("/api/accounting/payments"), new { invoiceId = billsA.Id, amount = 10_000m, postingDate = "2026-11-13" }, Ct));
        await OkAsync<InvoiceDto>(await clerkClient.PostAsync(U($"/api/accounting/invoices/{loose.Id}/submit"), null, Ct));
        Assert.Equal(95_000m, (await Credit(clerkClient)).Exposure);

        // The credit controller may submit order B over the limit.
        Assert.True((await Credit(admin, b.NetTotal)).CanOverride);
        await OkAsync<SalesOrderDto>(await admin.PostAsync(U($"/api/selling/sales-orders/{b.Id}/submit"), null, Ct));
        Assert.Equal(146_000m, (await Credit(clerkClient)).Exposure);

        // Closing an order releases what was not billed.
        await OkAsync<SalesOrderDto>(await clerkClient.PostAsync(U($"/api/selling/sales-orders/{b.Id}/close"), null, Ct));
        Assert.Equal(95_000m, (await Credit(clerkClient)).Exposure);
    }

    [Fact]
    public async Task A_customer_without_a_limit_is_never_stopped_and_the_check_needs_the_company()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("No Limit PLC", Ct);
        var outsider = await admin.NewCompanyAsync("No Limit Outsider PLC", Ct);
        var item = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = company.Id, code = "SUG", name = "Sugar", uom = "qt", isStockItem = false }, Ct));
        var customer = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company.Id, name = "Merkato Traders", type = "Customer" }, Ct));
        var (clerk, _, _) = await factory.UserWithAsync(admin, "credit.nolimit", company.Id, SellingPermissions.OrdersCreate, SellingPermissions.OrdersSubmit, SellingPermissions.OrdersCancel, CorePermissions.PartiesRead);
        using var clerkClient = clerk;

        var order = await OkAsync<SalesOrderDto>(await clerkClient.PostAsJsonAsync(U("/api/selling/sales-orders"), new
        {
            companyId = company.Id, customerId = customer.Id, orderDate = "2026-11-10", lines = new[] { new { itemId = item.Id, qty = 1_000m, rate = 5_000m } },
        }, Ct));
        await OkAsync<SalesOrderDto>(await clerkClient.PostAsync(U($"/api/selling/sales-orders/{order.Id}/submit"), null, Ct));
        var check = (await clerkClient.GetFromJsonAsync<CreditCheck>(U($"/api/core/parties/{customer.Id}/credit?companyId={company.Id}&amount=1000000"), Ct))!;
        Assert.Equal(((decimal?)null, false, 5_000_000m), (check.Limit, check.OverLimit, check.Exposure));
        Assert.Equal(HttpStatusCode.NotFound, (await clerkClient.GetAsync(U($"/api/core/parties/{customer.Id}/credit?companyId={outsider.Id}"), Ct)).StatusCode);
    }

    [Fact]
    public async Task A_vat_registered_seller_counts_orders_with_vat_as_the_customer_will_pay_them()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var created = await admin.PostAsJsonAsync(U("/api/core/companies"), new
        {
            name = $"Credit VAT PLC {TestData.Abbreviation()}", abbreviation = TestData.Abbreviation(), legalForm = "PrivateLimitedCompany", tin = TestData.Tin(),
            vatRegistrationNumber = "VAT-CR-1",
        }, Ct);
        var company = await OkAsync<CompanyDto>(created);
        var sugar = await OkAsync<ItemDto>(await admin.PostAsJsonAsync(U("/api/core/items"), new { companyId = company.Id, code = "SUG", name = "Sugar", uom = "qt", isStockItem = false }, Ct));
        var customer = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"),
            new { companyId = company.Id, name = "Piassa Wholesale", type = "Customer", tin = TestData.Tin(), creditLimit = 100_000m }, Ct));
        var (clerk, _, _) = await factory.UserWithAsync(admin, "credit.vat", company.Id, SellingPermissions.OrdersRead, SellingPermissions.OrdersCreate, SellingPermissions.OrdersSubmit, SellingPermissions.OrdersCancel,
            CorePermissions.PartiesRead);
        using var clerkClient = clerk;

        // 90,000 net is 103,500 with 15% VAT: over 100,000, though the net amount is not.
        var check = (await clerkClient.GetFromJsonAsync<CreditCheck>(U($"/api/selling/sales-orders/credit-check?companyId={company.Id}&customerId={customer.Id}&netAmount=90000"), Ct))!;
        Assert.Equal((103_500m, true), (check.After, check.OverLimit));
        var order = await OkAsync<SalesOrderDto>(await clerkClient.PostAsJsonAsync(U("/api/selling/sales-orders"), new
        {
            companyId = company.Id, customerId = customer.Id, orderDate = "2026-11-10", lines = new[] { new { itemId = sugar.Id, qty = 30m, rate = 3_000m } },
        }, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await clerkClient.PostAsync(U($"/api/selling/sales-orders/{order.Id}/submit"), null, Ct)).StatusCode);

        // 80,000 net (92,000 with VAT) fits; once submitted it counts as 92,000.
        var smaller = await OkAsync<SalesOrderDto>(await clerkClient.PostAsJsonAsync(U("/api/selling/sales-orders"), new
        {
            companyId = company.Id, customerId = customer.Id, orderDate = "2026-11-10", lines = new[] { new { itemId = sugar.Id, qty = 20m, rate = 4_000m } },
        }, Ct));
        await OkAsync<SalesOrderDto>(await clerkClient.PostAsync(U($"/api/selling/sales-orders/{smaller.Id}/submit"), null, Ct));
        Assert.Equal(92_000m, (await clerkClient.GetFromJsonAsync<CreditCheck>(U($"/api/core/parties/{customer.Id}/credit?companyId={company.Id}"), Ct))!.Exposure);
    }
}
