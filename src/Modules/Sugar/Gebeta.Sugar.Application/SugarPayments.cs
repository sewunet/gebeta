using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

/// <param name="PaidFromAccount">The cash or bank account the advance was paid from, or the account of the inputs handed over.</param>
public sealed record CreateAdvanceCommand(Guid CompanyId, Guid GrowerId, DateOnly Date, AdvanceKind Kind, string Description, decimal Amount, string? PaidFromAccount,
    Guid? AmendedFromId = null) : ICommand<GrowerAdvanceDto>;

public sealed record UpdateAdvanceCommand(Guid Id, CreateAdvanceCommand Body) : ICommand<GrowerAdvanceDto>;

public sealed record DeleteAdvanceCommand(Guid Id) : ICommand<GrowerAdvanceDto>;

public sealed record SubmitAdvanceCommand(Guid Id) : ICommand<GrowerAdvanceDto>;

public sealed record CancelAdvanceCommand(Guid Id) : ICommand<GrowerAdvanceDto>;

public sealed record GetAdvanceQuery(Guid Id) : IQuery<GrowerAdvanceDto>;

public sealed record ListAdvancesQuery(Guid CompanyId, Guid? GrowerId) : IQuery<IReadOnlyList<GrowerAdvanceDto>>;

/// <param name="PeriodTo">Cane weighed and services done up to this day are paid.</param>
public sealed record CreateRunCommand(Guid CompanyId, Guid CampaignId, DateOnly PeriodTo, DateOnly Date, string? Remark, Guid? AmendedFromId = null)
    : ICommand<CanePaymentRunDto>;

/// <summary>Changes a draft run, working it out again.</summary>
public sealed record UpdateRunCommand(Guid Id, CreateRunCommand Body) : ICommand<CanePaymentRunDto>;

public sealed record DeleteRunCommand(Guid Id) : ICommand<CanePaymentRunDto>;

public sealed record SubmitRunCommand(Guid Id) : ICommand<CanePaymentRunDto>;

public sealed record CancelRunCommand(Guid Id) : ICommand<CanePaymentRunDto>;

/// <param name="Account">The bank account the net was paid from.</param>
public sealed record RecordRunPaymentCommand(Guid Id, DateOnly PaidOn, string Account, string? Reference) : ICommand<CanePaymentRunDto>;

public sealed record GetRunQuery(Guid Id) : IQuery<CanePaymentRunDto>;

public sealed record ListRunsQuery(Guid CompanyId, Guid? CampaignId) : IQuery<IReadOnlyList<CanePaymentRunDto>>;

public sealed record GrowerStatementQuery(Guid GrowerId, DateOnly From, DateOnly To) : IQuery<GrowerStatementDto>;

