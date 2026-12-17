using Gebeta.Accounting.Contracts;
using Gebeta.Accounting.Domain.Invoicing;
using Gebeta.Accounting.Domain.Ledger;
using Gebeta.Application;
using Gebeta.SharedKernel;

namespace Gebeta.Accounting.Application;

/// <summary>The VAT figures of the month containing <paramref name="Date"/> as they would be closed, without posting anything.</summary>
public sealed record PreviewVatClosingQuery(Guid CompanyId, DateOnly Date) : IQuery<VatClosingDto>;

/// <summary>Closes the VAT of the month containing <paramref name="Date"/> (an Ethiopian month for companies on the Ethiopian fiscal year).</summary>
public sealed record CloseVatCommand(Guid CompanyId, DateOnly Date) : ICommand<VatClosingDto>;

/// <summary>Records the payment of a closed month's VAT to the Ministry of Revenue from a bank or cash account.</summary>
public sealed record PayVatCommand(Guid VatClosingId, DateOnly PostingDate, string? BankAccountCode, string? Reference) : ICommand<VatClosingDto>;

/// <summary>Cancels the latest VAT closing, reversing its journals, so the month can be corrected and closed again.</summary>
public sealed record CancelVatClosingCommand(Guid VatClosingId, string Reason) : ICommand<VatClosingDto>;

public sealed record ListVatClosingsQuery(Guid CompanyId) : IQuery<IReadOnlyList<VatClosingDto>>;

public sealed record GetVatClosingQuery(Guid VatClosingId) : IQuery<VatClosingDto>;

