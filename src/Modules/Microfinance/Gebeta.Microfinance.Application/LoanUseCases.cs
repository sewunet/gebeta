using Gebeta.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Application;

public sealed record GuarantorInput(Guid MemberId, decimal? Amount);

/// <param name="AnnualRate">Left out: the product's rate.</param>
/// <param name="LoanOfficerId">The employee who follows the loan up, for the collection sheet.</param>
/// <param name="AmendedFromId">A cancelled loan this application replaces.</param>
/// <param name="Frequency">Left out: the product's (monthly, fortnightly or weekly).</param>
public sealed record ApplyLoanCommand(Guid MemberId, Guid ProductId, DateOnly AppliedOn, decimal Principal, int TermMonths, decimal? AnnualRate, string Purpose,
    Guid? LoanOfficerId, IReadOnlyList<GuarantorInput>? Guarantors, Guid? AmendedFromId = null, RepaymentFrequency? Frequency = null) : ICommand<LoanDto>;

public sealed record UpdateLoanCommand(Guid Id, ApplyLoanCommand Body) : ICommand<LoanDto>;

public sealed record DeleteLoanCommand(Guid Id) : ICommand<LoanDto>;

/// <param name="MonthlyIncome">The member's income a month (salary, business), as the appraiser found it.</param>
/// <param name="OtherObligations">Their payments a month outside this institution: rent, loans elsewhere, an iqub share.</param>
/// <param name="RecommendedAmount">Left out: the requested amount, or the most the member may borrow when that is less.</param>
/// <param name="On">Left out: today. An appraisal made on paper is entered with its own date, never in the future.</param>
public sealed record AppraiseLoanCommand(Guid Id, decimal MonthlyIncome, decimal OtherObligations, decimal? RecommendedAmount, string? Notes, DateOnly? On = null)
    : ICommand<LoanDto>;

/// <summary>What an appraisal would work out, for the form to show before it is recorded. <paramref name="Amount"/> left out: the requested amount.</summary>
/// <summary>Whether the member may borrow from the product: each check, passed or not. <paramref name="LoanId"/>: the application itself, left out of the member's loans.</summary>
public sealed record LoanEligibilityQuery(Guid MemberId, Guid ProductId, DateOnly? On = null, Guid? LoanId = null) : IQuery<EligibilityDto>;

public sealed record PreviewAppraisalQuery(Guid Id, decimal MonthlyIncome, decimal OtherObligations, decimal? Amount) : IQuery<AppraisalPreviewDto>;

/// <param name="Amount">Left out: the amount the appraisal recommends (or the requested amount when there is none); never more.</param>
/// <param name="AnnualRate">Left out: the rate applied for.</param>
/// <param name="CommitteeReference">The credit committee's resolution; needed from the settings' threshold.</param>
/// <param name="On">Left out: today; the committee's meeting when it is entered afterwards, never in the future.</param>
public sealed record ApproveLoanCommand(Guid Id, decimal? Amount = null, decimal? AnnualRate = null, string? CommitteeReference = null, string? Note = null,
    DateOnly? On = null) : ICommand<LoanDto>;

public sealed record RejectLoanCommand(Guid Id, string Reason, DateOnly? On = null) : ICommand<LoanDto>;

/// <param name="Reference">The agreement's number, if the institution numbers them.</param>
public sealed record RecordLoanAgreementCommand(Guid Id, DateOnly SignedOn, string? Reference) : ICommand<LoanDto>;

/// <param name="FromAccountCode">The cash or bank account it is paid out of; cash on hand when not given.</param>
/// <param name="FirstRepaymentOn">Left out: a month after the payout.</param>
public sealed record DisburseLoanCommand(Guid Id, DateOnly On, string? FromAccountCode, DateOnly? FirstRepaymentOn) : ICommand<LoanDto>;

public sealed record CancelLoanCommand(Guid Id) : ICommand<LoanDto>;

public sealed record RepayLoanCommand(Guid LoanId, DateOnly On, decimal Amount, string? CashAccountCode, string? Reference) : ICommand<LoanRepaymentDto>;

public sealed record CancelRepaymentCommand(Guid Id) : ICommand<LoanRepaymentDto>;

/// <param name="Reference">The board or credit committee decision that writes it off.</param>
public sealed record WriteOffLoanCommand(Guid Id, DateOnly On, string Reference) : ICommand<LoanDto>;

public sealed record GetLoanQuery(Guid Id) : IQuery<LoanDto>;

