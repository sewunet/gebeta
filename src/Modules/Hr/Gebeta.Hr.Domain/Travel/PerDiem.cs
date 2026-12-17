using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Hr.Domain.Travel;

/// <summary>How a grade's daily per diem is set.</summary>
public enum PerDiemBasis
{
    /// <summary>A fixed amount a day.</summary>
    FixedRate,

    /// <summary>A percentage of a day's salary (the monthly base salary ÷ 30), so it follows pay.</summary>
    SalaryPercent,
}

/// <summary>A company trip rule a per diem component follows (replaces the trip rule on <c>per_diem_component</c>).</summary>
public enum TripRule
{
    None,

    /// <summary>Not paid on the first day when the trip leaves after the grade's "departure after" time.</summary>
    Breakfast,

    /// <summary>Not paid on the last day when the trip is back before the grade's "return before" time.</summary>
    Dinner,
}

/// <summary>A share of the daily per diem (breakfast, lunch, dinner, incidentals): the shares of a grade add up to 100%.</summary>
public sealed record PerDiemComponent(string Name, decimal SharePercent, TripRule TripRule);

/// <summary>The most an employee of a grade may claim in an expense category in an Ethiopian month.</summary>
public sealed record CategoryLimit(Guid CategoryId, decimal MonthlyLimit);

/// <summary>
/// The per diem rules of a grade: the basis of the daily amount, its components (none: the daily amount is paid whole for every day), the trip rules,
/// and limits per expense category.
/// </summary>
public sealed record PerDiemRules(PerDiemBasis Basis, decimal? SalaryPercent, IReadOnlyList<PerDiemComponent> Components, TimeOnly? DepartureAfter,
    TimeOnly? ReturnBefore, IReadOnlyList<CategoryLimit> CategoryLimits)
{
    public static readonly PerDiemRules Fixed = new(PerDiemBasis.FixedRate, null, [], null, null, []);
}

/// <summary>
/// What an expense is for (replaces <c>per_diem_expense_category</c>): fuel, taxi, stationery, communication. Each books to its own expense account, and a
/// grade can limit it per month.
/// </summary>
public sealed class ExpenseCategory : Entity, IAudited
{
    private ExpenseCategory()
    {
        Name = string.Empty;
        AccountCode = PerDiemClaim.DefaultExpenseAccount;
    }

