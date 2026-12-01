using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Hr.Domain.Travel;

/// <summary>
/// A per diem grade (replaces the custom per diem fields on Employee Grade): the daily rate paid for a day away on duty, the most refunded for a hotel
/// night against a receipt (none: the receipt in full), and the most an employee of the grade may claim in expenses in an Ethiopian month (none: no limit).
/// </summary>
public sealed class PerDiemGrade : Entity, IAudited
{
    private PerDiemGrade()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public decimal DailyRate { get; private set; }
    public decimal? BedLimitPerNight { get; private set; }
    public decimal? MonthlyExpenseLimit { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static PerDiemGrade Create(Guid companyId, string code, string name, decimal dailyRate, decimal? bedLimitPerNight, decimal? monthlyExpenseLimit)
    {
        var grade = new PerDiemGrade { CompanyId = companyId };
        grade.Update(code, name, dailyRate, bedLimitPerNight, monthlyExpenseLimit, true);
        return grade;
    }

    public void Update(string code, string name, decimal dailyRate, decimal? bedLimitPerNight, decimal? monthlyExpenseLimit, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Trim().Length > 20 || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            throw new DomainException("hr.grade_name", "A grade needs a code (at most 20 characters) and a name (at most 140).");
        }

        static bool Money(decimal v) => v >= 0m && Rounding.ToCurrency(v) == v;
        if (dailyRate <= 0m || !Money(dailyRate) || bedLimitPerNight is { } bed && (bed <= 0m || !Money(bed))
            || monthlyExpenseLimit is { } limit && (limit <= 0m || !Money(limit)))
        {
            throw new DomainException("hr.grade_amounts", "The daily rate and any limits must be positive amounts in birr and cents.");
        }

        (Code, Name, DailyRate, BedLimitPerNight, MonthlyExpenseLimit, IsActive) =
            (code.Trim().ToUpperInvariant(), name.Trim(), dailyRate, bedLimitPerNight, monthlyExpenseLimit, isActive);
    }
}

/// <summary>The per diem grade an employee is on (HR's own table extending Core's employee).</summary>
public sealed class EmployeePerDiemGrade : Entity, IAudited
{
    private EmployeePerDiemGrade()
    {
    }

    public Guid CompanyId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Guid GradeId { get; private set; }

    /// <summary>Changes show in the employee's history.</summary>
    public Guid? HistoryOwnerId => EmployeeId;

    public static EmployeePerDiemGrade Create(Guid companyId, Guid employeeId, Guid gradeId) => new() { CompanyId = companyId, EmployeeId = employeeId, GradeId = gradeId };

    public void Change(Guid gradeId) => GradeId = gradeId;
}

public enum ClaimKind
{
    /// <summary>Days away on duty at the grade's daily rate, and the hotel refunded against receipts up to the bed limit.</summary>
    PerDiem,

    /// <summary>Money spent for the company against receipts, within the grade's monthly limit.</summary>
    Expense,
}

public enum ClaimApproval
{
    Pending,
    Approved,
    Rejected,
}

/// <summary>
/// A per diem or expense claim (replaces <c>employee_per_diem_and_expense_request</c>). Draft, then submitted for approval; approved or rejected; an
/// approved claim is paid from a cash or bank account, which posts the expense through Accounting. The grade's rate and limits are copied onto the
/// claim when it is made, so a later change of grade does not change it.
/// </summary>
public sealed class PerDiemClaim : DocumentBase
{
    public const string PerDiemAccount = "6700";
    public const string DefaultExpenseAccount = "6900";

    private PerDiemClaim()
    {
        EmployeeName = string.Empty;
        GradeCode = string.Empty;
        Purpose = string.Empty;
        AccountCode = PerDiemAccount;
    }

    private PerDiemClaim(Guid companyId, DateOnly postingDate)
        : base(companyId, postingDate)
    {
        EmployeeName = string.Empty;
        GradeCode = string.Empty;
        Purpose = string.Empty;
        AccountCode = PerDiemAccount;
    }

    public override string DocumentType => "Per Diem and Expense Claim";

    public ClaimKind Kind { get; private set; }
    public Guid EmployeeId { get; private set; }
    public string EmployeeName { get; private set; }
    public Guid GradeId { get; private set; }
    public string GradeCode { get; private set; }

    /// <summary>Why: the trip's purpose, or what the expense was for.</summary>
    public string Purpose { get; private set; }

    public string? Destination { get; private set; }
    public DateOnly? FromDate { get; private set; }
    public DateOnly? ToDate { get; private set; }
    public int Days { get; private set; }
    public int Nights { get; private set; }
    public decimal DailyRate { get; private set; }
    public decimal PerDiemAmount { get; private set; }
    public decimal HotelReceipts { get; private set; }
    public decimal? BedLimitPerNight { get; private set; }
    public decimal HotelRefund { get; private set; }

    /// <summary>Expense claims: the amount on the receipts, and the grade's monthly limit when it was made.</summary>
    public decimal ExpenseAmount { get; private set; }

