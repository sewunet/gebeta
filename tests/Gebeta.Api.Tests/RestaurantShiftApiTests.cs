using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Accounting.Application;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Persistence;
using Gebeta.Restaurant.Contracts;
using Gebeta.Restaurant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Api.Tests;

/// <summary>A cashier shift closed in Restaurant, and what Accounting makes of it: invoices, the VAT report, the customer's account and the drawer.</summary>
public class RestaurantShiftApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>Hands the company's closed shifts to Accounting's consumer, twice each, as a message broker may.</summary>
    private async Task DeliverAsync(Guid companyId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RestaurantDbContext>();
        var pending = (await db.Set<OutboxMessage>().Where(m => m.RoutingKey.Contains("shift-closed") && m.ProcessedAt == null).ToListAsync(Ct))
            .Select(m => (Message: m, Event: JsonSerializer.Deserialize<RestaurantShiftClosed>(m.Payload, MessagingModel.Json)!)).Where(x => x.Event.CompanyId == companyId).ToList();
        Assert.NotEmpty(pending);
        foreach (var (message, shift) in pending.SelectMany(x => new[] { x, x }))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            await using var transaction = await inner.ServiceProvider.GetRequiredService<IAccountingUnitOfWork>().BeginTransactionAsync(Ct);
            await inner.ServiceProvider.GetRequiredService<RestaurantShiftClosedConsumer>().HandleAsync(shift, Ct);
            await transaction.CommitAsync(Ct);
            message.ProcessedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_closed_shift_is_in_the_books_the_vat_report_and_the_customers_account()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var p = await RestaurantOrderApiTests.PlaceAsync(admin);
        var company = await OkAsync<CompanyDto>(await admin.PutAsJsonAsync(U($"/api/core/companies/{p.CompanyId}"), new { name = $"Shift PLC {TestData.Abbreviation()}", vatRegistrationNumber = $"V{TestData.Tin()}" }, Ct));
        var customer = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = company.Id, name = "Blue Nile NGO", type = "Customer", creditLimit = 300m }, Ct));
        var (client, _, _) = await factory.UserWithAsync(admin, "restaurant.shift.cashier", p.CompanyId, RestaurantPermissions.SetupRead, RestaurantPermissions.OrdersRead, RestaurantPermissions.OrdersTake,
            RestaurantPermissions.OrdersManage, RestaurantPermissions.OrdersCancel, RestaurantPermissions.BillsTake, RestaurantPermissions.BillsRefund, RestaurantPermissions.ShiftsOperate);
        using var cashier = client;
        async Task<ShiftDto> Open(decimal change) => await OkAsync<ShiftDto>(await cashier.PostAsJsonAsync(U("/api/restaurant/shifts"), new { outletId = p.Outlet.Id, openingFloat = change }, Ct));
        async Task<OrderDto> Shiro(string table) => await OkAsync<OrderDto>(await cashier.PostAsJsonAsync(U("/api/restaurant/orders"), RestaurantOrderApiTests.Order(p, table), Ct)); // 253.00
        Task<HttpResponseMessage> Pay(OrderDto order, object? buyer, params object[] payments) =>
            cashier.PostAsJsonAsync(U("/api/restaurant/bills"), new { id = Guid.NewGuid(), orderId = order.Id, buyer, payments }, Ct);
        async Task Refund(BillDto bill, string method, decimal amount) =>
            await OkAsync<BillDto>(await cashier.PostAsJsonAsync(U($"/api/restaurant/bills/{bill.Id}/refund"), new { key = Guid.NewGuid(), method, amount, reason = "Cold food" }, Ct));

        // Accounts are checked against the chart.
        var accounts = new { sales = "4100", serviceCharge = "4100", cash = "1110", card = "1120", telebirr = "9999", cbeBirr = "1120", bank = "1120", shortage = "6900", surplus = "4200" };
        var unknown = await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{p.Outlet.Id}/accounts"), accounts, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Contains("9999", await unknown.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal("6900", (await OkAsync<OutletDto>(await admin.PutAsJsonAsync(U($"/api/restaurant/outlets/{p.Outlet.Id}/accounts"), accounts with { telebirr = "1120" }, Ct))).Accounts.Shortage);

        var shift = await Open(500m);
        var walkIn = await OkAsync<BillDto>(await Pay(await Shiro("1"), null, new { method = "Cash", amount = 253m }));
        await Refund(walkIn, "Cash", 53m);
        var withTin = await OkAsync<BillDto>(await Pay(await Shiro("2"), new { name = "Abay Trading", tin = "0012345678" }, new { method = "Telebirr", amount = 253m, transactionNumber = $"S{Guid.NewGuid():N}"[..12] }));
        var onCredit = await OkAsync<BillDto>(await Pay(await Shiro("3"), new { customerId = customer.Id }, new { method = "Credit", amount = 200m }, new { method = "Cash", amount = 53m }));
        var fourth = await Shiro("4");
        var over = await Pay(fourth, new { customerId = customer.Id }, new { method = "Credit", amount = 253m });
        Assert.Contains("over their credit limit", await over.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        await OkAsync<OrderDto>(await cashier.PostAsJsonAsync(U($"/api/restaurant/orders/{fourth.Id}/cancel"), new { reason = "No credit left" }, Ct));

        // The cashier counts without being told what should be there; the manager sees it.
        var blind = Assert.Single((await cashier.GetFromJsonAsync<List<ShiftDto>>(U($"/api/restaurant/outlets/{p.Outlet.Id}/shifts"), Ct))!);
        Assert.Equal((0, null), (blind.Money.Count, blind.ExpectedCash));
        Assert.Equal(753m, Assert.Single((await admin.GetFromJsonAsync<List<ShiftDto>>(U($"/api/restaurant/outlets/{p.Outlet.Id}/shifts"), Ct))!).ExpectedCash);
        var closed = await OkAsync<ShiftDto>(await cashier.PostAsJsonAsync(U($"/api/restaurant/shifts/{shift.Id}/close"), new { countedCash = 750m }, Ct));
        Assert.Equal((753m, -3m), (closed.ExpectedCash, closed.Difference));
        Assert.Equal([("Cash", 253m), ("Telebirr", 253m), ("Credit", 200m)], closed.Money.Select(m => (m.Method, m.Amount)));
        await DeliverAsync(company.Id);

        var day = closed.BusinessDay.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        async Task<List<InvoiceDto>> Invoices() => (await admin.GetFromJsonAsync<List<InvoiceDto>>(U($"/api/accounting/invoices?companyId={company.Id}&kind=Sales&from={day}&to={day}"), Ct))!;
        var invoices = await Invoices();
        Assert.Equal(3, invoices.Count);
        var summary = invoices.Single(i => i.Id == shift.Id);
        Assert.Equal((200m, 26.09m, 0m, shift.Number), (summary.GrandTotal, summary.VatAmount, summary.Outstanding, summary.OrderReference));
        Assert.Equal(("0012345678", 0m), (invoices.Single(i => i.Id == withTin.Id).PartyTin, invoices.Single(i => i.Id == withTin.Id).Outstanding));
        Assert.Equal((253m, 200m), (invoices.Single(i => i.Id == onCredit.Id).GrandTotal, invoices.Single(i => i.Id == onCredit.Id).Outstanding));
        Assert.Equal(3, (await cashier.GetFromJsonAsync<List<ShiftDto>>(U($"/api/restaurant/outlets/{p.Outlet.Id}/shifts"), Ct))!.Single().Invoices.Count);

        async Task<Dictionary<string, decimal>> Balances()
        {
            var tb = await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={company.Id}&asOf={day}"), Ct);
            Assert.Equal(tb!.TotalDebit, tb.TotalCredit);
            return tb.Rows.ToDictionary(r => r.Code, r => Math.Abs(r.Balance));
        }

        var books = await Balances();
        Assert.Equal((250m, 253m, 200m, 613.91m, 92.09m, 3m), (books["1110"], books["1120"], books["1200"], books["4100"], books["2300"], books["6900"]));
        Assert.Equal(92.09m, (await admin.GetFromJsonAsync<VatReportDto>(U($"/api/accounting/reports/vat?companyId={company.Id}&from={day}&to={day}"), Ct))!.OutputVat);

        // The next shift gives money back for the first one's bills: credit notes, and less owed by the customer.
        shift = await Open(100m);
        await Refund(withTin, "Cash", 100m);
        await Refund(onCredit, "Credit", 50m);
        await OkAsync<ShiftDto>(await cashier.PostAsJsonAsync(U($"/api/restaurant/shifts/{shift.Id}/close"), new { countedCash = 0m }, Ct));
        await DeliverAsync(company.Id);
        invoices = await Invoices();
        Assert.Equal([(50m, "Blue Nile NGO"), (100m, "Abay Trading")], invoices.Where(i => i.IsReturn).OrderBy(i => i.GrandTotal).Select(i => (i.GrandTotal, i.PartyName)));
        Assert.Equal(150m, invoices.Single(i => i.Id == onCredit.Id).Outstanding);
        books = await Balances();
        Assert.Equal((150m, 150m), (books["1110"], books["1200"]));
        var statement = await admin.GetFromJsonAsync<PartyStatementDto>(U($"/api/accounting/reports/party-statement?companyId={company.Id}&partyId={customer.Id}&kind=Sales&from={day}&to={day}"), Ct);
        Assert.Equal((150m, 150m), (statement!.Closing, statement.Ageing.Total));
    }
}
