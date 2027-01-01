using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Accounting.Application;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Messaging;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Infrastructure.Persistence;
using Gebeta.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Api.Tests;

/// <summary>
/// Savings and Loans end to end: the accounts set up, products, members, compulsory and voluntary savings with a teller's mistake cancelled and amended,
/// a loan refused for too little savings, edited, approved, paid out less its fee and repaid, interest less 5% tax, arrears, the collection sheet, the
/// portfolio at risk, the provision, a write-off, and the general ledger agreeing with all of it at the member's branch.
/// </summary>
public class MicrofinanceApiTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task RefusedAsync(HttpResponseMessage response, HttpStatusCode status, string? saying = null)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        if (saying is not null)
        {
            Assert.Contains(saying, body, StringComparison.Ordinal);
        }
    }

    /// <summary>Hands the company's pending Savings and Loans journals to Accounting, as RabbitMQ would.</summary>
    private async Task DeliverJournalsAsync(Guid companyId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MicrofinanceDbContext>();

        // Cancellations name only their source: deliver those of this company's journals (the other tests run alongside).
        var mine = (await db.Set<OutboxMessage>().AsNoTracking().Where(m => m.ClrType.Contains(nameof(MicrofinanceJournalRequested))).ToListAsync(Ct))
            .Select(m => JsonSerializer.Deserialize<MicrofinanceJournalRequested>(m.Payload, MessagingModel.Json)!).Where(e => e.CompanyId == companyId)
            .Select(e => e.SourceId).ToHashSet();
        foreach (var message in await db.Set<OutboxMessage>().Where(m => m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            var unitOfWork = inner.ServiceProvider.GetRequiredService<IAccountingUnitOfWork>();
            if (message.ClrType.Contains(nameof(MicrofinanceJournalRequested), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<MicrofinanceJournalRequested>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<MicrofinanceJournalRequestedConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else if (message.ClrType.Contains(nameof(MicrofinanceJournalCancelled), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<MicrofinanceJournalCancelled>(message.Payload, MessagingModel.Json)!;
                if (!mine.Contains(e.SourceId))
                {
                    continue;
                }

                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<MicrofinanceJournalCancelledConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else
            {
                continue;
            }

            message.ProcessedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task Members_save_and_borrow_and_the_ledger_agrees()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Lemlem Savings and Credit Cooperative", Ct, "Cooperative");
        var id = company.Id;
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3)); // Addis Ababa
        var day0 = today.AddDays(-120);

        // The accounts the products post to are added to the chart; a product naming an account that does not exist is refused.
        var added = await OkAsync<List<string>>(await admin.PostAsync(U($"/api/microfinance/companies/{id}/accounts"), null, Ct));
        Assert.Equal(["1600", "1650", "2500", "2510", "2520", "3150", "4320", "4330", "4340", "4350", "6800", "6850"], added);
        Assert.Empty(await OkAsync<List<string>>(await admin.PostAsync(U($"/api/microfinance/companies/{id}/accounts"), null, Ct)));
        var branch = await OkAsync<CostCenterDto>(await admin.PostAsJsonAsync(U("/api/core/cost-centers"), new { companyId = id, code = "ADM", name = "Adama branch" }, Ct));

        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/microfinance/savings-products"), new
        {
            companyId = id, code = "XXX", name = "Bad", kind = "Voluntary", annualRate = 0.07m, minimumBalance = 0m, accountCode = "2999",
        }, Ct), HttpStatusCode.BadRequest, "2999");
        var compulsory = await OkAsync<SavingsProductDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-products"), new
        {
            companyId = id, code = "cmp", name = "Compulsory savings", kind = "Compulsory", annualRate = 0.07m, minimumBalance = 0m,
        }, Ct));
        var voluntary = await OkAsync<SavingsProductDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-products"), new
        {
            companyId = id, code = "VOL", name = "Voluntary savings", kind = "Voluntary", annualRate = 0.07m, minimumBalance = 50m,
        }, Ct));
        Assert.Equal(("CMP", "2510", 0.05m), (compulsory.Code, compulsory.AccountCode, compulsory.InterestTaxRate));
        var general = await OkAsync<LoanProductDto>(await admin.PostAsJsonAsync(U("/api/microfinance/loan-products"), new
        {
            companyId = id, code = "GEN", name = "General loan", annualRate = 0.18m, method = "DecliningBalance", minAmount = 1_000m, maxAmount = 300_000m,
            maxTermMonths = 24, serviceFeeRate = 0.02m, requiredSavingsRate = 0.25m, guarantorsRequired = 1,
        }, Ct));

        // Members
        object MemberBody(string first, string father, string? nationalId, DateOnly? born = null) => new
        {
            companyId = id, firstName = first, fatherName = father, grandfatherName = "Ayana", gender = "Female", dateOfBirth = Iso(born ?? new DateOnly(1988, 3, 1)),
            phone = "0911000111", nationalId, address = "Adama, kebele 04", branchId = branch.Id, joinedOn = Iso(day0), employer = "Adama Science and Technology University",
        };
        var almaz = await OkAsync<MemberDto>(await admin.PostAsJsonAsync(U("/api/microfinance/members"), MemberBody("Almaz", "Bekele", "FAN-1001"), Ct));
        var hana = await OkAsync<MemberDto>(await admin.PostAsJsonAsync(U("/api/microfinance/members"), MemberBody("Hana", "Girma", "FAN-1002"), Ct));
        Assert.Equal(("Almaz Bekele Ayana", "Adama branch", "MBR-00001"), (almaz.FullName, almaz.BranchName, almaz.Number));
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/microfinance/members"), MemberBody("Other", "Person", "FAN-1001"), Ct), HttpStatusCode.Conflict);
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/microfinance/members"), MemberBody("Young", "Person", null, day0.AddYears(-16)), Ct), HttpStatusCode.BadRequest);

        // Savings: compulsory and voluntary, deposits, a refused withdrawal of compulsory savings, a teller's mistake cancelled and amended.
        var almazCompulsory = await OkAsync<SavingsAccountDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-accounts"),
            new { memberId = almaz.Id, productId = compulsory.Id, openedOn = Iso(day0) }, Ct));
        var almazVoluntary = await OkAsync<SavingsAccountDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-accounts"),
            new { memberId = almaz.Id, productId = voluntary.Id, openedOn = Iso(day0) }, Ct));
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/microfinance/savings-accounts"), new { memberId = almaz.Id, productId = voluntary.Id, openedOn = Iso(day0) }, Ct),
            HttpStatusCode.Conflict);
        Task<HttpResponseMessage> Counter(Guid account, string kind, int day, decimal amount, Guid? amends = null) =>
            admin.PostAsJsonAsync(U("/api/microfinance/savings-transactions"), new
            {
                accountId = account, kind, date = Iso(day0.AddDays(day)), amount, cashAccountCode = "1110", reference = $"R-{day}", amendedFromId = amends,
            }, Ct);
        await OkAsync<SavingsTransactionDto>(await Counter(almazCompulsory.Id, "Deposit", 5, 10_000m));
        await OkAsync<SavingsTransactionDto>(await Counter(almazVoluntary.Id, "Deposit", 5, 5_000m));
        await RefusedAsync(await Counter(almazCompulsory.Id, "Withdrawal", 10, 500m), HttpStatusCode.BadRequest, "closed");
        await RefusedAsync(await Counter(almazVoluntary.Id, "Withdrawal", 10, 4_960m), HttpStatusCode.BadRequest, "4,950.00");
        await OkAsync<SavingsTransactionDto>(await Counter(almazVoluntary.Id, "Withdrawal", 15, 1_000m));
        var wrong = await OkAsync<SavingsTransactionDto>(await Counter(almazVoluntary.Id, "Deposit", 16, 777m));
        var cancelled = await OkAsync<SavingsTransactionDto>(await admin.PostAsync(U($"/api/microfinance/savings-transactions/{wrong.Id}/cancel"), null, Ct));
        Assert.Equal("Cancelled", cancelled.Status);
        var right = await OkAsync<SavingsTransactionDto>(await Counter(almazVoluntary.Id, "Deposit", 16, 770m, wrong.Id));
        Assert.Equal(wrong.Number, right.AmendedFromNumber);
        var statement = await OkAsync<SavingsStatementDto>(await admin.GetAsync(U($"/api/microfinance/savings-accounts/{almazVoluntary.Id}"), Ct));
        Assert.Equal((4_770m, 4_770m), (statement.Account.Balance, statement.Transactions[^1].BalanceAfter));

        // A loan: too little savings for 50,000, so the draft is cut to 40,000 (25% is 10,000), approved, paid out less its 2% fee. Approved straight away by
        // whoever applied: the appraisal, maker-checker and agreement are tested in LoanApprovalTests.
        await admin.LoanRulesAsync(id);
        object LoanBody(decimal amount) => new
        {
            memberId = almaz.Id, productId = general.Id, appliedOn = Iso(day0.AddDays(25)), principal = amount, termMonths = 12, purpose = "Stock for a small shop",
            guarantors = new[] { new { memberId = hana.Id, amount = (decimal?)null } },
        };
        var loan = await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U("/api/microfinance/loans"), LoanBody(50_000m), Ct));
        Assert.Equal(("Applied", 12, 1_000m), (loan.Status, loan.Schedule.Count, loan.ServiceFee));
        await RefusedAsync(await admin.PostAsync(U($"/api/microfinance/loans/{loan.Id}/approve"), null, Ct), HttpStatusCode.BadRequest, "12,500.00");
        loan = await OkAsync<LoanDto>(await admin.PutAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}"), LoanBody(40_000m), Ct));
        loan = await OkAsync<LoanDto>(await admin.PostAsync(U($"/api/microfinance/loans/{loan.Id}/approve"), null, Ct));
        Assert.Equal(("Approved", "Hana Girma Ayana"), (loan.Status, Assert.Single(loan.Guarantors).MemberName));
        await RefusedAsync(await admin.PutAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}"), LoanBody(30_000m), Ct), HttpStatusCode.BadRequest);
        loan = await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/disburse"), new { on = Iso(day0.AddDays(30)), fromAccountCode = "1110" }, Ct));
        Assert.Equal(("Active", 40_000m, Iso(day0.AddDays(30).AddMonths(1))), (loan.Status, loan.Outstanding, Iso(loan.Schedule[0].DueOn)));

        // Compulsory savings stay while the loan is open; a member who guarantees an open loan cannot leave.
        await RefusedAsync(await admin.PostAsJsonAsync(U($"/api/microfinance/savings-accounts/{almazCompulsory.Id}/close"), new { date = Iso(today) }, Ct),
            HttpStatusCode.BadRequest, loan.Number!);
        await RefusedAsync(await admin.PostAsJsonAsync(U($"/api/microfinance/members/{hana.Id}/exit"), new { on = Iso(today) }, Ct), HttpStatusCode.BadRequest, "guarantees");

        // The first instalment repaid on its day; a wrong repayment cancelled; the second instalment left unpaid.
        var first = loan.Schedule[0];
        Task<HttpResponseMessage> Repay(DateOnly on, decimal amount) =>
            admin.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/repayments"), new { on = Iso(on), amount, cashAccountCode = "1110", reference = "R-loan" }, Ct);
        var oops = await OkAsync<LoanRepaymentDto>(await Repay(first.DueOn, 100m));
        Assert.Equal((0m, 100m), (oops.Principal, oops.Interest));
        await OkAsync<LoanRepaymentDto>(await admin.PostAsync(U($"/api/microfinance/repayments/{oops.Id}/cancel"), null, Ct));
        var repaid = await OkAsync<LoanRepaymentDto>(await Repay(first.DueOn, first.Total));
        Assert.Equal((first.Principal, 600m), (repaid.Principal, repaid.Interest)); // 1.5% of 40,000
        await RefusedAsync(await Repay(first.DueOn.AddDays(-1), 10m), HttpStatusCode.BadRequest, "date order");

        loan = await OkAsync<LoanDto>(await admin.GetAsync(U($"/api/microfinance/loans/{loan.Id}"), Ct));
        var second = loan.Schedule[1];
        var late = today.DayNumber - second.DueOn.DayNumber;
        Assert.True(late > 0, "the second instalment is overdue");
        Assert.Equal((late, second.Total, "Overdue"), (loan.DaysInArrears, loan.Overdue, second.Status));

        // The collection sheet and the portfolio at risk.
        var due = await OkAsync<List<DueRowDto>>(await admin.GetAsync(U($"/api/microfinance/due?companyId={id}&from={Iso(today)}&to={Iso(today.AddDays(31))}"), Ct));
        Assert.Equal(2, due[0].Installment);
        Assert.Equal(late, due[0].DaysLate);
        var portfolio = await OkAsync<PortfolioDto>(await admin.GetAsync(U($"/api/microfinance/portfolio?companyId={id}"), Ct));
        var row = Assert.Single(portfolio.Loans);
        Assert.Equal((40_000m - first.Principal, late >= 30 ? "SpecialMention" : "Pass"), (row.Outstanding, row.Classification));
        Assert.Equal("Adama branch", Assert.Single(portfolio.Branches).BranchName);

        // Interest on voluntary savings to yesterday: 5% withheld; the period is then closed to back-dated entries.
        var preview = await OkAsync<InterestRunDto>(await admin.GetAsync(U($"/api/microfinance/interest-runs/preview?productId={voluntary.Id}&from={Iso(day0)}&to={Iso(today.AddDays(-1))}"), Ct));
        var interestLine = Assert.Single(preview.Lines);
        Assert.Equal(Math.Round(interestLine.Gross * 0.05m, 2, MidpointRounding.AwayFromZero), interestLine.Tax);
        var run = await OkAsync<InterestRunDto>(await admin.PostAsJsonAsync(U("/api/microfinance/interest-runs"),
            new { productId = voluntary.Id, from = Iso(day0), to = Iso(today.AddDays(-1)) }, Ct));
        Assert.Equal((preview.Gross, preview.Tax, "Submitted"), (run.Gross, run.Tax, run.Status));
        await RefusedAsync(await Counter(almazVoluntary.Id, "Deposit", 100, 10m), HttpStatusCode.BadRequest, "Interest is posted");
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/microfinance/interest-runs"), new { productId = voluntary.Id, from = Iso(today.AddDays(-5)), to = Iso(today.AddDays(-1)) }, Ct),
            HttpStatusCode.BadRequest, "start the period after");

        // The provision brought to what the classes require; the same again is refused.
        var provision = await OkAsync<ProvisionRunDto>(await admin.PostAsJsonAsync(U("/api/microfinance/provisions"), new { companyId = id, on = Iso(today) }, Ct));
        Assert.Equal((portfolio.Required, 0m, portfolio.Required), (provision.Required, provision.BookedBefore, provision.Adjustment));
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/microfinance/provisions"), new { companyId = id, on = Iso(today) }, Ct), HttpStatusCode.BadRequest, "already");

        // The ledger, at the branch.
        await DeliverJournalsAsync(id);
        async Task<decimal> Balance(string code) =>
            (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf={Iso(today)}"), Ct))!
                .Rows.Where(r => r.Code == code).Sum(r => r.Debit - r.Credit); // debit less credit, whatever the account's side
        var outstanding = 40_000m - first.Principal;
        Assert.Equal(outstanding, await Balance("1600"));
        Assert.Equal(-10_000m, await Balance("2510"));
        Assert.Equal(-(4_770m + run.Net), await Balance("2500"));
        Assert.Equal(-run.Tax, await Balance("2400"));
        Assert.Equal(run.Gross, await Balance("6800"));
        Assert.Equal(-800m, await Balance("4330"));
        Assert.Equal(-600m, await Balance("4320"));
        Assert.Equal(provision.Required, await Balance("6850"));
        Assert.Equal(-provision.Required, await Balance("1650"));
        Assert.Equal(10_000m + 5_000m + 770m - 1_000m - 39_200m + first.Total, await Balance("1110")); // the cancelled deposit and repayment reversed

        // Written off by the board: the loan leaves the books against the provision.
        loan = await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/write-off"), new { on = Iso(today), reference = "Board minute 14/2019" }, Ct));
        Assert.Equal(("WrittenOff", outstanding), (loan.Status, loan.WrittenOffAmount));
        await DeliverJournalsAsync(id);
        Assert.Equal(0m, await Balance("1600"));
        Assert.Equal(outstanding - provision.Required, await Balance("1650"));
        portfolio = await OkAsync<PortfolioDto>(await admin.GetAsync(U($"/api/microfinance/portfolio?companyId={id}"), Ct));
        Assert.Equal((0, provision.Required - outstanding), (portfolio.Count, portfolio.Booked));

        // Members and loans take attachments (an ID copy, the application form, the committee minute).
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(U($"/api/attachments?companyId={id}&entityId={loan.Id}"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(U($"/api/attachments?companyId={id}&entityId={almaz.Id}"), Ct)).StatusCode);

        var members = await OkAsync<List<MemberDto>>(await admin.GetAsync(U($"/api/microfinance/members?companyId={id}&search=almaz"), Ct));
        Assert.Equal(10_000m + 4_770m + run.Net, Assert.Single(members).Savings);
    }
}
