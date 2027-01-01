using Gebeta.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Application;

public sealed record PortfolioQuery(Guid CompanyId, DateOnly? AsOf, Guid? BranchId) : IQuery<PortfolioDto>;

/// <summary>The collection sheet: instalments falling due in the period and everything overdue before it, by branch and loan officer.</summary>
public sealed record DueQuery(Guid CompanyId, DateOnly From, DateOnly To, Guid? BranchId, Guid? LoanOfficerId) : IQuery<IReadOnlyList<DueRowDto>>;

public sealed record RunProvisionCommand(Guid CompanyId, DateOnly On) : ICommand<ProvisionRunDto>;

public sealed record CancelProvisionCommand(Guid Id) : ICommand<ProvisionRunDto>;

public sealed record ListProvisionRunsQuery(Guid CompanyId) : IQuery<IReadOnlyList<ProvisionRunDto>>;

/// <summary>
/// The loan book (docs/modules/savings-and-loans.md): every loan out on a date with its arrears and class, the portfolio at risk by branch, the provision the
/// classes require against what is booked, and the provision run that posts the difference.
/// </summary>
public sealed class PortfolioHandler(
    IMicrofinanceRepository repository,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IMicrofinanceNumbers numbers,
    IMicrofinanceUnitOfWork unitOfWork,
    ILedger ledger,
    TimeProvider clock)
    : MicrofinanceHandler(access, currentUser, numbers, unitOfWork, ledger, clock),
      IQueryHandler<PortfolioQuery, PortfolioDto>,
      IQueryHandler<DueQuery, IReadOnlyList<DueRowDto>>,
      ICommandHandler<RunProvisionCommand, ProvisionRunDto>,
      ICommandHandler<CancelProvisionCommand, ProvisionRunDto>,
      IQueryHandler<ListProvisionRunsQuery, IReadOnlyList<ProvisionRunDto>>
{
    public const string ProvisionPattern = "LLP-.FY.-.###";

    public async Task<Result<PortfolioDto>> Handle(PortfolioQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return await PortfolioAsync(query.CompanyId, query.AsOf ?? Today, query.BranchId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<DueRowDto>>> Handle(DueQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.To < query.From)
        {
            return Error.Validation("The period ends before it starts.");
        }

        var loans = (await repository.ListLoansAsync(query.CompanyId, null, LoanStatus.Active, query.BranchId, cancellationToken).ConfigureAwait(false))
            .Where(l => query.LoanOfficerId is null || l.LoanOfficerId == query.LoanOfficerId).ToList();
        var schedules = (await repository.InstallmentsOfLoansAsync(loans.Select(l => l.Id).ToList(), cancellationToken).ConfigureAwait(false)).ToLookup(i => i.LoanId);
        var phones = (await repository.MembersAsync(loans.Select(l => l.MemberId).Distinct().ToList(), cancellationToken).ConfigureAwait(false)).ToDictionary(m => m.Id, m => m.Phone);
        var today = Today;
        return loans
            .SelectMany(l => schedules[l.Id].Where(i => !i.Settled && i.DueOn <= query.To).Select(i => new DueRowDto(l.Id, l.Name!, l.MemberId, l.MemberName,
                phones.GetValueOrDefault(l.MemberId), l.BranchName, l.LoanOfficerName, i.Number, i.DueOn, i.PrincipalLeft, i.InterestLeft, i.Left,
                i.DueOn < today ? today.DayNumber - i.DueOn.DayNumber : 0, i.DueOn < today ? l.Penalties.On(i.Left, i.DueOn, today) : 0m)))
            .OrderBy(r => r.BranchName, StringComparer.Ordinal).ThenBy(r => r.LoanOfficerName, StringComparer.Ordinal).ThenBy(r => r.DueOn).ThenBy(r => r.MemberName, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Brings the provision to what the loans' classes require on the date. Runs go in date order; the latest can be cancelled.</summary>
    public async Task<Result<ProvisionRunDto>> Handle(RunProvisionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        if (command.On > Today)
        {
            return Error.Validation("The provision is made for a date that has come.");
        }

        var runs = (await repository.ListProvisionRunsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted).ToList();
        if (runs.Count > 0 && command.On < runs.Max(r => r.PostingDate))
        {
            return Error.Validation($"The provision was made on {runs.Max(r => r.PostingDate):yyyy-MM-dd}; a new one comes on or after that date.");
        }

        var settings = await repository.GetSettingsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(command.CompanyId);
        if (await UnknownAccountAsync(command.CompanyId, [settings.ProvisionAccountCode, settings.ProvisionExpenseAccountCode], cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        var portfolio = await PortfolioAsync(command.CompanyId, command.On, null, cancellationToken).ConfigureAwait(false);
        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        ProvisionRun run;
        try
        {
            run = ProvisionRun.Create(command.CompanyId, command.On, portfolio.Outstanding, portfolio.Required, portfolio.Booked);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        run.AssignName(await NextNumberAsync(command.CompanyId, run.DocumentType, ProvisionPattern, run.PostingDate, cancellationToken).ConfigureAwait(false));
        Stamp(run, created: true);
        repository.Add(run);
        PublishJournal(run.Id, run.Name!, run.DocumentType, run.CompanyId, run.PostingDate,
            $"Loan loss provision on {run.PostingDate:yyyy-MM-dd}: {portfolio.Required:N2} required on a portfolio of {portfolio.Outstanding:N2}, {portfolio.Booked:N2} booked",
            run.JournalLines(settings));
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(run);
    }

    public async Task<Result<ProvisionRunDto>> Handle(CancelProvisionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var run = await AccessibleAsync(repository.GetProvisionRunAsync(command.Id, cancellationToken), r => r.CompanyId, cancellationToken).ConfigureAwait(false);
        if (run is null)
        {
            return Error.NotFound("Provision run", command.Id);
        }

        var latest = (await repository.ListProvisionRunsAsync(run.CompanyId, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted)
            .OrderBy(r => r.PostingDate).ThenBy(r => r.CreatedAt).LastOrDefault();
        if (latest?.Id != run.Id)
        {
            return Error.Validation(latest is null ? $"{run.Name} is {run.DocStatus}." : $"Cancel the later provision {latest.Name} first.");
        }

        try
        {
            run.Cancel();
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(run);
        PublishReversal(run.Id);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(run);
    }

    public async Task<Result<IReadOnlyList<ProvisionRunDto>>> Handle(ListProvisionRunsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await repository.ListProvisionRunsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    private async Task<PortfolioDto> PortfolioAsync(Guid companyId, DateOnly asOf, Guid? branchId, CancellationToken cancellationToken)
    {
        var settings = await repository.GetSettingsAsync(companyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(companyId);
        var loans = (await repository.ListLoansAsync(companyId, null, null, branchId, cancellationToken).ConfigureAwait(false))
            .Where(l => l.DisbursedOn is { } paid && paid <= asOf && l.Status != LoanStatus.Cancelled && !(l.ClosedOn <= asOf) && !(l.WrittenOffOn <= asOf))
            .ToList();
        var ids = loans.Select(l => l.Id).ToList();
        var schedules = (await repository.InstallmentsOfLoansAsync(ids, cancellationToken).ConfigureAwait(false)).ToLookup(i => i.LoanId);
        var repayments = (await repository.RepaymentsOfLoansAsync(ids, cancellationToken).ConfigureAwait(false))
            .Where(r => r.DocStatus == DocStatus.Submitted && r.PostingDate <= asOf).ToLookup(r => r.LoanId);

        var rows = new List<PortfolioRowDto>();
        foreach (var loan in loans)
        {
            var position = LoanPosition.On(schedules[loan.Id].ToList(), repayments[loan.Id].SelectMany(r => r.Allocations), asOf);
            if (position.Outstanding <= 0m)
            {
                continue;
            }

            var loanClass = settings.Classify(position.DaysInArrears);
            var rate = settings.RateOf(loanClass);
            rows.Add(new PortfolioRowDto(loan.Id, loan.Name!, loan.MemberId, loan.MemberName, loan.BranchName, loan.LoanOfficerName, loan.ProductCode, loan.DisbursedOn!.Value,
                loan.Principal, position.Outstanding, position.PrincipalOverdue + position.InterestOverdue, position.DaysInArrears, loanClass.ToString(), rate,
                Text.Money(position.Outstanding * rate), loan.Reschedules));
        }

        rows = rows.OrderByDescending(r => r.DaysInArrears).ThenBy(r => r.Number, StringComparer.Ordinal).ToList();
        var starts = new Dictionary<LoanClass, int>
        {
            [LoanClass.Pass] = 0, [LoanClass.SpecialMention] = settings.SpecialMentionDays, [LoanClass.Substandard] = settings.SubstandardDays,
            [LoanClass.Doubtful] = settings.DoubtfulDays, [LoanClass.Loss] = settings.LossDays,
        };
        var classes = Enum.GetValues<LoanClass>().Select(c =>
        {
            var inClass = rows.Where(r => r.Classification == c.ToString()).ToList();
            return new PortfolioClassDto(c.ToString(), starts[c], inClass.Count, inClass.Sum(r => r.Outstanding), settings.RateOf(c), inClass.Sum(r => r.Provision));
        }).ToList();
        var atRisk = rows.Where(r => r.DaysInArrears >= 30).ToList();
        var branches = loans.GroupBy(l => (l.BranchId, l.BranchName)).Select(g =>
        {
            var inBranch = rows.Where(r => g.Any(l => l.Id == r.LoanId)).ToList();
            var outstanding = inBranch.Sum(r => r.Outstanding);
            var risk = inBranch.Where(r => r.DaysInArrears >= 30).Sum(r => r.Outstanding);
            return new PortfolioBranchDto(g.Key.BranchId, g.Key.BranchName, inBranch.Count, outstanding, risk, outstanding == 0m ? 0m : Math.Round(risk / outstanding, 4),
                inBranch.Sum(r => r.Provision));
        }).Where(b => b.Loans > 0).OrderBy(b => b.BranchName, StringComparer.Ordinal).ToList();

        var total = rows.Sum(r => r.Outstanding);
        var required = rows.Sum(r => r.Provision);
        var (booked, writtenOff) = await repository.BookedProvisionAsync(companyId, asOf, cancellationToken).ConfigureAwait(false);
        var net = booked - writtenOff;
        var recovered = await repository.RecoveredAsync(companyId, asOf, cancellationToken).ConfigureAwait(false);
        return new PortfolioDto(asOf, rows, classes, branches, rows.Count, total, atRisk.Sum(r => r.Outstanding),
            total == 0m ? 0m : Math.Round(atRisk.Sum(r => r.Outstanding) / total, 4), required, net, branchId is null ? required - net : 0m, writtenOff,
            rows.Where(r => r.Reschedules > 0).Sum(r => r.Outstanding), recovered);
    }

    private static ProvisionRunDto ToDto(ProvisionRun r) =>
        new(r.Id, r.Name, r.PostingDate, r.Portfolio, r.Required, r.BookedBefore, r.Adjustment, r.DocStatus.ToString());
}