    public decimal? MonthlyLimit { get; private set; }

    /// <summary>The expense account debited when paid: 6700 Travel and Per Diem for per diem; chosen for an expense (6900 by default).</summary>
    public string AccountCode { get; private set; }

    public decimal Total { get; private set; }

    public ClaimApproval Approval { get; private set; } = ClaimApproval.Pending;
    public string? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public string? RejectReason { get; private set; }

    public DateOnly? PaidOn { get; private set; }
    public string? PaidFromAccountCode { get; private set; }
    public string? PaymentReference { get; private set; }

    /// <summary>The source id of the payment journal.</summary>
    public Guid? PaymentId { get; private set; }

    /// <summary>The employee advance the claim was paid out of, and how much of it came from the advance (the rest in cash or by bank).</summary>
    public Guid? AdvanceId { get; private set; }

    public string? AdvanceNumber { get; private set; }
    public decimal FromAdvance { get; private set; }

    public bool IsPaid => PaidOn is not null;

    /// <summary>The Ethiopian month an expense is counted in against the monthly limit.</summary>
    public (int Year, int Month) ExpenseMonth => EthiopianMonthOf(PostingDate);

    public static (int Year, int Month) EthiopianMonthOf(DateOnly date)
    {
        var e = EthiopianDate.FromGregorian(date);
        return (e.Year, e.Month);
    }

    /// <summary>The first and last day (Gregorian) of the Ethiopian month containing <paramref name="date"/>.</summary>
    public static (DateOnly Start, DateOnly End) EthiopianMonthRange(DateOnly date)
    {
        var e = EthiopianDate.FromGregorian(date);
        return (new EthiopianDate(e.Year, e.Month, 1).ToGregorian(), new EthiopianDate(e.Year, e.Month, EthiopianDate.DaysInMonth(e.Year, e.Month)).ToGregorian());
    }

    /// <summary>A per diem claim: days from <paramref name="from"/> to <paramref name="to"/> inclusive, nights one fewer.</summary>
    public static PerDiemClaim ForTrip(Guid companyId, Guid employeeId, string employeeName, PerDiemGrade grade, DateOnly postingDate, string purpose,
        string? destination, DateOnly from, DateOnly to, decimal hotelReceipts)
    {
        ArgumentNullException.ThrowIfNull(grade);
        if (to < from)
        {
            throw new DomainException("hr.claim_dates", "The trip cannot end before it starts.");
        }

        if (to.DayNumber - from.DayNumber + 1 > 366)
        {
            throw new DomainException("hr.claim_dates", "A trip is at most a year; claim long assignments month by month.");
        }

        if (hotelReceipts < 0m || Rounding.ToCurrency(hotelReceipts) != hotelReceipts)
        {
            throw new DomainException("hr.claim_amount", "Hotel receipts cannot be negative (birr and cents).");
        }

        var claim = New(companyId, employeeId, employeeName, grade, postingDate, purpose, ClaimKind.PerDiem);
        var days = to.DayNumber - from.DayNumber + 1;
        claim.Destination = Clean(destination, 140);
        (claim.FromDate, claim.ToDate, claim.Days, claim.Nights) = (from, to, days, days - 1);
        claim.DailyRate = grade.DailyRate;
        claim.PerDiemAmount = Rounding.ToCurrency(days * grade.DailyRate);
        claim.HotelReceipts = hotelReceipts;
        claim.BedLimitPerNight = grade.BedLimitPerNight;
        claim.HotelRefund = grade.BedLimitPerNight is { } bed ? Math.Min(hotelReceipts, claim.Nights * bed) : hotelReceipts;
        claim.Total = claim.PerDiemAmount + claim.HotelRefund;
        return claim;
    }

    /// <summary>An expense claim against receipts, dated the day spent; the monthly limit is checked on submit and approval.</summary>
    public static PerDiemClaim ForExpense(Guid companyId, Guid employeeId, string employeeName, PerDiemGrade grade, DateOnly date, string purpose, decimal amount,
        string? accountCode)
    {
        ArgumentNullException.ThrowIfNull(grade);
        if (amount <= 0m || Rounding.ToCurrency(amount) != amount)
        {
            throw new DomainException("hr.claim_amount", "The expense must be a positive amount in birr and cents.");
        }

        var claim = New(companyId, employeeId, employeeName, grade, date, purpose, ClaimKind.Expense);
        claim.ExpenseAmount = amount;
        claim.MonthlyLimit = grade.MonthlyExpenseLimit;
        claim.AccountCode = Clean(accountCode, 20) ?? DefaultExpenseAccount;
        claim.Total = amount;
        return claim;
    }

    private static PerDiemClaim New(Guid companyId, Guid employeeId, string employeeName, PerDiemGrade grade, DateOnly postingDate, string purpose, ClaimKind kind)
    {
        if (!grade.IsActive || grade.CompanyId != companyId)
        {
            throw new DomainException("hr.claim_grade", $"Grade {grade.Code} is not an active grade of this company.");
        }

        return new PerDiemClaim(companyId, postingDate)
        {
            Kind = kind, EmployeeId = employeeId, EmployeeName = employeeName, GradeId = grade.Id, GradeCode = grade.Code,
            Purpose = Clean(purpose, 300) ?? throw new DomainException("hr.claim_purpose", "Say what the trip or expense was for."),
        };
    }

