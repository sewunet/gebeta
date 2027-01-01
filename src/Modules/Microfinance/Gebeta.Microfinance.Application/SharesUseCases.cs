using Gebeta.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Application;

/// <param name="CashAccountCode">The cash or bank account paid in to or out of; cash on hand when not given.</param>
public sealed record ShareTransactionCommand(Guid MemberId, ShareTransactionKind Kind, DateOnly Date, int Shares, string? CashAccountCode, string? Reference)
    : ICommand<ShareTransactionDto>;

/// <summary>Shares a member held in the old system, posted against the take-on account.</summary>
public sealed record TakeOnSharesCommand(Guid MemberId, DateOnly Date, int Shares, string? Reference) : ICommand<ShareTransactionDto>;

public sealed record CancelShareTransactionCommand(Guid Id) : ICommand<ShareTransactionDto>;

public sealed record ListShareTransactionsQuery(Guid CompanyId, Guid? MemberId) : IQuery<IReadOnlyList<ShareTransactionDto>>;

public sealed record SharesQuery(Guid CompanyId) : IQuery<SharesDto>;

/// <param name="Declared">What the general assembly declared for the period, before tax.</param>
/// <param name="SavingsProductId">The voluntary savings product each member's dividend is credited to (an account is opened for those without one).</param>
public sealed record PreviewDividendQuery(Guid CompanyId, DateOnly From, DateOnly To, DateOnly PaidOn, decimal Declared, Guid SavingsProductId) : IQuery<DividendRunDto>;

/// <param name="Reference">The general assembly's decision, e.g. "GA resolution 3/2019".</param>
public sealed record RunDividendCommand(Guid CompanyId, DateOnly From, DateOnly To, DateOnly PaidOn, decimal Declared, Guid SavingsProductId, string Reference)
    : ICommand<DividendRunDto>;

public sealed record CancelDividendRunCommand(Guid Id) : ICommand<DividendRunDto>;

public sealed record ListDividendRunsQuery(Guid CompanyId) : IQuery<IReadOnlyList<DividendRunDto>>;

public sealed record GetDividendRunQuery(Guid Id) : IQuery<DividendRunDto>;