/// <summary>
/// Monthly VAT closing (docs/modules/accounting.md, "VAT closing"): output VAT is set off against input VAT and the credit brought forward; what is
/// left is payable to the Ministry of Revenue by the end of the next month, or carried forward as a credit. Figures come from the ledger, so VAT
/// paid at customs and posted to input VAT by journal counts too; the invoice figures (the VAT report) are shown beside them.
/// </summary>
public sealed class VatClosingHandler(
    IVatClosingRepository closings,
    IInvoiceRepository invoices,
    IAccountRepository accounts,
    IJournalRepository journals,
    ICompanyDirectory companies,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IAccountingNumbers numbers,
    IAccountingUnitOfWork unitOfWork,
    TimeProvider clock)
    : IQueryHandler<PreviewVatClosingQuery, VatClosingDto>,
      ICommandHandler<CloseVatCommand, VatClosingDto>,
      ICommandHandler<PayVatCommand, VatClosingDto>,
      ICommandHandler<CancelVatClosingCommand, VatClosingDto>,
      IQueryHandler<ListVatClosingsQuery, IReadOnlyList<VatClosingDto>>,
      IQueryHandler<GetVatClosingQuery, VatClosingDto>
{
    public async Task<Result<VatClosingDto>> Handle(PreviewVatClosingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var company = await AccessibleCompanyAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        if (company is null)
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var month = await MonthAsync(query.CompanyId, query.Date, company.UsesEthiopianFiscalYear, cancellationToken).ConfigureAwait(false);
        if (month.Error is { } error)
        {
            return error;
        }

        var (period, due, figures, invoiceOutput, invoiceInput) = month.Value;
        return new VatClosingDto(null, query.CompanyId, period.Label, period.Start, period.End, due, figures.OutputVat, figures.InputVat, figures.CreditBroughtForward,
            figures.Offset, figures.Payable, figures.CreditCarriedForward, invoiceOutput, invoiceInput, "Preview", null, null, null, null, null, null, null, null, null, null);
    }

    /// <summary>
    /// Closes a month that has ended and has no draft invoices. The journal (dated the month's last day) debits VAT payable and credits input VAT
    /// by the amount set off; from then on nothing can be posted to the VAT accounts in or before the month.
    /// </summary>
    public async Task<Result<VatClosingDto>> Handle(CloseVatCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var company = await AccessibleCompanyAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        if (company is null)
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var period = AccountingPeriod.Containing(command.Date, company.UsesEthiopianFiscalYear);
        if (period.End >= Today())
        {
            return Error.Validation($"{period.Label} has not ended yet; its VAT is closed after {period.End:yyyy-MM-dd}.");
        }

        var drafts = (await invoices.ListAsync(command.CompanyId, null, period.Start, period.End, cancellationToken).ConfigureAwait(false))
            .Where(i => i.DocStatus == DocStatus.Draft).Select(i => i.Name ?? i.PartyName).ToList();
        if (drafts.Count > 0)
        {
            return Error.Validation($"{period.Label} still has draft invoices; submit or delete them first: {string.Join(", ", drafts)}.");
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var month = await MonthAsync(command.CompanyId, command.Date, company.UsesEthiopianFiscalYear, cancellationToken).ConfigureAwait(false);
        if (month.Error is { } error)
        {
            return error;
        }

        var (_, due, figures, invoiceOutput, invoiceInput) = month.Value;
        var latest = await closings.LatestActiveAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        VatClosing closing;
        try
        {
            closing = VatClosing.Close(command.CompanyId, period, due, figures, invoiceOutput, invoiceInput, latest?.End, currentUser.Username, clock.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return ex.Code == "accounting.vat_already_closed" ? Error.Conflict(ex.Message) : Error.Validation(ex.Message);
        }

        try
        {
            if (figures.Offset != 0m)
            {
                var byCode = await VatAccountsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
                var amount = Math.Abs(figures.Offset);
                var (debit, credit) = figures.Offset > 0m ? (Invoice.OutputVatAccount, Invoice.InputVatAccount) : (Invoice.InputVatAccount, Invoice.OutputVatAccount);
                var journal = await PostAsync(command.CompanyId, period.End, $"VAT closing {period.Label}",
                    [new JournalLine(byCode[debit].Id, amount, 0m, $"VAT set off {period.Label}"), new JournalLine(byCode[credit].Id, 0m, amount, $"VAT set off {period.Label}")],
                    closing.Id, cancellationToken).ConfigureAwait(false);
                closing.AttachJournal(journal.Id, journal.Name!);
            }

            closings.Add(closing);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return ToDto(closing);
    }

    public async Task<Result<VatClosingDto>> Handle(PayVatCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var closing = await AccessibleAsync(command.VatClosingId, cancellationToken).ConfigureAwait(false);
        if (closing is null)
        {
            return Error.NotFound("VAT closing", command.VatClosingId);
        }

        var bankCode = string.IsNullOrWhiteSpace(command.BankAccountCode) ? EthiopianChartOfAccounts.Bank : command.BankAccountCode.Trim();
        var all = (await accounts.ListAsync(closing.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(a => a.Code);
        if (!all.TryGetValue(bankCode, out var bank) || bank.IsGroup || bank.RootType != RootType.Asset)
        {
            return Error.Validation($"Account {bankCode} is not a cash or bank account of this company.");
        }

        try
        {
            closing.Pay(command.PostingDate, bankCode, command.Reference, currentUser.Username, clock.GetUtcNow());
            await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            var reference = closing.PaymentReference is { } r ? $" · {r}" : string.Empty;
            var journal = await PostAsync(closing.CompanyId, command.PostingDate, $"VAT paid to the Ministry of Revenue for {closing.Label}{reference}",
                [new JournalLine(all[Invoice.OutputVatAccount].Id, closing.Payable, 0m, $"VAT {closing.Label}"), new JournalLine(bank.Id, 0m, closing.Payable, $"VAT {closing.Label}{reference}")],
                null, cancellationToken).ConfigureAwait(false);
            closing.AttachPaymentJournal(journal.Id, journal.Name!);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return ToDto(closing);
    }

    /// <summary>Only the latest closing can be cancelled (later months start from its credit carried forward); its journals are reversed.</summary>
    public async Task<Result<VatClosingDto>> Handle(CancelVatClosingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var closing = await AccessibleAsync(command.VatClosingId, cancellationToken).ConfigureAwait(false);
        if (closing is null)
        {
            return Error.NotFound("VAT closing", command.VatClosingId);
        }

        var latest = await closings.LatestActiveAsync(closing.CompanyId, cancellationToken).ConfigureAwait(false);
        if (closing.Status != VatClosingStatus.Cancelled && latest?.Id != closing.Id)
        {
            return Error.Validation($"Cancel the later VAT closings first ({latest?.Label}); each month starts from the credit the one before left.");
        }

        try
        {
            closing.Cancel(command.Reason, currentUser.Username, clock.GetUtcNow());
            foreach (var id in new[] { closing.PaymentJournalId, closing.JournalId })
            {
                if (id is { } journalId && await journals.GetAsync(journalId, cancellationToken).ConfigureAwait(false) is { DocStatus: DocStatus.Submitted } journal)
                {
                    journals.Add(journal.Reverse());
                    journal.ModifiedAt = clock.GetUtcNow();
                }
            }

            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return ToDto(closing);
    }

    public async Task<Result<IReadOnlyList<VatClosingDto>>> Handle(ListVatClosingsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await closings.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    public async Task<Result<VatClosingDto>> Handle(GetVatClosingQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await AccessibleAsync(query.VatClosingId, cancellationToken).ConfigureAwait(false) is { } closing
            ? ToDto(closing)
            : Error.NotFound("VAT closing", query.VatClosingId);
    }

    /// <summary>The month's figures: output and input VAT posted in it (leaving out earlier VAT closings and payments), the input VAT credit at its start.</summary>
    private async Task<Result<(AccountingPeriod Period, DateOnly Due, VatFigures Figures, decimal InvoiceOutput, decimal InvoiceInput)>> MonthAsync(Guid companyId,
        DateOnly date, bool ethiopian, CancellationToken cancellationToken)
    {
        var period = AccountingPeriod.Containing(date, ethiopian);
        var due = AccountingPeriod.Containing(period.End.AddDays(1), ethiopian).End;
        Dictionary<string, Account> byCode;
        try
        {
            byCode = await VatAccountsAsync(companyId, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var output = byCode[Invoice.OutputVatAccount].Id;
        var input = byCode[Invoice.InputVatAccount].Id;
        var moved = await journals.TotalsBetweenAsync(companyId, period.Start, period.End, cancellationToken, excludeSource: JournalSource.VatClosing).ConfigureAwait(false);
        var outputVat = moved.Where(t => t.AccountId == output).Sum(t => t.Credit - t.Debit);
        var inputVat = moved.Where(t => t.AccountId == input).Sum(t => t.Debit - t.Credit);
        var broughtForward = (await journals.TotalsAsync(companyId, period.Start.AddDays(-1), cancellationToken).ConfigureAwait(false))
            .Where(t => t.AccountId == input).Sum(t => t.Debit - t.Credit);

        var submitted = (await invoices.ListAsync(companyId, null, period.Start, period.End, cancellationToken).ConfigureAwait(false))
            .Where(i => i.DocStatus == DocStatus.Submitted && i.VatAmount != 0m).ToList();
        static decimal Signed(Invoice i) => i.IsReturn ? -i.VatAmount : i.VatAmount;
        return (period, due, new VatFigures(outputVat, inputVat, broughtForward),
            submitted.Where(i => i.Kind == InvoiceKind.Sales).Sum(Signed), submitted.Where(i => i.Kind == InvoiceKind.Purchase).Sum(Signed));
    }

    private async Task<Dictionary<string, Account>> VatAccountsAsync(Guid companyId, CancellationToken cancellationToken)
    {
        var byCode = (await accounts.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(a => a.Code);
        return byCode.ContainsKey(Invoice.OutputVatAccount) && byCode.ContainsKey(Invoice.InputVatAccount)
            ? byCode
            : throw new DomainException("accounting.vat_accounts",
                $"The chart has no VAT accounts ({Invoice.InputVatAccount} input VAT, {Invoice.OutputVatAccount} VAT payable); post an invoice or set up the chart first.");
    }

    private async Task<JournalEntry> PostAsync(Guid companyId, DateOnly date, string remark, List<JournalLine> lines, Guid? sourceId, CancellationToken cancellationToken)
    {
        var journal = JournalEntry.Create(companyId, date, remark, lines, JournalSource.VatClosing, sourceId, remark.Length > 60 ? remark[..60] : remark);
        journal.AssignName(await numbers.NextAsync(companyId, journal.DocumentType, JournalHandler.DefaultPattern, date, cancellationToken).ConfigureAwait(false));
        journal.CreatedAt = clock.GetUtcNow();
        journal.CreatedBy = currentUser.Username;
        journals.Add(journal);
        journals.Add(journal.Post());
        unitOfWork.Publish(new JournalPosted(journal.Id, journal.Name!, companyId, nameof(JournalSource.VatClosing), sourceId, journal.TotalDebit, journal.CreatedAt));
        return journal;
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Africa/Addis_Ababa")).DateTime);

    private async Task<CompanyInfo?> AccessibleCompanyAsync(Guid companyId, CancellationToken cancellationToken) =>
        await access.CanAccessAsync(companyId, cancellationToken).ConfigureAwait(false)
            ? await companies.GetAsync(companyId, cancellationToken).ConfigureAwait(false)
            : null;

    private async Task<VatClosing?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var closing = await closings.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return closing is not null && await access.CanAccessAsync(closing.CompanyId, cancellationToken).ConfigureAwait(false) ? closing : null;
    }

    private static VatClosingDto ToDto(VatClosing c) => new(c.Id, c.CompanyId, c.Label, c.Start, c.End, c.DueDate, c.OutputVat, c.InputVat, c.CreditBroughtForward,
        c.Offset, c.Payable, c.CreditCarriedForward, c.InvoiceOutputVat, c.InvoiceInputVat, c.Status.ToString(), c.JournalId, c.JournalNumber, c.PaidOn,
        c.BankAccountCode, c.PaymentReference, c.PaymentJournalId, c.PaymentJournalNumber, c.CancelReason, c.CreatedAt, c.CreatedBy);
}
