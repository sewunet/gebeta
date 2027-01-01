using Gebeta.Application;
using Gebeta.Microfinance.Contracts;
using Gebeta.Microfinance.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Microfinance.Application;

/// <param name="BranchId">The Core cost centre of the branch that serves the member.</param>
/// <param name="Language">The language of their text messages: am (the default) or en.</param>
public sealed record SaveMemberCommand(Guid CompanyId, string FirstName, string FatherName, string? GrandfatherName, string Gender, DateOnly? DateOfBirth, string? Phone,
    string? NationalId, string? Address, Guid BranchId, DateOnly JoinedOn, string? Employer, string? GroupName, string? Remark, string? Language = null) : ICommand<MemberDto>;

public sealed record UpdateMemberCommand(Guid Id, SaveMemberCommand Body) : ICommand<MemberDto>;

public sealed record ExitMemberCommand(Guid Id, DateOnly On) : ICommand<MemberDto>;

public sealed record GetMemberQuery(Guid Id) : IQuery<MemberDto>;

public sealed record ListMembersQuery(Guid CompanyId, string? Search, Guid? BranchId, string? Status) : IQuery<IReadOnlyList<MemberDto>>;

/// <param name="TermMonths">Fixed-term products: how long a deposit is held.</param>
/// <param name="EarlyRate">Fixed-term products: the rate a deposit broken early earns.</param>
public sealed record SaveSavingsProductCommand(Guid CompanyId, string Code, string Name, SavingsKind Kind, decimal AnnualRate, decimal MinimumBalance, decimal? InterestTaxRate,
    string? AccountCode, string? InterestExpenseAccountCode, string? TaxAccountCode, bool IsActive = true, int? TermMonths = null, decimal? EarlyRate = null)
    : ICommand<SavingsProductDto>;

public sealed record UpdateSavingsProductCommand(Guid Id, SaveSavingsProductCommand Body) : ICommand<SavingsProductDto>;

public sealed record ListSavingsProductsQuery(Guid CompanyId) : IQuery<IReadOnlyList<SavingsProductDto>>;

public sealed record SaveLoanProductCommand(Guid CompanyId, string Code, string Name, decimal AnnualRate, InterestMethod Method, decimal MinAmount, decimal? MaxAmount,
    int MaxTermMonths, decimal ServiceFeeRate, decimal RequiredSavingsRate, int GuarantorsRequired, string? PortfolioAccountCode, string? InterestIncomeAccountCode,
    string? FeeIncomeAccountCode, bool IsActive = true, RepaymentFrequency Frequency = RepaymentFrequency.Monthly, decimal PenaltyRate = 0m, int PenaltyGraceDays = 0,
    string? PenaltyIncomeAccountCode = null, decimal? MaxDebtServiceRatio = null, int MinMembershipMonths = 0) : ICommand<LoanProductDto>;

public sealed record UpdateLoanProductCommand(Guid Id, SaveLoanProductCommand Body) : ICommand<LoanProductDto>;

public sealed record ListLoanProductsQuery(Guid CompanyId) : IQuery<IReadOnlyList<LoanProductDto>>;

public sealed record GetMicrofinanceSettingsQuery(Guid CompanyId) : IQuery<MicrofinanceSettingsDto>;

/// <summary>Adds the loan, savings, interest and provision accounts the products post to by default, where the chart lacks them.</summary>
public sealed record SetUpAccountsCommand(Guid CompanyId) : ICommand<IReadOnlyList<string>>;

/// <remarks>The settings after the provision accounts are kept as they are when left out.</remarks>
public sealed record SaveMicrofinanceSettingsCommand(Guid CompanyId, int SpecialMentionDays, int SubstandardDays, int DoubtfulDays, int LossDays, decimal PassRate,
    decimal SpecialMentionRate, decimal SubstandardRate, decimal DoubtfulRate, decimal LossRate, string? ProvisionAccountCode, string? ProvisionExpenseAccountCode,
    string? RecoveryIncomeAccountCode = null, string? TakeOnAccountCode = null, decimal? ShareValue = null, int? MinimumShares = null, string? ShareCapitalAccountCode = null,
    decimal? DividendTaxRate = null, string? DividendTaxAccountCode = null, string? DividendSourceAccountCode = null, bool? RemindersEnabled = null,
    int? ReminderDaysBefore = null, string? SmsSignature = null, LoanApprovalRules? Approval = null, LoanEligibilityRules? Eligibility = null) : ICommand<MicrofinanceSettingsDto>;