    public Guid CompanyId { get; private set; }
    public string Name { get; private set; }
    public string AccountCode { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static ExpenseCategory Create(Guid companyId, string name, string accountCode)
    {
        var category = new ExpenseCategory { CompanyId = companyId };
        category.Update(name, accountCode, true);
        return category;
    }

    public void Update(string name, string accountCode, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            throw new DomainException("hr.category_name", "A category needs a name of at most 80 characters.");
        }

        if (string.IsNullOrWhiteSpace(accountCode) || accountCode.Trim().Length > 20)
        {
            throw new DomainException("hr.category_account", "Give the expense account the category books to.");
        }

        (Name, AccountCode, IsActive) = (name.Trim(), accountCode.Trim(), isActive);
    }
}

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

    public PerDiemBasis Basis { get; private set; }

    /// <summary>With <see cref="PerDiemBasis.SalaryPercent"/>: the percentage of a day's salary paid a day.</summary>
    public decimal? SalaryPercent { get; private set; }

    public TimeOnly? DepartureAfter { get; private set; }
    public TimeOnly? ReturnBefore { get; private set; }

    private List<PerDiemComponent> _components = [];
    private List<CategoryLimit> _categoryLimits = [];

    public IReadOnlyList<PerDiemComponent> Components => _components;
    public IReadOnlyList<CategoryLimit> CategoryLimits => _categoryLimits;

    public PerDiemRules Rules => new(Basis, SalaryPercent, _components, DepartureAfter, ReturnBefore, _categoryLimits);

    public static PerDiemGrade Create(Guid companyId, string code, string name, decimal dailyRate, decimal? bedLimitPerNight, decimal? monthlyExpenseLimit,
        PerDiemRules? rules = null)
    {
        var grade = new PerDiemGrade { CompanyId = companyId };
        grade.Update(code, name, dailyRate, bedLimitPerNight, monthlyExpenseLimit, true, rules);
        return grade;
    }

    /// <summary>The daily per diem: the fixed rate, or the percentage of a day's salary (monthly base ÷ 30) when <paramref name="monthlySalary"/> is known.</summary>
    public decimal DailyAmount(decimal? monthlySalary)
    {
        if (Basis == PerDiemBasis.FixedRate)
        {
            return DailyRate;
        }

        if (monthlySalary is not { } salary || salary <= 0m)
        {
            throw new DomainException("hr.grade_salary", $"Grade {Code} pays a percentage of salary, and the employee has no salary in Payroll on the trip's first day.");
        }

        return Rounding.ToCurrency(salary / 30m * SalaryPercent!.Value / 100m);
    }

    public decimal? LimitFor(Guid categoryId) => _categoryLimits.FirstOrDefault(l => l.CategoryId == categoryId)?.MonthlyLimit;

    public void Update(string code, string name, decimal dailyRate, decimal? bedLimitPerNight, decimal? monthlyExpenseLimit, bool isActive, PerDiemRules? rules = null)
    {
        rules ??= PerDiemRules.Fixed;
        ArgumentNullException.ThrowIfNull(rules.Components);
        ArgumentNullException.ThrowIfNull(rules.CategoryLimits);
        if (string.IsNullOrWhiteSpace(code) || code.Trim().Length > 20 || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 140)
        {
            throw new DomainException("hr.grade_name", "A grade needs a code (at most 20 characters) and a name (at most 140).");
        }

        static bool Money(decimal v) => v >= 0m && Rounding.ToCurrency(v) == v;
        if (rules.Basis == PerDiemBasis.SalaryPercent)
        {
            if (rules.SalaryPercent is not { } percent || percent <= 0m || percent > 500m || decimal.Round(percent, 2) != percent)
            {
                throw new DomainException("hr.grade_percent", "Give the percentage of a day's salary paid a day (above 0, two decimals).");
            }

            dailyRate = 0m; // follows the salary
        }

        var components = rules.Components.Select(c => c with { Name = c.Name?.Trim() ?? string.Empty }).ToList();
        if (components.Any(c => c.Name.Length is 0 or > 60 || c.SharePercent <= 0m || decimal.Round(c.SharePercent, 2) != c.SharePercent)
            || components.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
        {
            throw new DomainException("hr.grade_components", "Each component needs its own name (at most 60 characters) and a share above 0%.");
        }

        if (components.Count > 0 && components.Sum(c => c.SharePercent) != 100m)
        {
            throw new DomainException("hr.grade_components", $"The components' shares add up to {components.Sum(c => c.SharePercent):0.##}%; they must add up to 100%.");
        }

        if (rules.CategoryLimits.Any(l => l.MonthlyLimit <= 0m || !Money(l.MonthlyLimit)) || rules.CategoryLimits.GroupBy(l => l.CategoryId).Any(g => g.Count() > 1))
        {
            throw new DomainException("hr.grade_amounts", "Each category has one monthly limit, a positive amount in birr and cents.");
        }

        if (rules.Basis == PerDiemBasis.FixedRate && dailyRate <= 0m || !Money(dailyRate) || bedLimitPerNight is { } bed && (bed <= 0m || !Money(bed))
            || monthlyExpenseLimit is { } limit && (limit <= 0m || !Money(limit)))
        {
            throw new DomainException("hr.grade_amounts", "The daily rate and any limits must be positive amounts in birr and cents.");
        }

        (Code, Name, DailyRate, BedLimitPerNight, MonthlyExpenseLimit, IsActive) =
            (code.Trim().ToUpperInvariant(), name.Trim(), dailyRate, bedLimitPerNight, monthlyExpenseLimit, isActive);
        (Basis, SalaryPercent, DepartureAfter, ReturnBefore) =
            (rules.Basis, rules.Basis == PerDiemBasis.SalaryPercent ? rules.SalaryPercent : null, rules.DepartureAfter, rules.ReturnBefore);
        _components = components;
        _categoryLimits = rules.CategoryLimits.ToList();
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

/// <summary>
/// One component of a trip's per diem (replaces <c>per_diem_breakdown</c>): its share of the daily amount, the days paid, less days it was provided free
/// (meals by the host) and a day taken off by a trip rule.
/// </summary>
public sealed record PerDiemLine(string Name, decimal SharePercent, decimal Rate, int Days, int ProvidedFree, int TripRuleOff, decimal Amount);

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

    /// <summary>How the daily amount was set, and the monthly salary it came from (salary-percentage grades).</summary>
    public PerDiemBasis Basis { get; private set; }

    public decimal? SalaryBase { get; private set; }
    public decimal? SalaryPercent { get; private set; }
    public TimeOnly? DepartureTime { get; private set; }
    public TimeOnly? ReturnTime { get; private set; }

    private List<PerDiemLine> _lines = [];

    /// <summary>The per diem by component; empty when the grade has none (the daily amount paid whole).</summary>
    public IReadOnlyList<PerDiemLine> Lines => _lines;

    /// <summary>Expense claims: the category, and the grade's monthly limit for it when the claim was made.</summary>
    public Guid? CategoryId { get; private set; }

    public string? CategoryName { get; private set; }
    public decimal? CategoryLimit { get; private set; }

    /// <summary>Paid with the salary of the payroll month containing <see cref="PaidOn"/>, through Payroll (no cash or bank payment).</summary>
    public bool PaidWithSalary { get; private set; }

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

    /// <summary>
    /// A per diem claim: days from <paramref name="from"/> to <paramref name="to"/> inclusive, nights one fewer. The daily amount is the grade's rate, or its
    /// percentage of a day's <paramref name="monthlySalary"/>. With components, each is paid for the days less the days it was provided free
    /// (<paramref name="providedFree"/>, by component name) and less a day its trip rule takes off.
    /// </summary>
    public static PerDiemClaim ForTrip(Guid companyId, Guid employeeId, string employeeName, PerDiemGrade grade, DateOnly postingDate, string purpose,
        string? destination, DateOnly from, DateOnly to, decimal hotelReceipts, decimal? monthlySalary = null, TimeOnly? departureTime = null,
        TimeOnly? returnTime = null, IReadOnlyDictionary<string, int>? providedFree = null)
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

        if (from == to && departureTime is { } leave && returnTime is { } back && back < leave)
        {
            throw new DomainException("hr.claim_dates", "On a one-day trip the return cannot be before the departure.");
        }

        if (hotelReceipts < 0m || Rounding.ToCurrency(hotelReceipts) != hotelReceipts)
        {
            throw new DomainException("hr.claim_amount", "Hotel receipts cannot be negative (birr and cents).");
        }

        var claim = New(companyId, employeeId, employeeName, grade, postingDate, purpose, ClaimKind.PerDiem);
        var days = to.DayNumber - from.DayNumber + 1;
        claim.Destination = Clean(destination, 140);
        (claim.FromDate, claim.ToDate, claim.Days, claim.Nights) = (from, to, days, days - 1);
        (claim.Basis, claim.DepartureTime, claim.ReturnTime) = (grade.Basis, departureTime, returnTime);
        if (grade.Basis == PerDiemBasis.SalaryPercent)
        {
            (claim.SalaryBase, claim.SalaryPercent) = (monthlySalary, grade.SalaryPercent);
        }

        claim.DailyRate = grade.DailyAmount(monthlySalary);
        claim._lines = Breakdown(grade, claim.DailyRate, days, departureTime, returnTime, providedFree ?? new Dictionary<string, int>());
        claim.PerDiemAmount = claim._lines.Count == 0 ? Rounding.ToCurrency(days * claim.DailyRate) : claim._lines.Sum(l => l.Amount);
        claim.HotelReceipts = hotelReceipts;
        claim.BedLimitPerNight = grade.BedLimitPerNight;
        claim.HotelRefund = grade.BedLimitPerNight is { } bed ? Math.Min(hotelReceipts, claim.Nights * bed) : hotelReceipts;
        claim.Total = claim.PerDiemAmount + claim.HotelRefund;
        return claim;
    }

    private static List<PerDiemLine> Breakdown(PerDiemGrade grade, decimal daily, int days, TimeOnly? departureTime, TimeOnly? returnTime,
        IReadOnlyDictionary<string, int> providedFree)
    {
        var unknown = providedFree.Keys.FirstOrDefault(k => !grade.Components.Any(c => string.Equals(c.Name, k, StringComparison.OrdinalIgnoreCase)));
        if (unknown is not null)
        {
            throw new DomainException("hr.claim_free", $"Grade {grade.Code} has no component {unknown}.");
        }

        // Company trip rules: leaving late, no breakfast on the first day; back early, no dinner on the last.
        var breakfastOff = grade.DepartureAfter is { } after && departureTime is { } leave && leave > after;
        var dinnerOff = grade.ReturnBefore is { } before && returnTime is { } back && back < before;
        var lines = new List<PerDiemLine>();
        foreach (var c in grade.Components)
        {
            var free = providedFree.FirstOrDefault(kv => string.Equals(kv.Key, c.Name, StringComparison.OrdinalIgnoreCase)).Value;
            if (free < 0 || free > days)
            {
                throw new DomainException("hr.claim_free", $"{c.Name} can be provided free on 0 to {days} days.");
            }

            var off = (c.TripRule == TripRule.Breakfast && breakfastOff) || (c.TripRule == TripRule.Dinner && dinnerOff) ? 1 : 0;
            var rate = Rounding.ToCurrency(daily * c.SharePercent / 100m);
            lines.Add(new PerDiemLine(c.Name, c.SharePercent, rate, days, free, off, Rounding.ToCurrency(rate * Math.Max(0, days - free - off))));
        }

        return lines;
    }

    /// <summary>An expense claim against receipts, dated the day spent; the monthly limit is checked on submit and approval.</summary>
    public static PerDiemClaim ForExpense(Guid companyId, Guid employeeId, string employeeName, PerDiemGrade grade, DateOnly date, string purpose, decimal amount,
        string? accountCode, ExpenseCategory? category = null)
    {
        ArgumentNullException.ThrowIfNull(grade);
        if (amount <= 0m || Rounding.ToCurrency(amount) != amount)
        {
            throw new DomainException("hr.claim_amount", "The expense must be a positive amount in birr and cents.");
        }

        var claim = New(companyId, employeeId, employeeName, grade, date, purpose, ClaimKind.Expense);
        claim.ExpenseAmount = amount;
        claim.MonthlyLimit = grade.MonthlyExpenseLimit;
        if (category is not null)
        {
            if (category.CompanyId != companyId || !category.IsActive)
            {
                throw new DomainException("hr.claim_category", $"{category.Name} is not an active expense category of this company.");
            }

            (claim.CategoryId, claim.CategoryName, claim.CategoryLimit) = (category.Id, category.Name, grade.LimitFor(category.Id));
        }

        // The category's account unless one is chosen for this claim.
        claim.AccountCode = Clean(accountCode, 20) ?? category?.AccountCode ?? DefaultExpenseAccount;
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
    public void CheckMonthlyLimit(decimal usedThisMonth, decimal usedInCategory = 0m)
    {
        if (Kind == ClaimKind.Expense && MonthlyLimit is { } limit && usedThisMonth + Total > limit)
        {
            throw new DomainException("hr.claim_over_limit", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"Over the monthly expense limit of grade {GradeCode}: {limit:N2} a month, {usedThisMonth:N2} already claimed, {Math.Max(0m, limit - usedThisMonth):N2} left."));
        }

        if (Kind == ClaimKind.Expense && CategoryLimit is { } categoryLimit && usedInCategory + Total > categoryLimit)
        {
            throw new DomainException("hr.claim_over_limit", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"Over the monthly limit for {CategoryName} of grade {GradeCode}: {categoryLimit:N2} a month, {usedInCategory:N2} already claimed, {Math.Max(0m, categoryLimit - usedInCategory):N2} left."));
        }
    }

    public void Approve(string by, DateTimeOffset at, decimal usedThisMonth, decimal usedInCategory = 0m)
    {
        EnsurePending();
        CheckMonthlyLimit(usedThisMonth, usedInCategory);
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

    /// <summary>
    /// Pays an approved claim with the salary of the payroll month containing <paramref name="payrollDate"/>: Payroll adds it to that month's slip, which
    /// books and pays it. It cannot then be cancelled here (a slip may already have paid it); correct it in Payroll.
    /// </summary>
    public void PayWithSalary(DateOnly payrollDate)
    {
        if (DocStatus != DocStatus.Submitted || Approval != ClaimApproval.Approved || IsPaid)
        {
            throw new DomainException("hr.claim_pay", "Only an approved claim not yet paid can be paid.");
        }

        if (payrollDate < PostingDate)
        {
            throw new DomainException("hr.claim_pay", "A claim cannot be paid with an earlier month's salary than its date.");
        }

        (PaidOn, PaidWithSalary, PaymentId) = (payrollDate, true, Guid.CreateVersion7());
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

    protected override void OnCancel()
    {
        if (PaidWithSalary)
        {
            throw new DomainException("hr.claim_cancel", "This claim was paid with salary through Payroll; correct it there (cancel its additional salary) instead.");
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

    Task<IReadOnlyList<ExpenseCategory>> ListCategoriesAsync(Guid companyId, CancellationToken cancellationToken);
    Task<ExpenseCategory?> GetCategoryAsync(Guid id, CancellationToken cancellationToken);
    void Add(ExpenseCategory category);

    /// <summary>The employee's expense claims dated from <paramref name="from"/> to <paramref name="to"/>, for the monthly limit.</summary>
    Task<IReadOnlyList<PerDiemClaim>> ExpenseClaimsAsync(Guid employeeId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    void Add(PerDiemClaim claim);
}