public sealed record ListLoansQuery(Guid CompanyId, Guid? MemberId, string? Status, Guid? BranchId) : IQuery<IReadOnlyList<LoanDto>>;

public sealed record ListRepaymentsQuery(Guid CompanyId, DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<LoanRepaymentDto>>;

/// <summary>
/// Loans (docs/modules/savings-and-loans.md): the application as a draft (edited, deleted), approval with the savings and guarantor checks, the payout that
/// fixes the schedule and posts the loan less its fee, repayments allocated to the schedule, cancellation and amendment, and write-off.
/// </summary>
public sealed class LoansHandler(
    IMicrofinanceRepository repository,
    IEmployeeDirectory employees,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IMicrofinanceNumbers numbers,
    IMicrofinanceUnitOfWork unitOfWork,
    ILedger ledger,
    TimeProvider clock)
    : MicrofinanceHandler(access, currentUser, numbers, unitOfWork, ledger, clock),
      ICommandHandler<ApplyLoanCommand, LoanDto>,
      ICommandHandler<UpdateLoanCommand, LoanDto>,
      ICommandHandler<DeleteLoanCommand, LoanDto>,
      ICommandHandler<AppraiseLoanCommand, LoanDto>,
      IQueryHandler<PreviewAppraisalQuery, AppraisalPreviewDto>, IQueryHandler<LoanEligibilityQuery, EligibilityDto>,
      ICommandHandler<ApproveLoanCommand, LoanDto>,
      ICommandHandler<RejectLoanCommand, LoanDto>,
      ICommandHandler<RecordLoanAgreementCommand, LoanDto>,
      ICommandHandler<DisburseLoanCommand, LoanDto>,
      ICommandHandler<CancelLoanCommand, LoanDto>,
      ICommandHandler<RepayLoanCommand, LoanRepaymentDto>,
      ICommandHandler<CancelRepaymentCommand, LoanRepaymentDto>,
      ICommandHandler<WriteOffLoanCommand, LoanDto>,
      IQueryHandler<GetLoanQuery, LoanDto>,
      IQueryHandler<ListLoansQuery, IReadOnlyList<LoanDto>>,
      IQueryHandler<ListRepaymentsQuery, IReadOnlyList<LoanRepaymentDto>>
{
    public const string LoanPattern = "LN-.FY.-.#####";
    public const string RepaymentPattern = "LRP-.FY.-.######";

    public async Task<Result<LoanDto>> Handle(ApplyLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var (loan, guarantors) = built.Value;
        if (command.AmendedFromId is { } amends)
        {
            var cancelled = await AccessibleAsync(repository.GetLoanAsync(amends, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
            if (cancelled is null || cancelled.CompanyId != loan.CompanyId)
            {
                return Error.NotFound("Loan", amends);
            }

            if (await UnitOfWork.AmendmentOfAsync<Loan>(amends, cancellationToken).ConfigureAwait(false) is { } already)
            {
                return Error.Validation($"{cancelled.Name} is already replaced by {already.Number}; amend that one instead.");
            }

            try
            {
                loan.MarkAsAmendmentOf(cancelled);
            }
            catch (DomainException ex)
            {
                return Refused(ex);
            }
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        loan.AssignName(await NextNumberAsync(loan.CompanyId, loan.DocumentType, LoanPattern, loan.PostingDate, cancellationToken).ConfigureAwait(false));
        Stamp(loan, created: true);
        repository.Add(loan);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await repository.ReplaceGuarantorsAsync(loan.Id, guarantors.Select(g => Rebind(g, loan)).ToList(), cancellationToken).ConfigureAwait(false);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await LoanDtoAsync(loan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LoanDto>> Handle(UpdateLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(repository.GetLoanAsync(command.Id, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Loan", command.Id);
        }

        if (draft.DocStatus != DocStatus.Draft)
        {
            return Error.Validation($"{draft.Name} is {draft.Status}: only an application not yet approved is edited. Cancel it and amend it instead.");
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, cancellationToken, draft.Id).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (built.Value.Loan.CompanyId != draft.CompanyId)
        {
            return Error.Validation("A loan stays with its company.");
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            UnitOfWork.ReplaceDraft(draft, built.Value.Loan);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(draft);
        await repository.ReplaceGuarantorsAsync(draft.Id, built.Value.Guarantors.Select(g => Rebind(g, draft)).ToList(), cancellationToken).ConfigureAwait(false);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await LoanDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LoanDto>> Handle(DeleteLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(repository.GetLoanAsync(command.Id, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Loan", command.Id);
        }

        var shown = await LoanDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            UnitOfWork.DeleteDraft(draft);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        await repository.ReplaceGuarantorsAsync(draft.Id, [], cancellationToken).ConfigureAwait(false);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return shown;
    }

    /// <summary>
    /// Records the appraisal of an application not yet decided: the member's income and other obligations, the instalments of their other loans here, the
    /// debt-service ratio and the most they may borrow under the product's limits, and the amount recommended.
    /// </summary>
    public async Task<Result<LoanDto>> Handle(AppraiseLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loan = await AccessibleAsync(repository.GetLoanAsync(command.Id, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", command.Id);
        }

        var product = (await repository.GetLoanProductAsync(loan.ProductId, cancellationToken).ConfigureAwait(false))!;
        var (existing, _) = await OtherLoansAsync(loan, cancellationToken).ConfigureAwait(false);
        var compulsory = await CompulsorySavingsAsync(loan, cancellationToken).ConfigureAwait(false);
        try
        {
            if (command.On > Today)
            {
                return Error.Validation("An appraisal cannot be dated in the future.");
            }

            var figures = LoanAppraisal.Work(loan, product, command.MonthlyIncome, command.OtherObligations, existing, compulsory, command.RecommendedAmount ?? loan.RequestedAmount);
            loan.Appraise(figures, product, command.RecommendedAmount, command.Notes, CurrentUser.Username, command.On ?? Today);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(loan);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await LoanDtoAsync(loan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<AppraisalPreviewDto>> Handle(PreviewAppraisalQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var loan = await AccessibleAsync(repository.GetLoanAsync(query.Id, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", query.Id);
        }

        var product = (await repository.GetLoanProductAsync(loan.ProductId, cancellationToken).ConfigureAwait(false))!;
        var (existing, others) = await OtherLoansAsync(loan, cancellationToken).ConfigureAwait(false);
        var compulsory = await CompulsorySavingsAsync(loan, cancellationToken).ConfigureAwait(false);
        try
        {
            var f = LoanAppraisal.Work(loan, product, query.MonthlyIncome, query.OtherObligations, existing, compulsory, query.Amount ?? loan.RequestedAmount);
            return new AppraisalPreviewDto(f.MonthlyIncome, f.OtherObligations, f.ExistingInstalments, f.Amount, f.ProposedInstalment, f.DebtServiceRatio, f.MaxDebtServiceRatio,
                f.AffordableInstalment, f.MaxByAffordability, f.MaxBySavings, f.MaxByProduct, f.MaxEligible, f.CompulsorySavings, others);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }
    }

    /// <summary>
    /// The credit committee's approval, under the settings' rules: appraised first, by someone other than who entered or appraised it, for at most the amount
    /// recommended, with the committee's resolution from the threshold; the member is active, their compulsory savings cover the product's share of the amount
    /// approved, and the guarantors are enough.
    /// </summary>
    public async Task<Result<LoanDto>> Handle(ApproveLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loan = await AccessibleAsync(repository.GetLoanAsync(command.Id, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", command.Id);
        }

        var member = (await repository.GetMemberAsync(loan.MemberId, cancellationToken).ConfigureAwait(false))!;
        var product = (await repository.GetLoanProductAsync(loan.ProductId, cancellationToken).ConfigureAwait(false))!;
        var settings = await SettingsAsync(loan.CompanyId, cancellationToken).ConfigureAwait(false);
        var guarantors = await repository.GuarantorsAsync(loan.Id, cancellationToken).ConfigureAwait(false);
        var guarantorMembers = await repository.MembersAsync(guarantors.Select(g => g.MemberId).ToList(), cancellationToken).ConfigureAwait(false);
        var compulsory = await CompulsorySavingsAsync(loan, cancellationToken).ConfigureAwait(false);
        var eligibility = await EligibilityAsync(member, product, settings, loan.Id, loan.PostingDate, cancellationToken).ConfigureAwait(false);
        try
        {
            member.EnsureActive();
            LoanEligibility.Ensure(eligibility); // the member may have fallen behind on another loan since applying
            loan.Decide(settings.ApprovalRules, product, CurrentUser.Username, command.Amount, command.AnnualRate, command.CommitteeReference);
            loan.CheckForApproval(product, compulsory, guarantors, guarantorMembers);
            if (command.On > Today)
            {
                return Error.Validation("A loan cannot be approved on a future date.");
            }

            loan.Approve(CurrentUser.Username, command.On ?? Today, command.Note);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(loan);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await LoanDtoAsync(loan, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Turns down an application not yet decided, with the reason; it can be amended and applied for again under a new number.</summary>
    public async Task<Result<LoanDto>> Handle(RejectLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loan = await AccessibleAsync(repository.GetLoanAsync(command.Id, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", command.Id);
        }

        try
        {
            if (command.On > Today)
            {
                return Error.Validation("An application cannot be rejected on a future date.");
            }

            loan.Reject(command.Reason, CurrentUser.Username, command.On ?? Today);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(loan);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await LoanDtoAsync(loan, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The loan agreement signed by the member (and the guarantors) on an approved loan, before it is paid out.</summary>
    public async Task<Result<LoanDto>> Handle(RecordLoanAgreementCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loan = await AccessibleAsync(repository.GetLoanAsync(command.Id, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", command.Id);
        }

        try
        {
            loan.AgreementSigned(command.SignedOn, command.Reference, CurrentUser.Username, Today);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(loan);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await LoanDtoAsync(loan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LoanDto>> Handle(DisburseLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loan = await AccessibleAsync(repository.GetLoanAsync(command.Id, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", command.Id);
        }

        if (command.On > Today)
        {
            return Error.Validation("A loan cannot be paid out on a future date.");
        }

        var settings = await SettingsAsync(loan.CompanyId, cancellationToken).ConfigureAwait(false);
        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<LoanInstallment> schedule;
        try
        {
            schedule = loan.Disburse(command.On, command.FromAccountCode, command.FirstRepaymentOn, settings.RequireSignedAgreement);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        if (await UnknownAccountAsync(loan.CompanyId, loan.DisbursementLines().Select(l => l.AccountCode).Distinct().ToList(), cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        Stamp(loan);
        repository.Add(schedule);
        PublishJournal(loan.Id, loan.Name!, "Loan Disbursement", loan.CompanyId, command.On,
            $"{loan.ProductCode} loan {loan.Name} to {loan.MemberName} ({loan.MemberNumber}), {loan.TermMonths} months at {loan.AnnualRate:P2}, fee {loan.ServiceFee:N2}",
            loan.DisbursementLines());
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await LoanDtoAsync(loan, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>An approved loan, or one paid out with nothing repaid: cancelled, its schedule dropped and its payout reversed; amended with a new number.</summary>
    public async Task<Result<LoanDto>> Handle(CancelLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loan = await AccessibleAsync(repository.GetLoanAsync(command.Id, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", command.Id);
        }

        var repayments = (await repository.RepaymentsAsync(loan.Id, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted).ToList();
        if (repayments.Any(r => !r.TakenOn))
        {
            return Error.Validation($"{loan.Name} has repayments: cancel them first.");
        }

        if (loan.Reschedules > 0)
        {
            return Error.Validation($"{loan.Name} was rescheduled; it stands as it is.");
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        bool paidOut;
        try
        {
            // A loan taken on goes with the past repayments entered with it; they had no journal of their own.
            foreach (var history in repayments)
            {
                var tracked = (await repository.GetRepaymentAsync(history.Id, cancellationToken).ConfigureAwait(false))!;
                loan.RepaymentCancelled(tracked);
                tracked.Cancel();
                Stamp(tracked);
            }

            paidOut = loan.CancelLoan();
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(loan);
        if (paidOut)
        {
            await repository.RemoveInstallmentsAsync(loan.Id, cancellationToken).ConfigureAwait(false);
            PublishReversal(loan.Id);
        }

        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await LoanDtoAsync(loan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LoanRepaymentDto>> Handle(RepayLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loan = await AccessibleAsync(repository.GetLoanAsync(command.LoanId, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", command.LoanId);
        }

        if (command.On > Today)
        {
            return Error.Validation("A repayment cannot be dated in the future.");
        }

        var previous = (await repository.RepaymentsAsync(loan.Id, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted).ToList();
        if (previous.Count > 0 && command.On < previous.Max(r => r.PostingDate))
        {
            return Error.Validation($"{loan.Name} has a repayment on {previous.Max(r => r.PostingDate):yyyy-MM-dd}; enter repayments in date order.");
        }

        if (loan.RescheduledOn is { } rescheduled && command.On < rescheduled)
        {
            return Error.Validation($"{loan.Name} was rescheduled on {rescheduled:yyyy-MM-dd}; date the repayment on or after that.");
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var schedule = await repository.InstallmentsAsync(loan.Id, cancellationToken).ConfigureAwait(false);
        LoanRepayment repayment;
        try
        {
            repayment = LoanRepayment.Make(loan, schedule, command.On, command.Amount, command.CashAccountCode, command.Reference);
            loan.Repaid(repayment);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        if (await UnknownAccountAsync(loan.CompanyId, [repayment.CashAccountCode], cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        repayment.AssignName(await NextNumberAsync(loan.CompanyId, repayment.DocumentType, RepaymentPattern, repayment.PostingDate, cancellationToken).ConfigureAwait(false));
        Stamp(repayment, created: true);
        Stamp(loan);
        repository.Add(repayment);
        PublishJournal(repayment.Id, repayment.Name!, repayment.DocumentType, loan.CompanyId, repayment.PostingDate,
            $"Repayment of {loan.Name}, {loan.MemberName}: principal {repayment.Principal:N2}, interest {repayment.Interest:N2}{(repayment.Penalty > 0m ? $", penalty {repayment.Penalty:N2}" : string.Empty)}{(repayment.Reference is { } r ? ", " + r : string.Empty)}",
            repayment.JournalLines(loan));
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(repayment);
    }

    /// <summary>Only a loan's latest repayment is cancelled: its allocation comes off the schedule and its journal is reversed.</summary>
    public async Task<Result<LoanRepaymentDto>> Handle(CancelRepaymentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var repayment = await AccessibleAsync(repository.GetRepaymentAsync(command.Id, cancellationToken), r => r.CompanyId, cancellationToken).ConfigureAwait(false);
        if (repayment is null)
        {
            return Error.NotFound("Loan repayment", command.Id);
        }

        var latest = (await repository.RepaymentsAsync(repayment.LoanId, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted)
            .OrderBy(r => r.PostingDate).ThenBy(r => r.CreatedAt).LastOrDefault();
        if (latest?.Id != repayment.Id)
        {
            return Error.Validation(latest is null ? $"{repayment.Name} is {repayment.DocStatus}." : $"Cancel the later repayment {latest.Name} first.");
        }

        var loan = (await repository.GetLoanAsync(repayment.LoanId, cancellationToken).ConfigureAwait(false))!;
        if (repayment.TakenOn)
        {
            return Error.Validation($"{repayment.Name} came with {loan.Name} from the old system; cancel the loan taken on to correct it.");
        }

        if (repayment.ScheduleVersion != loan.Reschedules)
        {
            return Error.Validation($"{loan.Name} was rescheduled after {repayment.Name}; the repayment stays.");
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var schedule = await repository.InstallmentsAsync(loan.Id, cancellationToken).ConfigureAwait(false);
        try
        {
            loan.RepaymentCancelled(repayment);
            repayment.Cancel();
            LoanSchedule.Undo(schedule, repayment.Allocations);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(repayment);
        Stamp(loan);
        PublishReversal(repayment.Id);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(repayment);
    }

    public async Task<Result<LoanDto>> Handle(WriteOffLoanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loan = await AccessibleAsync(repository.GetLoanAsync(command.Id, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        if (loan is null)
        {
            return Error.NotFound("Loan", command.Id);
        }

        var settings = await repository.GetSettingsAsync(loan.CompanyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(loan.CompanyId);
        var schedule = await repository.InstallmentsAsync(loan.Id, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<JournalLine> lines;
        try
        {
            lines = loan.WriteOff(command.On, LoanSchedule.Arrears(schedule, command.On).Days, command.Reference, settings.ProvisionAccountCode);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        if (await UnknownAccountAsync(loan.CompanyId, [settings.ProvisionAccountCode], cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        Stamp(loan);
        PublishJournal(loan.WriteOffId!.Value, loan.Name!, "Loan Write-off", loan.CompanyId, command.On,
            $"{loan.Name} of {loan.MemberName} written off against the provision ({loan.WriteOffReference})", lines);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await LoanDtoAsync(loan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<LoanDto>> Handle(GetLoanQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var loan = await AccessibleAsync(repository.GetLoanAsync(query.Id, cancellationToken), l => l.CompanyId, cancellationToken).ConfigureAwait(false);
        return loan is null ? Error.NotFound("Loan", query.Id) : await LoanDtoAsync(loan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<LoanDto>>> Handle(ListLoansQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        LoanStatus? status = Enum.TryParse<LoanStatus>(query.Status, true, out var s) ? s : null;
        var loans = await repository.ListLoansAsync(query.CompanyId, query.MemberId, status, query.BranchId, cancellationToken).ConfigureAwait(false);
        var schedules = (await repository.InstallmentsOfLoansAsync(loans.Where(l => l.Status == LoanStatus.Active).Select(l => l.Id).ToList(), cancellationToken)
            .ConfigureAwait(false)).ToLookup(i => i.LoanId);
        var settings = await repository.GetSettingsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(query.CompanyId);
        return loans.Select(l => ToDto(l, [], schedules[l.Id].OrderBy(i => i.Number).ToList(), [], [], settings, Today, null, null, summary: true)).ToList();
    }

    public async Task<Result<IReadOnlyList<LoanRepaymentDto>>> Handle(ListRepaymentsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await repository.ListRepaymentsAsync(query.CompanyId, query.From, query.To, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    private async Task<Result<(Loan Loan, IReadOnlyList<LoanGuarantor> Guarantors)>> BuildAsync(ApplyLoanCommand c, CancellationToken cancellationToken, Guid? editing = null)
    {
        var member = await AccessibleAsync(repository.GetMemberAsync(c.MemberId, cancellationToken), m => m.CompanyId, cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return Error.NotFound("Member", c.MemberId);
        }

        var product = await repository.GetLoanProductAsync(c.ProductId, cancellationToken).ConfigureAwait(false);
        if (product is null || product.CompanyId != member.CompanyId)
        {
            return Error.NotFound("Loan product", c.ProductId);
        }

        string? officer = null;
        if (c.LoanOfficerId is { } officerId)
        {
            var employee = await employees.GetAsync(officerId, cancellationToken).ConfigureAwait(false);
            if (employee is null || employee.CompanyId != member.CompanyId)
            {
                return Error.Validation("Choose a loan officer who is an employee of this company.");
            }

            officer = employee.FullName;
        }

        var inputs = c.Guarantors ?? [];
        if (inputs.Select(g => g.MemberId).Distinct().Count() != inputs.Count)
        {
            return Error.Validation("Name each guarantor once.");
        }

        var guarantorMembers = await repository.MembersAsync(inputs.Select(g => g.MemberId).ToList(), cancellationToken).ConfigureAwait(false);
        try
        {
            var loan = Loan.Apply(member, product, c.AppliedOn, c.Principal, c.TermMonths, c.AnnualRate, c.Purpose, c.LoanOfficerId, officer, c.Frequency);
            var settings = await SettingsAsync(member.CompanyId, cancellationToken).ConfigureAwait(false);
            LoanEligibility.Ensure(await EligibilityAsync(member, product, settings, editing, c.AppliedOn, cancellationToken).ConfigureAwait(false));
            var guarantors = inputs.Select(g => LoanGuarantor.For(loan, guarantorMembers.SingleOrDefault(m => m.Id == g.MemberId)
                ?? throw new DomainException("microfinance.guarantor", "Choose guarantors who are members."), g.Amount)).ToList();
            return (loan, guarantors);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }
    }

    public async Task<Result<EligibilityDto>> Handle(LoanEligibilityQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var member = await AccessibleAsync(repository.GetMemberAsync(query.MemberId, cancellationToken), m => m.CompanyId, cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return Error.NotFound("Member", query.MemberId);
        }

        var product = await repository.GetLoanProductAsync(query.ProductId, cancellationToken).ConfigureAwait(false);
        if (product is null || product.CompanyId != member.CompanyId)
        {
            return Error.NotFound("Loan product", query.ProductId);
        }

        var on = query.On ?? Today;
        var settings = await SettingsAsync(member.CompanyId, cancellationToken).ConfigureAwait(false);
        var checks = await EligibilityAsync(member, product, settings, query.LoanId, on, cancellationToken).ConfigureAwait(false);
        return new EligibilityDto(member.Id, product.Id, on, checks.All(x => x.Passed), checks.Select(x => new EligibilityCheckDto(x.Code, x.Passed, x.Message)).ToList());
    }

    /// <summary>The checks on the member borrowing from the product: membership and age on <paramref name="on"/>, their other loans as they stand today.</summary>
    private async Task<IReadOnlyList<EligibilityCheck>> EligibilityAsync(Member member, LoanProduct product, MicrofinanceSettings settings, Guid? except, DateOnly on,
        CancellationToken cancellationToken)
    {
        var open = await repository.OpenLoansOfMemberAsync(member.Id, cancellationToken).ConfigureAwait(false);
        var schedules = (await repository.InstallmentsOfLoansAsync(open.Where(l => l.Status == LoanStatus.Active).Select(l => l.Id).ToList(), cancellationToken)
            .ConfigureAwait(false)).ToLookup(i => i.LoanId);
        return LoanEligibility.Check(member, product, settings.EligibilityRules, settings.MinimumShares, LoanEligibility.Standing(open, schedules, except, Today), on);
    }

    private async Task<MicrofinanceSettings> SettingsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await repository.GetSettingsAsync(companyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(companyId);

    /// <summary>The borrower's compulsory savings in open accounts.</summary>
    private async Task<decimal> CompulsorySavingsAsync(Loan loan, CancellationToken cancellationToken) =>
        (await repository.ListAccountsAsync(loan.CompanyId, loan.MemberId, null, null, SavingsAccountStatus.Open, cancellationToken).ConfigureAwait(false))
            .Where(a => a.Kind == SavingsKind.Compulsory).Sum(a => a.Balance);

    /// <summary>
    /// The member's other loans that take part of their income: those paid out, at their next instalment not yet paid, and those approved and waiting to be
    /// paid out, at the instalment their schedule will have; each as a monthly amount.
    /// </summary>
    private async Task<(decimal Total, IReadOnlyList<ExistingLoanDto> Loans)> OtherLoansAsync(Loan loan, CancellationToken cancellationToken)
    {
        var others = (await repository.OpenLoansOfMemberAsync(loan.MemberId, cancellationToken).ConfigureAwait(false))
            .Where(l => l.Id != loan.Id && l.Status is LoanStatus.Active or LoanStatus.Approved).OrderBy(l => l.PostingDate).ToList();
        var schedules = (await repository.InstallmentsOfLoansAsync(others.Where(l => l.Status == LoanStatus.Active).Select(l => l.Id).ToList(), cancellationToken)
            .ConfigureAwait(false)).ToLookup(i => i.LoanId);
        var rows = others.Select(o =>
        {
            var next = schedules[o.Id].Where(i => !i.Settled).OrderBy(i => i.Number).FirstOrDefault();
            var instalment = o.Status == LoanStatus.Active ? (next is null ? 0m : next.Principal + next.Interest) : LoanAppraisal.FirstInstalment(o, o.Principal);
            return new ExistingLoanDto(o.Id, o.Name, o.ProductCode, o.Status.ToString(), o.Status == LoanStatus.Active ? o.Outstanding : o.Principal,
                LoanAppraisal.Monthly(instalment, o.Frequency));
        }).ToList();
        return (rows.Sum(r => r.MonthlyInstalment), rows);
    }

    /// <summary>Guarantors checked against a rebuilt loan belong to the one that is kept.</summary>
    private static LoanGuarantor Rebind(LoanGuarantor g, Loan loan) => LoanGuarantor.ForLoan(loan.Id, g);

    private Task<LoanDto> LoanDtoAsync(Loan loan, CancellationToken cancellationToken) => LoanView(repository, UnitOfWork, loan, Today, cancellationToken);

    /// <summary>A loan with its guarantors, schedule, repayments and recoveries, as the loan page shows it.</summary>
    internal static async Task<LoanDto> LoanView(IMicrofinanceRepository repository, IMicrofinanceUnitOfWork unitOfWork, Loan loan, DateOnly today, CancellationToken cancellationToken)
    {
        var guarantors = await repository.GuarantorsAsync(loan.Id, cancellationToken).ConfigureAwait(false);
        var schedule = await repository.InstallmentsAsync(loan.Id, cancellationToken).ConfigureAwait(false);
        var repayments = await repository.RepaymentsAsync(loan.Id, cancellationToken).ConfigureAwait(false);
        var recoveries = await repository.RecoveriesAsync(loan.Id, cancellationToken).ConfigureAwait(false);
        var settings = await repository.GetSettingsAsync(loan.CompanyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(loan.CompanyId);
        var from = loan.AmendedFromId is { } id ? await unitOfWork.DocumentAsync<Loan>(id, cancellationToken).ConfigureAwait(false) : null;
        var by = loan.DocStatus == DocStatus.Cancelled ? await unitOfWork.AmendmentOfAsync<Loan>(loan.Id, cancellationToken).ConfigureAwait(false) : null;
        return ToDto(loan, guarantors, schedule, repayments, recoveries, settings, today, from, by, summary: false);
    }

    internal static LoanDto ToDto(Loan l, IReadOnlyList<LoanGuarantor> guarantors, IReadOnlyList<LoanInstallment> schedule, IReadOnlyList<LoanRepayment> repayments,
        IReadOnlyList<LoanRecovery> recoveries, MicrofinanceSettings settings, DateOnly today, DocumentLink? amendedFrom, DocumentLink? amendedBy, bool summary)
    {
        var active = l.Status == LoanStatus.Active;
        var (days, principalOverdue, interestOverdue) = active ? LoanSchedule.Arrears(schedule, today) : (0, 0m, 0m);
        var shown = schedule.Count > 0 || summary || l.Status is LoanStatus.Cancelled
            ? schedule
            : LoanSchedule.Build(l.Id, l.Principal, l.AnnualRate, l.TermMonths, l.Method, l.FirstRepaymentOn ?? LoanSchedule.DefaultFirst(l.PostingDate, l.Frequency), l.Frequency);
        var balance = shown.Sum(i => i.Principal);
        var rows = new List<LoanInstallmentDto>();
        if (!summary)
        {
            var current = shown.Where(i => i.DueOn >= today).OrderBy(i => i.Number).FirstOrDefault();
            foreach (var i in shown.OrderBy(i => i.Number))
            {
                balance -= i.Principal;
                var status = i.Settled ? "Paid" : i.DueOn < today ? "Overdue" : i == current ? "Due" : "Upcoming";
                rows.Add(new LoanInstallmentDto(i.Number, i.DueOn, i.Principal, i.Interest, i.Principal + i.Interest, i.PrincipalPaid, i.InterestPaid, i.InterestWaived, i.Left,
                    balance, status, i.PenaltyPaid));
            }
        }

        return new LoanDto(l.Id, l.Name, l.CompanyId, l.MemberId, l.MemberNumber, l.MemberName, l.ProductId, l.ProductCode, l.BranchId, l.BranchName, l.LoanOfficerId,
            l.LoanOfficerName, l.PostingDate, l.Principal, l.AnnualRate, l.Method.ToString(), l.TermMonths, l.Purpose, l.ServiceFee, l.Status.ToString(), l.DocStatus.ToString(),
            l.ApprovedBy, l.DisbursedOn, l.FirstRepaymentOn, l.DisbursedFromAccountCode, l.PrincipalRepaid, l.InterestRepaid, l.Outstanding, days,
            principalOverdue + interestOverdue, active ? settings.Classify(days).ToString() : null,
            active && schedule.Count > 0 ? LoanSchedule.PayoffAmount(schedule, today, l.Penalties) : null, l.ClosedOn, l.WrittenOffOn, l.WrittenOffAmount, l.WriteOffReference,
            guarantors.Select(g => new LoanGuarantorDto(g.MemberId, g.MemberNumber, g.MemberName, g.Amount)).ToList(), rows,
            repayments.Select(ToDto).ToList(), l.AmendedFromId, amendedFrom?.Number, amendedBy?.Id, amendedBy?.Number, l.Frequency.ToString(),
            shown.Count > 0 ? shown.Count : LoanSchedule.Instalments(l.TermMonths, l.Frequency), l.PenaltyRate, l.PenaltyGraceDays, l.PenaltyRepaid,
            active ? LoanSchedule.PenaltyDue(schedule, today, l.Penalties) : 0m, l.CapitalisedInterest, l.Reschedules, l.RescheduledOn, l.RescheduleReason,
            l.RecoveredAmount, l.TakenOn, l.TakeOnReference, l.TakenOnOn, recoveries.Select(ToDto).ToList(), l.RequestedAmount,
            l.AppraisedOn is { } appraised
                ? new LoanAppraisalDto(l.MonthlyIncome ?? 0m, l.OtherObligations ?? 0m, l.ExistingInstalments ?? 0m, l.DebtServiceRatio ?? 0m, l.MaxEligibleAmount ?? 0m,
                    l.RecommendedAmount ?? l.RequestedAmount, l.AppraisalNotes, l.AppraisedBy, appraised)
                : null,
            l.ApprovedOn, l.CommitteeReference, l.ApprovalNote, l.RejectedBy, l.RejectedOn, l.RejectionReason, l.AgreementSignedOn, l.AgreementReference, l.CreatedBy,
            new LoanRulesDto(settings.RequireAppraisal, settings.AllowSelfApproval, settings.CommitteeThreshold, settings.RequireSignedAgreement));
    }

    internal static LoanRepaymentDto ToDto(LoanRepayment r) =>
        new(r.Id, r.Name, r.LoanId, r.LoanNumber, r.MemberName, r.PostingDate, r.Amount, r.Principal, r.Interest, r.CashAccountCode, r.Reference, r.DocStatus.ToString(),
            r.Penalty, r.TakenOn);

    internal static LoanRecoveryDto ToDto(LoanRecovery r) =>
        new(r.Id, r.Name, r.LoanId, r.LoanNumber, r.MemberName, r.PostingDate, r.Amount, r.CashAccountCode, r.IncomeAccountCode, r.Reference, r.DocStatus.ToString());
}
