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
/// Savings and Loans after the payout: a late repayment with its penalty, a reschedule that capitalises the arrears, a recovery on a loan written off,
/// a loan, savings and shares taken on from an old system, a fixed-term deposit broken early and moved to voluntary savings, a weekly loan, members'
/// shares and the dividend the general assembly declared, the text-message reminders, and the general ledger agreeing with all of it.
/// </summary>
public class MicrofinanceServicingApiTests(GebetaApiFactory factory)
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
    public async Task Loans_are_serviced_balances_taken_on_and_dividends_paid_and_the_ledger_agrees()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Lemlem Savings and Credit Cooperative II", Ct, "Cooperative");
        var id = company.Id;
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var day0 = today.AddDays(-200);
        DateOnly D(int days) => day0.AddDays(days);

        await OkAsync<List<string>>(await admin.PostAsync(U($"/api/microfinance/companies/{id}/accounts"), null, Ct));
        var branch = await OkAsync<CostCenterDto>(await admin.PostAsJsonAsync(U("/api/core/cost-centers"), new { companyId = id, code = "ADM", name = "Adama branch" }, Ct));

        // Settings: shares of 100 birr, at least 5 a member; reminders three days ahead.
        var defaults = await OkAsync<MicrofinanceSettingsDto>(await admin.GetAsync(U($"/api/microfinance/settings?companyId={id}"), Ct));
        Assert.Equal(("4340", "3900", 100m, 0.10m, false), (defaults.RecoveryIncomeAccountCode, defaults.TakeOnAccountCode, defaults.ShareValue, defaults.DividendTaxRate,
            defaults.SmsGateway));
        var settings = await OkAsync<MicrofinanceSettingsDto>(await admin.PutAsJsonAsync(U("/api/microfinance/settings"), defaults with
        {
            MinimumShares = 5, RemindersEnabled = true, ReminderDaysBefore = 3, SmsSignature = "Lemlem SACCO",
        }, Ct));
        Assert.Equal((5, true, 3), (settings.MinimumShares, settings.RemindersEnabled, settings.ReminderDaysBefore));
        await admin.LoanRulesAsync(id); // loans approved and paid out straight away: the decision itself is tested in LoanApprovalTests

        var voluntary = await OkAsync<SavingsProductDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-products"), new
        {
            companyId = id, code = "VOL", name = "Voluntary savings", kind = "Voluntary", annualRate = 0.07m, minimumBalance = 0m,
        }, Ct));
        var fixedTerm = await OkAsync<SavingsProductDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-products"), new
        {
            companyId = id, code = "FTD", name = "Fixed deposit, 6 months", kind = "FixedTerm", annualRate = 0.10m, minimumBalance = 10_000m, termMonths = 6, earlyRate = 0.05m,
        }, Ct));
        Assert.Equal(("2520", 6, 0.05m), (fixedTerm.AccountCode, fixedTerm.TermMonths, fixedTerm.EarlyRate));
        var group = await OkAsync<LoanProductDto>(await admin.PostAsJsonAsync(U("/api/microfinance/loan-products"), new
        {
            companyId = id, code = "GRP", name = "Group loan", annualRate = 0.12m, method = "Flat", minAmount = 1_000m, maxAmount = 300_000m, maxTermMonths = 24,
            serviceFeeRate = 0m, requiredSavingsRate = 0m, guarantorsRequired = 0, penaltyRate = 0.365m, penaltyGraceDays = 3,
        }, Ct));
        Assert.Equal(("Monthly", 0.365m, 3, "4350"), (group.Frequency, group.PenaltyRate, group.PenaltyGraceDays, group.PenaltyIncomeAccountCode));

        async Task<MemberDto> Member(string first, DateOnly joined, string phone = "0911000111", string? language = null) =>
            await OkAsync<MemberDto>(await admin.PostAsJsonAsync(U("/api/microfinance/members"), new
            {
                companyId = id, firstName = first, fatherName = "Bekele", gender = "Female", phone, branchId = branch.Id, joinedOn = Iso(joined), language,
            }, Ct));
        var almaz = await Member("Almaz", day0);
        var hana = await Member("Hana", day0);
        var kebede = await Member("Kebede", day0.AddDays(-200), language: "en");
        Assert.Equal(("am", "en"), (almaz.Language, kebede.Language));

        async Task<LoanDto> PaidOut(MemberDto member, int paidOn, int firstDue, decimal principal = 60_000m)
        {
            var loan = await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U("/api/microfinance/loans"), new
            {
                memberId = member.Id, productId = group.Id, appliedOn = Iso(D(paidOn)), principal, termMonths = 12, purpose = "Shop stock",
            }, Ct));
            await OkAsync<LoanDto>(await admin.PostAsync(U($"/api/microfinance/loans/{loan.Id}/approve"), null, Ct));
            return await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/disburse"),
                new { on = Iso(D(paidOn)), fromAccountCode = "1110", firstRepaymentOn = Iso(D(firstDue)) }, Ct));
        }

        // A weekly loan: 52 instalments for a year, a week apart.
        var weekly = await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U("/api/microfinance/loans"), new
        {
            memberId = almaz.Id, productId = group.Id, appliedOn = Iso(D(1)), principal = 52_000m, termMonths = 12, purpose = "Vegetable trade", frequency = "Weekly",
        }, Ct));
        Assert.Equal(("Weekly", 52, 7), (weekly.Frequency, weekly.Instalments, weekly.Schedule[1].DueOn.DayNumber - weekly.Schedule[0].DueOn.DayNumber));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(U($"/api/microfinance/loans/{weekly.Id}"), Ct)).StatusCode);

        // A repayment ten days late pays a penalty for the seven days past the grace.
        var loan = await PaidOut(almaz, 10, 40);
        var late = await OkAsync<LoanRepaymentDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/repayments"),
            new { on = Iso(D(50)), amount = 5_639.20m, cashAccountCode = "1110" }, Ct));
        Assert.Equal((5_000m, 600m, 39.20m), (late.Principal, late.Interest, late.Penalty));

        // Rescheduled after two missed instalments: their 1,200 of interest capitalised; the repayment before it stays.
        var rescheduled = await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/reschedule"), new
        {
            on = Iso(D(120)), termMonths = 12, capitaliseInterest = true, reason = "Drought: the harvest failed",
        }, Ct));
        Assert.Equal((1, 1_200m, 56_200m), (rescheduled.Reschedules, rescheduled.CapitalisedInterest, rescheduled.Outstanding));
        Assert.Equal(13, rescheduled.Schedule.Count);
        Assert.Equal(2, rescheduled.Schedule[1].Number);
        await RefusedAsync(await admin.PostAsync(U($"/api/microfinance/repayments/{late.Id}/cancel"), null, Ct), "rescheduled after");
        await RefusedAsync(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/repayments"), new { on = Iso(D(110)), amount = 100m }, Ct), "rescheduled on");

        // Written off, then recovered in part.
        var bad = await PaidOut(hana, 10, 40, 30_000m);
        await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{bad.Id}/write-off"), new { on = Iso(D(150)), reference = "Board 4/2019" }, Ct));
        await RefusedAsync(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{bad.Id}/recoveries"), new { on = Iso(D(160)), amount = 30_000.01m }, Ct),
            "still to be recovered");
        var first = await OkAsync<LoanRecoveryDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{bad.Id}/recoveries"),
            new { on = Iso(D(160)), amount = 4_000m, reference = "Court order" }, Ct));
        await OkAsync<LoanRecoveryDto>(await admin.PostAsync(U($"/api/microfinance/recoveries/{first.Id}/cancel"), null, Ct));
        await OkAsync<LoanRecoveryDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{bad.Id}/recoveries"), new { on = Iso(D(161)), amount = 5_000m }, Ct));
        var badNow = await OkAsync<LoanDto>(await admin.GetAsync(U($"/api/microfinance/loans/{bad.Id}"), Ct));
        Assert.Equal(("WrittenOff", 5_000m, 2), (badNow.Status, badNow.RecoveredAmount, badNow.Recoveries.Count));
        await RefusedAsync(await admin.PostAsJsonAsync(U($"/api/microfinance/loans/{loan.Id}/recoveries"), new { on = Iso(D(160)), amount = 1m }, Ct), "written off");

        // Taken on from the old system: a loan with three past repayments, savings with their entries, and shares.
        var takenOn = await OkAsync<LoanDto>(await admin.PostAsJsonAsync(U("/api/microfinance/take-on/loans"), new
        {
            memberId = kebede.Id, productId = group.Id, disbursedOn = Iso(D(-100)), principal = 60_000m, termMonths = 12, takenOnOn = Iso(D(5)), oldNumber = "OLD-77",
            history = new[] { new { date = Iso(D(-70)), amount = 5_600m }, new { date = Iso(D(-40)), amount = 5_600m }, new { date = Iso(D(-9)), amount = 5_600m } },
        }, Ct));
        Assert.Equal((true, "OLD-77", 45_000m, 3), (takenOn.TakenOn, takenOn.TakeOnReference, takenOn.Outstanding, takenOn.Repayments.Count(r => r.TakenOn)));
        await RefusedAsync(await admin.PostAsync(U($"/api/microfinance/repayments/{takenOn.Repayments[^1].Id}/cancel"), null, Ct), "old system");

        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/microfinance/take-on/savings"), new
        {
            memberId = kebede.Id, productId = voluntary.Id, openedOn = Iso(D(-200)), takenOnOn = Iso(D(5)),
            history = new[] { new { date = Iso(D(6)), kind = "Deposit", amount = 10_000m } },
        }, Ct), "up to the take-on date");
        var oldSavings = await OkAsync<SavingsAccountDto>(await admin.PostAsJsonAsync(U("/api/microfinance/take-on/savings"), new
        {
            memberId = kebede.Id, productId = voluntary.Id, openedOn = Iso(D(-200)), takenOnOn = Iso(D(5)),
            history = new[] { new { date = Iso(D(-200)), kind = "Deposit", amount = 10_000m }, new { date = Iso(D(-50)), kind = "Withdrawal", amount = 2_000m } },
        }, Ct));
        Assert.Equal((8_000m, true, D(5)), (oldSavings.Balance, oldSavings.TakenOn, oldSavings.InterestPostedTo));
        await OkAsync<SavingsTransactionDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-transactions"), new
        {
            accountId = oldSavings.Id, kind = "Deposit", date = Iso(D(20)), amount = 500m,
        }, Ct));
        await RefusedAsync(await admin.PostAsync(U($"/api/microfinance/take-on/savings/{oldSavings.Id}/cancel"), null, Ct), "entries since");
        await OkAsync<ShareTransactionDto>(await admin.PostAsJsonAsync(U("/api/microfinance/take-on/shares"), new { memberId = hana.Id, date = Iso(D(0)), shares = 20 }, Ct));

        // Shares bought at the counter, not fewer than the minimum.
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/microfinance/share-transactions"), new
        {
            memberId = almaz.Id, kind = "Purchase", date = Iso(D(1)), shares = 3,
        }, Ct), "at least 5");
        await OkAsync<ShareTransactionDto>(await admin.PostAsJsonAsync(U("/api/microfinance/share-transactions"), new
        {
            memberId = almaz.Id, kind = "Purchase", date = Iso(D(1)), shares = 10, cashAccountCode = "1110", reference = "Receipt 4",
        }, Ct));
        var shares = await OkAsync<SharesDto>(await admin.GetAsync(U($"/api/microfinance/shares?companyId={id}"), Ct));
        Assert.Equal((2, 30, 3_000m), (shares.Members, shares.Shares, shares.Capital));

        // A fixed-term deposit broken after 100 days earns the early rate and moves to voluntary savings.
        var almazVoluntary = await OkAsync<SavingsAccountDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-accounts"),
            new { memberId = almaz.Id, productId = voluntary.Id, openedOn = Iso(D(1)) }, Ct));
        var deposit = await OkAsync<SavingsAccountDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-accounts"),
            new { memberId = almaz.Id, productId = fixedTerm.Id, openedOn = Iso(D(1)) }, Ct));
        await OkAsync<SavingsTransactionDto>(await admin.PostAsJsonAsync(U("/api/microfinance/savings-transactions"), new
        {
            accountId = deposit.Id, kind = "Deposit", date = Iso(D(1)), amount = 50_000m, cashAccountCode = "1110",
        }, Ct));
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/microfinance/savings-transactions"), new
        {
            accountId = deposit.Id, kind = "Withdrawal", date = Iso(D(30)), amount = 1_000m,
        }, Ct), "fixed-term deposit");
        var statement = await OkAsync<SavingsStatementDto>(await admin.GetAsync(U($"/api/microfinance/savings-accounts/{deposit.Id}"), Ct));
        Assert.Equal((D(1).AddMonths(6), true), (statement.Account.MaturesOn, statement.Matured));
        var term = D(1).AddMonths(6).DayNumber - D(1).DayNumber; // matured: 10% for the whole term, less 5% tax
        var interest = Math.Round(50_000m * 0.10m * term / 365m, 2, MidpointRounding.AwayFromZero);
        Assert.Equal(50_000m + interest - Math.Round(interest * 0.05m, 2, MidpointRounding.AwayFromZero), statement.PayoutToday);
        var paid = await OkAsync<SavingsAccountDto>(await admin.PostAsJsonAsync(U($"/api/microfinance/savings-accounts/{deposit.Id}/pay-out"),
            new { date = Iso(D(101)), toAccountId = almazVoluntary.Id }, Ct));
        Assert.Equal(("Closed", 0m), (paid.Status, paid.Balance));
        var moved = await OkAsync<SavingsStatementDto>(await admin.GetAsync(U($"/api/microfinance/savings-accounts/{almazVoluntary.Id}"), Ct));
        Assert.Equal(50_000m + 684.93m - 34.25m, moved.Account.Balance); // 5% for 100 days, less 5% tax

        // The dividend the general assembly declared, by shares held day by day: Hana's 20 for 100 days, Almaz's 10 for 99.
        var preview = await OkAsync<DividendRunDto>(await admin.GetAsync(U(
            $"/api/microfinance/dividend-runs/preview?companyId={id}&from={Iso(D(0))}&to={Iso(D(99))}&paidOn={Iso(D(100))}&declared=3000&savingsProductId={voluntary.Id}"), Ct));
        Assert.Equal(("Preview", 3_000m, 300m), (preview.Status, preview.Gross, preview.Tax));
        Assert.Equal([993.31m, 2_006.69m], preview.Lines.OrderBy(l => l.Gross).Select(l => l.Gross));
        var dividend = await OkAsync<DividendRunDto>(await admin.PostAsJsonAsync(U("/api/microfinance/dividend-runs"), new
        {
            companyId = id, from = Iso(D(0)), to = Iso(D(99)), paidOn = Iso(D(100)), declared = 3_000m, savingsProductId = voluntary.Id, reference = "GA resolution 3/2019",
        }, Ct));
        Assert.Equal(("Submitted", 2, 2_700m), (dividend.Status, dividend.Members, dividend.Net));
        var hanaSavings = await OkAsync<List<SavingsAccountDto>>(await admin.GetAsync(U($"/api/microfinance/savings-accounts?companyId={id}&memberId={hana.Id}"), Ct));
        Assert.Equal(2_006.69m - 200.67m, Assert.Single(hanaSavings).Balance); // opened for the dividend
        await RefusedAsync(await admin.PostAsJsonAsync(U("/api/microfinance/share-transactions"), new
        {
            memberId = almaz.Id, kind = "Purchase", date = Iso(D(50)), shares = 1,
        }, Ct), "Dividends are paid");

        // Reminders: Selam's first instalment falls due in two days; she is reminded once, in Amharic. No gateway is set up here, so it is kept as not sent.
        // Almaz's and Kebede's loans have instalments 2 to 4 weeks late: they get the week-late reminder.
        var selam = await Member("Selam", D(150), "+251 922 33 44 55");
        await PaidOut(selam, 180, 202);
        var run = await OkAsync<ReminderRunDto>(await admin.PostAsJsonAsync(U("/api/microfinance/reminders/send"), new { companyId = id }, Ct));
        Assert.Equal(["LongOverdue", "LongOverdue"], run.Messages.Where(m => m.MemberName != selam.FullName).Select(m => m.Kind));
        Assert.Equal("en", run.Messages.Single(m => m.MemberName == kebede.FullName).Language);
        var message = run.Messages.Single(m => m.MemberName == selam.FullName);
        Assert.Equal(("DueSoon", "251922334455", "NotSent", "am"), (message.Kind, message.Phone, message.Status, message.Language));
        Assert.EndsWith("- Lemlem SACCO", message.Text, StringComparison.Ordinal);
        Assert.Empty((await OkAsync<ReminderRunDto>(await admin.PostAsJsonAsync(U("/api/microfinance/reminders/send"), new { companyId = id }, Ct))).Messages);
        Assert.Equal(3, (await OkAsync<List<SmsMessageDto>>(await admin.GetAsync(U($"/api/microfinance/sms-messages?companyId={id}"), Ct))).Count);
        Assert.Equal(3, (await OkAsync<List<SmsMessageDto>>(await admin.GetAsync(U($"/api/microfinance/sms-messages?companyId={id}&from={Iso(today)}&to={Iso(today)}"), Ct))).Count);
        Assert.Empty(await OkAsync<List<SmsMessageDto>>(await admin.GetAsync(U($"/api/microfinance/sms-messages?companyId={id}&from={Iso(today.AddDays(-9))}&to={Iso(today.AddDays(-1))}"), Ct)));

        var portfolio = await OkAsync<PortfolioDto>(await admin.GetAsync(U($"/api/microfinance/portfolio?companyId={id}"), Ct));
        Assert.Equal((56_200m, 5_000m), (portfolio.Rescheduled, portfolio.Recovered));

        // The general ledger
        await DeliverJournalsAsync(id);
        async Task<decimal> Balance(string code) =>
            (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf={Iso(today)}"), Ct))!
                .Rows.Where(r => r.Code == code).Sum(r => r.Debit - r.Credit);
        Assert.Equal(-39.20m, await Balance("4350"));
        Assert.Equal(-5_000m, await Balance("4340"));
        Assert.Equal(-1_800m, await Balance("4320")); // instalment 1's interest and the 1,200 capitalised
        Assert.Equal(-3_000m, await Balance("3150"));
        Assert.Equal(-45_000m + 8_000m + 2_000m, await Balance("3900"));
        Assert.Equal(0m, await Balance("2520"));
        Assert.Equal(3_000m, await Balance("3200"));
        Assert.Equal(-(34.25m + 300m), await Balance("2400"));
        Assert.Equal(56_200m + 45_000m + 60_000m, await Balance("1600")); // Almaz's rescheduled loan, Kebede's taken on, Selam's
    }
}
