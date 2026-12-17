using Gebeta.Accounting.Contracts;
using Gebeta.Accounting.Domain.Invoicing;
using Gebeta.Accounting.Domain.Ledger;
using Gebeta.Application;
using Gebeta.SharedKernel;

namespace Gebeta.Accounting.Application;

public sealed record ReceiveAdvanceCommand(Guid CompanyId, Guid CustomerId, DateOnly PostingDate, decimal Amount, string? BankAccountCode, string? Reference, string? OrderReference)
    : ICommand<CustomerAdvanceDto>;

public sealed record ApplyAdvanceCommand(Guid AdvanceId, Guid InvoiceId, decimal? Amount, DateOnly? PostingDate) : ICommand<CustomerAdvanceDto>;

public sealed record CancelAdvanceCommand(Guid AdvanceId) : ICommand<CustomerAdvanceDto>;

public sealed record ListAdvancesQuery(Guid CompanyId, Guid? CustomerId, string? OrderReference) : IQuery<IReadOnlyList<CustomerAdvanceDto>>;

/// <summary>Customer advances: received with their VAT, set against invoices (docs/modules/accounting.md).</summary>
public sealed class AdvanceHandler(
    ICustomerAdvanceRepository advances,
    IInvoiceRepository invoices,
    IAccountRepository accounts,
    IJournalRepository journals,
    ChartSetup chart,
    IPartyDirectory parties,
    ICompanyDirectory companies,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IAccountingNumbers numbers,
    IAccountingUnitOfWork unitOfWork,
    AccountingOptions options,
    TimeProvider clock)
    : ICommandHandler<ReceiveAdvanceCommand, CustomerAdvanceDto>,
      ICommandHandler<ApplyAdvanceCommand, CustomerAdvanceDto>,
      ICommandHandler<CancelAdvanceCommand, CustomerAdvanceDto>,
      IQueryHandler<ListAdvancesQuery, IReadOnlyList<CustomerAdvanceDto>>
{
    public async Task<Result<CustomerAdvanceDto>> Handle(ReceiveAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var customer = await parties.GetAsync(command.CustomerId, cancellationToken).ConfigureAwait(false);
        if (customer is null || customer.CompanyId != command.CompanyId || customer.Type == "Supplier")
        {
            return Error.Validation("Choose a customer of this company.");
        }

        var company = await companies.GetAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        var bankCode = string.IsNullOrWhiteSpace(command.BankAccountCode) ? EthiopianChartOfAccounts.Bank : command.BankAccountCode.Trim();
        await chart.EnsureAsync(command.CompanyId, cancellationToken).ConfigureAwait(false); // Customer Advances (2120) for a chart made before it existed
        var bank = (await accounts.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(a => a.Code == bankCode);
        if (bank is null || bank.IsGroup || bank.RootType != RootType.Asset)
        {
            return Error.Validation($"Account {bankCode} is not a cash or bank account of this company.");
        }

        CustomerAdvance advance;
        try
        {
            advance = CustomerAdvance.Receive(command.CompanyId, customer.Id, customer.Name, command.PostingDate, command.Amount,
                company?.IsVatRegistered == true ? options.VatRatePercent : 0m, bankCode, command.Reference, command.OrderReference);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false); // the new account, if the chart was completed
        advance.AssignName(await numbers.NextAsync(advance.CompanyId, advance.DocumentType, "ADV-.FY.-.#####", advance.PostingDate, cancellationToken).ConfigureAwait(false));
        advance.Submit();
        advance.CreatedAt = clock.GetUtcNow();
        advance.CreatedBy = currentUser.Username;
        advances.Add(advance);
        await PostAsync(advance.CompanyId, advance.PostingDate, $"Advance {advance.Name} · {advance.CustomerName}", advance.ReceiptLines(), advance.Id, advance.Name!, cancellationToken)
            .ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(advance);
    }

    public async Task<Result<CustomerAdvanceDto>> Handle(ApplyAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var advance = await advances.GetAsync(command.AdvanceId, cancellationToken).ConfigureAwait(false);
        if (advance is null || !await access.CanAccessAsync(advance.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Advance", command.AdvanceId);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var locked = await invoices.LockAsync([command.InvoiceId], cancellationToken).ConfigureAwait(false);
        var invoice = locked.Count > 0 ? locked[0] : null;
        if (invoice is null || invoice.CompanyId != advance.CompanyId)
        {
            return Error.NotFound("Invoice", command.InvoiceId);
        }

        var amount = command.Amount ?? Math.Min(advance.Remaining, invoice.Outstanding);
        var date = command.PostingDate ?? (invoice.PostingDate > advance.PostingDate ? invoice.PostingDate : advance.PostingDate);
        try
        {
            var (vat, lines) = advance.PrepareApplication(invoice, amount);
            var journalId = await PostAsync(advance.CompanyId, date, $"Advance {advance.Name} applied to {invoice.Name}", lines, Guid.NewGuid(), advance.Name!, cancellationToken)
                .ConfigureAwait(false);
            advance.RecordApplication(invoice, amount, vat, date, journalId);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        advance.ModifiedAt = invoice.ModifiedAt = clock.GetUtcNow();
        advance.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(advance);
    }

    public async Task<Result<CustomerAdvanceDto>> Handle(CancelAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var advance = await advances.GetAsync(command.AdvanceId, cancellationToken).ConfigureAwait(false);
        if (advance is null || !await access.CanAccessAsync(advance.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Advance", command.AdvanceId);
        }

        try
        {
            advance.Withdraw();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (await journals.FindBySourceAsync(advance.Id, cancellationToken).ConfigureAwait(false) is { DocStatus: DocStatus.Submitted } journal)
        {
            journals.Add(journal.Reverse());
        }

        advance.ModifiedAt = clock.GetUtcNow();
        advance.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(advance);
    }

    public async Task<Result<IReadOnlyList<CustomerAdvanceDto>>> Handle(ListAdvancesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await advances.ListAsync(query.CompanyId, query.CustomerId, query.OrderReference, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    private async Task<Guid> PostAsync(Guid companyId, DateOnly date, string remark, IReadOnlyList<(string AccountCode, decimal Debit, decimal Credit, string Description)> lines,
        Guid sourceId, string sourceNumber, CancellationToken cancellationToken)
    {
        var byCode = (await accounts.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(a => a.Code);
        var journal = JournalEntry.Create(companyId, date, remark, lines.Select(l => new JournalLine(byCode[l.AccountCode].Id, l.Debit, l.Credit, l.Description)).ToList(),
            JournalSource.Payment, sourceId, sourceNumber);
        journal.AssignName(await numbers.NextAsync(companyId, journal.DocumentType, JournalHandler.DefaultPattern, date, cancellationToken).ConfigureAwait(false));
        journal.CreatedAt = clock.GetUtcNow();
        journal.CreatedBy = currentUser.Username;
        journals.Add(journal);
        journals.Add(journal.Post());
        return journal.Id;
    }

    private static CustomerAdvanceDto ToDto(CustomerAdvance a) => new(a.Id, a.Name, a.CompanyId, a.CustomerId, a.CustomerName, a.PostingDate, a.Amount, a.VatPercent, a.VatAmount,
        a.Applied, a.Remaining, a.BankAccountCode, a.Reference, a.OrderReference, a.DocStatus.ToString(),
        a.Applications.Select(x => new AdvanceApplicationDto(x.InvoiceId, x.InvoiceNumber, x.Date, x.Amount, x.VatAmount)).ToList());
}