    /// <summary>
    /// An expense claim within the monthly limit: <paramref name="usedThisMonth"/> is the employee's other expense claims in the same Ethiopian month
    /// that are not rejected or cancelled.
    /// </summary>
    public void CheckMonthlyLimit(decimal usedThisMonth)
    {
        if (Kind == ClaimKind.Expense && MonthlyLimit is { } limit && usedThisMonth + Total > limit)
        {
            throw new DomainException("hr.claim_over_limit", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"Over the monthly expense limit of grade {GradeCode}: {limit:N2} a month, {usedThisMonth:N2} already claimed, {Math.Max(0m, limit - usedThisMonth):N2} left."));
        }
    }

    public void Approve(string by, DateTimeOffset at, decimal usedThisMonth)
    {
        EnsurePending();
        CheckMonthlyLimit(usedThisMonth);
        (Approval, ApprovedBy, ApprovedAt) = (ClaimApproval.Approved, by, at);
    }

    public void Reject(string by, DateTimeOffset at, string reason)
    {
        EnsurePending();
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("hr.claim_reject", "Say why the claim is rejected.");
        }

        (Approval, ApprovedBy, ApprovedAt, RejectReason) = (ClaimApproval.Rejected, by, at, reason.Trim());
    }

    /// <summary>
    /// Pays an approved claim, out of the employee's advance first when one is given (<paramref name="advance"/>), and the rest from a cash or bank
    /// account; the caller posts the journal (<see cref="PaymentLines"/>).
    /// </summary>
    public void Pay(DateOnly date, string? fromAccountCode, string? reference, EmployeeAdvance? advance = null)
    {
        if (DocStatus != DocStatus.Submitted || Approval != ClaimApproval.Approved || IsPaid)
        {
            throw new DomainException("hr.claim_pay", "Only an approved claim not yet paid can be paid.");
        }

        if (date < PostingDate)
        {
            throw new DomainException("hr.claim_pay", "A claim cannot be paid before its date.");
        }

        var fromAdvance = advance?.ApplyClaim(Id, Name ?? string.Empty, date, Total, EmployeeId) ?? 0m;
        if (fromAdvance < Total && string.IsNullOrWhiteSpace(fromAccountCode))
        {
            throw new DomainException("hr.claim_pay", "Choose the cash or bank account it is paid from.");
        }

        (PaidOn, PaidFromAccountCode, PaymentReference, PaymentId) = (date, fromAdvance < Total ? fromAccountCode!.Trim() : null, Clean(reference, 60), Guid.CreateVersion7());
        (AdvanceId, AdvanceNumber, FromAdvance) = (advance?.Id, advance?.Name, fromAdvance);
    }

    /// <summary>The payment journal: the expense (per diem, or the expense account) against the advance and/or the account the rest was paid from.</summary>
    public IReadOnlyList<(string AccountCode, decimal Debit, decimal Credit)> PaymentLines()
    {
        var lines = new List<(string, decimal, decimal)> { (AccountCode, Total, 0m) };
        if (FromAdvance > 0m)
        {
            lines.Add((EmployeeAdvance.AdvancesAccount, 0m, FromAdvance));
        }

        if (Total > FromAdvance)
        {
            lines.Add((PaidFromAccountCode!, 0m, Total - FromAdvance));
        }

        return lines;
    }

    protected override void OnSubmit()
    {
        if (Total <= 0m)
        {
            throw new DomainException("hr.claim_amount", "There is nothing to pay on this claim.");
        }
    }

    private void EnsurePending()
    {
        if (DocStatus != DocStatus.Submitted || Approval != ClaimApproval.Pending)
        {
            throw new DomainException("hr.claim_not_pending", $"{Name} is not waiting for approval.");
        }
    }

    private static string? Clean(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var v = value.Trim();
        return v.Length <= max ? v : throw new DomainException("hr.claim_length", $"At most {max} characters.");
    }
}

public interface IPerDiemRepository
{
    Task<PerDiemGrade?> GetGradeAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<PerDiemGrade>> ListGradesAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(PerDiemGrade grade);

    Task<EmployeePerDiemGrade?> GradeOfAsync(Guid employeeId, CancellationToken cancellationToken);
    Task<IReadOnlyList<EmployeePerDiemGrade>> AssignmentsAsync(Guid companyId, CancellationToken cancellationToken);
    void Add(EmployeePerDiemGrade assignment);

    Task<PerDiemClaim?> GetClaimAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<PerDiemClaim>> ListClaimsAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>The employee's expense claims dated from <paramref name="from"/> to <paramref name="to"/>, for the monthly limit.</summary>
    Task<IReadOnlyList<PerDiemClaim>> ExpenseClaimsAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    void Add(PerDiemClaim claim);
}
