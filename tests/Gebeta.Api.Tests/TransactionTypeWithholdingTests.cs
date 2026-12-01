using System.Net.Http.Json;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;

namespace Gebeta.Api.Tests;

/// <summary>Withholding tax is taken only in B2B and B2G dealings; a B2C or G2C party is never withheld on, whatever the amount.</summary>
public class TransactionTypeWithholdingTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task Withholding_applies_to_business_and_government_parties_only()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Transaction Type PLC", Ct);
        var id = company.Id;
        async Task<PartyDto> Party(object body) => (await (await admin.PostAsJsonAsync(U("/api/core/parties"), body, Ct)).Content.ReadFromJsonAsync<PartyDto>(Ct))!;

        // Not given: B2B with a TIN, B2C without.
        var business = await Party(new { companyId = id, name = "Nazret Cleaning PLC", type = "Supplier", tin = "0040000881" });
        var person = await Party(new { companyId = id, name = "Ato Girma (casual)", type = "Supplier" });
        Assert.Equal(("B2B", "B2C"), (business.TransactionType, person.TransactionType));
        var ministry = await Party(new { companyId = id, name = "Adama City Water Authority", type = "Both", tin = "0040000882", transactionType = "B2G" });
        var consumer = await Party(new { companyId = id, name = "Walk-in customer", type = "Customer", tin = "0040000883", transactionType = "B2C" });

        var billNo = 0;
        async Task<InvoiceDto> Draft(string kind, Guid party, bool customerWithholds = false) =>
            (await (await admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
            {
                kind, companyId = id, partyId = party, postingDate = "2026-11-20", supplierInvoiceNumber = kind == "Purchase" ? $"S-{++billNo}" : null, customerWithholds,
                lines = new object[] { new { description = "Cleaning, Hidar", quantity = 1, rate = 12_000m, accountCode = kind == "Purchase" ? "6900" : "4100", isService = true } },
            }, Ct)).Content.ReadFromJsonAsync<InvoiceDto>(Ct))!;

        Assert.Equal(360m, (await Draft("Purchase", business.Id)).WithholdingAmount);
        Assert.Equal(360m, (await Draft("Purchase", ministry.Id)).WithholdingAmount);
        Assert.Equal(0m, (await Draft("Purchase", person.Id)).WithholdingAmount);
        Assert.Equal(360m, (await Draft("Sales", ministry.Id, customerWithholds: true)).WithholdingAmount);
        Assert.Equal(0m, (await Draft("Sales", consumer.Id, customerWithholds: true)).WithholdingAmount);

        // Editing a party without giving the type keeps it; giving one changes it.
        var kept = (await (await admin.PutAsJsonAsync(U($"/api/core/parties/{ministry.Id}"), new { name = ministry.Name, type = "Both", tin = ministry.Tin }, Ct))
            .Content.ReadFromJsonAsync<PartyDto>(Ct))!;
        Assert.Equal("B2G", kept.TransactionType);
        var changed = (await (await admin.PutAsJsonAsync(U($"/api/core/parties/{person.Id}"), new { name = person.Name, type = "Supplier", transactionType = "B2B" }, Ct))
            .Content.ReadFromJsonAsync<PartyDto>(Ct))!;
        Assert.Equal("B2B", changed.TransactionType);
        Assert.Equal(3_600m, (await Draft("Purchase", person.Id)).WithholdingAmount); // a business supplier without a TIN: 30%
    }
}
