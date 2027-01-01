using Gebeta.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Application;

public sealed record FollowUpBody(DateOnly Date, string Kind, string Outcome, string? Contact, string? Notes, decimal? PromisedAmount, DateOnly? PromisedOn,
    DateOnly? NextActionOn);

public sealed record RecordFollowUpCommand(Guid LoanId, FollowUpBody Body) : ICommand<LoanFollowUpDto>;

public sealed record UpdateFollowUpCommand(Guid Id, FollowUpBody Body) : ICommand<LoanFollowUpDto>;

public sealed record DeleteFollowUpCommand(Guid Id) : ICommand<bool>;

public sealed record ListFollowUpsQuery(Guid LoanId) : IQuery<IReadOnlyList<LoanFollowUpDto>>;

/// <summary>The collections worklist: loans in arrears and promises to pay, what to follow up today first.</summary>
public sealed record CollectionsQuery(Guid CompanyId, Guid? BranchId, Guid? LoanOfficerId) : IQuery<CollectionsDto>;

/// <summary>
/// Collections follow-up (docs/modules/savings-and-loans.md): each call, visit, word with a guarantor or the employer, or demand letter on a late loan, with what
/// came of it; promises to pay kept or broken as the repayments show; and the worklist of whom to follow up today.
/// </summary>
public sealed class CollectionsHandler(
    IMicrofinanceRepository repository,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IMicrofinanceNumbers numbers,
    IMicrofinanceUnitOfWork unitOfWork,
    ILedger ledger,
    TimeProvider clock)
    : MicrofinanceHandler(access, currentUser, numbers, unitOfWork, ledger, clock),
      ICommandHandler<RecordFollowUpCommand, LoanFollowUpDto>,
      ICommandHandler<UpdateFollowUpCommand, LoanFollowUpDto>,
      ICommandHandler<DeleteFollowUpCommand, bool>,
      IQueryHandler<ListFollowUpsQuery, IReadOnlyList<LoanFollowUpDto>>,
      IQueryHandler<CollectionsQuery, CollectionsDto>
{
    private static readonly string[] Order = ["Broken", "PromiseDue", "NextDue", "NoFollowUp", "Promised", "Planned", "FollowedUp"];

    public async Task<Result<LoanFollowUpDto>> Handle(RecordFollowUpCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loan = await AccessibleAsync(repository.GetLoanAsync(command.LoanId, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", command.LoanId);
        }

        var details = Details(command.Body);
        if (details.IsFailure)
        {
            return details.Error!;
        }

        var schedule = await repository.InstallmentsAsync(loan.Id, cancellationToken).ConfigureAwait(false);
        var (days, overdue) = Arrears(schedule, details.Value.Date);
        LoanFollowUp followUp;
        try
        {
            followUp = LoanFollowUp.Record(loan, details.Value, days, overdue, Today);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(followUp, created: true);
        repository.Add(followUp);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(followUp, loan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LoanFollowUpDto>> Handle(UpdateFollowUpCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var followUp = await AccessibleAsync(repository.GetFollowUpAsync(command.Id, cancellationToken), f => f.CompanyId, cancellationToken).ConfigureAwait(false);
        if (followUp is null)
        {
            return Error.NotFound("Follow-up", command.Id);
        }

        var details = Details(command.Body);
        if (details.IsFailure)
        {
            return details.Error!;
        }

        var loan = (await repository.GetLoanAsync(followUp.LoanId, cancellationToken).ConfigureAwait(false))!;
        try
        {
            followUp.Update(loan, details.Value, Today);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(followUp);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(followUp, loan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<bool>> Handle(DeleteFollowUpCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var followUp = await AccessibleAsync(repository.GetFollowUpAsync(command.Id, cancellationToken), f => f.CompanyId, cancellationToken).ConfigureAwait(false);
        if (followUp is null)
        {
            return Error.NotFound("Follow-up", command.Id);
        }

        repository.Remove(followUp);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<Result<IReadOnlyList<LoanFollowUpDto>>> Handle(ListFollowUpsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var loan = await AccessibleAsync(repository.GetLoanAsync(query.LoanId, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", query.LoanId);
        }

        var followUps = await repository.FollowUpsOfLoansAsync([loan.Id], cancellationToken).ConfigureAwait(false);
        var payments = await PaymentsAsync([loan], cancellationToken).ConfigureAwait(false);
        return followUps.OrderByDescending(f => f.Date).ThenByDescending(f => f.CreatedAt).Select(f => ToDto(f, payments[loan.Id], Today)).ToList();
    }

    public async Task<Result<CollectionsDto>> Handle(CollectionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var today = Today;
        var loans = (await repository.ListLoansAsync(query.CompanyId, null, LoanStatus.Active, query.BranchId, cancellationToken).ConfigureAwait(false))
            .Concat(await repository.ListLoansAsync(query.CompanyId, null, LoanStatus.WrittenOff, query.BranchId, cancellationToken).ConfigureAwait(false))
            .Where(l => query.LoanOfficerId is null || l.LoanOfficerId == query.LoanOfficerId).ToList();
        var ids = loans.Select(l => l.Id).ToList();
        var schedules = (await repository.InstallmentsOfLoansAsync(ids, cancellationToken).ConfigureAwait(false)).ToLookup(i => i.LoanId);
        var followUps = (await repository.FollowUpsOfLoansAsync(ids, cancellationToken).ConfigureAwait(false)).ToLookup(f => f.LoanId);
        var payments = await PaymentsAsync(loans, cancellationToken).ConfigureAwait(false);
        var settings = await repository.GetSettingsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(query.CompanyId);
        var phones = (await repository.MembersAsync(loans.Select(l => l.MemberId).Distinct().ToList(), cancellationToken).ConfigureAwait(false))
            .ToDictionary(m => m.Id, m => m.Phone);

        var rows = new List<CollectionRowDto>();
        var kept = 0;
        foreach (var loan in loans)
        {
            var schedule = schedules[loan.Id].ToList();
            var written = loan.Status == LoanStatus.WrittenOff;
            var (days, overdue) = written ? (0, 0m) : Arrears(schedule, today);
            var log = followUps[loan.Id].OrderBy(f => f.Date).ThenBy(f => f.CreatedAt).ToList();
            var last = log.LastOrDefault();
            var promise = log.LastOrDefault(f => f.PromisedOn is not null);
            var status = promise?.Promise(payments[loan.Id], today);
            kept += log.Count(f => f.Promise(payments[loan.Id], today) == PromiseStatus.Kept);
            var lateSince = written ? (DateOnly?)null : schedule.Where(i => !i.Settled && i.DueOn < today).Select(i => (DateOnly?)i.DueOn).Min();
            var next = last?.NextActionOn;
            var reason = status == PromiseStatus.Broken && days > 0 ? "Broken"
                : status == PromiseStatus.Pending && promise!.PromisedOn <= today ? "PromiseDue"
                : next is { } n && n <= today && (days > 0 || written) ? "NextDue"
                : days > 0 && (last is null || last.Date < lateSince) ? "NoFollowUp"
                : status == PromiseStatus.Pending ? "Promised"
                : next is not null && (days > 0 || written) ? "Planned"
                : days > 0 ? "FollowedUp"
                : null;
            if (reason is null)
            {
                continue; // up to date, or written off with nothing planned
            }

            rows.Add(new CollectionRowDto(loan.Id, loan.Name!, loan.MemberId, loan.MemberName, phones.GetValueOrDefault(loan.MemberId), loan.BranchName,
                loan.LoanOfficerName, loan.Status.ToString(), days, overdue, written ? Math.Max(0m, (loan.WrittenOffAmount ?? 0m) - loan.RecoveredAmount)
                    : schedule.Sum(i => i.PrincipalLeft), written ? null : settings.Classify(days).ToString(), log.Count, last?.Date, last?.Kind.ToString(),
                last?.Outcome.ToString(), promise?.PromisedAmount, promise?.PromisedOn, status?.ToString(), next, reason,
                reason is "Broken" or "PromiseDue" or "NextDue" or "NoFollowUp"));
        }

        rows = [.. rows.OrderBy(r => r.Due ? 0 : 1).ThenBy(r => Array.IndexOf(Order, r.Reason)).ThenByDescending(r => r.DaysInArrears)
            .ThenBy(r => r.MemberName, StringComparer.Ordinal)];
        return new CollectionsDto(today, rows.Count, rows.Count(r => r.Due), rows.Sum(r => r.Overdue), rows.Count(r => r.Reason == "Broken"),
            rows.Count(r => r.Reason == "PromiseDue"), rows.Count(r => r.Reason == "NoFollowUp"), kept, rows);
    }

    private static Result<FollowUpDetails> Details(FollowUpBody b)
    {
        ArgumentNullException.ThrowIfNull(b);
        if (!Enum.TryParse<FollowUpKind>(b.Kind, true, out var kind) || !Enum.IsDefined(kind))
        {
            return Error.Validation("Say how the member was followed up: a call, a visit, a text message, a guarantor, the employer, a demand letter or other.");
        }

        if (!Enum.TryParse<FollowUpOutcome>(b.Outcome, true, out var outcome) || !Enum.IsDefined(outcome))
        {
            return Error.Validation("Say what came of it: reached, not reached, promised to pay, refused or disputed.");
        }

        return new FollowUpDetails(b.Date, kind, outcome, b.Contact, b.Notes, b.PromisedAmount, b.PromisedOn, b.NextActionOn);
    }

    /// <summary>How many days the oldest unpaid instalment is past due on <paramref name="on"/>, and what is overdue.</summary>
    private static (int Days, decimal Overdue) Arrears(IEnumerable<LoanInstallment> schedule, DateOnly on)
    {
        var late = schedule.Where(i => !i.Settled && i.DueOn < on).ToList();
        return late.Count == 0 ? (0, 0m) : (on.DayNumber - late.Min(i => i.DueOn).DayNumber, late.Sum(i => i.Left));
    }

    /// <summary>What each loan's member paid: repayments, and on a loan written off its recoveries; cancelled ones left out.</summary>
    private async Task<ILookup<Guid, (DateOnly Date, decimal Amount)>> PaymentsAsync(IReadOnlyCollection<Loan> loans, CancellationToken cancellationToken)
    {
        var ids = loans.Select(l => l.Id).ToList();
        var repayments = await repository.RepaymentsOfLoansAsync(ids, cancellationToken).ConfigureAwait(false);
        var written = loans.Where(l => l.Status == LoanStatus.WrittenOff).Select(l => l.Id).ToList();
        var recoveries = await repository.RecoveriesOfLoansAsync(written, cancellationToken).ConfigureAwait(false);
        return repayments.Where(r => r.DocStatus == DocStatus.Submitted).Select(r => (r.LoanId, r.PostingDate, r.Amount))
            .Concat(recoveries.Where(r => r.DocStatus == DocStatus.Submitted).Select(r => (r.LoanId, r.PostingDate, r.Amount)))
            .ToLookup(x => x.LoanId, x => (x.PostingDate, x.Amount));
    }

    private async Task<LoanFollowUpDto> DtoAsync(LoanFollowUp followUp, Loan loan, CancellationToken cancellationToken) =>
        ToDto(followUp, (await PaymentsAsync([loan], cancellationToken).ConfigureAwait(false))[loan.Id], Today);

    private static LoanFollowUpDto ToDto(LoanFollowUp f, IEnumerable<(DateOnly Date, decimal Amount)> payments, DateOnly today)
    {
        var paid = payments.ToList();
        return new(f.Id, f.LoanId, f.LoanNumber, f.MemberId, f.MemberName, f.BranchName, f.Date, f.Kind.ToString(), f.Outcome.ToString(), f.Contact, f.Notes,
            f.PromisedAmount, f.PromisedOn, f.Promise(paid, today)?.ToString(), f.PaidTowards(paid), f.NextActionOn, f.DaysLateThen, f.OverdueThen, f.CreatedBy,
            f.CreatedAt);
    }
}
