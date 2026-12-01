using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gebeta.Accounting.Application;
using Gebeta.Accounting.Contracts;
using Gebeta.Core.Contracts;
using Gebeta.Hr.Contracts;
using Gebeta.Accounting.Infrastructure.Persistence;
using Gebeta.Hr.Application;
using Gebeta.Hr.Infrastructure.Persistence;
using Gebeta.Messaging;
using Gebeta.Payroll.Application;
using Gebeta.Payroll.Contracts;
using Gebeta.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gebeta.Api.Tests;

/// <summary>
/// Per diem by grade for a field trip (days at the daily rate, hotel refunded up to the bed limit), expenses within the grade's monthly limit for the
/// Ethiopian month, approval, and payment into the ledger; a paid claim cancelled reverses its journal.
/// </summary>
public class PerDiemClaimTests(GebetaApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Uri U(string path) => new(path, UriKind.Relative);

    private static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>Hands the company's pending HR journals to Accounting, as RabbitMQ would.</summary>
    private async Task DeliverJournalsAsync(Guid companyId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HrDbContext>();
        foreach (var message in await db.Set<OutboxMessage>().Where(m => m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            var unitOfWork = inner.ServiceProvider.GetRequiredService<IAccountingUnitOfWork>();
            if (message.ClrType.Contains(nameof(HrJournalRequested), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<HrJournalRequested>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<HrJournalRequestedConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else if (message.ClrType.Contains(nameof(SalaryDeductionRequested), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<SalaryDeductionRequested>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                var payroll = inner.ServiceProvider.GetRequiredService<IPayrollUnitOfWork>();
                await using var transaction = await payroll.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<SalaryDeductionRequestedConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else if (message.ClrType.Contains(nameof(SalaryEarningRequested), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<SalaryEarningRequested>(message.Payload, MessagingModel.Json)!;
                if (e.CompanyId != companyId)
                {
                    continue;
                }

                var payroll = inner.ServiceProvider.GetRequiredService<IPayrollUnitOfWork>();
                await using var transaction = await payroll.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<SalaryEarningRequestedConsumer>().HandleAsync(e, Ct);
                await transaction.CommitAsync(Ct);
            }
            else if (message.ClrType.Contains(nameof(HrJournalCancelled), StringComparison.Ordinal))
            {
                var e = JsonSerializer.Deserialize<HrJournalCancelled>(message.Payload, MessagingModel.Json)!;
                await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<HrJournalCancelledConsumer>().HandleAsync(e, Ct);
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
    public async Task Per_diem_by_grade_and_expenses_within_the_monthly_limit_are_approved_and_paid_into_the_ledger()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Field Trips PLC", Ct);
        var id = company.Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);
        var employee = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Dawit", fatherName = "Alemu", gender = "Male", dateOfJoining = "2024-01-01" }, Ct));

        // Grade O-5: 600 a day, hotel up to 800 a night, 3,000 of expenses an Ethiopian month.
        var grade = await OkAsync<PerDiemGradeDto>(await admin.PostAsJsonAsync(U("/api/hr/per-diem-grades"),
            new { companyId = id, grade = new { code = "o-5", name = "Officer 5", dailyRate = 600m, bedLimitPerNight = 800m, monthlyExpenseLimit = 3_000m } }, Ct));
        Assert.Equal("O-5", grade.Code);

        async Task<HttpResponseMessage> Claim(object body) => await admin.PostAsJsonAsync(U("/api/hr/claims"), body, Ct);

        // No grade yet: refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await Claim(new { employeeId = employee.Id, kind = "Expense", date = "2026-11-12", purpose = "Taxi", amount = 200m })).StatusCode);
        await OkAsync<EmployeeGradeDto>(await admin.PutAsJsonAsync(U($"/api/hr/employees/{employee.Id}/per-diem-grade"), new { gradeId = grade.Id }, Ct));

        // A trip Hidar 3-6 (12-15 November): 4 days at 600, 3 nights; hotel receipts of 3,000 are refunded up to 3 × 800.
        var trip = await OkAsync<PerDiemClaimDto>(await Claim(new
        {
            employeeId = employee.Id, kind = "PerDiem", date = "2026-11-16", purpose = "Sugar cane survey", destination = "Wonji",
            fromDate = "2026-11-12", toDate = "2026-11-15", hotelReceipts = 3_000m,
        }));
        Assert.Equal(("PDE-2019-00001", 4, 3, 2_400m, 2_400m, 4_800m, "6700"),
            (trip.Number, trip.Days, trip.Nights, trip.PerDiemAmount, trip.HotelRefund, trip.Total, trip.AccountCode));

        // Expenses in Hidar: 2,000 then 1,500 is over the 3,000 limit; 1,000 fits.
        var taxi = await OkAsync<PerDiemClaimDto>(await Claim(new { employeeId = employee.Id, kind = "Expense", date = "2026-11-12", purpose = "Taxi and fuel", amount = 2_000m }));
        var tooMuch = await Claim(new { employeeId = employee.Id, kind = "Expense", date = "2026-11-20", purpose = "Printing", amount = 1_500m });
        Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);
        Assert.Contains("monthly expense limit", await tooMuch.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var printing = await OkAsync<PerDiemClaimDto>(await Claim(new { employeeId = employee.Id, kind = "Expense", date = "2026-11-20", purpose = "Printing", amount = 1_000m }));
        Assert.Equal(2_000m, printing.UsedThisMonth);
        // A new Ethiopian month (Tahsas 1 = 10 December) starts afresh.
        await OkAsync<PerDiemClaimDto>(await Claim(new { employeeId = employee.Id, kind = "Expense", date = "2026-12-10", purpose = "Taxi", amount = 2_500m }));

        // Submit, approve, pay from the bank.
        foreach (var action in new[] { "submit", "approve" })
        {
            trip = await OkAsync<PerDiemClaimDto>(await admin.PostAsync(U($"/api/hr/claims/{trip.Id}/{action}"), null, Ct));
        }

        Assert.Equal(("Approved", "admin"), (trip.State, trip.ApprovedBy));
        trip = await OkAsync<PerDiemClaimDto>(await admin.PostAsJsonAsync(U($"/api/hr/claims/{trip.Id}/pay"), new { date = "2026-11-18", fromAccountCode = "1120", reference = "CHQ 1001" }, Ct));
        Assert.Equal("Paid", trip.State);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/hr/claims/{trip.Id}/pay"), new { date = "2026-11-18", fromAccountCode = "1120" }, Ct)).StatusCode);

        // A rejected claim no longer counts against the limit.
        await OkAsync<PerDiemClaimDto>(await admin.PostAsync(U($"/api/hr/claims/{taxi.Id}/submit"), null, Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/hr/claims/{taxi.Id}/reject"), new { reason = "" }, Ct)).StatusCode);
        taxi = await OkAsync<PerDiemClaimDto>(await admin.PostAsJsonAsync(U($"/api/hr/claims/{taxi.Id}/reject"), new { reason = "No receipts" }, Ct));
        Assert.Equal(("Rejected", "No receipts"), (taxi.State, taxi.RejectReason));
        Assert.Equal(0m, (await admin.GetFromJsonAsync<PerDiemClaimDto>(U($"/api/hr/claims/{printing.Id}"), Ct))!.UsedThisMonth);

        // The payment posts Dr 6700 Travel and Per Diem, Cr the bank; cancelling the paid claim reverses it.
        await DeliverJournalsAsync(id);
        decimal Balance(TrialBalanceDto tb, string code) => tb.Rows.SingleOrDefault(r => r.Code == code)?.Balance ?? 0m;
        var tb = (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2026-12-31"), Ct))!;
        Assert.Equal((4_800m, -4_800m), (Balance(tb, "6700"), Balance(tb, "1120")));
        await OkAsync<PerDiemClaimDto>(await admin.PostAsync(U($"/api/hr/claims/{trip.Id}/cancel"), null, Ct));
        await DeliverJournalsAsync(id);
        tb = (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2026-12-31"), Ct))!;
        Assert.Equal(0m, Balance(tb, "6700"));

        var list = (await admin.GetFromJsonAsync<List<PerDiemClaimDto>>(U($"/api/hr/claims?companyId={id}"), Ct))!;
        Assert.Equal(4, list.Count);
    }

    [Fact]
    public async Task An_advance_is_paid_then_accounted_for_by_the_claim_cash_returned_and_salary()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Advances PLC", Ct);
        var id = company.Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);
        var employee = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Hana", fatherName = "Girma", gender = "Female", dateOfJoining = "2024-01-01" }, Ct));
        var grade = await OkAsync<PerDiemGradeDto>(await admin.PostAsJsonAsync(U("/api/hr/per-diem-grades"),
            new { companyId = id, grade = new { code = "O-3", name = "Officer 3", dailyRate = 500m } }, Ct));
        await OkAsync<EmployeeGradeDto>(await admin.PutAsJsonAsync(U($"/api/hr/employees/{employee.Id}/per-diem-grade"), new { gradeId = grade.Id }, Ct));

        async Task<EmployeeAdvanceDto> Advance(decimal amount, string settleBy)
        {
            var draft = await OkAsync<EmployeeAdvanceDto>(await admin.PostAsJsonAsync(U("/api/hr/advances"),
                new { employeeId = employee.Id, date = "2026-11-10", purpose = "Field trip to Wonji", amount, settleBy }, Ct));
            return await OkAsync<EmployeeAdvanceDto>(await admin.PostAsync(U($"/api/hr/advances/{draft.Id}/submit"), null, Ct));
        }

        // 3,000 given for the trip, to be accounted for by 20 November.
        var advance = await Advance(3_000m, "2026-11-20");
        Assert.Equal("ADV-2019-00001", advance.Number);
        advance = await OkAsync<EmployeeAdvanceDto>(await admin.PostAsync(U($"/api/hr/advances/{advance.Id}/approve"), null, Ct));
        advance = await OkAsync<EmployeeAdvanceDto>(await admin.PostAsJsonAsync(U($"/api/hr/advances/{advance.Id}/pay"), new { date = "2026-11-10", fromAccountCode = "1110" }, Ct));
        Assert.Equal(("Outstanding", 3_000m), (advance.State, advance.Outstanding));

        // The trip's per diem (4 days at 500 = 2,000) is paid out of the advance: nothing more is paid in cash.
        var claim = await OkAsync<PerDiemClaimDto>(await admin.PostAsJsonAsync(U("/api/hr/claims"), new
        {
            employeeId = employee.Id, kind = "PerDiem", date = "2026-11-16", purpose = "Survey", fromDate = "2026-11-12", toDate = "2026-11-15",
        }, Ct));
        foreach (var action in new[] { "submit", "approve" })
        {
            claim = await OkAsync<PerDiemClaimDto>(await admin.PostAsync(U($"/api/hr/claims/{claim.Id}/{action}"), null, Ct));
        }

        claim = await OkAsync<PerDiemClaimDto>(await admin.PostAsJsonAsync(U($"/api/hr/claims/{claim.Id}/pay"), new { date = "2026-11-16", advanceId = advance.Id }, Ct));
        Assert.Equal(("Paid", 2_000m, "ADV-2019-00001", (string?)null), (claim.State, claim.FromAdvance, claim.AdvanceNumber, claim.PaidFromAccountCode));

        // 600 comes back in cash; more than is outstanding is refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U($"/api/hr/advances/{advance.Id}/return"),
            new { date = "2026-11-17", amount = 1_500m, toAccountCode = "1110" }, Ct)).StatusCode);
        advance = await OkAsync<EmployeeAdvanceDto>(await admin.PostAsJsonAsync(U($"/api/hr/advances/{advance.Id}/return"),
            new { date = "2026-11-17", amount = 600m, toAccountCode = "1110", reference = "CR-118" }, Ct));
        Assert.Equal(400m, advance.Outstanding);
        Assert.True(advance.Overdue); // still 400 not accounted for after 20 November

        // While it is overdue, no new advance is approved.
        var second = await Advance(1_000m, "2026-12-10");
        var refused = await admin.PostAsync(U($"/api/hr/advances/{second.Id}/approve"), null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("ADV-2019-00001", await refused.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // The last 400 is deducted from salary: Payroll records a loan of 400 at 200 a month.
        advance = await OkAsync<EmployeeAdvanceDto>(await admin.PostAsJsonAsync(U($"/api/hr/advances/{advance.Id}/recover-from-salary"),
            new { date = "2026-11-25", instalment = 200m, startMonth = "2026-12-01" }, Ct));
        Assert.Equal(("Settled", 0m, false), (advance.State, advance.Outstanding, advance.Overdue));
        Assert.Equal(["Claim", "CashReturned", "Salary"], advance.Settlements.Select(x => x.Kind));
        await OkAsync<EmployeeAdvanceDto>(await admin.PostAsync(U($"/api/hr/advances/{second.Id}/approve"), null, Ct));

        await DeliverJournalsAsync(id);
        var loan = Assert.Single((await admin.GetFromJsonAsync<List<EmployeeLoanDto>>(U($"/api/payroll/loans?companyId={id}"), Ct))!);
        Assert.Equal((400m, 200m, "Running", "Advance recovery"), (loan.Principal, loan.Instalment, loan.Status, loan.Component));

        // Ledger: 3,000 out to the advance; 2,000 per diem and 600 cash back credit it; 400 is left on 1400 for payroll to recover.
        var tb = (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2026-12-31"), Ct))!;
        decimal Balance(string code) => tb.Rows.SingleOrDefault(r => r.Code == code)?.Balance ?? 0m;
        Assert.Equal((400m, 2_000m, -2_400m), (Balance("1400"), Balance("6700"), Balance("1110")));

        // Cancelling the claim reopens its 2,000 on the advance.
        await OkAsync<PerDiemClaimDto>(await admin.PostAsync(U($"/api/hr/claims/{claim.Id}/cancel"), null, Ct));
        Assert.Equal(2_000m, (await admin.GetFromJsonAsync<EmployeeAdvanceDto>(U($"/api/hr/advances/{advance.Id}"), Ct))!.Outstanding);
    }

    /// <summary>Hands Accounting's pending advance messages to HR, as RabbitMQ would.</summary>
    private async Task DeliverToHrAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingDbContext>();
        foreach (var message in await db.Set<OutboxMessage>().Where(m => m.ProcessedAt == null).OrderBy(m => m.OccurredAt).ToListAsync(Ct))
        {
            await using var inner = factory.Services.CreateAsyncScope();
            var hr = inner.ServiceProvider.GetRequiredService<IHrUnitOfWork>();
            if (message.ClrType.Contains(nameof(AdvanceSpentOnInvoice), StringComparison.Ordinal))
            {
                await using var transaction = await hr.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<AdvanceSpentOnInvoiceConsumer>()
                    .HandleAsync(JsonSerializer.Deserialize<AdvanceSpentOnInvoice>(message.Payload, MessagingModel.Json)!, Ct);
                await transaction.CommitAsync(Ct);
            }
            else if (message.ClrType.Contains(nameof(AdvanceInvoicePaymentCancelled), StringComparison.Ordinal))
            {
                await using var transaction = await hr.BeginTransactionAsync(Ct);
                await inner.ServiceProvider.GetRequiredService<AdvanceInvoicePaymentCancelledConsumer>()
                    .HandleAsync(JsonSerializer.Deserialize<AdvanceInvoicePaymentCancelled>(message.Payload, MessagingModel.Json)!, Ct);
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
    public async Task A_supplier_invoice_the_employee_paid_with_the_advance_is_paid_from_employee_advances()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Imprest PLC", Ct);
        var id = company.Id;
        await admin.PostAsync(U($"/api/accounting/companies/{id}/chart"), null, Ct);
        var employee = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Yared", fatherName = "Mekonnen", gender = "Male", dateOfJoining = "2024-01-01" }, Ct));

        // 5,000 given to buy spare parts at Merkato.
        var advance = await OkAsync<EmployeeAdvanceDto>(await admin.PostAsJsonAsync(U("/api/hr/advances"),
            new { employeeId = employee.Id, date = "2026-11-10", purpose = "Spare parts from Merkato", amount = 5_000m, settleBy = "2026-12-31" }, Ct));
        foreach (var action in new[] { "submit", "approve" })
        {
            advance = await OkAsync<EmployeeAdvanceDto>(await admin.PostAsync(U($"/api/hr/advances/{advance.Id}/{action}"), null, Ct));
        }

        await OkAsync<EmployeeAdvanceDto>(await admin.PostAsJsonAsync(U($"/api/hr/advances/{advance.Id}/pay"), new { date = "2026-11-10", fromAccountCode = "1110" }, Ct));

        // The shop's invoice for 3,500, paid by the employee with the advance.
        var shop = await OkAsync<PartyDto>(await admin.PostAsJsonAsync(U("/api/core/parties"), new { companyId = id, name = "Merkato Spare Parts", type = "Supplier", tin = TestData.Tin() }, Ct));
        var bill = await OkAsync<InvoiceDto>(await admin.PostAsJsonAsync(U("/api/accounting/invoices"), new
        {
            kind = "Purchase", companyId = id, partyId = shop.Id, postingDate = "2026-11-11", supplierInvoiceNumber = "MSP-0091",
            lines = new object[] { new { description = "Bearings", quantity = 1, rate = 3_500m, accountCode = "6500", isService = false } },
        }, Ct));
        bill = await OkAsync<InvoiceDto>(await admin.PostAsync(U($"/api/accounting/invoices/{bill.Id}/submit"), null, Ct));

        // More than is outstanding on the advance is refused; the invoice is then paid out of it, from 1400.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/accounting/payments"),
            new { invoiceId = bill.Id, amount = 6_000m, postingDate = "2026-11-11", employeeAdvanceId = advance.Id }, Ct)).StatusCode);
        var payment = await OkAsync<PaymentDto>(await admin.PostAsJsonAsync(U("/api/accounting/payments"),
            new { invoiceId = bill.Id, amount = 3_500m, postingDate = "2026-11-11", employeeAdvanceId = advance.Id }, Ct));
        Assert.Equal(("1400", advance.Id, advance.Number), (payment.BankAccountCode, payment.EmployeeAdvanceId, payment.Reference));

        await DeliverToHrAsync();
        advance = (await admin.GetFromJsonAsync<EmployeeAdvanceDto>(U($"/api/hr/advances/{advance.Id}"), Ct))!;
        var settled = Assert.Single(advance.Settlements);
        Assert.Equal(("SupplierInvoice", 3_500m, 1_500m), (settled.Kind, settled.Amount, advance.Outstanding));
        Assert.Contains("MSP", (await admin.GetFromJsonAsync<InvoiceDto>(U($"/api/accounting/invoices/{bill.Id}"), Ct))!.SupplierInvoiceNumber, StringComparison.Ordinal);

        // The rest comes back in cash: the advance is accounted for and 1400 is back to nothing.
        await OkAsync<EmployeeAdvanceDto>(await admin.PostAsJsonAsync(U($"/api/hr/advances/{advance.Id}/return"), new { date = "2026-11-12", amount = 1_500m, toAccountCode = "1110" }, Ct));
        await DeliverJournalsAsync(id);
        var tb = (await admin.GetFromJsonAsync<TrialBalanceDto>(U($"/api/accounting/reports/trial-balance?companyId={id}&asOf=2026-12-31"), Ct))!;
        decimal Balance(string code) => tb.Rows.SingleOrDefault(r => r.Code == code)?.Balance ?? 0m;
        Assert.Equal((0m, 3_500m, 0m), (Balance("1400"), Balance("6500"), Balance("2100")));

        // Cancelling the payment puts the 3,500 back on the advance.
        await OkAsync<PaymentDto>(await admin.PostAsync(U($"/api/accounting/payments/{payment.Id}/cancel"), null, Ct));
        await DeliverToHrAsync();
        Assert.Equal(3_500m, (await admin.GetFromJsonAsync<EmployeeAdvanceDto>(U($"/api/hr/advances/{advance.Id}"), Ct))!.Outstanding);
    }

    [Fact]
    public async Task Meals_provided_free_trip_rules_salary_percent_categories_and_payment_with_salary()
    {
        using var admin = factory.ClientFor(GebetaApiFactory.AdminUser);
        var company = await admin.NewCompanyAsync("Per Diem Rules PLC", Ct);
        var id = company.Id;
        var employee = await OkAsync<EmployeeDto>(await admin.PostAsJsonAsync(U("/api/core/employees"),
            new { companyId = id, firstName = "Selam", fatherName = "Girma", gender = "Female", dateOfJoining = "2024-01-01" }, Ct));
        var structure = await OkAsync<SalaryStructureDto>(await admin.PostAsJsonAsync(U("/api/payroll/structures"), new { companyId = id, name = "Staff" }, Ct));
        (await admin.PostAsJsonAsync(U("/api/payroll/assignments"), new { employeeId = employee.Id, structureId = structure.Id, @base = 15_000m, fromDate = "2024-01-01" }, Ct))
            .EnsureSuccessStatusCode();

        var fuel = await OkAsync<ExpenseCategoryDto>(await admin.PostAsJsonAsync(U("/api/hr/expense-categories"), new { companyId = id, name = "Fuel", accountCode = "6610" }, Ct));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(U("/api/hr/expense-categories"), new { companyId = id, name = "fuel", accountCode = "6610" }, Ct)).StatusCode);

        // 40% of a day's salary, split into meals; leaving after noon no breakfast, back before 18:00 no dinner; fuel up to 1,000 a month.
        var meals = new[]
        {
            new { name = "Breakfast", sharePercent = 20m, tripRule = "Breakfast" }, new { name = "Lunch", sharePercent = 35m, tripRule = "None" },
            new { name = "Dinner", sharePercent = 35m, tripRule = "Dinner" }, new { name = "Incidentals", sharePercent = 10m, tripRule = "None" },
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(U("/api/hr/per-diem-grades"), new
        {
            companyId = id, grade = new { code = "S", name = "Staff", dailyRate = 0m, basis = "SalaryPercent", salaryPercent = 40m, components = meals.Take(2) },
        }, Ct)).StatusCode); // shares of 55%
        var grade = await OkAsync<PerDiemGradeDto>(await admin.PostAsJsonAsync(U("/api/hr/per-diem-grades"), new
        {
            companyId = id,
            grade = new
            {
                code = "S", name = "Staff", dailyRate = 0m, monthlyExpenseLimit = 3_000m, basis = "SalaryPercent", salaryPercent = 40m, components = meals,
                departureAfter = "12:00", returnBefore = "18:00", categoryLimits = new[] { new { categoryId = fuel.Id, monthlyLimit = 1_000m } },
            },
        }, Ct));
        Assert.Equal(("SalaryPercent", 4, 1), (grade.Basis, grade.Components.Count, grade.CategoryLimits.Count));
        await OkAsync<EmployeeGradeDto>(await admin.PutAsJsonAsync(U($"/api/hr/employees/{employee.Id}/per-diem-grade"), new { gradeId = grade.Id }, Ct));

        // Three days at 15,000 ÷ 30 × 40% = 200 a day; left at 14:00, back at 16:00, lunch provided on two days.
        var trip = await OkAsync<PerDiemClaimDto>(await admin.PostAsJsonAsync(U("/api/hr/claims"), new
        {
            employeeId = employee.Id, kind = "PerDiem", date = "2026-11-19", purpose = "Training", destination = "Adama", fromDate = "2026-11-16", toDate = "2026-11-18",
            departureTime = "14:00", returnTime = "16:00", providedFree = new Dictionary<string, int> { ["Lunch"] = 2 },
        }, Ct));
        Assert.Equal((200m, 15_000m, 350m), (trip.DailyRate, trip.SalaryBase, trip.PerDiemAmount)); // 80 + 70 + 140 + 60
        Assert.Equal([("Breakfast", 80m), ("Lunch", 70m), ("Dinner", 140m), ("Incidentals", 60m)], trip.Lines!.Select(l => (l.Name, l.Amount)));

        // Fuel: 800, then 300 more is over the category's 1,000.
        var first = await OkAsync<PerDiemClaimDto>(await admin.PostAsJsonAsync(U("/api/hr/claims"),
            new { employeeId = employee.Id, kind = "Expense", date = "2026-11-17", purpose = "Fuel", amount = 800m, categoryId = fuel.Id }, Ct));
        Assert.Equal(("6610", "Fuel"), (first.AccountCode, first.CategoryName));
        var over = await admin.PostAsJsonAsync(U("/api/hr/claims"),
            new { employeeId = employee.Id, kind = "Expense", date = "2026-11-18", purpose = "Fuel", amount = 300m, categoryId = fuel.Id }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, over.StatusCode);
        Assert.Contains("for Fuel", await over.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);

        // Paid with November's salary: a non-taxable Per Diem earning on the month's slip; it cannot be cancelled in HR afterwards.
        foreach (var action in new[] { "submit", "approve" })
        {
            trip = await OkAsync<PerDiemClaimDto>(await admin.PostAsync(U($"/api/hr/claims/{trip.Id}/{action}"), null, Ct));
        }

        trip = await OkAsync<PerDiemClaimDto>(await admin.PostAsJsonAsync(U($"/api/hr/claims/{trip.Id}/pay"), new { date = "2026-11-30", withSalary = true }, Ct));
        Assert.Equal(("Paid", true), (trip.State, trip.PaidWithSalary));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(U($"/api/hr/claims/{trip.Id}/cancel"), null, Ct)).StatusCode);
        await DeliverJournalsAsync(id);
        var pay = Assert.Single(await admin.GetFromJsonAsync<List<AdditionalSalaryDto>>(U($"/api/payroll/additional-salaries?companyId={id}&from=2026-11-01&to=2026-11-30"), Ct)
            ?? []);
        Assert.Equal(("Per Diem", false, "Submitted", 350m), (pay.Component, pay.IsTaxable, pay.Status, pay.Total));
    }
}
