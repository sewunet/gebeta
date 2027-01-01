using System.Globalization;
using Gebeta.Accounting.Contracts;
using Gebeta.Accounting.Domain.Invoicing;
using Gebeta.Accounting.Domain.Ledger;
using Gebeta.Application;
using Gebeta.SharedKernel;

namespace Gebeta.Accounting.Application;

/// <summary>Accounting settings (configuration section <c>Accounting</c>): Ethiopian VAT and withholding.</summary>
public sealed class AccountingOptions
{
    public const string Section = "Accounting";

    public decimal VatRatePercent { get; set; } = TaxRules.EthiopianDefault.VatRatePercent;
    public decimal WithholdingRatePercent { get; set; } = TaxRules.EthiopianDefault.WithholdingRatePercent;
    public decimal WithholdingGoodsThreshold { get; set; } = TaxRules.EthiopianDefault.WithholdingGoodsThreshold;
    public decimal WithholdingServicesThreshold { get; set; } = TaxRules.EthiopianDefault.WithholdingServicesThreshold;

    /// <summary>The rate withheld from a supplier (B2B or B2G) who gives no TIN.</summary>
    public decimal WithholdingNoTinRatePercent { get; set; } = TaxRules.EthiopianDefault.WithholdingNoTinRatePercent;

    public decimal TotGoodsRatePercent { get; set; } = TaxRules.EthiopianDefault.TotGoodsRatePercent;
    public decimal TotServicesRatePercent { get; set; } = TaxRules.EthiopianDefault.TotServicesRatePercent;
    public decimal TotLowerServicesRatePercent { get; set; } = TaxRules.EthiopianDefault.TotLowerServicesRatePercent;

    /// <summary>Whether this company withholds tax from its suppliers (designated withholding agent).</summary>
    public bool IsWithholdingAgent { get; set; } = true;

    /// <summary>The rules in force now (the properties above).</summary>
    public TaxRules Rules => new(VatRatePercent, WithholdingRatePercent, WithholdingGoodsThreshold, WithholdingServicesThreshold, WithholdingNoTinRatePercent,
        TotGoodsRatePercent, TotServicesRatePercent, TotLowerServicesRatePercent);

    /// <summary>The day the withholding rate and thresholds above took effect; an invoice dated before it is withheld on under the earlier ones.</summary>
    public DateOnly WithholdingFrom { get; set; } = TaxRules.Proclamation1395From;

    public decimal EarlierWithholdingRatePercent { get; set; } = TaxRules.EthiopianBefore1395.WithholdingRatePercent;
    public decimal EarlierWithholdingGoodsThreshold { get; set; } = TaxRules.EthiopianBefore1395.WithholdingGoodsThreshold;
    public decimal EarlierWithholdingServicesThreshold { get; set; } = TaxRules.EthiopianBefore1395.WithholdingServicesThreshold;

    /// <summary>
    /// The rules for a document dated <paramref name="date"/>: a purchase invoice entered late, or a cancelled one corrected, is withheld on as the
    /// law stood on its own date, not as it stands today.
    /// </summary>
    public TaxRules RulesOn(DateOnly date) => date < WithholdingFrom
        ? Rules with
        {
            WithholdingRatePercent = EarlierWithholdingRatePercent, WithholdingGoodsThreshold = EarlierWithholdingGoodsThreshold,
            WithholdingServicesThreshold = EarlierWithholdingServicesThreshold,
        }
        : Rules;
}

/// <param name="ItemId">Optional Core item; the line keeps its code. For purchases of stock items the account is usually 2150 (cleared against goods received).</param>
/// <param name="Unit">One of the item's other units when the quantity and rate are in it; null for the stock unit.</param>
public sealed record InvoiceLineInput(string Description, decimal Quantity, decimal Rate, string AccountCode, bool IsService, bool VatApplicable = true, Guid? ItemId = null,
    string? Unit = null);

/// <param name="CustomerWithholds">Sales only: the customer is a withholding agent and deducts withholding tax.</param>
/// <param name="Seller">Purchases from a supplier without a TIN and without their invoice: who sold, for the purchase voucher.</param>
public sealed record CreateInvoiceCommand(InvoiceKind Kind, Guid CompanyId, Guid PartyId, DateOnly PostingDate, DateOnly? DueDate,
    IReadOnlyList<InvoiceLineInput> Lines, string? SupplierInvoiceNumber, bool CustomerWithholds = false, string? OrderReference = null, VoucherSellerInput? Seller = null,
    Guid? AmendedFromId = null)
    : ICommand<InvoiceDto>;

/// <summary>Edits a draft invoice: the same fields as a new one, checked the same way; it keeps its number.</summary>
public sealed record UpdateInvoiceCommand(Guid Id, CreateInvoiceCommand Body) : ICommand<InvoiceDto>;

/// <summary>Deletes a draft invoice that was never submitted.</summary>
public sealed record DeleteInvoiceCommand(Guid Id) : ICommand<InvoiceDto>;

/// <summary>The totals of an invoice still being typed. Only the quantities, rates and tax marks of its lines count; nothing is checked against the books or saved.</summary>
public sealed record PreviewInvoiceTotalsQuery(InvoiceKind Kind, Guid CompanyId, Guid PartyId, DateOnly PostingDate, IReadOnlyList<InvoiceTotalsLine> Lines,
    bool CustomerWithholds = false) : IQuery<InvoiceTotalsDto>;

public sealed record InvoiceTotalsLine(decimal Quantity, decimal Rate, bool IsService, bool VatApplicable = true);

public sealed record VoucherSellerInput(string? Name, string? IdNumber, string? Address, string? Phone);

/// <summary>Names the seller of a draft purchase for its purchase voucher.</summary>
public sealed record SetVoucherSellerCommand(Guid InvoiceId, VoucherSellerInput? Seller) : ICommand<InvoiceDto>;

/// <param name="AcceptMatchDifferences">A purchase invoice that differs from its order and the goods received is submitted only with this, by someone allowed.</param>
public sealed record SubmitInvoiceCommand(Guid InvoiceId, bool AcceptMatchDifferences = false) : ICommand<InvoiceDto>;

public sealed record CancelInvoiceCommand(Guid InvoiceId) : ICommand<InvoiceDto>;

/// <summary>Enters (or corrects) the supplier's tax invoice number on a draft purchase invoice.</summary>
public sealed record SetSupplierInvoiceNumberCommand(Guid InvoiceId, string? SupplierInvoiceNumber) : ICommand<InvoiceDto>;

public sealed record GetInvoiceQuery(Guid InvoiceId) : IQuery<InvoiceDto>;

