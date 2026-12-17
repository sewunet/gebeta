using Gebeta.Accounting.Contracts;
using Gebeta.Accounting.Domain.Invoicing;
using Gebeta.Accounting.Domain.Ledger;
using Gebeta.Accounting.Domain.Recurring;
using Gebeta.Application;
using Gebeta.SharedKernel;

namespace Gebeta.Accounting.Application;

/// <param name="PartyId">Invoices: the customer or supplier.</param>
public sealed record RecurringInput(string Name, RecurrenceCalendar Calendar, RecurrenceFrequency Frequency, int DayOfMonth, DateOnly StartDate, DateOnly? EndDate,
    Guid? PartyId, bool CustomerWithholds, int DueDays, string? Remark, IReadOnlyList<RecurringJournalLineDto>? JournalLines,
    IReadOnlyList<RecurringInvoiceLineDto>? InvoiceLines);

public sealed record CreateRecurringCommand(Guid CompanyId, RecurringKind Kind, RecurringInput Input) : ICommand<RecurringDocumentDto>;

public sealed record UpdateRecurringCommand(Guid Id, RecurringInput Input) : ICommand<RecurringDocumentDto>;

public sealed record SetRecurringActiveCommand(Guid Id, bool Active) : ICommand<RecurringDocumentDto>;

public sealed record DeleteRecurringCommand(Guid Id) : ICommand<RecurringDocumentDto>;

/// <summary>The company's templates, with what is due up to <paramref name="AsOf"/> (today when not given).</summary>
public sealed record ListRecurringQuery(Guid CompanyId, DateOnly? AsOf) : IQuery<IReadOnlyList<RecurringDocumentDto>>;

public sealed record GetRecurringQuery(Guid Id, DateOnly? AsOf) : IQuery<RecurringDocumentDto>;

/// <summary>Creates, as drafts, every document due up to <paramref name="AsOf"/>: of the templates named, or of all the company's.</summary>
public sealed record GenerateRecurringCommand(Guid CompanyId, DateOnly? AsOf, IReadOnlyList<Guid>? TemplateIds) : ICommand<RecurringRunDto>;