/// <summary>
/// Advances to outgrowers and cane payment runs (docs/modules/sugar.md, "Outgrowers"). A run pays every grower's cane weighed up to a day and not yet paid, at the
/// campaign's price on the day of each load, less the factory's services, the cooperative's levy, withholding and the advances; it posts through Accounting.
/// </summary>
public sealed class SugarPaymentsHandler(
    ISugarRepository sugar,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISugarNumbers numbers,
    ISugarUnitOfWork unitOfWork,
    IPartyDirectory parties,
    ISugarLedgerAccess ledger,
    TimeProvider clock)
    : SugarDocumentHandlerBase(access, currentUser, numbers, unitOfWork, clock),
      ICommandHandler<CreateAdvanceCommand, GrowerAdvanceDto>,
      ICommandHandler<UpdateAdvanceCommand, GrowerAdvanceDto>,
      ICommandHandler<DeleteAdvanceCommand, GrowerAdvanceDto>,
      ICommandHandler<SubmitAdvanceCommand, GrowerAdvanceDto>,
      ICommandHandler<CancelAdvanceCommand, GrowerAdvanceDto>,
      IQueryHandler<GetAdvanceQuery, GrowerAdvanceDto>,
      IQueryHandler<ListAdvancesQuery, IReadOnlyList<GrowerAdvanceDto>>,
      ICommandHandler<CreateRunCommand, CanePaymentRunDto>,
      ICommandHandler<UpdateRunCommand, CanePaymentRunDto>,
      ICommandHandler<DeleteRunCommand, CanePaymentRunDto>,
      ICommandHandler<SubmitRunCommand, CanePaymentRunDto>,
      ICommandHandler<CancelRunCommand, CanePaymentRunDto>,
      ICommandHandler<RecordRunPaymentCommand, CanePaymentRunDto>,
      IQueryHandler<GetRunQuery, CanePaymentRunDto>,
      IQueryHandler<ListRunsQuery, IReadOnlyList<CanePaymentRunDto>>,
      IQueryHandler<GrowerStatementQuery, GrowerStatementDto>
{
    public const string AdvancePattern = "GAD-.FY.-.#####";
    public const string RunPattern = "CPR-.FY.-.#####";

    // ---------------------------------------------------------------- advances

    public async Task<Result<GrowerAdvanceDto>> Handle(CreateAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAdvanceAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var advance = built.Value;
        if (await AmendAsync(advance, command.AmendedFromId, sugar.GetAdvanceAsync, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await SaveNewAsync(advance, AdvancePattern, () => sugar.Add(advance), cancellationToken).ConfigureAwait(false);
        return await AdvanceDtoAsync(advance, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<GrowerAdvanceDto>> Handle(UpdateAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetAdvanceAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Grower advance", command.Id);
        }

        if (EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildAdvanceAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        return await ReplaceAsync(draft, built.Value, cancellationToken).ConfigureAwait(false) is { } failed
            ? failed
            : await AdvanceDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<GrowerAdvanceDto>> Handle(DeleteAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetAdvanceAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Grower advance", command.Id);
        }

        var shown = await AdvanceDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DeleteAsync(draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>Posts the advance: Dr grower advances, Cr the account it was paid from.</summary>
    public async Task<Result<GrowerAdvanceDto>> Handle(SubmitAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var advance = await AccessibleAsync(command.Id, sugar.GetAdvanceAsync, cancellationToken).ConfigureAwait(false);
        if (advance is null)
        {
            return Error.NotFound("Grower advance", command.Id);
        }

        var settings = await SettingsAsync(advance.CompanyId, cancellationToken).ConfigureAwait(false);
        if (await ledger.UnknownAccountAsync(advance.CompanyId, [settings.GrowerAdvancesAccount, advance.PaidFromAccount!], cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return Error.Validation($"There is no account {unknown} to post to in the chart of accounts.");
        }

        try
        {
            advance.Submit();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        UnitOfWork.Publish(new SugarJournalRequested(advance.Id, advance.Name!, advance.CompanyId, advance.PostingDate,
            $"Advance {advance.Name} to {advance.GrowerName}: {advance.Description}",
            [new(settings.GrowerAdvancesAccount, advance.Amount, 0m, $"Advance to {advance.GrowerName}"), new(advance.PaidFromAccount!, 0m, advance.Amount, advance.Description)],
            Clock.GetUtcNow()));
        Touch(advance);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await AdvanceDtoAsync(advance, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<GrowerAdvanceDto>> Handle(CancelAdvanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var advance = await AccessibleAsync(command.Id, sugar.GetAdvanceAsync, cancellationToken).ConfigureAwait(false);
        if (advance is null)
        {
            return Error.NotFound("Grower advance", command.Id);
        }

        if (advance.Kind == AdvanceKind.CarriedForward)
        {
            return Error.Validation($"{advance.Name} was carried forward by a cane payment run: cancel the run instead.");
        }

        try
        {
            advance.EnsureCancellable();
            advance.Cancel();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        UnitOfWork.Publish(new SugarJournalCancelled(advance.Id, Clock.GetUtcNow()));
        Touch(advance);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await AdvanceDtoAsync(advance, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<GrowerAdvanceDto>> Handle(GetAdvanceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var advance = await AccessibleAsync(query.Id, sugar.GetAdvanceAsync, cancellationToken).ConfigureAwait(false);
        return advance is null ? Error.NotFound("Grower advance", query.Id) : await AdvanceDtoAsync(advance, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<GrowerAdvanceDto>>> Handle(ListAdvancesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await sugar.AdvancesAsync(query.CompanyId, query.GrowerId, cancellationToken).ConfigureAwait(false))
            .OrderByDescending(a => a.PostingDate).ThenByDescending(a => a.Name, StringComparer.Ordinal).Select(a => SugarMapping.ToDto(a, null, null)).ToList();
    }

    private async Task<Result<GrowerAdvance>> BuildAdvanceAsync(CreateAdvanceCommand c, CancellationToken cancellationToken)
    {
        if (!await Access.CanAccessAsync(c.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", c.CompanyId);
        }

        var grower = await sugar.GetGrowerAsync(c.GrowerId, cancellationToken).ConfigureAwait(false);
        if (grower is null || grower.CompanyId != c.CompanyId)
        {
            return Error.Validation("Choose a grower of this company.");
        }

        try
        {
            return GrowerAdvance.Create(grower, c.Date, c.Kind, c.Description, c.Amount, c.PaidFromAccount);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    private async Task<GrowerAdvanceDto> AdvanceDtoAsync(GrowerAdvance advance, CancellationToken cancellationToken)
    {
        var from = advance.AmendedFromId is { } a ? await UnitOfWork.DocumentAsync<GrowerAdvance>(a, cancellationToken).ConfigureAwait(false) : null;
        var by = advance.DocStatus == DocStatus.Cancelled ? await UnitOfWork.AmendmentOfAsync<GrowerAdvance>(advance.Id, cancellationToken).ConfigureAwait(false) : null;
        return SugarMapping.ToDto(advance, from, by);
    }

    // ---------------------------------------------------------------- payment runs

    public async Task<Result<CanePaymentRunDto>> Handle(CreateRunCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildRunAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var run = built.Value;
        if (await AmendAsync(run, command.AmendedFromId, sugar.GetRunAsync, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await SaveNewAsync(run, RunPattern, () => sugar.Add(run), cancellationToken).ConfigureAwait(false);
        return await RunDtoAsync(run, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<CanePaymentRunDto>> Handle(UpdateRunCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetRunAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Cane payment run", command.Id);
        }

        if (EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildRunAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        return await ReplaceAsync(draft, built.Value, cancellationToken).ConfigureAwait(false) is { } failed
            ? failed
            : await RunDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<CanePaymentRunDto>> Handle(DeleteRunCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, sugar.GetRunAsync, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Cane payment run", command.Id);
        }

        var shown = await RunDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DeleteAsync(draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>
    /// Works the run out again (so it pays what is unpaid now), marks the loads paid and the services charged, recovers the advances oldest first, carries
    /// forward what the cane did not cover, and posts the run.
    /// </summary>
    public async Task<Result<CanePaymentRunDto>> Handle(SubmitRunCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var run = await AccessibleAsync(command.Id, sugar.GetRunAsync, cancellationToken).ConfigureAwait(false);
        if (run is null)
        {
            return Error.NotFound("Cane payment run", command.Id);
        }

        var campaign = (await sugar.GetCampaignAsync(run.CampaignId, cancellationToken).ConfigureAwait(false))!;
        var settings = await SettingsAsync(run.CompanyId, cancellationToken).ConfigureAwait(false);
        var accounts = new[] { settings.CaneAccount, settings.GrowerPayableAccount, settings.GrowerAdvancesAccount, settings.ServicesIncomeAccount, settings.LevyPayableAccount,
            settings.WithholdingAccount };
        if (await ledger.UnknownAccountAsync(run.CompanyId, accounts.Distinct().ToList(), cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return Error.Validation($"There is no account {unknown} to post to in the chart of accounts: correct the estate settings.");
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var worked = await LinesAsync(run.CompanyId, campaign, run.PeriodTo, cancellationToken).ConfigureAwait(false);
        if (worked.IsFailure)
        {
            return worked.Error!;
        }

        try
        {
            run.Recalculate(worked.Value);
            var tickets = await sugar.TicketsAsync(run.Lines.SelectMany(l => l.TicketIds).ToList(), cancellationToken).ConfigureAwait(false);
            foreach (var ticket in tickets)
            {
                ticket.PayIn(run.Id);
            }

            foreach (var card in await sugar.JobCardsAsync(run.Lines.SelectMany(l => l.CardIds).ToList(), cancellationToken).ConfigureAwait(false))
            {
                card.ChargeIn(run.Id);
            }

            var recoveries = run.Lines.SelectMany(l => l.Recoveries).ToList();
            var advances = (await sugar.AdvancesAsync(recoveries.Select(r => r.AdvanceId).ToList(), cancellationToken).ConfigureAwait(false)).ToDictionary(a => a.Id);
            foreach (var recovery in recoveries)
            {
                advances[recovery.AdvanceId].Recover(recovery.Amount);
            }

            run.Submit();
            foreach (var line in run.Lines.Where(l => l.CarriedForward > 0m))
            {
                var grower = (await sugar.GetGrowerAsync(line.GrowerId, cancellationToken).ConfigureAwait(false))!;
                var carried = GrowerAdvance.CarryForward(grower, run.PostingDate, line.CarriedForward, run.Id, run.Name!);
                carried.AssignName(await Numbers.NextAsync(carried.CompanyId, carried.DocumentType, AdvancePattern, carried.PostingDate, cancellationToken).ConfigureAwait(false));
                carried.Submit();
                carried.CreatedAt = Clock.GetUtcNow();
                carried.CreatedBy = CurrentUser.Username;
                sugar.Add(carried);
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        UnitOfWork.Publish(new SugarJournalRequested(run.Id, run.Name!, run.CompanyId, run.PostingDate,
            $"Cane payment {run.Name}, {run.CampaignName}, cane weighed up to {run.PeriodTo:yyyy-MM-dd}", RunJournal(run, settings), Clock.GetUtcNow()));
        Touch(run);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await RunDtoAsync(run, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Puts the loads, services and advances back as they were and reverses the run's journal, and its payment's when it was paid.</summary>
    public async Task<Result<CanePaymentRunDto>> Handle(CancelRunCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var run = await AccessibleAsync(command.Id, sugar.GetRunAsync, cancellationToken).ConfigureAwait(false);
        if (run is null)
        {
            return Error.NotFound("Cane payment run", command.Id);
        }

        var carried = run.DocStatus == DocStatus.Submitted
            ? (await sugar.AdvancesAsync(run.CompanyId, null, cancellationToken).ConfigureAwait(false))
                .Where(a => a.FromRunId == run.Id && a.DocStatus == DocStatus.Submitted).ToList()
            : [];
        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var advance in carried)
            {
                advance.EnsureCancellable();
                advance.Cancel();
                Touch(advance);
            }

            var wasSubmitted = run.DocStatus == DocStatus.Submitted;
            run.Cancel();
            if (wasSubmitted)
            {
                foreach (var ticket in await sugar.TicketsAsync(run.Lines.SelectMany(l => l.TicketIds).ToList(), cancellationToken).ConfigureAwait(false))
                {
                    ticket.Unpay(run.Id);
                }

                foreach (var card in await sugar.JobCardsAsync(run.Lines.SelectMany(l => l.CardIds).ToList(), cancellationToken).ConfigureAwait(false))
                {
                    card.Uncharge(run.Id);
                }

                var recoveries = run.Lines.SelectMany(l => l.Recoveries).ToList();
                var advances = (await sugar.AdvancesAsync(recoveries.Select(r => r.AdvanceId).ToList(), cancellationToken).ConfigureAwait(false)).ToDictionary(a => a.Id);
                foreach (var recovery in recoveries)
                {
                    advances[recovery.AdvanceId].Unrecover(recovery.Amount);
                }

                UnitOfWork.Publish(new SugarJournalCancelled(run.Id, Clock.GetUtcNow()));
                if (run.PaymentId is { } paymentId)
                {
                    UnitOfWork.Publish(new SugarJournalCancelled(paymentId, Clock.GetUtcNow()));
                }
            }
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message.Replace("cane payments: cancel those runs first", "a later cane payment: cancel that run first", StringComparison.Ordinal));
        }

        Touch(run);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await RunDtoAsync(run, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The net left the bank: Dr growers payable, Cr the bank account.</summary>
    public async Task<Result<CanePaymentRunDto>> Handle(RecordRunPaymentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var run = await AccessibleAsync(command.Id, sugar.GetRunAsync, cancellationToken).ConfigureAwait(false);
        if (run is null)
        {
            return Error.NotFound("Cane payment run", command.Id);
        }

        if (await ledger.UnknownAccountAsync(run.CompanyId, [command.Account.Trim()], cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return Error.Validation($"There is no account {unknown} to post to in the chart of accounts.");
        }

        try
        {
            run.RecordPayment(command.PaidOn, command.Account, command.Reference);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var settings = await SettingsAsync(run.CompanyId, cancellationToken).ConfigureAwait(false);
        if (run.Net > 0m)
        {
            var remark = $"Cane payment {run.Name} paid{(run.PaymentReference is { } r ? $", {r}" : "")}";
            UnitOfWork.Publish(new SugarJournalRequested(run.PaymentId!.Value, run.Name!, run.CompanyId, run.PaidOn!.Value, remark,
                [new(settings.GrowerPayableAccount, run.Net, 0m, remark), new(run.PaidFromAccount!, 0m, run.Net, remark)], Clock.GetUtcNow()));
        }

        Touch(run);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await RunDtoAsync(run, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<CanePaymentRunDto>> Handle(GetRunQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var run = await AccessibleAsync(query.Id, sugar.GetRunAsync, cancellationToken).ConfigureAwait(false);
        return run is null ? Error.NotFound("Cane payment run", query.Id) : await RunDtoAsync(run, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<CanePaymentRunDto>>> Handle(ListRunsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await Access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await sugar.RunsAsync(query.CompanyId, query.CampaignId, cancellationToken).ConfigureAwait(false))
            .OrderByDescending(r => r.PostingDate).ThenByDescending(r => r.Name, StringComparer.Ordinal).Select(r => SugarMapping.ToDto(r, null, null)).ToList();
    }

    private async Task<Result<CanePaymentRun>> BuildRunAsync(CreateRunCommand c, CancellationToken cancellationToken)
    {
        if (!await Access.CanAccessAsync(c.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", c.CompanyId);
        }

        var campaign = await sugar.GetCampaignAsync(c.CampaignId, cancellationToken).ConfigureAwait(false);
        if (campaign is null || campaign.CompanyId != c.CompanyId)
        {
            return Error.Validation("Choose a campaign of this company.");
        }

        var lines = await LinesAsync(c.CompanyId, campaign, c.PeriodTo, cancellationToken).ConfigureAwait(false);
        if (lines.IsFailure)
        {
            return lines.Error!;
        }

        try
        {
            return CanePaymentRun.Create(c.CompanyId, campaign, c.PeriodTo, c.Date, lines.Value, c.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    /// <summary>
    /// Each grower with outgrower cane of the campaign weighed up to <paramref name="periodTo"/> and not paid, or services to charge: their loads at the price of
    /// the day each was weighed, the services, the cooperative's levy, withholding as Accounting applies it, and their advances, oldest first. The grower's name,
    /// TIN and withholding are refreshed from Core.
    /// </summary>
    private async Task<Result<IReadOnlyList<PaymentLine>>> LinesAsync(Guid companyId, Campaign campaign, DateOnly periodTo, CancellationToken cancellationToken)
    {
        var tickets = (await sugar.UnpaidGrowerTicketsAsync(companyId, periodTo, cancellationToken).ConfigureAwait(false)).Where(t => campaign.Covers(t.PostingDate)).ToList();
        var cards = await sugar.UnchargedGrowerCardsAsync(companyId, periodTo, cancellationToken).ConfigureAwait(false);
        var prices = (await sugar.PricesAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(p => p.CampaignId == campaign.Id).ToList();
        var growers = (await sugar.GrowersAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(g => g.Id);
        var advances = (await sugar.AdvancesAsync(companyId, null, cancellationToken).ConfigureAwait(false))
            .Where(a => a.DocStatus == DocStatus.Submitted && a.Balance > 0m && a.PostingDate <= periodTo)
            .OrderBy(a => a.PostingDate).ThenBy(a => a.Name, StringComparer.Ordinal).ToList();
        var withholding = await ledger.WithholdingAsync(companyId, cancellationToken).ConfigureAwait(false);
        var terms = new WithholdingTerms(withholding.RatePercent, withholding.GoodsThreshold, withholding.NoTinRatePercent);

        var lines = new List<PaymentLine>();
        foreach (var growerId in tickets.Select(t => t.GrowerId!.Value).Concat(cards.Select(c => c.GrowerId!.Value)).Distinct())
        {
            if (!growers.TryGetValue(growerId, out var grower))
            {
                continue;
            }

            if (await parties.GetAsync(grower.PartyId, cancellationToken).ConfigureAwait(false) is { } party)
            {
                grower.Refresh(party.Name, party.Tin, party.IsSubjectToWithholding);
            }

            var loads = new List<LoadToPay>();
            foreach (var ticket in tickets.Where(t => t.GrowerId == growerId).OrderBy(t => t.WeighedAt))
            {
                if (CanePrice.On(prices, ticket.PostingDate) is not { } price)
                {
                    return Error.Validation($"Campaign {campaign.Name} has no cane price on {ticket.PostingDate:yyyy-MM-dd}, when {ticket.Name} was weighed: set it in the estate setup.");
                }

                loads.Add(new LoadToPay(ticket.Id, ticket.NetTonnes, ticket.Pol, ticket.FactoryCut, ticket.FactoryHauled, price.Terms));
            }

            var services = cards.Where(c => c.GrowerId == growerId).OrderBy(c => c.PostingDate).Select(c => (c.Id, c.TotalCost)).ToList();
            var owed = advances.Where(a => a.GrowerId == growerId).Select(a => new AdvanceOwed(a.Id, a.Balance)).ToList();
            var cooperative = grower.CooperativeId is { } coopId ? growers.GetValueOrDefault(coopId) : null;
            lines.Add(CanePayment.Calculate(grower, cooperative, loads, services, owed, terms));
        }

        return lines;
    }

    /// <summary>
    /// Dr the cane (gross) and the grower advances (what is carried forward); Cr the services, the levy, withholding, the advances recovered and the growers
    /// payable (net). The two sides are equal by the way the line is worked out.
    /// </summary>
    private static List<SugarJournalLine> RunJournal(CanePaymentRun run, SugarSettings settings)
    {
        var lines = new List<SugarJournalLine>
        {
            new(settings.CaneAccount, run.Gross, 0m, $"Outgrower cane, {run.Tonnes:0.###} t"),
            new(settings.GrowerAdvancesAccount, run.CarriedForward, 0m, "Services not covered by the cane, carried forward"),
            new(settings.ServicesIncomeAccount, 0m, run.Charges, "Cutting, haulage and field services charged to growers"),
            new(settings.LevyPayableAccount, 0m, run.Levy, "Cooperative levies"),
            new(settings.WithholdingAccount, 0m, run.Withholding, "Withholding on outgrower cane"),
            new(settings.GrowerAdvancesAccount, 0m, run.AdvancesRecovered, "Advances recovered"),
            new(settings.GrowerPayableAccount, 0m, run.Net, "Net payable to growers"),
        };
        return lines.Where(l => l.Debit != 0m || l.Credit != 0m).ToList();
    }

    private async Task<CanePaymentRunDto> RunDtoAsync(CanePaymentRun run, CancellationToken cancellationToken)
    {
        var from = run.AmendedFromId is { } a ? await UnitOfWork.DocumentAsync<CanePaymentRun>(a, cancellationToken).ConfigureAwait(false) : null;
        var by = run.DocStatus == DocStatus.Cancelled ? await UnitOfWork.AmendmentOfAsync<CanePaymentRun>(run.Id, cancellationToken).ConfigureAwait(false) : null;
        return SugarMapping.ToDto(run, from, by);
    }

    private async Task<SugarSettings> SettingsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await sugar.GetSettingsAsync(companyId, cancellationToken).ConfigureAwait(false) ?? SugarSettings.For(companyId);

    // ---------------------------------------------------------------- statement

    /// <summary>
    /// What the factory owes the grower, line by line: each run adds the cane less charges, levy and withholding; each advance and each payment from the bank
    /// takes off. Loads are listed with their tonnes; they count once a run pays them.
    /// </summary>
    public async Task<Result<GrowerStatementDto>> Handle(GrowerStatementQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var grower = await sugar.GetGrowerAsync(query.GrowerId, cancellationToken).ConfigureAwait(false);
        if (grower is null || !await Access.CanAccessAsync(grower.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Grower", query.GrowerId);
        }

        if (query.To < query.From || query.To.DayNumber - query.From.DayNumber > 800)
        {
            return Error.Validation("Give a period of at most 800 days, its end on or after its start.");
        }

        var all = new List<StatementLineDto>();
        foreach (var advance in (await sugar.AdvancesAsync(grower.CompanyId, grower.Id, cancellationToken).ConfigureAwait(false))
                     .Where(a => a.DocStatus == DocStatus.Submitted && a.Kind != AdvanceKind.CarriedForward))
        {
            all.Add(new(advance.PostingDate, "Advance", advance.Id, advance.Name, advance.Description, null, -advance.Amount, 0m));
        }

        foreach (var run in (await sugar.RunsAsync(grower.CompanyId, null, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted))
        {
            if (run.Lines.FirstOrDefault(l => l.GrowerId == grower.Id) is not { } line)
            {
                continue;
            }

            var description = $"{line.Loads} loads: {line.Gross:N2}, less charges {line.Charges:N2}, levy {line.Levy:N2}, withholding {line.Withholding:N2}";
            all.Add(new(run.PostingDate, "Payment", run.Id, run.Name, description, line.Tonnes, line.Gross - line.Charges - line.Levy - line.Withholding, 0m));
            if (run.PaidOn is { } paidOn && line.Net > 0m)
            {
                all.Add(new(paidOn, "Paid", run.Id, run.Name, $"Paid to {line.PayTo}{(line.BankAccount is { } b ? $", {line.BankName} {b}" : "")}", null, -line.Net, 0m));
            }
        }

        var fields = (await sugar.FieldsAsync(grower.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(f => f.Id, f => f.Number);
        var tickets = (await sugar.UnpaidGrowerTicketsAsync(grower.CompanyId, query.To, cancellationToken).ConfigureAwait(false)).Where(t => t.GrowerId == grower.Id).ToList();
        var paidTickets = await sugar.TicketsAsync(
            (await sugar.RunsAsync(grower.CompanyId, null, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted)
                .SelectMany(r => r.Lines.Where(l => l.GrowerId == grower.Id).SelectMany(l => l.TicketIds)).ToList(), cancellationToken).ConfigureAwait(false);
        foreach (var ticket in tickets.Concat(paidTickets).Where(t => t.PostingDate >= query.From && t.PostingDate <= query.To))
        {
            all.Add(new(ticket.PostingDate, "Cane", ticket.Id, ticket.Name, $"Field {fields.GetValueOrDefault(ticket.FieldId, "?")}{(ticket.PaymentRunId is null ? ", not paid yet" : "")}",
                ticket.NetTonnes, 0m, 0m));
        }

        var opening = all.Where(l => l.Date < query.From).Sum(l => l.Amount);
        var owed = opening;
        var lines = new List<StatementLineDto>();
        foreach (var line in all.Where(l => l.Date >= query.From && l.Date <= query.To)
                     .OrderBy(l => l.Date).ThenBy(l => l.Kind == "Cane" ? 0 : l.Kind == "Advance" ? 1 : l.Kind == "Payment" ? 2 : 3).ThenBy(l => l.Number, StringComparer.Ordinal))
        {
            owed += line.Amount;
            lines.Add(line with { Owed = owed });
        }

        var runs = (await sugar.RunsAsync(grower.CompanyId, null, cancellationToken).ConfigureAwait(false))
            .Where(r => r.DocStatus == DocStatus.Submitted && r.PostingDate >= query.From && r.PostingDate <= query.To)
            .SelectMany(r => r.Lines.Where(l => l.GrowerId == grower.Id)).ToList();
        var gross = runs.Sum(l => l.Gross);
        return new GrowerStatementDto(grower.Id, grower.Code, grower.Name, query.From, query.To, opening, lines, lines.Where(l => l.Kind == "Cane").Sum(l => l.Tonnes ?? 0m),
            gross, runs.Sum(l => l.Charges + l.Levy + l.Withholding), -lines.Where(l => l.Kind == "Paid").Sum(l => l.Amount), owed, tickets.Sum(t => t.NetTonnes));
    }
}
