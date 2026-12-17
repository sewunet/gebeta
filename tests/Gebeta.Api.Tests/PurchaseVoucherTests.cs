using System.Net;
using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Buying from a seller without a TIN who gives no invoice: the company makes out a numbered purchase voucher naming the seller.</summary>
public class PurchaseVoucherTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task A_purchase_without_tin_or_invoice_needs_the_sellers_identity_and_gets_a_voucher_number()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Voucher Mill PLC", Ct);
        var id = company.Id;
        var farmers = await (await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Local wheat farmers", type = "Supplier" }, Ct))
            .Content.ReadFromJsonAsync<PartyDto>(Ct);
        var trader = await (await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Adama Grain Traders", type = "Supplier", tin = "0040000777" }, Ct))
            .Content.ReadFromJsonAsync<PartyDto>(Ct);

        async Task<InvoiceDto> Draft(Guid party, object? seller = null, string? supplierInvoiceNumber = null) =>
            (await (await admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
            {
                kind = "Purchase", companyId = id, partyId = party, postingDate = "2026-11-20", supplierInvoiceNumber, seller,
                lines = new object[] { new { description = "Wheat, 12 qt", quantity = 12, rate = 6_300m, accountCode = "6900", isService = false } },
            }, Ct)).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;
        Task<HttpResponseMessage> Submit(InvoiceDto invoice) => admin.PostAsync(U($"/api/accounting/invoices/{invoice.Id}/submit"), null, Ct);

        // No TIN, no invoice, nobody named: refused until the seller is identified.
        var unnamed = await Draft(farmers!.Id);
        Assert.True(unnamed.NeedsPurchaseVoucher);
        var refused = await Submit(unnamed);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("purchase voucher", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync(U($"/api/accounting/invoices/{unnamed.Id}/seller"),
            new { name = "Ato Tesfaye Bekele", idNumber = "AD/03/112233", address = "Dodota woreda, kebele 04", phone = "+251 91 123 4567" }, Ct)).StatusCode);
        var first = (await (await Submit(unnamed)).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;
        Assert.Equal(("PV-2019-00001", "Ato Tesfaye Bekele", "AD/03/112233", "Dodota woreda, kebele 04"),
            (first.PurchaseVoucherNumber, first.SellerName, first.SellerIdNumber, first.SellerAddress));

        // Named when the draft is made; the vouchers are numbered in their own series.
        var second = (await (await Submit(await Draft(farmers.Id, new { name = "W/ro Almaz Girma", address = "Adama, kebele 11" }))).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;
        Assert.Equal("PV-2019-00002", second.PurchaseVoucherNumber);

        // A supplier with a TIN, or one whose invoice number is entered, needs no voucher.
        var withTin = (await (await Submit(await Draft(trader!.Id))).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;
        Assert.Equal((false, (string?)null), (withTin.NeedsPurchaseVoucher, withTin.PurchaseVoucherNumber));
        var withInvoice = (await (await Submit(await Draft(farmers.Id, supplierInvoiceNumber: "HANDWRITTEN-7"))).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;
        Assert.Null(withInvoice.PurchaseVoucherNumber);

        // The seller can no longer be changed once submitted.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(U($"/api/accounting/invoices/{first.Id}/seller"), new { name = "Someone else", address = "x" }, Ct)).StatusCode);
    }
}