/// <summary>
/// Recurring journals and invoices (docs/requirements/competitive-features.md #9). Documents are made through the ordinary journal and invoice
/// handlers, so they get the same checks, numbering, VAT and withholding as one typed by hand, and are left as drafts to be looked at and submitted.
/// </summary>
public sealed class RecurringHandler(
    IRecurringDocumentRepository templates,
    IAccountRepository accounts,
    IPartyDirectory parties,
    ICompanyAccess access,
    IPermissionChecker permissions,
    ICurrentUser currentUser,
    IAccountingUnitOfWork unitOfWork,
    ICommandHandler<CreateJournalCommand, JournalEntryDto> journals,
    ICommandHandler<CreateInvoiceCommand, InvoiceDto> invoices,
    TimeProvider clock)
    : ICommandHandler<CreateRecurringCommand, RecurringDocumentDto>,
      ICommandHandler<UpdateRecurringCommand, RecurringDocumentDto>,
      ICommandHandler<SetRecurringActiveCommand, RecurringDocumentDto>,
      ICommandHandler<DeleteRecurringCommand, RecurringDocumentDto>,
      IQueryHandler<ListRecurringQuery, IReadOnlyList<RecurringDocumentDto>>,
      IQueryHandler<GetRecurringQuery, RecurringDocumentDto>,
      ICommandHandler<GenerateRecurringCommand, RecurringRunDto>
{
    public async Task<Result<RecurringDocumentDto>> Handle(CreateRecurringCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var party = await CheckAsync(command.CompanyId, command.Kind, command.Input, cancellationToken).ConfigureAwait(false);
        if (party.IsFailure)
        {
            return party.Error!;
        }

        RecurringDocument template;
        try
        {
            var i = command.Input;
            template = RecurringDocument.Create(command.CompanyId, i.Name, command.Kind, i.Calendar, i.Frequency, i.DayOfMonth, i.StartDate, i.EndDate, i.PartyId,
                party.Value, i.CustomerWithholds, i.DueDays, i.Remark, JournalLines(i), InvoiceLines(i));
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        template.CreatedAt = clock.GetUtcNow();
        template.CreatedBy = currentUser.Username;
        templates.Add(template);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(template, Today());
    }

    public async Task<Result<RecurringDocumentDto>> Handle(UpdateRecurringCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var template = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (template is null)
        {
            return Error.NotFound("Recurring document", command.Id);
        }

        var party = await CheckAsync(template.CompanyId, template.Kind, command.Input, cancellationToken).ConfigureAwait(false);
        if (party.IsFailure)
        {
            return party.Error!;
        }

        try
        {
            var i = command.Input;
            template.Define(i.Name, i.Calendar, i.Frequency, i.DayOfMonth, i.StartDate, i.EndDate, i.PartyId, party.Value, i.CustomerWithholds, i.DueDays, i.Remark,
                JournalLines(i), InvoiceLines(i));
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await SaveAsync(template, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<RecurringDocumentDto>> Handle(SetRecurringActiveCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var template = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (template is null)
        {
            return Error.NotFound("Recurring document", command.Id);
        }

        template.SetActive(command.Active);
        return await SaveAsync(template, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<RecurringDocumentDto>> Handle(DeleteRecurringCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var template = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (template is null)
        {
            return Error.NotFound("Recurring document", command.Id);
        }

        var dto = ToDto(template, Today());
        templates.Remove(template); // documents already made stay as they are
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return dto;
    }

    public async Task<Result<IReadOnlyList<RecurringDocumentDto>>> Handle(ListRecurringQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var asOf = query.AsOf ?? Today();
        return Result.Success<IReadOnlyList<RecurringDocumentDto>>((await templates.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .OrderBy(t => t.NextDate ?? DateOnly.MaxValue).ThenBy(t => t.Name, StringComparer.Ordinal).Select(t => ToDto(t, asOf)).ToList());
    }

    public async Task<Result<RecurringDocumentDto>> Handle(GetRecurringQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var template = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return template is null ? Error.NotFound("Recurring document", query.Id) : ToDto(template, query.AsOf ?? Today());
    }

    public async Task<Result<RecurringRunDto>> Handle(GenerateRecurringCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var asOf = command.AsOf ?? Today();
        var wanted = command.TemplateIds is { Count: > 0 } ids ? ids.ToHashSet() : null;
        var mayJournal = await permissions.HasPermissionAsync(AccountingPermissions.JournalsCreate, cancellationToken).ConfigureAwait(false);
        var mayInvoice = await permissions.HasPermissionAsync(InvoicingPermissions.InvoicesCreate, cancellationToken).ConfigureAwait(false);
        var created = new List<RecurringCreatedDto>();
        var failed = new List<RecurringFailedDto>();
        foreach (var template in (await templates.ListAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
                     .Where(t => wanted is null || wanted.Contains(t.Id)).OrderBy(t => t.NextDate).ThenBy(t => t.Name, StringComparer.Ordinal))
        {
            var due = template.DueDates(asOf);
            if (due.Count > 0 && !(template.IsInvoice ? mayInvoice : mayJournal))
            {
                failed.Add(new RecurringFailedDto(template.Id, template.Name, due[0], template.IsInvoice ? "You may not create invoices." : "You may not create journals."));
                continue;
            }

            foreach (var date in due)
            {
                // The document is made and committed by its own handler; the template then moves on. A failure stops this template at that date.
                var made = await MakeAsync(template, date, cancellationToken).ConfigureAwait(false);
                if (made.IsFailure)
                {
                    failed.Add(new RecurringFailedDto(template.Id, template.Name, date, made.Error!.Message));
                    break;
                }

                template.MarkGenerated(date, made.Value.Number);
                template.ModifiedAt = clock.GetUtcNow();
                template.ModifiedBy = currentUser.Username;
                await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                created.Add(made.Value);
            }
        }

        return new RecurringRunDto(asOf, created, failed);
    }

    private async Task<Result<RecurringCreatedDto>> MakeAsync(RecurringDocument t, DateOnly date, CancellationToken cancellationToken)
    {
        if (t.Kind == RecurringKind.Journal)
        {
            var journal = await journals.Handle(new CreateJournalCommand(t.CompanyId, date, t.Fill(t.Remark ?? t.Name, date),
                t.JournalLines.Select(l => new JournalLineInput(l.AccountCode, l.Debit, l.Credit, l.Description is null ? null : t.Fill(l.Description, date), l.CostCenterId)).ToList()),
                cancellationToken).ConfigureAwait(false);
            return journal.IsFailure ? journal.Error! : new RecurringCreatedDto(t.Id, t.Name, date, t.Kind.ToString(), journal.Value.Id, journal.Value.Number);
        }

        var invoice = await invoices.Handle(new CreateInvoiceCommand(t.Kind == RecurringKind.SalesInvoice ? InvoiceKind.Sales : InvoiceKind.Purchase, t.CompanyId, t.PartyId!.Value,
            date, date.AddDays(t.DueDays),
            t.InvoiceLines.Select(l => new InvoiceLineInput(t.Fill(l.Description, date), l.Quantity, l.Rate, l.AccountCode, l.IsService, l.VatApplicable, l.ItemId)).ToList(),
            null, t.CustomerWithholds), cancellationToken).ConfigureAwait(false);
        return invoice.IsFailure ? invoice.Error! : new RecurringCreatedDto(t.Id, t.Name, date, t.Kind.ToString(), invoice.Value.Id, invoice.Value.Number);
    }

    /// <summary>The accounts are postable accounts of the company, and an invoice's party is one of its customers or suppliers; the party's name on success.</summary>
    private async Task<Result<string?>> CheckAsync(Guid companyId, RecurringKind kind, RecurringInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var postable = (await accounts.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(a => !a.IsGroup).Select(a => a.Code).ToHashSet();
        var codes = kind == RecurringKind.Journal ? (input.JournalLines ?? []).Select(l => l.AccountCode) : (input.InvoiceLines ?? []).Select(l => l.AccountCode);
        if (codes.FirstOrDefault(c => !postable.Contains(c)) is { } bad)
        {
            return Error.Validation($"Account {bad} is not a postable account of this company.");
        }

        if (kind == RecurringKind.Journal || input.PartyId is null)
        {
            return Result.Success<string?>(null);
        }

        var party = await parties.GetAsync(input.PartyId.Value, cancellationToken).ConfigureAwait(false);
        var wrongType = kind == RecurringKind.SalesInvoice ? "Supplier" : "Customer";
        if (party is null || party.CompanyId != companyId || party.Type == wrongType)
        {
            return Error.Validation(kind == RecurringKind.SalesInvoice ? "Choose a customer of this company." : "Choose a supplier of this company.");
        }

        return Result.Success<string?>(party.Name);
    }

    private async Task<Result<RecurringDocumentDto>> SaveAsync(RecurringDocument template, CancellationToken cancellationToken)
    {
        template.ModifiedAt = clock.GetUtcNow();
        template.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(template, Today());
    }

    private async Task<RecurringDocument?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var template = await templates.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return template is not null && await access.CanAccessAsync(template.CompanyId, cancellationToken).ConfigureAwait(false) ? template : null;
    }

    // The company works on Addis Ababa time (UTC+3): after 21:00 UTC it is already the next day there.
    private DateOnly Today() => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(3)).DateTime);

    private static List<RecurringJournalLine> JournalLines(RecurringInput i) =>
        (i.JournalLines ?? []).Select(l => new RecurringJournalLine(l.AccountCode, l.Debit, l.Credit, string.IsNullOrWhiteSpace(l.Description) ? null : l.Description.Trim(), l.CostCenterId)).ToList();

    private static List<RecurringInvoiceLine> InvoiceLines(RecurringInput i) =>
        (i.InvoiceLines ?? []).Select(l => new RecurringInvoiceLine(l.Description?.Trim() ?? string.Empty, l.Quantity, l.Rate, l.AccountCode, l.IsService, l.VatApplicable, l.ItemId)).ToList();

    private static RecurringDocumentDto ToDto(RecurringDocument t, DateOnly asOf) => new(t.Id, t.CompanyId, t.Name, t.Kind.ToString(), t.Calendar.ToString(), t.Frequency.ToString(),
        t.DayOfMonth, t.StartDate, t.EndDate, t.NextDate, t.IsActive, t.PartyId, t.PartyName, t.CustomerWithholds, t.DueDays, t.Remark,
        t.JournalLines.Select(l => new RecurringJournalLineDto(l.AccountCode, l.Debit, l.Credit, l.Description, l.CostCenterId)).ToList(),
        t.InvoiceLines.Select(l => new RecurringInvoiceLineDto(l.Description, l.Quantity, l.Rate, l.AccountCode, l.IsService, l.VatApplicable, l.ItemId)).ToList(),
        t.IsInvoice ? t.InvoiceLines.Sum(l => Rounding.ToCurrency(l.Quantity * l.Rate)) : t.JournalLines.Sum(l => l.Debit),
        t.LastDate, t.LastNumber, t.GeneratedCount, t.DueDates(asOf));
}
