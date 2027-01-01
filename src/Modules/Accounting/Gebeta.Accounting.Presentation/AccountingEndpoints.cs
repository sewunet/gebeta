using Gebeta.Accounting.Application;
using Gebeta.Accounting.Contracts;
using Gebeta.Application;
using Gebeta.Modularity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Gebeta.Accounting.Presentation;

public static class AccountingEndpoints
{
    private static void MapBudgets(IEndpointRouteBuilder endpoints)
    {
        var b = endpoints.MapGroup("/api/accounting/budgets").WithTags("Accounting: Budgets");
        b.MapGet("/", async (Guid companyId, IQueryHandler<ListBudgetsQuery, IReadOnlyList<BudgetDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListBudgetsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListBudgets").RequirePermission(BudgetPermissions.Read);
        b.MapGet("/{id:guid}", async (Guid id, IQueryHandler<GetBudgetQuery, BudgetDto> h, CancellationToken ct) =>
                (await h.Handle(new GetBudgetQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetBudget").RequirePermission(BudgetPermissions.Read);
        b.MapPost("/", async (CreateBudgetCommand command, ICommandHandler<CreateBudgetCommand, BudgetDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(command, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Created($"/api/accounting/budgets/{result.Value.Id}", result.Value) : result.ToHttp();
            })
            .WithName("CreateBudget").RequirePermission(BudgetPermissions.Create);
        b.MapPut("/{id:guid}/lines", async (Guid id, BudgetLinesBody body, ICommandHandler<SetBudgetLinesCommand, BudgetDto> h, CancellationToken ct) =>
                (await h.Handle(new SetBudgetLinesCommand(id, body.Lines ?? []), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetBudgetLines").RequirePermission(BudgetPermissions.Edit);
        b.MapPost("/{id:guid}/approve", async (Guid id, ICommandHandler<ApproveBudgetCommand, BudgetDto> h, CancellationToken ct) =>
                (await h.Handle(new ApproveBudgetCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ApproveBudget").RequirePermission(BudgetPermissions.Approve);
        b.MapPost("/{id:guid}/reopen", async (Guid id, ICommandHandler<ReopenBudgetCommand, BudgetDto> h, CancellationToken ct) =>
                (await h.Handle(new ReopenBudgetCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReopenBudget").RequirePermission(BudgetPermissions.Approve);
        b.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteBudgetCommand, BudgetDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteBudgetCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DeleteBudget").RequirePermission(BudgetPermissions.Delete);
        b.MapGet("/{id:guid}/report", async (Guid id, int? period, Guid? costCenterId, IQueryHandler<BudgetReportQuery, BudgetReportDto> h, CancellationToken ct) =>
                (await h.Handle(new BudgetReportQuery(id, period, costCenterId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("BudgetReport").RequirePermission(BudgetPermissions.Read);
    }

    private static void MapRecurring(IEndpointRouteBuilder endpoints)
    {
        var rec = endpoints.MapGroup("/api/accounting/recurring").WithTags("Accounting: Recurring journals and invoices");
        rec.MapGet("/", async (Guid companyId, DateOnly? asOf, IQueryHandler<ListRecurringQuery, IReadOnlyList<RecurringDocumentDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListRecurringQuery(companyId, asOf), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListRecurring").RequirePermission(RecurringPermissions.Read);
        rec.MapGet("/{id:guid}", async (Guid id, DateOnly? asOf, IQueryHandler<GetRecurringQuery, RecurringDocumentDto> h, CancellationToken ct) =>
                (await h.Handle(new GetRecurringQuery(id, asOf), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetRecurring").RequirePermission(RecurringPermissions.Read);
        rec.MapPost("/", async (CreateRecurringBody body, ICommandHandler<CreateRecurringCommand, RecurringDocumentDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(new CreateRecurringCommand(body.CompanyId, body.Kind, body.ToInput()), ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Created($"/api/accounting/recurring/{result.Value.Id}", result.Value) : result.ToHttp();
            })
            .WithName("CreateRecurring").RequirePermission(RecurringPermissions.Create);
        rec.MapPut("/{id:guid}", async (Guid id, CreateRecurringBody body, ICommandHandler<UpdateRecurringCommand, RecurringDocumentDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateRecurringCommand(id, body.ToInput()), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateRecurring").RequirePermission(RecurringPermissions.Edit);
        rec.MapPost("/{id:guid}/pause", async (Guid id, ICommandHandler<SetRecurringActiveCommand, RecurringDocumentDto> h, CancellationToken ct) =>
                (await h.Handle(new SetRecurringActiveCommand(id, false), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PauseRecurring").RequirePermission(RecurringPermissions.Edit);
        rec.MapPost("/{id:guid}/resume", async (Guid id, ICommandHandler<SetRecurringActiveCommand, RecurringDocumentDto> h, CancellationToken ct) =>
                (await h.Handle(new SetRecurringActiveCommand(id, true), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ResumeRecurring").RequirePermission(RecurringPermissions.Edit);
        rec.MapDelete("/{id:guid}", async (Guid id, ICommandHandler<DeleteRecurringCommand, RecurringDocumentDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteRecurringCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("DeleteRecurring").RequirePermission(RecurringPermissions.Delete);
        rec.MapPost("/generate", async (GenerateRecurringCommand command, ICommandHandler<GenerateRecurringCommand, RecurringRunDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("GenerateRecurring").RequirePermission(RecurringPermissions.Edit);
    }

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var acc = endpoints.MapGroup("/api/accounting").WithTags("Accounting");
        MapRecurring(endpoints);
        MapBudgets(endpoints);

        acc.MapGet("/accounts", async (Guid companyId, IQueryHandler<ListAccountsQuery, IReadOnlyList<AccountDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListAccountsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListAccounts").RequirePermission(AccountingPermissions.AccountsRead);

        acc.MapPost("/accounts", async (CreateAccountCommand command, ICommandHandler<CreateAccountCommand, AccountDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateAccount").RequirePermission(AccountingPermissions.AccountsCreate);

        acc.MapPost("/companies/{companyId:guid}/chart", async (Guid companyId, ICommandHandler<SetUpChartCommand, IReadOnlyList<AccountDto>> h, CancellationToken ct) =>
                (await h.Handle(new SetUpChartCommand(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetUpChart").RequirePermission(AccountingPermissions.AccountsCreate);

        acc.MapGet("/journals", async (Guid companyId, DateOnly from, DateOnly to, IQueryHandler<ListJournalsQuery, IReadOnlyList<JournalEntryDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListJournalsQuery(companyId, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListJournals").RequirePermission(AccountingPermissions.JournalsRead);

        acc.MapGet("/journals/{id:guid}", async (Guid id, IQueryHandler<GetJournalQuery, JournalEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new GetJournalQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetJournal").RequirePermission(AccountingPermissions.JournalsRead);

        acc.MapPost("/journals", async (CreateJournalCommand command, ICommandHandler<CreateJournalCommand, JournalEntryDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(command, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Created($"/api/accounting/journals/{result.Value.Id}", result.Value) : result.ToHttp();
            })
            .WithName("CreateJournal").RequirePermission(AccountingPermissions.JournalsCreate);
        acc.MapPut("/journals/{id:guid}", async (Guid id, CreateJournalCommand body, ICommandHandler<UpdateJournalCommand, JournalEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateJournalCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateJournal").RequirePermission(AccountingPermissions.JournalsCreate);
        acc.MapDelete("/journals/{id:guid}", async (Guid id, ICommandHandler<DeleteJournalCommand, JournalEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteJournalCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteJournal").RequirePermission(AccountingPermissions.JournalsCreate);

        acc.MapPost("/journals/{id:guid}/submit", async (Guid id, ICommandHandler<SubmitJournalCommand, JournalEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitJournalCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitJournal").RequirePermission(AccountingPermissions.JournalsSubmit);

        acc.MapPost("/journals/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelJournalCommand, JournalEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelJournalCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelJournal").RequirePermission(AccountingPermissions.JournalsCancel);

        acc.MapGet("/invoices", async (Guid companyId, Gebeta.Accounting.Domain.Invoicing.InvoiceKind? kind, DateOnly from, DateOnly to,
                IQueryHandler<ListInvoicesQuery, IReadOnlyList<InvoiceDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListInvoicesQuery(companyId, kind, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListInvoices").RequirePermission(InvoicingPermissions.InvoicesRead);
        acc.MapGet("/invoices/{id:guid}", async (Guid id, IQueryHandler<GetInvoiceQuery, InvoiceDto> h, CancellationToken ct) =>
                (await h.Handle(new GetInvoiceQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetInvoice").RequirePermission(InvoicingPermissions.InvoicesRead);
        acc.MapPost("/invoices", async (CreateInvoiceCommand command, ICommandHandler<CreateInvoiceCommand, InvoiceDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(command, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Created($"/api/accounting/invoices/{result.Value.Id}", result.Value) : result.ToHttp();
            })
            .WithName("CreateInvoice").RequirePermission(InvoicingPermissions.InvoicesCreate);
        // A draft is edited with the same fields as a new invoice, or deleted, by whoever may write invoices.
        acc.MapPut("/invoices/{id:guid}", async (Guid id, CreateInvoiceCommand body, ICommandHandler<UpdateInvoiceCommand, InvoiceDto> h, CancellationToken ct) =>
                (await h.Handle(new UpdateInvoiceCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UpdateInvoice").RequirePermission(InvoicingPermissions.InvoicesCreate);
        acc.MapDelete("/invoices/{id:guid}", async (Guid id, ICommandHandler<DeleteInvoiceCommand, InvoiceDto> h, CancellationToken ct) =>
                (await h.Handle(new DeleteInvoiceCommand(id), ct).ConfigureAwait(false)) is { IsFailure: true } failed ? failed.ToHttp() : Results.NoContent())
            .WithName("DeleteInvoice").RequirePermission(InvoicingPermissions.InvoicesCreate);
        acc.MapPost("/invoices/totals", async (PreviewInvoiceTotalsQuery query, IQueryHandler<PreviewInvoiceTotalsQuery, InvoiceTotalsDto> h, CancellationToken ct) =>
                (await h.Handle(query, ct).ConfigureAwait(false)).ToHttp())
            .WithName("PreviewInvoiceTotals").RequirePermission(InvoicingPermissions.InvoicesCreate);
        acc.MapPost("/invoices/{id:guid}/submit", async (Guid id, bool? acceptMatchDifferences, ICommandHandler<SubmitInvoiceCommand, InvoiceDto> h, CancellationToken ct) =>
                (await h.Handle(new SubmitInvoiceCommand(id, acceptMatchDifferences == true), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SubmitInvoice").RequirePermission(InvoicingPermissions.InvoicesSubmit);
        acc.MapGet("/invoices/{id:guid}/match", async (Guid id, IQueryHandler<GetInvoiceMatchQuery, InvoiceMatchDto> h, CancellationToken ct) =>
                (await h.Handle(new GetInvoiceMatchQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetInvoiceMatch").RequirePermission(InvoicingPermissions.InvoicesRead);
        acc.MapPut("/invoices/{id:guid}/seller", async (Guid id, VoucherSellerInput body, ICommandHandler<SetVoucherSellerCommand, InvoiceDto> h, CancellationToken ct) =>
                (await h.Handle(new SetVoucherSellerCommand(id, body), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetVoucherSeller").RequirePermission(InvoicingPermissions.InvoicesEdit);
        acc.MapPut("/invoices/{id:guid}/supplier-invoice-number", async (Guid id, SupplierInvoiceNumberBody body, ICommandHandler<SetSupplierInvoiceNumberCommand, InvoiceDto> h,
                CancellationToken ct) =>
                (await h.Handle(new SetSupplierInvoiceNumberCommand(id, body.SupplierInvoiceNumber), ct).ConfigureAwait(false)).ToHttp())
            .WithName("SetSupplierInvoiceNumber").RequirePermission(InvoicingPermissions.InvoicesEdit);
        acc.MapPost("/invoices/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelInvoiceCommand, InvoiceDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelInvoiceCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelInvoice").RequirePermission(InvoicingPermissions.InvoicesCancel);
        acc.MapPost("/invoices/{id:guid}/return", async (Guid id, ReturnRequest body, ICommandHandler<CreateReturnCommand, InvoiceDto> h, CancellationToken ct) =>
                (await h.Handle(new CreateReturnCommand(id, body.PostingDate, body.Lines), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateReturn").RequirePermission(InvoicingPermissions.InvoicesCreate);
        acc.MapPost("/invoices/opening", async (CreateOpeningInvoiceCommand command, ICommandHandler<CreateOpeningInvoiceCommand, InvoiceDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateOpeningInvoice").RequirePermission(AccountingPermissions.PeriodsClose);
        acc.MapGet("/invoices/{id:guid}/payments", async (Guid id, IQueryHandler<ListInvoicePaymentsQuery, IReadOnlyList<PaymentDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListInvoicePaymentsQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListInvoicePayments").RequirePermission(InvoicingPermissions.InvoicesRead);
        acc.MapGet("/payments/{id:guid}", async (Guid id, IQueryHandler<GetPaymentQuery, PaymentDto> h, CancellationToken ct) =>
                (await h.Handle(new GetPaymentQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetPayment").RequirePermission(InvoicingPermissions.InvoicesRead);

        acc.MapPost("/payments/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelPaymentCommand, PaymentDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelPaymentCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelPayment").RequirePermission(InvoicingPermissions.PaymentsCancel);
        acc.MapGet("/reports/ageing", async (Guid companyId, Gebeta.Accounting.Domain.Invoicing.InvoiceKind kind, DateOnly asOf,
                IQueryHandler<AgeingReportQuery, AgeingReportDto> h, CancellationToken ct) =>
                (await h.Handle(new AgeingReportQuery(companyId, kind, asOf), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AgeingReport").RequirePermission(AccountingPermissions.ReportsRead);
        acc.MapGet("/reports/party-statement", async (Guid companyId, Guid partyId, Gebeta.Accounting.Domain.Invoicing.InvoiceKind kind, DateOnly from, DateOnly to,
                string? format, IQueryHandler<PartyStatementQuery, PartyStatementDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(new PartyStatementQuery(companyId, partyId, kind, from, to), ct).ConfigureAwait(false);
                if (!result.IsSuccess || !CsvFile.Requested(format))
                {
                    return result.ToHttp();
                }

                var s = result.Value;
                return CsvFile.Create($"statement-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}.csv", ["Date", "Type", "Number", "Reference", "Due", "Debit", "Credit", "Balance"],
                    s.Lines.Select(l => new object?[] { l.Date, l.Type, l.Number, l.Reference, l.DueDate, l.Debit, l.Credit, l.Balance })
                        .Prepend([from, PartyStatementHandler.Opening, null, s.PartyName, null, null, null, s.Opening])
                        .Append([to, "Closing balance", null, null, null, s.TotalDebit, s.TotalCredit, s.Closing]));
            })
            .WithName("PartyStatement").RequirePermission(InvoicingPermissions.InvoicesRead);
        acc.MapPost("/payments", async (CreatePaymentCommand command, ICommandHandler<CreatePaymentCommand, PaymentDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreatePayment").RequirePermission(InvoicingPermissions.PaymentsCreate);
        // Customer advances: received with their VAT, set against the customer's invoices.
        acc.MapGet("/advances", async (Guid companyId, Guid? customerId, string? orderReference, IQueryHandler<ListAdvancesQuery, IReadOnlyList<CustomerAdvanceDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListAdvancesQuery(companyId, customerId, orderReference), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListCustomerAdvances").RequirePermission(InvoicingPermissions.InvoicesRead);
        acc.MapPost("/advances", async (ReceiveAdvanceCommand command, ICommandHandler<ReceiveAdvanceCommand, CustomerAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReceiveCustomerAdvance").RequirePermission(InvoicingPermissions.PaymentsCreate);
        acc.MapPost("/advances/{id:guid}/apply", async (Guid id, ApplyAdvanceBody b, ICommandHandler<ApplyAdvanceCommand, CustomerAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new ApplyAdvanceCommand(id, b.InvoiceId, b.Amount, b.PostingDate), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ApplyCustomerAdvance").RequirePermission(InvoicingPermissions.PaymentsCreate);
        acc.MapPost("/advances/{id:guid}/cancel", async (Guid id, ICommandHandler<CancelAdvanceCommand, CustomerAdvanceDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelAdvanceCommand(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelCustomerAdvance").RequirePermission(InvoicingPermissions.PaymentsCancel);
        // Suggested supplier payments: what falls due by a date, grouped by supplier; paying the ticked invoices makes one payment per supplier.
        acc.MapGet("/payment-proposal", async (Guid companyId, DateOnly dueBy, IQueryHandler<PaymentProposalQuery, PaymentProposalDto> h, CancellationToken ct) =>
                (await h.Handle(new PaymentProposalQuery(companyId, dueBy), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PaymentProposal").RequirePermission(InvoicingPermissions.InvoicesRead);
        acc.MapPost("/payment-proposal/pay", async (PayProposalCommand command, ICommandHandler<PayProposalCommand, PaymentRunDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("PayProposal").RequirePermission(InvoicingPermissions.PaymentsCreate);
        acc.MapGet("/invoices/{id:guid}/withholding-receipt", async (Guid id, IQueryHandler<GetWithholdingReceiptQuery, WithholdingReceiptDto> h, CancellationToken ct) =>
                (await h.Handle(new GetWithholdingReceiptQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetWithholdingReceipt").RequirePermission(InvoicingPermissions.InvoicesRead);
        // Declaration files (?format=csv). Column sets follow the MoR forms as far as known; VERIFY against the current VAT return and withholding schedule.
        acc.MapGet("/reports/vat", async (Guid companyId, DateOnly from, DateOnly to, string? format, IQueryHandler<VatReportQuery, VatReportDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(new VatReportQuery(companyId, from, to), ct).ConfigureAwait(false);
                return result.IsSuccess && CsvFile.Requested(format)
                    ? CsvFile.Create($"vat-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}.csv",
                        ["Type", "Invoice No", "Date", "Party Name", "Party TIN", "Taxable Amount", "VAT"],
                        result.Value.Rows.Select(r => new object?[] { r.Kind == "Sales" ? "Output (sales)" : "Input (purchases)", r.Number, r.Date, r.PartyName, r.PartyTin, r.Net, r.Vat })
                            .Append(["Total output VAT", null, null, null, null, null, result.Value.OutputVat])
                            .Append(["Total input VAT", null, null, null, null, null, result.Value.InputVat])
                            .Append(["Net VAT payable", null, null, null, null, null, result.Value.NetPayable]))
                    : result.ToHttp();
            })
            .WithName("VatReport").RequirePermission(AccountingPermissions.ReportsRead);
        acc.MapGet("/reports/withholding", async (Guid companyId, DateOnly from, DateOnly to, string? format, IQueryHandler<WithholdingReportQuery, WithholdingReportDto> h,
                CancellationToken ct) =>
            {
                var result = await h.Handle(new WithholdingReportQuery(companyId, from, to), ct).ConfigureAwait(false);
                return result.IsSuccess && CsvFile.Requested(format)
                    ? CsvFile.Create($"withholding-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}.csv",
                        ["Receipt No", "Date", "Supplier Name", "Supplier TIN", "Invoice No", "Goods/Services", "Taxable Amount", "Rate %", "Tax Withheld"],
                        result.Value.FromSuppliers.Select(r => new object?[] { r.ReceiptNumber, r.Date, r.PartyName, r.PartyTin, r.Number, r.SupplyType, r.TaxableAmount, r.RatePercent, r.Withheld })
                            .Append(["Total", null, null, null, null, null, result.Value.FromSuppliers.Sum(r => r.TaxableAmount), null, result.Value.TotalWithheldFromSuppliers]))
                    : result.ToHttp();
            })
            .WithName("WithholdingReport").RequirePermission(AccountingPermissions.ReportsRead);
        acc.MapGet("/reports/turnover-tax", async (Guid companyId, DateOnly from, DateOnly to, string? format, IQueryHandler<TurnoverTaxReportQuery, TurnoverTaxReportDto> h,
                CancellationToken ct) =>
            {
                var result = await h.Handle(new TurnoverTaxReportQuery(companyId, from, to), ct).ConfigureAwait(false);
                return result.IsSuccess && CsvFile.Requested(format)
                    ? CsvFile.Create($"turnover-tax-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}.csv",
                        ["Invoice No", "Date", "Buyer Name", "Buyer TIN", "Goods", "Goods Rate %", "Services", "Services Rate %", "TOT"],
                        result.Value.Rows.Select(r => new object?[] { r.Number, r.Date, r.PartyName, r.PartyTin, r.Goods, r.GoodsRatePercent, r.Services, r.ServicesRatePercent, r.Tot })
                            .Append(["Total", null, null, null, result.Value.Goods, null, result.Value.Services, null, result.Value.TotalTot]))
                    : result.ToHttp();
            })
            .WithName("TurnoverTaxReport").RequirePermission(AccountingPermissions.ReportsRead);

        acc.MapGet("/periods", async (Guid companyId, IQueryHandler<ListPeriodClosingsQuery, PeriodClosingsDto> h, CancellationToken ct) =>
                (await h.Handle(new ListPeriodClosingsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListPeriodClosings").RequirePermission(AccountingPermissions.ReportsRead);
        acc.MapPost("/periods/close", async (ClosePeriodCommand command, ICommandHandler<ClosePeriodCommand, PeriodClosingDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("ClosePeriod").RequirePermission(AccountingPermissions.PeriodsClose);
        acc.MapPost("/periods/reopen", async (ReopenPeriodCommand command, ICommandHandler<ReopenPeriodCommand, PeriodClosingDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("ReopenPeriod").RequirePermission(AccountingPermissions.PeriodsClose);
        // Monthly VAT closing: output VAT set off against input VAT; the rest is payable to the Ministry of Revenue or carried forward as a credit.
        acc.MapGet("/vat-closings", async (Guid companyId, IQueryHandler<ListVatClosingsQuery, IReadOnlyList<VatClosingDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListVatClosingsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListVatClosings").RequirePermission(AccountingPermissions.ReportsRead);
        acc.MapGet("/vat-closings/preview", async (Guid companyId, DateOnly date, IQueryHandler<PreviewVatClosingQuery, VatClosingDto> h, CancellationToken ct) =>
                (await h.Handle(new PreviewVatClosingQuery(companyId, date), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PreviewVatClosing").RequirePermission(AccountingPermissions.ReportsRead);
        acc.MapGet("/vat-closings/{id:guid}", async (Guid id, IQueryHandler<GetVatClosingQuery, VatClosingDto> h, CancellationToken ct) =>
                (await h.Handle(new GetVatClosingQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GetVatClosing").RequirePermission(AccountingPermissions.ReportsRead);
        acc.MapPost("/vat-closings", async (CloseVatCommand command, ICommandHandler<CloseVatCommand, VatClosingDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CloseVat").RequirePermission(AccountingPermissions.PeriodsClose);
        acc.MapPost("/vat-closings/{id:guid}/pay", async (Guid id, PayVatBody body, ICommandHandler<PayVatCommand, VatClosingDto> h, CancellationToken ct) =>
                (await h.Handle(new PayVatCommand(id, body.PostingDate, body.BankAccountCode, body.Reference), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PayVat").RequirePermission(InvoicingPermissions.PaymentsCreate);
        acc.MapPost("/vat-closings/{id:guid}/cancel", async (Guid id, ReasonBody body, ICommandHandler<CancelVatClosingCommand, VatClosingDto> h, CancellationToken ct) =>
                (await h.Handle(new CancelVatClosingCommand(id, body.Reason ?? string.Empty), ct).ConfigureAwait(false)).ToHttp())
            .WithName("CancelVatClosing").RequirePermission(AccountingPermissions.PeriodsClose);
        acc.MapPost("/opening-balances", async (PostOpeningBalancesCommand command, ICommandHandler<PostOpeningBalancesCommand, JournalEntryDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("PostOpeningBalances").RequirePermission(AccountingPermissions.PeriodsClose);
        acc.MapPost("/years/close", async (CloseYearCommand command, ICommandHandler<CloseYearCommand, JournalEntryDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CloseYear").RequirePermission(AccountingPermissions.PeriodsClose);
        acc.MapGet("/reports/profit-and-loss", async (Guid companyId, DateOnly from, DateOnly to, Guid? costCenterId, IQueryHandler<ProfitAndLossQuery, ProfitAndLossDto> h,
                CancellationToken ct) =>
                (await h.Handle(new ProfitAndLossQuery(companyId, from, to, costCenterId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ProfitAndLoss").RequirePermission(AccountingPermissions.ReportsRead);
        acc.MapGet("/reports/profit-and-loss/compare", async (Guid companyId, DateOnly from, DateOnly to, Gebeta.Accounting.Domain.Ledger.ReportComparison compare,
                Guid? costCenterId, string? format, IQueryHandler<ComparativeProfitAndLossQuery, ComparativeReportDto> h, CancellationToken ct) =>
                ComparativeResult(await h.Handle(new ComparativeProfitAndLossQuery(companyId, from, to, compare, costCenterId), ct).ConfigureAwait(false), format,
                    $"profit-and-loss-{from:yyyy-MM-dd}"))
            .WithName("ComparativeProfitAndLoss").RequirePermission(AccountingPermissions.ReportsRead);

        acc.MapGet("/reports/balance-sheet/compare", async (Guid companyId, DateOnly asOf, Gebeta.Accounting.Domain.Ledger.ReportComparison compare,
                string? format, IQueryHandler<ComparativeBalanceSheetQuery, ComparativeReportDto> h, CancellationToken ct) =>
                ComparativeResult(await h.Handle(new ComparativeBalanceSheetQuery(companyId, asOf, compare), ct).ConfigureAwait(false), format, $"balance-sheet-{asOf:yyyy-MM-dd}"))
            .WithName("ComparativeBalanceSheet").RequirePermission(AccountingPermissions.ReportsRead);

        acc.MapGet("/reports/balance-sheet", async (Guid companyId, DateOnly asOf, IQueryHandler<BalanceSheetQuery, BalanceSheetDto> h, CancellationToken ct) =>
                (await h.Handle(new BalanceSheetQuery(companyId, asOf), ct).ConfigureAwait(false)).ToHttp())
            .WithName("BalanceSheet").RequirePermission(AccountingPermissions.ReportsRead);
        acc.MapGet("/reports/general-ledger", async (Guid companyId, string account, DateOnly from, DateOnly to, IQueryHandler<GeneralLedgerQuery, GeneralLedgerDto> h,
                CancellationToken ct) =>
                (await h.Handle(new GeneralLedgerQuery(companyId, account, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("GeneralLedger").RequirePermission(AccountingPermissions.ReportsRead);

        acc.MapGet("/bank-accounts", async (Guid companyId, IQueryHandler<ListBankAccountsQuery, IReadOnlyList<BankAccountDto>> h, CancellationToken ct) =>
                (await h.Handle(new ListBankAccountsQuery(companyId), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ListBankAccounts").RequirePermission(BankingPermissions.Read);
        acc.MapPost("/bank-accounts", async (CreateBankAccountCommand command, ICommandHandler<CreateBankAccountCommand, BankAccountDto> h, CancellationToken ct) =>
                (await h.Handle(command, ct).ConfigureAwait(false)).ToHttp())
            .WithName("CreateBankAccount").RequirePermission(BankingPermissions.Create);
        acc.MapPost("/bank-accounts/{id:guid}/statement", async (Guid id, StatementBody body, ICommandHandler<ImportStatementCommand, ImportResultDto> h, CancellationToken ct) =>
                (await h.Handle(new ImportStatementCommand(id, body.Lines), ct).ConfigureAwait(false)).ToHttp())
            .WithName("ImportBankStatement").RequirePermission(BankingPermissions.Edit);
        acc.MapGet("/bank-accounts/{id:guid}/reconciliation", async (Guid id, DateOnly from, DateOnly to, IQueryHandler<ReconciliationQuery, ReconciliationDto> h,
                CancellationToken ct) =>
                (await h.Handle(new ReconciliationQuery(id, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("BankReconciliation").RequirePermission(BankingPermissions.Read);
        acc.MapPost("/bank-accounts/{id:guid}/match", async (Guid id, MatchBody body, ICommandHandler<MatchStatementLineCommand, ReconciliationDto> h, CancellationToken ct) =>
                (await h.Handle(new MatchStatementLineCommand(id, body.StatementLineId, body.GlEntryIds), ct).ConfigureAwait(false)).ToHttp())
            .WithName("MatchStatementLine").RequirePermission(BankingPermissions.Edit);
        acc.MapPost("/bank-accounts/{id:guid}/unmatch/{lineId:guid}", async (Guid id, Guid lineId, UnmatchBody? body, ICommandHandler<UnmatchStatementLineCommand, int> h,
                CancellationToken ct) =>
                (await h.Handle(new UnmatchStatementLineCommand(id, lineId, body?.Reason), ct).ConfigureAwait(false)).ToHttp())
            .WithName("UnmatchStatementLine").RequirePermission(BankingPermissions.Edit);
        acc.MapGet("/bank-accounts/{id:guid}/unmatch-log", async (Guid id, IQueryHandler<BankUnmatchLogQuery, IReadOnlyList<BankUnmatchLogDto>> h, CancellationToken ct) =>
                (await h.Handle(new BankUnmatchLogQuery(id), ct).ConfigureAwait(false)).ToHttp())
            .WithName("BankUnmatchLog").RequirePermission(BankingPermissions.Read);
        acc.MapPost("/bank-accounts/{id:guid}/lines/{lineId:guid}/post", async (Guid id, Guid lineId, PostLineBody body,
                ICommandHandler<PostStatementLineCommand, JournalEntryDto> h, CancellationToken ct) =>
                (await h.Handle(new PostStatementLineCommand(id, lineId, body.AccountCode, body.Remark), ct).ConfigureAwait(false)).ToHttp())
            .WithName("PostStatementLine").RequirePermission(BankingPermissions.Edit);
        acc.MapPost("/bank-accounts/{id:guid}/auto-match", async (Guid id, DateOnly from, DateOnly to, ICommandHandler<AutoMatchCommand, int> h, CancellationToken ct) =>
                (await h.Handle(new AutoMatchCommand(id, from, to), ct).ConfigureAwait(false)).ToHttp())
            .WithName("AutoMatchStatement").RequirePermission(BankingPermissions.Edit);

        acc.MapGet("/reports/trial-balance", async (Guid companyId, DateOnly asOf, IQueryHandler<TrialBalanceQuery, TrialBalanceDto> h, CancellationToken ct) =>
                (await h.Handle(new TrialBalanceQuery(companyId, asOf), ct).ConfigureAwait(false)).ToHttp())
            .WithName("TrialBalance").RequirePermission(AccountingPermissions.ReportsRead);
    }

    /// <summary>The comparative report as JSON, or as CSV with both columns, the change and the change in percent.</summary>
    private static IResult ComparativeResult(Gebeta.SharedKernel.Result<ComparativeReportDto> result, string? format, string name) =>
        result.IsSuccess && CsvFile.Requested(format)
            ? CsvFile.Create($"{name}-compared.csv",
                ["Section", "Code", "Account", $"{result.Value.CurrentFrom:yyyy-MM-dd} to {result.Value.CurrentTo:yyyy-MM-dd}",
                 $"{result.Value.ComparisonFrom:yyyy-MM-dd} to {result.Value.ComparisonTo:yyyy-MM-dd}", "Change", "Change %"],
                result.Value.Sections.SelectMany(s => s.Rows.Append(s.Total).Select(r => new object?[] { s.Name, r.Code, r.Name, r.Current, r.Comparison, r.Change, r.ChangePercent }))
                    .Concat(result.Value.Summary.Select(r => new object?[] { "", r.Code, r.Name, r.Current, r.Comparison, r.Change, r.ChangePercent })))
            : result.ToHttp();
}

/// <summary>Body of a credit or debit note: the date, and the lines to return (none = the whole invoice).</summary>
public sealed record ReturnRequest(DateOnly PostingDate, IReadOnlyList<InvoiceLineInput>? Lines);

public sealed record StatementBody(IReadOnlyList<StatementLineInput> Lines);

public sealed record MatchBody(Guid StatementLineId, IReadOnlyList<Guid> GlEntryIds);

public sealed record PostLineBody(string? AccountCode, string? Remark);

public sealed record SupplierInvoiceNumberBody(string? SupplierInvoiceNumber);

/// <summary>A recurring template as sent by the web app (the kind is ignored on update: it cannot change).</summary>
public sealed record CreateRecurringBody(Guid CompanyId, Gebeta.Accounting.Domain.Recurring.RecurringKind Kind, string Name,
    Gebeta.Accounting.Domain.Recurring.RecurrenceCalendar Calendar, Gebeta.Accounting.Domain.Recurring.RecurrenceFrequency Frequency, int DayOfMonth, DateOnly StartDate,
    DateOnly? EndDate, Guid? PartyId, bool CustomerWithholds, int DueDays, string? Remark, IReadOnlyList<RecurringJournalLineDto>? JournalLines,
    IReadOnlyList<RecurringInvoiceLineDto>? InvoiceLines)
{
    public RecurringInput ToInput() => new(Name, Calendar, Frequency, DayOfMonth, StartDate, EndDate, PartyId, CustomerWithholds, DueDays, Remark, JournalLines, InvoiceLines);
}

public sealed record PayVatBody(DateOnly PostingDate, string? BankAccountCode, string? Reference);

public sealed record ReasonBody(string? Reason);

public sealed record BudgetLinesBody(IReadOnlyList<BudgetLineInput>? Lines);

public sealed record UnmatchBody(string? Reason);

public sealed record ApplyAdvanceBody(Guid InvoiceId, decimal? Amount, DateOnly? PostingDate);