public sealed record ListInvoicesQuery(Guid CompanyId, InvoiceKind? Kind, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<InvoiceDto>>;

public sealed record PaymentAllocationInput(Guid InvoiceId, decimal Amount);

/// <summary>A payment for one invoice (<see cref="InvoiceId"/> and <see cref="Amount"/>) or several of the same party (<see cref="Allocations"/>).</summary>
/// <param name="EmployeeAdvanceId">Purchase invoices the employee paid with their advance (HR): paid from 1400 Employee Advances, and recorded on the advance.</param>
public sealed record CreatePaymentCommand(Guid? InvoiceId, decimal? Amount, DateOnly PostingDate, string? BankAccountCode, string? Reference,
    IReadOnlyList<PaymentAllocationInput>? Allocations = null, Guid? EmployeeAdvanceId = null) : ICommand<PaymentDto>;

/// <summary>HR's employee advances when HR is installed; none otherwise (provided in Infrastructure from the capability).</summary>
public interface IEmployeeAdvances
{
    Task<Gebeta.Hr.Contracts.EmployeeAdvanceInfo?> GetAsync(Guid advanceId, CancellationToken cancellationToken);
}

/// <summary>A credit note (sales) or debit note (purchase) against a submitted invoice; without lines, the whole invoice.</summary>
public sealed record CreateReturnCommand(Guid InvoiceId, DateOnly PostingDate, IReadOnlyList<InvoiceLineInput>? Lines) : ICommand<InvoiceDto>;

/// <summary>An invoice still open at cut-over, for its outstanding amount; posts nothing (the opening balances journal holds it).</summary>
public sealed record CreateOpeningInvoiceCommand(InvoiceKind Kind, Guid CompanyId, Guid PartyId, DateOnly PostingDate, DateOnly? DueDate, decimal Amount, string? Reference)
    : ICommand<InvoiceDto>;

public sealed record ListInvoicePaymentsQuery(Guid InvoiceId) : IQuery<IReadOnlyList<PaymentDto>>;

public sealed record GetPaymentQuery(Guid PaymentId) : IQuery<PaymentDto>;

public sealed record CancelPaymentCommand(Guid PaymentId) : ICommand<PaymentDto>;

public sealed record GetWithholdingReceiptQuery(Guid InvoiceId) : IQuery<WithholdingReceiptDto>;

public sealed record AgeingReportQuery(Guid CompanyId, InvoiceKind Kind, DateOnly AsOf) : IQuery<AgeingReportDto>;

public sealed record PaymentProposalQuery(Guid CompanyId, DateOnly DueBy) : IQuery<PaymentProposalDto>;

/// <summary>Pays the ticked invoices of a payment proposal in full, one payment per supplier, from one bank or cash account.</summary>
public sealed record PayProposalCommand(Guid CompanyId, DateOnly PostingDate, string? BankAccountCode, string? Reference, IReadOnlyList<Guid> InvoiceIds)
    : ICommand<PaymentRunDto>
{
    public const int MaxInvoices = 500;
}

public sealed record VatReportQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<VatReportDto>;

public sealed record TurnoverTaxReportQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<TurnoverTaxReportDto>;

public sealed record WithholdingReportQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<WithholdingReportDto>;

public sealed class InvoicingHandler(
    IInvoiceRepository invoices,
    IAccountRepository accounts,
    IJournalRepository journals,
    ChartSetup chart,
    IPartyDirectory parties,
    IItemDirectory items,
    ICompanyDirectory companies,
    ICustomerCredit credit,
    InvoiceMatcher matcher,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IAccountingNumbers numbers,
    IAccountingUnitOfWork unitOfWork,
    AccountingOptions options,
    TimeProvider clock,
    IEmployeeAdvances employeeAdvances,
    ICustomerAdvanceRepository advanceRecords)
    : ICommandHandler<CreateInvoiceCommand, InvoiceDto>, ICommandHandler<UpdateInvoiceCommand, InvoiceDto>, ICommandHandler<DeleteInvoiceCommand, InvoiceDto>,
      IQueryHandler<PreviewInvoiceTotalsQuery, InvoiceTotalsDto>,
      ICommandHandler<SubmitInvoiceCommand, InvoiceDto>,
      ICommandHandler<CancelInvoiceCommand, InvoiceDto>,
      ICommandHandler<SetSupplierInvoiceNumberCommand, InvoiceDto>,
      ICommandHandler<SetVoucherSellerCommand, InvoiceDto>,
      IQueryHandler<GetInvoiceQuery, InvoiceDto>,
      IQueryHandler<ListInvoicesQuery, IReadOnlyList<InvoiceDto>>,
      ICommandHandler<CreatePaymentCommand, PaymentDto>,
      IQueryHandler<VatReportQuery, VatReportDto>,
      IQueryHandler<WithholdingReportQuery, WithholdingReportDto>,
      IQueryHandler<TurnoverTaxReportQuery, TurnoverTaxReportDto>,
      ICommandHandler<CreateReturnCommand, InvoiceDto>,
      ICommandHandler<CreateOpeningInvoiceCommand, InvoiceDto>,
      IQueryHandler<ListInvoicePaymentsQuery, IReadOnlyList<PaymentDto>>,
      IQueryHandler<GetPaymentQuery, PaymentDto>,
      ICommandHandler<CancelPaymentCommand, PaymentDto>,
      IQueryHandler<AgeingReportQuery, AgeingReportDto>,
      IQueryHandler<PaymentProposalQuery, PaymentProposalDto>,
      ICommandHandler<PayProposalCommand, PaymentRunDto>,
      IQueryHandler<GetWithholdingReceiptQuery, WithholdingReceiptDto>
{
    public const string WithholdingReceiptType = "Withholding Receipt";
    public const string PurchaseVoucherType = "Purchase Voucher";

    public async Task<Result<InvoiceDto>> Handle(SetVoucherSellerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var invoice = await AccessibleAsync(command.InvoiceId, cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            return Error.NotFound("Invoice", command.InvoiceId);
        }

        try
        {
            invoice.SetSeller(command.Seller is { } s ? new VoucherSeller(s.Name ?? string.Empty, s.IdNumber, s.Address, s.Phone) : null);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        invoice.ModifiedAt = clock.GetUtcNow();
        invoice.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(invoice);
    }

    /// <summary>
    /// One supplier's tax invoice is recorded once: entering it twice would claim its input VAT twice in the VAT declaration to the Ministry of Revenue
    /// (and pay it twice).
    /// </summary>
    private static Error SupplierInvoiceTaken(string number, string supplier, string existing) =>
        Error.Validation($"{supplier}'s invoice {number} is already recorded as {existing}; a supplier's tax invoice can be recorded only once (its input VAT is claimed once).");

    public async Task<Result<InvoiceTotalsDto>> Handle(PreviewInvoiceTotalsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)
            || await companies.GetAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) is not { } company)
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var party = await parties.GetAsync(query.PartyId, cancellationToken).ConfigureAwait(false);
        if (party is null || party.CompanyId != query.CompanyId)
        {
            return Error.NotFound(query.Kind == InvoiceKind.Sales ? "Customer" : "Supplier", query.PartyId);
        }

        try
        {
            var invoice = Draft(query.Kind, company, party, query.PostingDate, query.PostingDate,
                (query.Lines ?? []).Select(l => new InvoiceLine("-", l.Quantity, l.Rate, "-", l.IsService, l.VatApplicable)).ToList(), query.CustomerWithholds, null);
            return new InvoiceTotalsDto(invoice.NetTotal, invoice.VatAmount, invoice.TotAmount, invoice.GrandTotal, invoice.WithholdingAmount, invoice.WithholdingRatePercent,
                invoice.PayableAmount);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    /// <summary>The invoice with its taxes, the same whether it is being saved or only worked out.</summary>
    private Invoice Draft(InvoiceKind kind, CompanyInfo company, PartyInfo party, DateOnly postingDate, DateOnly dueDate, IReadOnlyList<InvoiceLine> lines, bool customerWithholds,
        string? supplierInvoiceNumber)
    {
        var vatCharged = kind == InvoiceKind.Sales ? company.IsVatRegistered : party.IsVatRegistered;
        // Withholding only between businesses and government bodies (B2B, B2G); never in B2C or G2C dealings.
        var withholding = party.IsSubjectToWithholding && (kind == InvoiceKind.Purchase ? options.IsWithholdingAgent : customerWithholds);
        return Invoice.Create(kind, company.Id, party.Id, party.Name, party.Tin, postingDate, dueDate, lines, options.RulesOn(postingDate), vatCharged, withholding, supplierInvoiceNumber,
            kind == InvoiceKind.Sales && !company.IsVatRegistered && company.ChargesTurnoverTax
                ? new TurnoverTaxRates(options.TotGoodsRatePercent, company.TotServicesAtLowerRate ? options.TotLowerServicesRatePercent : options.TotServicesRatePercent)
                : null);
    }

    public async Task<Result<InvoiceDto>> Handle(CreateInvoiceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, null, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var invoice = built.Value;
        if (command.AmendedFromId is { } amends)
        {
            // The corrected invoice replaces the cancelled one with the next number; the cancelled one stays as it was, for the tax auditor.
            var cancelled = await AccessibleAsync(amends, cancellationToken).ConfigureAwait(false);
            if (cancelled is null || cancelled.CompanyId != command.CompanyId)
            {
                return Error.NotFound("Invoice", amends);
            }

            if (cancelled.TillShift is not null)
            {
                return Error.Validation($"{cancelled.Name} is a till sale of shift {cancelled.TillShift}; it is corrected at the till, not amended here.");
            }

            if (cancelled.Kind != command.Kind || cancelled.IsReturn || cancelled.IsOpening)
            {
                return Error.Validation($"{cancelled.Name} is not a {command.Kind.ToString().ToLowerInvariant()} invoice that can be amended.");
            }

            if (await unitOfWork.AmendmentOfAsync<Invoice>(amends, cancellationToken).ConfigureAwait(false) is { } already)
            {
                return Error.Validation($"{cancelled.Name} is already replaced by {already.Number}; amend that one instead.");
            }

            try
            {
                invoice.MarkAsAmendmentOf(cancelled);
            }
            catch (DomainException ex)
            {
                return Error.Validation(ex.Message);
            }
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        invoice.AssignName(await numbers.NextAsync(command.CompanyId, invoice.DocumentType, command.Kind == InvoiceKind.Sales ? "SINV-.FY.-.#####" : "PINV-.FY.-.#####",
            command.PostingDate, cancellationToken).ConfigureAwait(false));
        invoice.CreatedAt = clock.GetUtcNow();
        invoice.CreatedBy = currentUser.Username;
        invoices.Add(invoice);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(invoice);
    }

    public async Task<Result<InvoiceDto>> Handle(UpdateInvoiceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Invoice", command.Id);
        }

        if (draft.DocStatus != DocStatus.Draft)
        {
            return Error.Validation($"{draft.Name} is {draft.DocStatus.ToString().ToLowerInvariant()}: only a draft is edited. Cancel it and amend it instead.");
        }

        if (draft.IsReturn || draft.IsOpening || draft.Kind != command.Body.Kind || draft.CompanyId != command.Body.CompanyId)
        {
            return Error.Validation(draft.IsReturn || draft.IsOpening
                ? $"{draft.Name} is a {(draft.IsReturn ? "credit or debit note" : "opening invoice")}: delete the draft and make it again."
                : "An invoice stays in its company and stays a sales or purchase invoice.");
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, draft.Id, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        try
        {
            unitOfWork.ReplaceDraft(draft, built.Value);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        draft.ModifiedAt = clock.GetUtcNow();
        draft.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await WithLinksAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<InvoiceDto>> Handle(DeleteInvoiceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Invoice", command.Id);
        }

        try
        {
            unitOfWork.DeleteDraft(draft);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(draft);
    }

    /// <summary>An invoice from the fields of the form, checked against the books, not yet numbered or saved. <paramref name="exceptId"/> is the draft being edited.</summary>
    private async Task<Result<Invoice>> BuildAsync(CreateInvoiceCommand command, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)
            || await companies.GetAsync(command.CompanyId, cancellationToken).ConfigureAwait(false) is not { } company)
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var party = await parties.GetAsync(command.PartyId, cancellationToken).ConfigureAwait(false);
        if (party is null || party.CompanyId != command.CompanyId)
        {
            return Error.NotFound(command.Kind == InvoiceKind.Sales ? "Customer" : "Supplier", command.PartyId);
        }

        if (await chart.EnsureAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var byCode = (await accounts.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(a => a.Code);
        var bad = (command.Lines ?? []).FirstOrDefault(l => !byCode.TryGetValue(l.AccountCode, out var a) || a.IsGroup);
        if (bad is not null)
        {
            return Error.Validation($"Account {bad.AccountCode} is not a postable account of this company.");
        }

        if (command.Kind == InvoiceKind.Purchase && !string.IsNullOrWhiteSpace(command.SupplierInvoiceNumber)
            && await invoices.SameSupplierInvoiceAsync(command.CompanyId, party.Id, command.SupplierInvoiceNumber, exceptId, false, cancellationToken).ConfigureAwait(false) is { } taken)
        {
            return SupplierInvoiceTaken(command.SupplierInvoiceNumber.Trim(), party.Name, taken);
        }

        var known = new Dictionary<Guid, ItemInfo>();
        foreach (var itemId in (command.Lines ?? []).Where(l => l.ItemId is not null).Select(l => l.ItemId!.Value).Distinct())
        {
            if (await items.GetAsync(itemId, cancellationToken).ConfigureAwait(false) is not { } info || info.CompanyId != command.CompanyId)
            {
                return Error.Validation("An item on the invoice is not one of this company's items.");
            }

            known[itemId] = info;
        }

        var lines = new List<InvoiceLine>();
        foreach (var l in command.Lines ?? [])
        {
            var item = l.ItemId is { } itemId ? known[itemId] : null;
            if (item is null && !string.IsNullOrWhiteSpace(l.Unit))
            {
                return Error.Validation($"{l.Description}: only a line with an item has a unit.");
            }

            var written = item?.Read(l.Unit, l.Quantity, l.Rate) ?? new WrittenQty(l.Quantity, l.Rate, null);
            if (written.IsFailure)
            {
                return written.Error!;
            }

            lines.Add(new InvoiceLine(l.Description, written.Value.Qty, written.Value.Rate, l.AccountCode, l.IsService, l.VatApplicable, l.ItemId, item?.Code, written.Value.Pack));
        }

        Invoice invoice;
        try
        {
            invoice = Draft(command.Kind, company, party, command.PostingDate, command.DueDate ?? command.PostingDate.AddDays(30), lines,
                command.CustomerWithholds, command.SupplierInvoiceNumber);
            invoice.SetOrderReference(command.OrderReference);
            if (command.Kind == InvoiceKind.Purchase && command.Seller is { } seller)
            {
                invoice.SetSeller(new VoucherSeller(seller.Name ?? string.Empty, seller.IdNumber, seller.Address, seller.Phone));
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return invoice;
    }

    public async Task<Result<InvoiceDto>> Handle(SubmitInvoiceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var invoice = await AccessibleAsync(command.InvoiceId, cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            return Error.NotFound("Invoice", command.InvoiceId);
        }

        if (invoice is { Kind: InvoiceKind.Sales, IsReturn: false, IsOpening: false, DocStatus: DocStatus.Draft }
            && await credit.EnsureWithinLimitAsync(invoice.CompanyId, invoice.PartyId, invoice.PayableAmount, invoice.OrderReference, cancellationToken)
                .ConfigureAwait(false) is { IsFailure: true } over)
        {
            return over.Error!;
        }

        if (invoice is { Kind: InvoiceKind.Purchase, IsReturn: false, IsOpening: false, OrderReference: not null, DocStatus: DocStatus.Draft })
        {
            var match = await matcher.MatchAsync(invoice, cancellationToken).ConfigureAwait(false);
            if (match.Result == InvoiceMatcher.Differences)
            {
                if (!command.AcceptMatchDifferences || !match.CanAccept)
                {
                    return Error.Validation($"{invoice.Name} differs from order {invoice.OrderReference}: {string.Join("; ", match.Problems)}. "
                        + (match.CanAccept ? "Submit it accepting the differences, or correct it." : "Correct it, or ask someone allowed to accept the differences."));
                }

                invoice.AcceptMatchDifferences(currentUser.Username, clock.GetUtcNow());
            }
        }

        if (invoice is { Kind: InvoiceKind.Purchase, IsReturn: false, SupplierInvoiceNumber: { } supplierNumber, DocStatus: DocStatus.Draft }
            && await invoices.SameSupplierInvoiceAsync(invoice.CompanyId, invoice.PartyId, supplierNumber, invoice.Id, true, cancellationToken).ConfigureAwait(false) is { } used)
        {
            return SupplierInvoiceTaken(supplierNumber, invoice.PartyName, used);
        }

        try
        {
            await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            invoice.Submit();
            if (invoice.IsReturn)
            {
                // Locked and read in this transaction, so a payment or another note of the same invoice at the same moment waits, and this one
                // sees what that left outstanding instead of writing over it.
                var original = await LockedAsync(invoice.ReturnAgainstId!.Value, cancellationToken).ConfigureAwait(false)
                    ?? throw new DomainException("accounting.return_source", "The original invoice no longer exists.");
                original.ApplyReturn(invoice);
                original.ModifiedAt = clock.GetUtcNow();
            }

            if (invoice.NeedsPurchaseVoucher)
            {
                invoice.AssignPurchaseVoucher(await numbers.NextAsync(invoice.CompanyId, PurchaseVoucherType, "PV-.FY.-.#####", invoice.PostingDate, cancellationToken)
                    .ConfigureAwait(false));
            }

            if (invoice.NeedsWithholdingReceipt)
            {
                invoice.AssignWithholdingReceipt(await numbers.NextAsync(invoice.CompanyId, WithholdingReceiptType, "WHT-.FY.-.#####", invoice.PostingDate, cancellationToken)
                    .ConfigureAwait(false));
            }

            if (!invoice.IsOpening)
            {
                await PostAsync(invoice.CompanyId, invoice.PostingDate, $"{invoice.DocumentType} {invoice.Name} · {invoice.PartyName}", invoice.JournalLines(),
                    invoice.Kind == InvoiceKind.Sales ? JournalSource.SalesInvoice : JournalSource.PurchaseInvoice, invoice.Id, invoice.Name!, cancellationToken).ConfigureAwait(false);
            }

            invoice.ModifiedAt = clock.GetUtcNow();
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return ToDto(invoice);
    }

    public async Task<Result<InvoiceDto>> Handle(SetSupplierInvoiceNumberCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var invoice = await AccessibleAsync(command.InvoiceId, cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            return Error.NotFound("Invoice", command.InvoiceId);
        }

        if (!string.IsNullOrWhiteSpace(command.SupplierInvoiceNumber)
            && await invoices.SameSupplierInvoiceAsync(invoice.CompanyId, invoice.PartyId, command.SupplierInvoiceNumber, invoice.Id, false, cancellationToken)
                .ConfigureAwait(false) is { } taken)
        {
            return SupplierInvoiceTaken(command.SupplierInvoiceNumber.Trim(), invoice.PartyName, taken);
        }

        try
        {
            invoice.SetSupplierInvoiceNumber(command.SupplierInvoiceNumber);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        invoice.ModifiedAt = clock.GetUtcNow();
        invoice.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(invoice);
    }

    public async Task<Result<InvoiceDto>> Handle(CancelInvoiceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        // Locked before it is read, so a payment made at the same moment either comes first (and the cancel is refused) or waits for it.
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var invoice = await LockedAsync(command.InvoiceId, cancellationToken).ConfigureAwait(false);
        if (invoice is null || !await access.CanAccessAsync(invoice.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Invoice", command.InvoiceId);
        }

        try
        {
            invoice.Cancel();
            if (invoice.IsReturn && await LockedAsync(invoice.ReturnAgainstId!.Value, cancellationToken).ConfigureAwait(false) is { } original)
            {
                original.ReverseReturn(invoice);
                original.ModifiedAt = clock.GetUtcNow();
            }

            if (await journals.FindBySourceAsync(invoice.Id, cancellationToken).ConfigureAwait(false) is { DocStatus: DocStatus.Submitted } journal)
            {
                journals.Add(journal.Reverse());
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        invoice.ModifiedAt = clock.GetUtcNow();
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(invoice);
    }

    /// <summary>One invoice read under a row lock until the transaction ends (call inside one, before the invoice is read any other way).</summary>
    private async Task<Invoice?> LockedAsync(Guid id, CancellationToken cancellationToken) =>
        (await invoices.LockAsync([id], cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    public async Task<Result<InvoiceDto>> Handle(GetInvoiceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var invoice = await AccessibleAsync(query.InvoiceId, cancellationToken).ConfigureAwait(false);
        return invoice is null ? Error.NotFound("Invoice", query.InvoiceId) : await WithLinksAsync(invoice, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The invoice with the cancelled one it replaces and the one that replaced it.</summary>
    private async Task<InvoiceDto> WithLinksAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        var from = invoice.AmendedFromId is { } f ? await unitOfWork.DocumentAsync<Invoice>(f, cancellationToken).ConfigureAwait(false) : null;
        var by = invoice.DocStatus == DocStatus.Cancelled ? await unitOfWork.AmendmentOfAsync<Invoice>(invoice.Id, cancellationToken).ConfigureAwait(false) : null;
        return ToDto(invoice) with { AmendedFromId = from?.Id, AmendedFromNumber = from?.Number, AmendedById = by?.Id, AmendedByNumber = by?.Number };
    }

    public async Task<Result<IReadOnlyList<InvoiceDto>>> Handle(ListInvoicesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return Result.Success<IReadOnlyList<InvoiceDto>>(
            (await invoices.ListAsync(query.CompanyId, query.Kind, query.From, query.To, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList());
    }

    public async Task<Result<PaymentDto>> Handle(CreatePaymentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var requested = command.Allocations is { Count: > 0 }
            ? command.Allocations.ToList()
            : command.InvoiceId is { } single ? [new PaymentAllocationInput(single, command.Amount ?? 0m)] : [];
        if (requested.Count == 0)
        {
            return Error.Validation("Say which invoice or invoices the payment is for.");
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var locked = (await invoices.LockAsync(requested.Select(r => r.InvoiceId).ToList(), cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var shares = new List<(Invoice, decimal)>();
        foreach (var r in requested)
        {
            if (!locked.TryGetValue(r.InvoiceId, out var found) || !await access.CanAccessAsync(found.CompanyId, cancellationToken).ConfigureAwait(false))
            {
                return Error.NotFound("Invoice", r.InvoiceId);
            }

            shares.Add((found, r.Amount));
        }

        var invoice = shares[0].Item1;
        var bankCode = string.IsNullOrWhiteSpace(command.BankAccountCode) ? EthiopianChartOfAccounts.Bank : command.BankAccountCode.Trim();
        Gebeta.Hr.Contracts.EmployeeAdvanceInfo? advance = null;
        if (command.EmployeeAdvanceId is { } advanceId)
        {
            // The employee paid the supplier with their advance: the money comes out of 1400 Employee Advances, within what is outstanding on it.
            advance = await employeeAdvances.GetAsync(advanceId, cancellationToken).ConfigureAwait(false);
            if (advance is null || advance.CompanyId != invoice.CompanyId)
            {
                return Error.Validation("The employee advance was not found in this company.");
            }

            if (shares.Any(s => s.Item1.Kind != InvoiceKind.Purchase))
            {
                return Error.Validation("Only supplier invoices are paid out of an employee's advance.");
            }

            var total = shares.Sum(s => s.Item2);
            if (total > advance.Outstanding)
            {
                return Error.Validation(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"{advance.Number} of {advance.EmployeeName} has {advance.Outstanding:N2} outstanding, less than the {total:N2} to pay."));
            }

            bankCode = Payment.EmployeeAdvancesAccount;
        }

        if (await BankAccountErrorAsync(invoice.CompanyId, bankCode, cancellationToken).ConfigureAwait(false) is { } bankError)
        {
            return bankError;
        }

        try
        {
            var payment = await PayAsync(shares, command.PostingDate, bankCode, command.Reference ?? advance?.Number, cancellationToken).ConfigureAwait(false);
            if (advance is not null)
            {
                payment.FromEmployeeAdvance(advance.Id);
                unitOfWork.Publish(new Gebeta.Hr.Contracts.AdvanceSpentOnInvoice(advance.Id, payment.Id, payment.Name!, string.Join(", ", payment.Allocations.Select(a => a.InvoiceNumber)),
                    payment.PartyName, payment.PostingDate, payment.Amount, clock.GetUtcNow()));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return ToDto(payment);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    /// <summary>
    /// Suggested supplier payments (docs/requirements/competitive-features.md #12): every purchase invoice with something still to pay that falls due by
    /// <see cref="PaymentProposalQuery.DueBy"/>, grouped by supplier with the most overdue first. Amounts are after withholding, which is paid to the
    /// Ministry of Revenue, not to the supplier.
    /// </summary>
    public async Task<Result<PaymentProposalDto>> Handle(PaymentProposalQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var open = await invoices.OpenPurchasesDueAsync(query.CompanyId, query.DueBy, cancellationToken).ConfigureAwait(false);
        var suppliers = open.GroupBy(i => i.PartyId)
            .Select(g => new ProposedSupplierDto(g.Key, g.First().PartyName, g.First().PartyTin, g.Sum(i => i.Outstanding),
                g.Select(i => new ProposedInvoiceDto(i.Id, i.Name, i.SupplierInvoiceNumber, i.PostingDate, i.DueDate, query.DueBy.DayNumber - i.DueDate.DayNumber,
                    i.PayableAmount, i.Outstanding)).ToList()))
            .OrderBy(s => s.Invoices.Min(i => i.DueDate)).ThenBy(s => s.PartyName, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new PaymentProposalDto(query.DueBy, suppliers, suppliers.Sum(s => s.Total));
    }

    /// <summary>
    /// Pays the chosen invoices of a proposal in full: one payment per supplier through the multi-invoice payment, all or none. Each invoice is paid
    /// what is outstanding when the run is made (read under a row lock), so an invoice paid in the meantime is refused rather than paid twice.
    /// </summary>
    public async Task<Result<PaymentRunDto>> Handle(PayProposalCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var ids = (command.InvoiceIds ?? []).Distinct().ToList();
        if (ids.Count == 0)
        {
            return Error.Validation("Tick the invoices to pay.");
        }

        if (ids.Count > PayProposalCommand.MaxInvoices)
        {
            return Error.Validation($"One run pays at most {PayProposalCommand.MaxInvoices} invoices; split it.");
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var locked = (await invoices.LockAsync(ids, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var chosen = new List<Invoice>();
        foreach (var id in ids)
        {
            if (!locked.TryGetValue(id, out var invoice) || invoice.CompanyId != command.CompanyId)
            {
                return Error.NotFound("Invoice", id);
            }

            if (invoice.Kind != InvoiceKind.Purchase || invoice.IsReturn || invoice.DocStatus != DocStatus.Submitted)
            {
                return Error.Validation($"{invoice.Name} is not a submitted purchase invoice.");
            }

            if (invoice.Outstanding <= 0m)
            {
                return Error.Validation($"{invoice.Name} of {invoice.PartyName} is already paid; refresh the list.");
            }

            chosen.Add(invoice);
        }

        var bankCode = string.IsNullOrWhiteSpace(command.BankAccountCode) ? EthiopianChartOfAccounts.Bank : command.BankAccountCode.Trim();
        if (await BankAccountErrorAsync(command.CompanyId, bankCode, cancellationToken).ConfigureAwait(false) is { } bankError)
        {
            return bankError;
        }

        try
        {
            var made = new List<Payment>();
            foreach (var supplier in chosen.GroupBy(i => i.PartyId).OrderBy(g => g.First().PartyName, StringComparer.CurrentCultureIgnoreCase))
            {
                var shares = supplier.OrderBy(i => i.DueDate).ThenBy(i => i.Name).Select(i => (i, i.Outstanding)).ToList();
                made.Add(await PayAsync(shares, command.PostingDate, bankCode, command.Reference, cancellationToken).ConfigureAwait(false));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new PaymentRunDto(made.Select(ToDto).ToList(), made.Sum(p => p.Amount));
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    /// <summary>Creates, numbers and posts one payment for the shares (invoices already loaded under lock); the caller saves and commits.</summary>
    private async Task<Payment> PayAsync(IReadOnlyList<(Invoice Invoice, decimal Amount)> shares, DateOnly postingDate, string bankCode, string? reference,
        CancellationToken cancellationToken)
    {
        var invoice = shares[0].Invoice;
        var payment = Payment.Create(shares, postingDate, bankCode, reference);
        payment.AssignName(await numbers.NextAsync(invoice.CompanyId, payment.DocumentType, "PAY-.FY.-.#####", postingDate, cancellationToken).ConfigureAwait(false));
        payment.Submit();
        payment.CreatedAt = clock.GetUtcNow();
        payment.CreatedBy = currentUser.Username;
        foreach (var (paid, _) in shares)
        {
            paid.ModifiedAt = payment.CreatedAt;
        }

        invoices.Add(payment);
        var paidFor = shares.Count == 1 ? invoice.Name : $"{invoice.Name} and {shares.Count - 1} more";
        await PostAsync(invoice.CompanyId, postingDate, $"Payment {payment.Name} · {invoice.PartyName} · {paidFor}",
            payment.JournalLines(), JournalSource.Payment, payment.Id, payment.Name!, cancellationToken).ConfigureAwait(false);
        return payment;
    }

    private async Task<Error?> BankAccountErrorAsync(Guid companyId, string bankCode, CancellationToken cancellationToken)
    {
        var bankAccount = (await accounts.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(a => a.Code == bankCode);
        return bankAccount is null || bankAccount.IsGroup || bankAccount.RootType != RootType.Asset
            ? Error.Validation($"Account {bankCode} is not a cash or bank account of this company.")
            : null;
    }

    public async Task<Result<VatReportDto>> Handle(VatReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var submitted = (await invoices.ListAsync(query.CompanyId, null, query.From, query.To, cancellationToken).ConfigureAwait(false))
            .Where(i => i.DocStatus == DocStatus.Submitted && i.VatAmount != 0m).ToList();
        static decimal Sign(Invoice i) => i.IsReturn ? -1m : 1m;
        var rows = submitted.Select(i => new VatReportRow(i.Kind.ToString(), i.Name, i.PostingDate, i.PartyName, i.PartyTin, Sign(i) * i.NetTotal, Sign(i) * i.VatAmount)).ToList();
        // VAT on customer advances is due when received, and taken back when the advance is set against the invoice that charges it in full.
        foreach (var adv in (await advanceRecords.ReceivedBetweenAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false)).Where(a => a.VatAmount != 0m))
        {
            if (adv.PostingDate >= query.From && adv.PostingDate <= query.To)
            {
                rows.Add(new VatReportRow("Advance", adv.Name, adv.PostingDate, adv.CustomerName, null, adv.Amount - adv.VatAmount, adv.VatAmount));
            }

            rows.AddRange(adv.Applications.Where(x => x.Date >= query.From && x.Date <= query.To && x.VatAmount != 0m)
                .Select(x => new VatReportRow("AdvanceApplied", $"{adv.Name} → {x.InvoiceNumber}", x.Date, adv.CustomerName, null, -(x.Amount - x.VatAmount), -x.VatAmount)));
        }

        var output = submitted.Where(i => i.Kind == InvoiceKind.Sales).Sum(i => Sign(i) * i.VatAmount) + rows.Where(r => r.Kind.StartsWith("Advance", StringComparison.Ordinal)).Sum(r => r.Vat);
        var input = submitted.Where(i => i.Kind == InvoiceKind.Purchase).Sum(i => Sign(i) * i.VatAmount);
        return new VatReportDto(query.From, query.To, output, input, output - input, rows);
    }

    /// <summary>The turnover tax declaration: each sale with TOT in the period (credit notes negative), split into goods and services.</summary>
    public async Task<Result<TurnoverTaxReportDto>> Handle(TurnoverTaxReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var sales = (await invoices.ListAsync(query.CompanyId, InvoiceKind.Sales, query.From, query.To, cancellationToken).ConfigureAwait(false))
            .Where(i => i.DocStatus == DocStatus.Submitted && i.TotAmount != 0m).ToList();
        var rows = sales.Select(i =>
        {
            var sign = i.IsReturn ? -1m : 1m;
            var goods = i.Lines.Where(l => l.VatApplicable && !l.IsService).Sum(l => l.Amount);
            var services = i.Lines.Where(l => l.VatApplicable && l.IsService).Sum(l => l.Amount);
            return new TurnoverTaxRow(i.Name, i.PostingDate, i.PartyName, i.PartyTin, sign * goods, i.TotGoodsRatePercent, sign * services, i.TotServicesRatePercent,
                sign * i.TotAmount);
        }).ToList();
        return new TurnoverTaxReportDto(query.From, query.To, rows.Sum(r => r.Goods), rows.Sum(r => r.Services), rows.Sum(r => r.Tot), rows);
    }

    public async Task<Result<WithholdingReportDto>> Handle(WithholdingReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var withheld = (await invoices.ListAsync(query.CompanyId, null, query.From, query.To, cancellationToken).ConfigureAwait(false))
            .Where(i => i.DocStatus == DocStatus.Submitted && i.WithholdingAmount != 0m).ToList();
        WithholdingRow Row(Invoice i) => i.IsReturn
            ? new(i.Name, i.PostingDate, i.PartyName, i.PartyTin, -i.WithholdingBase, -i.WithholdingAmount, null, i.SupplyType, i.WithholdingRatePercent)
            : new(i.Name, i.PostingDate, i.PartyName, i.PartyTin, i.WithholdingBase, i.WithholdingAmount, i.WithholdingReceiptNumber, i.SupplyType, i.WithholdingRatePercent);
        var fromSuppliers = withheld.Where(i => i.Kind == InvoiceKind.Purchase).Select(Row).ToList();
        var byCustomers = withheld.Where(i => i.Kind == InvoiceKind.Sales).Select(Row).ToList();
        return new WithholdingReportDto(query.From, query.To, fromSuppliers.Sum(r => r.Withheld), byCustomers.Sum(r => r.Withheld), fromSuppliers, byCustomers);
    }

    private async Task PostAsync(Guid companyId, DateOnly date, string remark, IReadOnlyList<(string AccountCode, decimal Debit, decimal Credit, string Description)> lines,
        JournalSource source, Guid sourceId, string sourceNumber, CancellationToken cancellationToken)
    {
        var byCode = (await accounts.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(a => a.Code);
        var journal = JournalEntry.Create(companyId, date, remark,
            lines.Select(l => new JournalLine(byCode[l.AccountCode].Id, l.Debit, l.Credit, l.Description)).ToList(), source, sourceId, sourceNumber);
        journal.AssignName(await numbers.NextAsync(companyId, journal.DocumentType, JournalHandler.DefaultPattern, date, cancellationToken).ConfigureAwait(false));
        journal.CreatedAt = clock.GetUtcNow();
        journal.CreatedBy = currentUser.Username;
        journals.Add(journal);
        journals.Add(journal.Post());
    }

    private async Task<Invoice?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var invoice = await invoices.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return invoice is not null && await access.CanAccessAsync(invoice.CompanyId, cancellationToken).ConfigureAwait(false) ? invoice : null;
    }

    private static InvoiceDto ToDto(Invoice i) => new(i.Id, i.Name, i.Kind.ToString(), i.CompanyId, i.PartyId, i.PartyName, i.PartyTin, i.SupplierInvoiceNumber,
        i.PostingDate, i.DueDate, i.DocStatus.ToString(),
        i.Lines.Select(l => new InvoiceLineDto(l.Description, l.Quantity, l.Rate, l.Amount, l.AccountCode, l.IsService, l.VatApplicable, l.ItemId, l.ItemCode,
            l.Pack?.Uom, l.Pack?.Size, l.Pack?.Qty, l.Pack?.Rate)).ToList(),
        i.NetTotal, i.VatAmount, i.GrandTotal, i.WithholdingAmount, i.PayableAmount, i.Outstanding, i.IsReturn, i.ReturnAgainstNumber, i.IsOpening, i.WithholdingReceiptNumber, i.OrderReference,
        i.NeedsPurchaseVoucher, i.PurchaseVoucherNumber, i.SellerName ?? (i.NeedsPurchaseVoucher ? i.PartyName : null), i.SellerIdNumber, i.SellerAddress, i.SellerPhone, i.TotAmount, i.PaidAtTill);

    public async Task<Result<WithholdingReceiptDto>> Handle(GetWithholdingReceiptQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var invoice = await AccessibleAsync(query.InvoiceId, cancellationToken).ConfigureAwait(false);
        if (invoice?.WithholdingReceiptNumber is null)
        {
            return Error.NotFound("Withholding receipt", query.InvoiceId);
        }

        var company = await companies.GetAsync(invoice.CompanyId, cancellationToken).ConfigureAwait(false);
        return new WithholdingReceiptDto(invoice.Id, invoice.WithholdingReceiptNumber, invoice.PostingDate, invoice.DocStatus.ToString(), company?.Name ?? string.Empty,
            company?.Tin ?? string.Empty, invoice.PartyName, invoice.PartyTin, invoice.Name, invoice.SupplierInvoiceNumber, invoice.SupplyType, invoice.WithholdingBase,
            invoice.WithholdingRatePercent, invoice.WithholdingAmount);
    }

    private static PaymentDto ToDto(Payment p) => new(p.Id, p.Name, p.Kind.ToString(), p.PartyId, p.PartyName, p.Allocations[0].InvoiceId,
        string.Join(", ", p.Allocations.Select(a => a.InvoiceNumber)), p.Amount, p.BankAccountCode, p.PostingDate, p.Reference, p.DocStatus.ToString(),
        p.Allocations.Select(a => new PaymentAllocationDto(a.InvoiceId, a.InvoiceNumber, a.Amount)).ToList(), p.EmployeeAdvanceId);

    private async Task<Result<InvoiceDto>> NumberAndSaveAsync(Invoice invoice, string pattern, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        invoice.AssignName(await numbers.NextAsync(invoice.CompanyId, invoice.DocumentType, pattern, invoice.PostingDate, cancellationToken).ConfigureAwait(false));
        invoice.CreatedAt = clock.GetUtcNow();
        invoice.CreatedBy = currentUser.Username;
        invoices.Add(invoice);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(invoice);
    }

    public async Task<Result<InvoiceDto>> Handle(CreateReturnCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var original = await AccessibleAsync(command.InvoiceId, cancellationToken).ConfigureAwait(false);
        if (original is null)
        {
            return Error.NotFound("Invoice", command.InvoiceId);
        }

        var lines = command.Lines is { Count: > 0 }
            ? command.Lines.Select(l => Returned(l, original)).ToList()
            : original.Lines.ToList();
        var allowed = original.Lines.Select(l => l.AccountCode).ToHashSet(StringComparer.Ordinal);
        if (lines.FirstOrDefault(l => !allowed.Contains(l.AccountCode)) is { } stray)
        {
            return Error.Validation($"Account {stray.AccountCode} is not on {original.Name}; a return reverses the invoice's own lines.");
        }

        if (lines.FirstOrDefault(l => decimal.Round(l.Quantity, 3) != l.Quantity) is { Pack: not null } uneven)
        {
            return Error.Validation($"{uneven.Description}: {uneven.Pack.Qty:0.######} {uneven.Pack.Uom} is {uneven.Quantity:0.#########} in the stock unit, which is kept to three decimals.");
        }

        Invoice note;
        try
        {
            note = Invoice.CreateReturn(original, command.PostingDate, lines, options.RulesOn(original.PostingDate));
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await NumberAndSaveAsync(note, original.Kind == InvoiceKind.Sales ? "CN-.FY.-.#####" : "DN-.FY.-.#####", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A line of a return: in the unit its invoice line was written in, with the size the unit had then.</summary>
    private static InvoiceLine Returned(InvoiceLineInput l, Invoice original)
    {
        var source = original.Lines.FirstOrDefault(o => o.ItemId == l.ItemId);
        var sold = string.IsNullOrWhiteSpace(l.Unit) ? null
            : original.Lines.FirstOrDefault(o => o.Pack is { } p && string.Equals(p.Uom, l.Unit.Trim(), StringComparison.OrdinalIgnoreCase) && o.Description == l.Description)
                ?? throw new DomainException("accounting.return_unit", $"{l.Description} was not invoiced by the {l.Unit.Trim()}.");
        if (sold?.Pack is not { } pack)
        {
            return new InvoiceLine(l.Description, l.Quantity, l.Rate, l.AccountCode, l.IsService, l.VatApplicable, l.ItemId, source?.ItemCode);
        }

        var back = pack with { Qty = l.Quantity, Rate = l.Rate };
        return new InvoiceLine(l.Description, back.Qty * back.Size, back.PerStockUnit(back.Rate), l.AccountCode, l.IsService, l.VatApplicable, l.ItemId, source?.ItemCode, back);
    }

    public async Task<Result<InvoiceDto>> Handle(CreateOpeningInvoiceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var party = await parties.GetAsync(command.PartyId, cancellationToken).ConfigureAwait(false);
        if (party is null || party.CompanyId != command.CompanyId)
        {
            return Error.NotFound(command.Kind == InvoiceKind.Sales ? "Customer" : "Supplier", command.PartyId);
        }

        Invoice invoice;
        try
        {
            invoice = Invoice.CreateOpening(command.Kind, command.CompanyId, party.Id, party.Name, party.Tin, command.PostingDate, command.DueDate ?? command.PostingDate,
                command.Amount, command.Reference);
            invoice.Submit();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await NumberAndSaveAsync(invoice, command.Kind == InvoiceKind.Sales ? "SINV-.FY.-.#####" : "PINV-.FY.-.#####", cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PaymentDto>> Handle(GetPaymentQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var payment = await invoices.GetPaymentAsync(query.PaymentId, cancellationToken).ConfigureAwait(false);
        return payment is not null && await access.CanAccessAsync(payment.CompanyId, cancellationToken).ConfigureAwait(false)
            ? ToDto(payment)
            : Error.NotFound("Payment", query.PaymentId);
    }

    public async Task<Result<IReadOnlyList<PaymentDto>>> Handle(ListInvoicePaymentsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await AccessibleAsync(query.InvoiceId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Error.NotFound("Invoice", query.InvoiceId);
        }

        return Result.Success<IReadOnlyList<PaymentDto>>((await invoices.PaymentsForInvoiceAsync(query.InvoiceId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList());
    }

    /// <summary>Cancels a payment: its journal is reversed and the amount is owed on the invoice again.</summary>
    public async Task<Result<PaymentDto>> Handle(CancelPaymentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var payment = await invoices.GetPaymentAsync(command.PaymentId, cancellationToken).ConfigureAwait(false);
        if (payment is null || !await access.CanAccessAsync(payment.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Payment", command.PaymentId);
        }

        try
        {
            // The invoices it settled, locked: a payment or credit note of them at the same moment waits, and each sees what the other left.
            var settled = (await invoices.LockAsync(payment.Allocations.Select(a => a.InvoiceId).ToList(), cancellationToken).ConfigureAwait(false)).ToList();
            foreach (var settledInvoice in settled)
            {
                settledInvoice.ModifiedAt = clock.GetUtcNow();
            }

            payment.CancelAgainst(settled);
            if (payment.EmployeeAdvanceId is { } advanceId)
            {
                unitOfWork.Publish(new Gebeta.Hr.Contracts.AdvanceInvoicePaymentCancelled(advanceId, payment.Id, clock.GetUtcNow())); // outstanding on the advance again
            }
            if (await journals.FindBySourceAsync(payment.Id, cancellationToken).ConfigureAwait(false) is { DocStatus: DocStatus.Submitted } journal)
            {
                journals.Add(journal.Reverse());
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        payment.ModifiedAt = clock.GetUtcNow();
        payment.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(payment);
    }

    /// <summary>
    /// What each customer owes (sales) or is owed to each supplier (purchases) on <see cref="AgeingReportQuery.AsOf"/>: every submitted invoice
    /// dated by then, less payments and returns dated by then, bucketed by days past the due date.
    /// </summary>
    public async Task<Result<AgeingReportDto>> Handle(AgeingReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var all = (await invoices.ListAsync(query.CompanyId, query.Kind, DateOnly.MinValue, query.AsOf, cancellationToken).ConfigureAwait(false))
            .Where(i => i.DocStatus == DocStatus.Submitted).ToList();
        var paid = (await invoices.PaymentsAsync(query.CompanyId, DateOnly.MinValue, query.AsOf, cancellationToken).ConfigureAwait(false))
            .Where(p => p.DocStatus == DocStatus.Submitted).SelectMany(p => p.Allocations).GroupBy(a => a.InvoiceId).ToDictionary(g => g.Key, g => g.Sum(a => a.Amount));
        var returned = all.Where(i => i.IsReturn).GroupBy(i => i.ReturnAgainstId!.Value).ToDictionary(g => g.Key, g => g.Sum(i => i.Owed));

        var open = all.Where(i => !i.IsReturn)
            .Select(i => (Invoice: i, Open: i.Owed - paid.GetValueOrDefault(i.Id) - returned.GetValueOrDefault(i.Id)))
            .Where(x => x.Open != 0m).ToList();
        AgeingRow Row(Guid partyId, string name, string? tin, IEnumerable<(Invoice Invoice, decimal Open)> items)
        {
            decimal notDue = 0m, d30 = 0m, d60 = 0m, d90 = 0m, over = 0m;
            foreach (var (invoice, amount) in items)
            {
                var days = query.AsOf.DayNumber - invoice.DueDate.DayNumber;
                switch (days)
                {
                    case <= 0: notDue += amount; break;
                    case <= 30: d30 += amount; break;
                    case <= 60: d60 += amount; break;
                    case <= 90: d90 += amount; break;
                    default: over += amount; break;
                }
            }

            return new AgeingRow(partyId, name, tin, notDue, d30, d60, d90, over, notDue + d30 + d60 + d90 + over);
        }

        var rows = open.GroupBy(x => x.Invoice.PartyId)
            .Select(g => Row(g.Key, g.First().Invoice.PartyName, g.First().Invoice.PartyTin, g))
            .OrderByDescending(r => r.Total).ToList();
        return new AgeingReportDto(query.Kind.ToString(), query.AsOf, rows, Row(Guid.Empty, "Total", null, open));
    }
}

/// <summary>An order as the three-way match needs it (from Buying, through a capability), and whether Buying is there to ask at all.</summary>
public interface IPurchaseOrders
{
    bool Available { get; }

    Task<OrderForMatch?> FindAsync(Guid companyId, string orderNumber, CancellationToken cancellationToken);
}

/// <param name="Status">Draft, Submitted or Cancelled.</param>
public sealed record OrderForMatch(string Number, Guid SupplierId, string SupplierName, string Status, bool ReceiptsTracked,
    IReadOnlyList<(Guid ItemId, string ItemCode, decimal Qty, decimal Rate, decimal ReceivedQty)> Lines);

public sealed record GetInvoiceMatchQuery(Guid InvoiceId) : IQuery<InvoiceMatchDto>;

/// <summary>
/// The three-way match of a purchase invoice that names a purchase order (docs/requirements/competitive-features.md #10): goods billed up to what was
/// received, services up to what was ordered, never above the order rate, from the order's own supplier.
/// </summary>
public sealed class InvoiceMatcher(IInvoiceRepository invoices, IPurchaseOrders orders, IItemDirectory items, ICompanyAccess access, IPermissionChecker permissions)
    : IQueryHandler<GetInvoiceMatchQuery, InvoiceMatchDto>
{
    public const string NoOrder = "NoOrder";
    public const string NotChecked = "NotChecked";
    public const string Matched = "Matched";
    public const string Differences = "Differences";

    public async Task<Result<InvoiceMatchDto>> Handle(GetInvoiceMatchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var invoice = await invoices.GetAsync(query.InvoiceId, cancellationToken).ConfigureAwait(false);
        return invoice is null || !await access.CanAccessAsync(invoice.CompanyId, cancellationToken).ConfigureAwait(false)
            ? Error.NotFound("Invoice", query.InvoiceId)
            : await MatchAsync(invoice, cancellationToken).ConfigureAwait(false);
    }

    public async Task<InvoiceMatchDto> MatchAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var canAccept = await permissions.HasPermissionAsync(InvoicingPermissions.AcceptMatchDifferences, cancellationToken).ConfigureAwait(false);
        InvoiceMatchDto Result(string result, IReadOnlyList<string> problems, IReadOnlyList<InvoiceMatchLineDto> lines) =>
            new(invoice.Id, invoice.OrderReference, result, problems, lines, canAccept, invoice.MatchAcceptedBy, invoice.MatchAcceptedAt);
        if (invoice.Kind != InvoiceKind.Purchase || invoice.IsReturn || invoice.OrderReference is null)
        {
            return Result(NoOrder, [], []);
        }

        if (!orders.Available)
        {
            return Result(NotChecked, [], []);
        }

        var order = await orders.FindAsync(invoice.CompanyId, invoice.OrderReference, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Result(Differences, [$"order {invoice.OrderReference} was not found"], []);
        }

        var problems = new List<string>();
        if (order.Status != "Submitted")
        {
            problems.Add($"order {order.Number} is {order.Status.ToLowerInvariant()}, not submitted");
        }

        if (order.SupplierId != invoice.PartyId)
        {
            problems.Add($"the order is from {order.SupplierName}, not {invoice.PartyName}");
        }

        var stock = (await items.ListAsync(invoice.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id, i => i.IsStockItem);
        var billedBefore = await invoices.BilledAgainstOrderAsync(invoice.CompanyId, order.Number, invoice.Id, cancellationToken).ConfigureAwait(false);
        var results = ThreeWayMatch.Check(
            order.Lines.Select(l => new MatchOrderLine(l.ItemId, l.ItemCode, l.Qty, l.Rate, l.ReceivedQty, stock.GetValueOrDefault(l.ItemId, true))).ToList(),
            billedBefore,
            invoice.Lines.Where(l => l.ItemId is not null).Select(l => (l.ItemId!.Value, l.ItemCode, l.Quantity, l.Rate)),
            order.ReceiptsTracked);
        foreach (var r in results)
        {
            foreach (var issue in r.Issues)
            {
                problems.Add(issue switch
                {
                    MatchIssue.NotOnOrder => $"{r.ItemCode} is not on the order",
                    MatchIssue.MoreThanReceived => string.Create(CultureInfo.InvariantCulture,
                        $"{r.ItemCode}: billed {r.BilledBefore + r.InvoiceQty:0.###} in all, but {r.ReceivedQty:0.###} received"),
                    MatchIssue.MoreThanOrdered => string.Create(CultureInfo.InvariantCulture, $"{r.ItemCode}: billed {r.BilledBefore + r.InvoiceQty:0.###} in all, but {r.OrderedQty:0.###} ordered"),
                    _ => string.Create(CultureInfo.InvariantCulture, $"{r.ItemCode}: rate {r.InvoiceRate:N2} above the order's {r.OrderRate:N2}"),
                });
            }
        }

        return Result(problems.Count == 0 ? Matched : Differences, problems,
            results.Select(r => new InvoiceMatchLineDto(r.ItemId, r.ItemCode, r.OrderedQty, r.OrderRate, r.ReceivedQty, r.BilledBefore, r.InvoiceQty, r.InvoiceRate,
                r.AgainstReceipts, r.Limit, r.Issues.Select(i => i.ToString()).ToList())).ToList());
    }
}
