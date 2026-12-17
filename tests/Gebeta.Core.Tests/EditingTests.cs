using Gebeta.Core.Domain.Companies;
using Gebeta.Core.Domain.Employees;
using Gebeta.Core.Domain.Parties;

namespace Gebeta.Core.Tests;

public class EditingTests
{
    private static readonly Guid CompanyId = Guid.CreateVersion7();
    private static readonly DateOnly Joined = new(2024, 1, 15);

    private static Employee NewEmployee() => Employee.Create(CompanyId, "EMP-00001", "Almaz", "Tesfaye", null, Gender.Female, Joined, null).Value;

    [Fact]
    public void An_employee_can_be_corrected_but_keeps_the_number()
    {
        var e = NewEmployee();
        Assert.True(e.Update("Almaz", "Tesfaye", "Bekele", Gender.Female, Joined.AddDays(-5), "0012345678").IsSuccess);
        Assert.Equal("Almaz Tesfaye Bekele", e.FullName);
        Assert.Equal("0012345678", e.Tin?.Value);
        Assert.Equal("EMP-00001", e.Number);
        Assert.True(e.Update("", "Tesfaye", null, Gender.Female, Joined, null).IsFailure);
        Assert.True(e.Update("Almaz", "Tesfaye", null, Gender.Female, Joined, "12").IsFailure);
        Assert.Equal("Almaz Tesfaye Bekele", e.FullName); // a refused change leaves the record as it was
    }

    [Fact]
    public void Leaving_once_and_taking_back_a_mistake()
    {
        var e = NewEmployee();
        Assert.True(e.Leave(Joined.AddDays(-1)).IsFailure);
        Assert.True(e.Leave(new DateOnly(2026, 10, 31)).IsSuccess);
        Assert.Equal(EmployeeStatus.Left, e.Status);
        Assert.True(e.Leave(new DateOnly(2026, 11, 30)).IsFailure);
        Assert.True(e.Update("Almaz", "Tesfaye", null, Gender.Female, new DateOnly(2026, 11, 15), null).IsFailure); // joined after leaving

        Assert.True(e.Rejoin().IsSuccess);
        Assert.Equal(EmployeeStatus.Active, e.Status);
        Assert.Null(e.DateOfLeaving);
        Assert.True(e.Rejoin().IsFailure);
    }

    [Fact]
    public void A_company_changes_name_and_vat_registration_but_not_tin_or_abbreviation()
    {
        var company = Company.Create("Abay Systems", "ABS", LegalForm.PrivateLimitedCompany, "0012345678").Value;
        Assert.False(company.IsVatRegistered);
        Assert.True(company.Update("Abay Systems PLC", "VAT-123", "AA/14/2019").IsSuccess);
        Assert.True(company.IsVatRegistered);
        Assert.Equal("Abay Systems PLC", company.Name);
        Assert.Equal("ABS", company.Abbreviation);
        Assert.True(company.Update(" ", null, null).IsFailure);
        Assert.True(company.Update("Abay Systems PLC", null, null).IsSuccess);
        Assert.False(company.IsVatRegistered);
    }

    [Fact]
    public void A_party_is_edited_with_the_same_checks_as_when_created()
    {
        var party = Party.Create(CompanyId, "Merkato Traders", PartyType.Customer, null, null, null).Value;
        Assert.True(party.Update("Merkato Traders PLC", PartyType.Both, "0800000012", "VAT-12", "+251911000000").IsSuccess);
        Assert.Equal(PartyType.Both, party.Type);
        Assert.True(party.IsVatRegistered);
        Assert.True(party.Update("Merkato Traders PLC", PartyType.Both, "bad", null, null).IsFailure);
        Assert.Equal("0800000012", party.Tin?.Value);
    }

    [Fact]
    public void Only_customers_have_a_credit_limit_and_it_is_never_negative()
    {
        Assert.Equal(500_000m, Party.Create(CompanyId, "Merkato Traders", PartyType.Customer, null, null, null, 500_000m).Value.CreditLimit);
        Assert.Equal(0m, Party.Create(CompanyId, "Cash only", PartyType.Both, null, null, null, 0m).Value.CreditLimit);
        Assert.True(Party.Create(CompanyId, "Awash Chemicals", PartyType.Supplier, null, null, null, 1m).IsFailure);
        Assert.True(Party.Create(CompanyId, "Merkato Traders", PartyType.Customer, null, null, null, -1m).IsFailure);
        Assert.True(Party.Create(CompanyId, "Merkato Traders", PartyType.Customer, null, null, null, 10.005m).IsFailure);

        var party = Party.Create(CompanyId, "Merkato Traders", PartyType.Customer, null, null, null, 100m).Value;
        Assert.True(party.Update("Merkato Traders", PartyType.Customer, null, null, null).IsSuccess);
        Assert.Null(party.CreditLimit); // editing sends the whole party; no limit given removes it
    }

    [Theory]
    [InlineData(100, 50, 30, 30, false)] // 80 after, within 100
    [InlineData(100, 90, 30, 30, true)] // 120 after
    [InlineData(100, 100, 0, 0, false)] // adds nothing: at the limit is not over
    [InlineData(100, 150, 0, 0, false)] // already over, but billing an order already counted adds nothing
    public void A_document_is_over_when_what_it_adds_takes_the_customer_above_the_limit(int limit, int exposure, int amount, int adds, bool over)
    {
        Assert.Equal(adds, CreditPosition.Adds(amount, 0m));
        Assert.Equal(over, CreditPosition.IsOver(limit, exposure, CreditPosition.Adds(amount, 0m)));
        Assert.False(CreditPosition.IsOver(null, exposure, amount)); // no limit, never over
    }

    [Fact]
    public void An_invoice_for_an_order_adds_only_what_goes_beyond_the_order()
    {
        Assert.Equal(0m, CreditPosition.Adds(30m, 60m)); // the order's 60 not yet billed already counts
        Assert.Equal(10m, CreditPosition.Adds(70m, 60m)); // billed more than was left on the order
        Assert.Equal(70m, CreditPosition.Adds(70m, 0m));
    }
}