/// <summary>Members, products and the provisioning classes (docs/modules/savings-and-loans.md).</summary>
public sealed class MicrofinanceSetupHandler(
    IMicrofinanceRepository repository,
    ICostCenterDirectory branches,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IMicrofinanceNumbers numbers,
    IMicrofinanceUnitOfWork unitOfWork,
    ILedger ledger,
    ISmsGateway sms,
    TimeProvider clock)
    : MicrofinanceHandler(access, currentUser, numbers, unitOfWork, ledger, clock),
      ICommandHandler<SaveMemberCommand, MemberDto>,
      ICommandHandler<UpdateMemberCommand, MemberDto>,
      ICommandHandler<ExitMemberCommand, MemberDto>,
      IQueryHandler<GetMemberQuery, MemberDto>,
      IQueryHandler<ListMembersQuery, IReadOnlyList<MemberDto>>,
      ICommandHandler<SaveSavingsProductCommand, SavingsProductDto>,
      ICommandHandler<UpdateSavingsProductCommand, SavingsProductDto>,
      IQueryHandler<ListSavingsProductsQuery, IReadOnlyList<SavingsProductDto>>,
      ICommandHandler<SaveLoanProductCommand, LoanProductDto>,
      ICommandHandler<UpdateLoanProductCommand, LoanProductDto>,
      IQueryHandler<ListLoanProductsQuery, IReadOnlyList<LoanProductDto>>,
      IQueryHandler<GetMicrofinanceSettingsQuery, MicrofinanceSettingsDto>,
      ICommandHandler<SaveMicrofinanceSettingsCommand, MicrofinanceSettingsDto>,
      ICommandHandler<SetUpAccountsCommand, IReadOnlyList<string>>
{
    public const string MemberPattern = "MBR-.#####";

    // ---------------------------------------------------------------- members

    public async Task<Result<MemberDto>> Handle(SaveMemberCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var details = await DetailsAsync(command, null, cancellationToken).ConfigureAwait(false);
        if (details.IsFailure)
        {
            return details.Error!;
        }

        await using var transaction = await UnitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        Member member;
        try
        {
            member = Member.Create(command.CompanyId, await NextNumberAsync(command.CompanyId, "Member", MemberPattern, command.JoinedOn, cancellationToken).ConfigureAwait(false),
                details.Value);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(member, created: true);
        repository.Add(member);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(member, 0m, 0m);
    }

    public async Task<Result<MemberDto>> Handle(UpdateMemberCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var member = await AccessibleAsync(repository.GetMemberAsync(command.Id, cancellationToken), m => m.CompanyId, cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return Error.NotFound("Member", command.Id);
        }

        if (member.CompanyId != command.Body.CompanyId)
        {
            return Error.Validation("A member stays with their company.");
        }

        var details = await DetailsAsync(command.Body, member.Id, cancellationToken).ConfigureAwait(false);
        if (details.IsFailure)
        {
            return details.Error!;
        }

        try
        {
            member.Update(details.Value);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(member);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await MemberDtoAsync(member, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A member leaves once every account is closed and they neither owe nor guarantee an open loan.</summary>
    public async Task<Result<MemberDto>> Handle(ExitMemberCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var member = await AccessibleAsync(repository.GetMemberAsync(command.Id, cancellationToken), m => m.CompanyId, cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return Error.NotFound("Member", command.Id);
        }

        var open = (await repository.ListAccountsAsync(member.CompanyId, member.Id, null, null, SavingsAccountStatus.Open, cancellationToken).ConfigureAwait(false)).ToList();
        if (open.Count > 0)
        {
            return Error.Validation($"Close {string.Join(", ", open.Select(a => a.Number))} first, paying out the balance.");
        }

        if (await repository.OpenLoansOfMemberAsync(member.Id, cancellationToken).ConfigureAwait(false) is [var loan, ..])
        {
            return Error.Validation($"{member.FullName} still has loan {loan.Name} ({loan.Status}).");
        }

        if (await repository.OpenLoansGuaranteedByAsync(member.Id, cancellationToken).ConfigureAwait(false) is [var guaranteed, ..])
        {
            return Error.Validation($"{member.FullName} guarantees {guaranteed.Name} of {guaranteed.MemberName}; find another guarantor or wait until it is repaid.");
        }

        try
        {
            member.Exit(command.On);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        Stamp(member);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await MemberDtoAsync(member, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MemberDto>> Handle(GetMemberQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var member = await AccessibleAsync(repository.GetMemberAsync(query.Id, cancellationToken), m => m.CompanyId, cancellationToken).ConfigureAwait(false);
        return member is null ? Error.NotFound("Member", query.Id) : await MemberDtoAsync(member, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<MemberDto>>> Handle(ListMembersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        MemberStatus? status = Enum.TryParse<MemberStatus>(query.Status, true, out var s) ? s : null;
        var members = await repository.ListMembersAsync(query.CompanyId, query.Search, query.BranchId, status, cancellationToken).ConfigureAwait(false);
        var savings = await repository.SavingsByMemberAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        var loans = await repository.OutstandingByMemberAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        return members.Select(m => ToDto(m, savings.GetValueOrDefault(m.Id).Savings, loans.GetValueOrDefault(m.Id))).ToList();
    }

    private async Task<Result<MemberDetails>> DetailsAsync(SaveMemberCommand c, Guid? memberId, CancellationToken cancellationToken)
    {
        var branch = await branches.GetAsync(c.BranchId, cancellationToken).ConfigureAwait(false);
        if (branch is null || branch.CompanyId != c.CompanyId || !branch.IsActive)
        {
            return Error.Validation("Choose an active branch (cost centre) of this company.");
        }

        if (c.NationalId is { Length: > 0 } id && await repository.NationalIdTakenAsync(c.CompanyId, id.Trim(), memberId, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"Another member has the national ID {id.Trim()}.");
        }

        return new MemberDetails(c.FirstName, c.FatherName, c.GrandfatherName, c.Gender, c.DateOfBirth, c.Phone, c.NationalId, c.Address, branch.Id, branch.Name, c.JoinedOn,
            c.Employer, c.GroupName, c.Remark, c.Language);
    }

    private async Task<MemberDto> MemberDtoAsync(Member member, CancellationToken cancellationToken)
    {
        var accounts = await repository.ListAccountsAsync(member.CompanyId, member.Id, null, null, null, cancellationToken).ConfigureAwait(false);
        var loans = await repository.OpenLoansOfMemberAsync(member.Id, cancellationToken).ConfigureAwait(false);
        return ToDto(member, accounts.Sum(a => a.Balance), loans.Sum(l => l.Outstanding));
    }

    internal static MemberDto ToDto(Member m, decimal savings, decimal loans) =>
        new(m.Id, m.CompanyId, m.Number, m.FirstName, m.FatherName, m.GrandfatherName, m.FullName, m.Gender, m.DateOfBirth, m.Phone, m.NationalId, m.Address, m.BranchId,
            m.BranchName, m.JoinedOn, m.Status.ToString(), m.ExitedOn, m.Employer, m.GroupName, m.Remark, savings, loans, m.Language, m.Shares);

    // ---------------------------------------------------------------- products

    public async Task<Result<SavingsProductDto>> Handle(SaveSavingsProductCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        SavingsProduct product;
        try
        {
            product = SavingsProduct.Create(command.CompanyId, command.Code, Terms(command));
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        if (await repository.ProductCodeTakenAsync(command.CompanyId, product.Code, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"A product {product.Code} already exists.");
        }

        if (await UnknownAccountAsync(command.CompanyId, product.Accounts, cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        Stamp(product, created: true);
        repository.Add(product);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(product, null);
    }

    public async Task<Result<SavingsProductDto>> Handle(UpdateSavingsProductCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var product = await AccessibleAsync(repository.GetSavingsProductAsync(command.Id, cancellationToken), p => p.CompanyId, cancellationToken).ConfigureAwait(false);
        if (product is null)
        {
            return Error.NotFound("Savings product", command.Id);
        }

        var terms = Terms(command.Body);
        if (terms.Kind != product.Kind || (terms.AccountCode is { Length: > 0 } code && code != product.AccountCode))
        {
            var accounts = await repository.AccountsOfProductAsync(product.Id, cancellationToken).ConfigureAwait(false);
            if (accounts.Count > 0)
            {
                return Error.Validation($"{product.Code} has accounts: its kind and its savings account stay as they are.");
            }
        }

        try
        {
            product.Update(terms);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        if (await UnknownAccountAsync(product.CompanyId, product.Accounts, cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        Stamp(product);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(product, (await repository.LatestInterestRunAsync(product.Id, cancellationToken).ConfigureAwait(false))?.To);
    }

    public async Task<Result<IReadOnlyList<SavingsProductDto>>> Handle(ListSavingsProductsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var runs = (await repository.ListInterestRunsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Where(r => r.DocStatus == DocStatus.Submitted)
            .GroupBy(r => r.ProductId).ToDictionary(g => g.Key, g => g.Max(r => r.To));
        return (await repository.ListSavingsProductsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .Select(p => ToDto(p, runs.TryGetValue(p.Id, out var to) ? to : null)).ToList();
    }

    public async Task<Result<LoanProductDto>> Handle(SaveLoanProductCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        LoanProduct product;
        try
        {
            product = LoanProduct.Create(command.CompanyId, command.Code, Terms(command));
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        if (await repository.ProductCodeTakenAsync(command.CompanyId, product.Code, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict($"A product {product.Code} already exists.");
        }

        if (await UnknownAccountAsync(command.CompanyId, product.Accounts, cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        Stamp(product, created: true);
        repository.Add(product);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(product);
    }

    /// <summary>A change applies to loans applied for from now on: each loan keeps the rate, fee and accounts it was given.</summary>
    public async Task<Result<LoanProductDto>> Handle(UpdateLoanProductCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var product = await AccessibleAsync(repository.GetLoanProductAsync(command.Id, cancellationToken), p => p.CompanyId, cancellationToken).ConfigureAwait(false);
        if (product is null)
        {
            return Error.NotFound("Loan product", command.Id);
        }

        try
        {
            product.Update(Terms(command.Body));
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        if (await UnknownAccountAsync(product.CompanyId, product.Accounts, cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        Stamp(product);
        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(product);
    }

    public async Task<Result<IReadOnlyList<LoanProductDto>>> Handle(ListLoanProductsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await repository.ListLoanProductsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).Select(ToDto).ToList();
    }

    private static SavingsProductTerms Terms(SaveSavingsProductCommand c) =>
        new(c.Name, c.Kind, c.AnnualRate, c.MinimumBalance, c.InterestTaxRate, c.AccountCode, c.InterestExpenseAccountCode, c.TaxAccountCode, c.IsActive, c.TermMonths, c.EarlyRate);

    private static LoanProductTerms Terms(SaveLoanProductCommand c) =>
        new(c.Name, c.AnnualRate, c.Method, c.MinAmount, c.MaxAmount, c.MaxTermMonths, c.ServiceFeeRate, c.RequiredSavingsRate, c.GuarantorsRequired, c.PortfolioAccountCode,
            c.InterestIncomeAccountCode, c.FeeIncomeAccountCode, c.IsActive, c.Frequency, c.PenaltyRate, c.PenaltyGraceDays, c.PenaltyIncomeAccountCode, c.MaxDebtServiceRatio, c.MinMembershipMonths);

    internal static SavingsProductDto ToDto(SavingsProduct p, DateOnly? postedTo) =>
        new(p.Id, p.CompanyId, p.Code, p.Name, p.Kind.ToString(), p.AnnualRate, p.MinimumBalance, p.InterestTaxRate, p.AccountCode, p.InterestExpenseAccountCode,
            p.TaxAccountCode, p.IsActive, postedTo, p.TermMonths, p.EarlyRate);

    internal static LoanProductDto ToDto(LoanProduct p) =>
        new(p.Id, p.CompanyId, p.Code, p.Name, p.AnnualRate, p.Method.ToString(), p.MinAmount, p.MaxAmount, p.MaxTermMonths, p.ServiceFeeRate, p.RequiredSavingsRate,
            p.GuarantorsRequired, p.PortfolioAccountCode, p.InterestIncomeAccountCode, p.FeeIncomeAccountCode, p.IsActive, p.Frequency.ToString(), p.PenaltyRate,
            p.PenaltyGraceDays, p.PenaltyIncomeAccountCode, p.MaxDebtServiceRatio, p.MinMembershipMonths);

    // ---------------------------------------------------------------- settings

    public async Task<Result<MicrofinanceSettingsDto>> Handle(GetMicrofinanceSettingsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return ToDto(await repository.GetSettingsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false) ?? MicrofinanceSettings.Defaults(query.CompanyId), sms.IsConfigured);
    }

    public async Task<Result<MicrofinanceSettingsDto>> Handle(SaveMicrofinanceSettingsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var settings = await repository.GetSettingsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        var isNew = settings is null;
        settings ??= MicrofinanceSettings.Defaults(command.CompanyId);
        if (command.ShareValue is { } value && value != settings.ShareValue && await repository.AnySharesAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.Validation($"Members hold shares of {settings.ShareValue:N2} birr; the value of a share stays.");
        }

        var c = command;
        try
        {
            settings.Update(c.SpecialMentionDays, c.SubstandardDays, c.DoubtfulDays, c.LossDays, c.PassRate, c.SpecialMentionRate, c.SubstandardRate, c.DoubtfulRate, c.LossRate,
                c.ProvisionAccountCode, c.ProvisionExpenseAccountCode);
            settings.UpdateAccounts(c.RecoveryIncomeAccountCode ?? settings.RecoveryIncomeAccountCode, c.TakeOnAccountCode ?? settings.TakeOnAccountCode);
            settings.UpdateShares(c.ShareValue ?? settings.ShareValue, c.MinimumShares ?? settings.MinimumShares, c.ShareCapitalAccountCode ?? settings.ShareCapitalAccountCode,
                c.DividendTaxRate ?? settings.DividendTaxRate, c.DividendTaxAccountCode ?? settings.DividendTaxAccountCode,
                c.DividendSourceAccountCode ?? settings.DividendSourceAccountCode);
            settings.UpdateReminders(c.RemindersEnabled ?? settings.RemindersEnabled, c.ReminderDaysBefore ?? settings.ReminderDaysBefore, c.SmsSignature ?? settings.SmsSignature);
            settings.UpdateApproval(c.Approval ?? settings.ApprovalRules);
            settings.UpdateEligibility(c.Eligibility ?? settings.EligibilityRules);
        }
        catch (DomainException ex)
        {
            return Refused(ex);
        }

        if (await UnknownAccountAsync(command.CompanyId, [settings.ProvisionAccountCode, settings.ProvisionExpenseAccountCode, settings.RecoveryIncomeAccountCode,
                settings.TakeOnAccountCode, settings.ShareCapitalAccountCode, settings.DividendTaxAccountCode, settings.DividendSourceAccountCode], cancellationToken)
                .ConfigureAwait(false) is { } unknown)
        {
            return unknown;
        }

        Stamp(settings, created: isNew);
        if (isNew)
        {
            repository.Add(settings);
        }

        await UnitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(settings, sms.IsConfigured);
    }

    public async Task<Result<IReadOnlyList<string>>> Handle(SetUpAccountsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        return Result.Success(await Ledger.AddAccountsAsync(command.CompanyId,
            MicrofinanceAccounts.Standard.Select(a => new MicrofinanceAccount(a.Code, a.Name, a.Kind, a.Parent)).ToList(), cancellationToken).ConfigureAwait(false));
    }

    internal static MicrofinanceSettingsDto ToDto(MicrofinanceSettings s, bool gateway) =>
        new(s.CompanyId, s.SpecialMentionDays, s.SubstandardDays, s.DoubtfulDays, s.LossDays, s.PassRate, s.SpecialMentionRate, s.SubstandardRate, s.DoubtfulRate, s.LossRate,
            s.ProvisionAccountCode, s.ProvisionExpenseAccountCode, s.RecoveryIncomeAccountCode, s.TakeOnAccountCode, s.ShareValue, s.MinimumShares, s.ShareCapitalAccountCode,
            s.DividendTaxRate, s.DividendTaxAccountCode, s.DividendSourceAccountCode, s.RemindersEnabled, s.ReminderDaysBefore, s.SmsSignature, gateway, s.RequireAppraisal,
            s.AllowSelfApproval, s.CommitteeThreshold, s.RequireSignedAgreement, s.RequireKyc, s.RequireMinimumShares, s.MaxDaysInArrears, s.MaxOpenLoans);
}