/// <summary>
/// Members' shares and dividends (docs/modules/savings-and-loans.md; Cooperative Societies Proclamation 985/2016): shares bought and redeemed against share
/// capital, and the dividend the general assembly declares, shared by shares held day by day and credited to members' savings less the tax withheld.
/// </summary>
public sealed class SharesHandler(
    IMicrofinanceRepository repository,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IMicrofinanceNumbers numbers,
    IMicrofinanceUnitOfWork unitOfWork,
    ILedger ledger,
    TimeProvider clock)
    : MicrofinanceHandler(access, currentUser, numbers, unitOfWork, ledger, clock),
      ICommandHandler<ShareTransactionCommand, ShareTransactionDto>,
      ICommandHandler<TakeOnSharesCommand, ShareTransactionDto>,
      ICommandHandler<CancelShareTransactionCommand, ShareTransactionDto>,
      IQueryHandler<ListShareTransactionsQuery, IReadOnlyList<ShareTransactionDto>>,
      IQueryHandler<SharesQuery, SharesDto>,
      IQueryHandler<PreviewDividendQuery, DividendRunDto>,
      ICommandHandler<RunDividendCommand, DividendRunDto>,
      ICommandHandler<CancelDividendRunCommand, DividendRunDto>,
      IQueryHandler<ListDividendRunsQuery, IReadOnlyList<DividendRunDto>>,
      IQueryHandler<GetDividendRunQuery, DividendRunDto>
{
    public const string SharePattern = "SHR-.FY.-.######";
    public const string DividendPattern = "DIV-.FY.-.###";

    public Task<Result<ShareTransactionDto>> Handle(ShareTransactionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return PostAsync(command.MemberId, command.Kind, command.Date, command.Shares, command.CashAccountCode, command.Reference, takenOn: false, cancellationToken);
    }

    public Task<Result<ShareTransactionDto>> Handle(TakeOnSharesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return PostAsync(command.MemberId, ShareTransactionKind.Purchase, command.Date, command.Shares, null, command.Reference ?? "Old system", takenOn: true, cancellationToken);
    }

    /// <summary>Only a member's latest share transaction is cancelled, and not one in a period a dividend was paid for.</summary>
    public async Task<Result<ShareTransactionDto>> Handle(CancelShareTransactionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var entry = await AccessibleAsync(repository.GetShareTransactionAsync(command.Id, cancellationToken), t => t.CompanyId, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return Error.NotFound("Share transaction", command.Id);
        }

        var latest = (await repository.ShareTransactionsAsync(entry.CompanyId, entry.MemberId, cancellationToken).ConfigureAwait(false))
            .Where(t => t.DocStatus == DocStatus.Submitted).OrderBy(t => t.PostingDate).ThenBy(t => t.CreatedAt).LastOrDefault();
        if (latest?.Id != entry.Id)
        {
            return Error.Validation(latest is null ? $"{entry.Name} is {entry.DocStatus}." : $"Cancel {entry.MemberName}'s later share transaction {latest.Name} first.");
        }

        if (await LatestDividendToAsync(entry.CompanyId, cancellationToken).ConfigureAwait(false) is { } paidTo && entry.PostingDate <= paidTo)
        {
            return Error.Validation($"Dividends are paid on shares held up to {paidTo:yyyy-MM-dd}; {entry.Name} is in that period and stays.");
        }

        var member = (await repository.GetMemberAsync(entry.MemberId, cancellationToken).ConfigureAwait(false))!;
        try
        {
            if (member.Status == MemberStatus.Exited)
            {
                throw new DomainException("microfinance.member_exited", $"{member.FullName} has left; their share transactions stay.");
            }

            entry.Cancel();
            member.SharesChanged(-entry.SignedShares);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(entry);
        Stamp(member);
        PublishReversal(entry.Id);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(entry);
    }

    public async Task<Result<IReadOnlyList<ShareTransactionDto>>> Handle(ListShareTransactionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await repository.ShareTransactionsAsync(query.CompanyId, query.MemberId, cancellationToken).ConfigureAwait(false))
            .OrderByDescending(t => t.PostingDate).ThenByDescending(t => t.Name, StringComparer.Ordinal).Select(ToDto).ToList();
    }

    public async Task<Result<SharesDto>> Handle(SharesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var settings = await repository.GetSettingsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(query.CompanyId);
        var holders = (await repository.ListMembersAsync(query.CompanyId, null, null, null, cancellationToken).ConfigureAwait(false)).Where(m => m.Shares > 0)
            .Select(m => new ShareholderDto(m.Id, m.Number, m.FullName, m.BranchName, m.Status.ToString(), m.Shares, Text.Money(m.Shares * settings.ShareValue))).ToList();
        var capital = (await repository.ShareTransactionsAsync(query.CompanyId, null, cancellationToken).ConfigureAwait(false))
            .Where(t => t.DocStatus == DocStatus.Submitted).Sum(t => t.Kind == ShareTransactionKind.Purchase ? t.Amount : -t.Amount);
        return new SharesDto(settings.ShareValue, settings.MinimumShares, holders.Count, holders.Sum(h => h.Shares), capital, holders);
    }

    public async Task<Result<DividendRunDto>> Handle(PreviewDividendQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var built = await BuildRunAsync(query.CompanyId, query.From, query.To, query.PaidOn, query.Declared, query.SavingsProductId, "Preview", cancellationToken).ConfigureAwait(false);
        return built.IsFailure ? built.Error! : RunDto(built.Value.Run, built.Value.Lines, preview: true);
    }

    /// <summary>Credits each member's dividend less tax to their savings, opening an account in the product for those without one, and posts one journal.</summary>
    public async Task<Result<DividendRunDto>> Handle(RunDividendCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var built = await BuildRunAsync(command.CompanyId, command.From, command.To, command.PaidOn, command.Declared, command.SavingsProductId, command.Reference, cancellationToken)
            .ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var (run, lines, product, settings) = built.Value;
        if (await UnknownAccountAsync(run.CompanyId, [settings.DividendSourceAccountCode, settings.DividendTaxAccountCode, product.AccountCode], cancellationToken)
                .ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        run.AssignName(await NextNumberAsync(run.CompanyId, run.DocumentType, DividendPattern, run.PostingDate, cancellationToken).ConfigureAwait(false));
        run.Submit();
        Stamp(run, created: true);
        repository.Add(run);
        var accounts = (await repository.AccountsOfProductAsync(product.Id, cancellationToken).ConfigureAwait(false)).Where(a => a.Status == SavingsAccountStatus.Open)
            .ToDictionary(a => a.MemberId);
        var members = (await repository.MembersAsync(lines.Select(l => l.MemberId).ToList(), cancellationToken).ConfigureAwait(false)).ToDictionary(m => m.Id);
        var seq = 0;
        try
        {
            foreach (var line in lines.Where(l => l.Net > 0m))
            {
                if (!accounts.TryGetValue(line.MemberId, out var account))
                {
                    account = SavingsAccount.Open(await NextNumberAsync(run.CompanyId, "Savings Account", SavingsHandler.AccountPattern, run.PostingDate, cancellationToken)
                        .ConfigureAwait(false), members[line.MemberId], product, run.PostingDate);
                    Stamp(account, created: true);
                    repository.Add(account);
                    accounts[line.MemberId] = account;
                }

                var credit = SavingsTransaction.Dividend(account, run, line);
                credit.AssignName($"{run.Name}/{++seq:0000}");
                credit.Submit();
                account.Apply(credit);
                Stamp(credit, created: true);
                Stamp(account);
                repository.Add(credit);
            }
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        PublishJournal(run.Id, run.Name!, run.DocumentType, run.CompanyId, run.PostingDate,
            $"Dividend on members' shares {run.From:yyyy-MM-dd} to {run.To:yyyy-MM-dd} ({run.Reference}): {run.Gross:N2} to {run.Members} members, tax withheld {run.Tax:N2}",
            DividendRun.JournalLines(settings, product, lines));
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return RunDto(run, lines, preview: false);
    }

    public async Task<Result<DividendRunDto>> Handle(CancelDividendRunCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var run = await AccessibleAsync(repository.GetDividendRunAsync(command.Id, cancellationToken), r => r.CompanyId, cancellationToken).ConfigureAwait(false);
        if (run is null)
        {
            return Error.NotFound("Dividend run", command.Id);
        }

        var latest = (await repository.ListDividendRunsAsync(run.CompanyId, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted)
            .OrderBy(r => r.To).LastOrDefault();
        if (latest?.Id != run.Id)
        {
            return Error.Validation(latest is null ? $"{run.Name} is {run.DocStatus}." : $"Cancel the later dividend run {latest.Name} first.");
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var credits = await repository.TransactionsOfDividendRunAsync(run.Id, cancellationToken).ConfigureAwait(false);
        try
        {
            run.Cancel();
            foreach (var credit in credits)
            {
                var account = (await repository.GetAccountAsync(credit.AccountId, cancellationToken).ConfigureAwait(false))!;
                if (account.Status != SavingsAccountStatus.Open)
                {
                    throw new DomainException("microfinance.account_closed", $"{account.Number} is closed; the dividend credited to it stays.");
                }

                credit.Cancel();
                account.Apply(credit, reverse: true);
                Stamp(credit);
                Stamp(account);
            }
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(run);
        PublishReversal(run.Id);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await RunDtoAsync(run, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<DividendRunDto>>> Handle(ListDividendRunsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await repository.ListDividendRunsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(r => RunDto(r, [], preview: false)).ToList();
    }

    public async Task<Result<DividendRunDto>> Handle(GetDividendRunQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var run = await AccessibleAsync(repository.GetDividendRunAsync(query.Id, cancellationToken), r => r.CompanyId, cancellationToken).ConfigureAwait(false);
        return run is null ? Error.NotFound("Dividend run", query.Id) : await RunDtoAsync(run, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<ShareTransactionDto>> PostAsync(Guid memberId, ShareTransactionKind kind, DateOnly date, int shares, string? cashAccountCode, string? reference,
        bool takenOn, CancellationToken cancellationToken)
    {
        var member = await AccessibleAsync(repository.GetMemberAsync(memberId, cancellationToken), m => m.CompanyId, cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return Error.NotFound("Member", memberId);
        }

        if (date > Today)
        {
            return Error.Validation("A share transaction cannot be dated in the future.");
        }

        if (await LatestDividendToAsync(member.CompanyId, cancellationToken).ConfigureAwait(false) is { } paidTo && date <= paidTo)
        {
            return Error.Validation($"Dividends are paid on shares held up to {paidTo:yyyy-MM-dd}; date the transaction after that.");
        }

        var previous = (await repository.ShareTransactionsAsync(member.CompanyId, member.Id, cancellationToken).ConfigureAwait(false))
            .Where(t => t.DocStatus == DocStatus.Submitted).Select(t => t.PostingDate).DefaultIfEmpty().Max();
        if (date < previous)
        {
            return Error.Validation($"{member.FullName} has a share transaction on {previous:yyyy-MM-dd}; enter them in date order.");
        }

        var settings = await repository.GetSettingsAsync(member.CompanyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(member.CompanyId);
        ShareTransaction entry;
        try
        {
            entry = ShareTransaction.Make(member, kind, date, shares, settings, cashAccountCode, reference, takenOn);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        if (await UnknownAccountAsync(member.CompanyId, [entry.CashAccountCode, entry.ShareCapitalAccountCode], cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        entry.AssignName(await NextNumberAsync(member.CompanyId, entry.DocumentType, SharePattern, entry.PostingDate, cancellationToken).ConfigureAwait(false));
        Stamp(entry, created: true);
        Stamp(member);
        repository.Add(entry);
        var what = takenOn ? "taken on from the old system" : kind == ShareTransactionKind.Purchase ? "bought" : "redeemed";
        PublishJournal(entry.Id, entry.Name!, entry.DocumentType, entry.CompanyId, entry.PostingDate,
            $"{entry.Shares} shares of {entry.ShareValue:N2} {what}, {member.FullName} ({member.Number}){(entry.Reference is { } r ? ", " + r : string.Empty)}", entry.JournalLines());
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(entry);
    }

    private async Task<DateOnly?> LatestDividendToAsync(Guid companyId, CancellationToken cancellationToken) =>
        (await repository.ListDividendRunsAsync(companyId, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted)
        .Select(r => (DateOnly?)r.To).Max();

    private async Task<Result<(DividendRun Run, IReadOnlyList<DividendLine> Lines, SavingsProduct Product, MicrofinanceSettings Settings)>> BuildRunAsync(Guid companyId,
        DateOnly from, DateOnly to, DateOnly paidOn, decimal declared, Guid productId, string reference, CancellationToken cancellationToken)
    {
        var product = await repository.GetSavingsProductAsync(productId, cancellationToken).ConfigureAwait(false);
        if (product is null || product.CompanyId != companyId)
        {
            return Error.NotFound("Savings product", productId);
        }

        var settings = await repository.GetSettingsAsync(companyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(companyId);
        var members = (await repository.ListMembersAsync(companyId, null, null, MemberStatus.Active, cancellationToken).ConfigureAwait(false)).ToDictionary(m => m.Id);
        var movements = (await repository.ShareMovementsAsync(companyId, to, cancellationToken).ConfigureAwait(false)).ToLookup(m => m.MemberId);
        var days = members.Values.OrderBy(m => m.Number, StringComparer.Ordinal)
            .Select(m => (Member: m, Held: Dividends.ShareDays(movements[m.Id].Select(x => (x.Date, x.Signed)), from, to <= from ? from : to)))
            .Where(x => x.Held.ShareDays > 0).ToList();
        var all = days.Sum(x => x.Held.ShareDays);
        var lines = days.Select(x =>
        {
            var gross = Dividends.Share(declared, x.Held.ShareDays, all);
            return new DividendLine(x.Member.Id, x.Member.Number, x.Member.FullName, x.Member.BranchId, x.Held.ShareDays, x.Held.AverageShares, gross,
                Text.Money(gross * settings.DividendTaxRate));
        }).ToList();
        var previous = await LatestDividendToAsync(companyId, cancellationToken).ConfigureAwait(false);
        try
        {
            return (DividendRun.Create(companyId, from, to, paidOn, Today, previous, declared, settings.DividendTaxRate, reference, product, lines), lines, product, settings);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }
    }

    private async Task<DividendRunDto> RunDtoAsync(DividendRun run, CancellationToken cancellationToken)
    {
        var credits = await repository.TransactionsOfDividendRunAsync(run.Id, cancellationToken).ConfigureAwait(false);
        var accounts = new Dictionary<Guid, SavingsAccount>();
        foreach (var id in credits.Select(c => c.AccountId).Distinct())
        {
            accounts[id] = (await repository.GetAccountAsync(id, cancellationToken).ConfigureAwait(false))!;
        }

        var lines = credits.Select(c => new DividendLine(accounts[c.AccountId].MemberId, accounts[c.AccountId].MemberNumber, c.MemberName, Guid.Empty, 0, 0m, c.GrossInterest ?? 0m,
            c.Tax ?? 0m)).ToList();
        return RunDto(run, lines, preview: false);
    }

    private static DividendRunDto RunDto(DividendRun run, IReadOnlyList<DividendLine> lines, bool preview) =>
        new(preview ? null : run.Id, run.Name, run.CompanyId, run.From, run.To, run.PostingDate, run.Declared, run.Gross, run.Tax, run.Net, run.TaxRate, run.Members, run.Reference,
            run.SavingsProductId, run.SavingsProductCode, preview ? "Preview" : run.DocStatus.ToString(),
            lines.Select(l => new DividendLineDto(l.MemberId, l.MemberNumber, l.MemberName, l.ShareDays, l.AverageShares, l.Gross, l.Tax, l.Net)).ToList());

    internal static ShareTransactionDto ToDto(ShareTransaction t) =>
        new(t.Id, t.Name, t.MemberId, t.MemberNumber, t.MemberName, t.PostingDate, t.Kind.ToString(), t.Shares, t.ShareValue, t.Amount, t.CashAccountCode, t.Reference, t.TakenOn,
            t.DocStatus.ToString());
}
