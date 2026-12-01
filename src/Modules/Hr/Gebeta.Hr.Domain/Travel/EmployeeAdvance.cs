using Gebeta.SharedKernel;

namespace Gebeta.Hr.Domain.Travel;

public enum AdvanceSettlementKind
{
    /// <summary>A per diem or expense claim paid out of the advance.</summary>
    Claim,

    /// <summary>The unused part returned in cash or to the bank.</summary>
    CashReturned,

    /// <summary>The rest handed to Payroll to deduct from salary (an employee loan).</summary>
    Salary,

    /// <summary>A supplier's invoice the employee paid with the advance (paid in Accounting from 1400).</summary>
    SupplierInvoice,
}

/// <summary>Part of an advance accounted for: by a claim, cash returned, or deduction from salary.</summary>
public sealed record AdvanceSettlement(Guid Id, DateOnly Date, AdvanceSettlementKind Kind, decimal Amount, string? Reference, Guid? SourceId, string? AccountCode);

/// <summary>
/// An employee advance (imprest): money given before a trip or a purchase, then accounted for by the claim it pays, cash returned, or deduction from
/// salary (replaces the advance clearance and auto-repayment doctypes). Paying it debits 1400 Employee Advances; every settlement credits it, so the
/// account's balance is what employees still have to account for.
/// </summary>
public sealed class EmployeeAdvance : DocumentBase
{
    public const string AdvancesAccount = "1400";

    private List<AdvanceSettlement> _settlements = [];

    private EmployeeAdvance()
    {
        EmployeeName = string.Empty;
        Purpose = string.Empty;
    }

    private EmployeeAdvance(Guid companyId, DateOnly postingDate)
        : base(companyId, postingDate)
    {
        EmployeeName = string.Empty;
        Purpose = string.Empty;
    }

    public override string DocumentType => "Employee Advance";

    public Guid EmployeeId { get; private set; }
    public string EmployeeName { get; private set; }
    public string Purpose { get; private set; }
    public decimal Amount { get; private set; }

    /// <summary>The day by which it should be accounted for (e.g. a week after the trip); after it an unsettled advance is overdue.</summary>
    public DateOnly SettleBy { get; private set; }

    public ClaimApproval Approval { get; private set; } = ClaimApproval.Pending;
    public string? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public string? RejectReason { get; private set; }
    public DateOnly? PaidOn { get; private set; }
    public string? PaidFromAccountCode { get; private set; }
    public string? PaymentReference { get; private set; }

    /// <summary>The source id of the payment journal.</summary>
    public Guid? PaymentId { get; private set; }

    public IReadOnlyList<AdvanceSettlement> Settlements => _settlements;
    public bool IsPaid => PaidOn is not null;
    public decimal Settled => _settlements.Sum(s => s.Amount);
    public decimal Outstanding => IsPaid && DocStatus == DocStatus.Submitted ? Amount - Settled : 0m;
    public bool IsSettled => IsPaid && Outstanding <= 0m;
    public bool IsOverdue(DateOnly today) => Outstanding > 0m && today > SettleBy;

    public static EmployeeAdvance Request(Guid companyId, Guid employeeId, string employeeName, DateOnly date, string purpose, decimal amount, DateOnly settleBy)
    {
        if (string.IsNullOrWhiteSpace(purpose) || purpose.Trim().Length > 300)
        {
            throw new DomainException("hr.advance_purpose", "Say what the advance is for (at most 300 characters).");
        }

        if (amount <= 0m || Rounding.ToCurrency(amount) != amount)
        {
            throw new DomainException("hr.advance_amount", "The advance must be a positive amount in birr and cents.");
        }

        if (settleBy < date)
        {
            throw new DomainException("hr.advance_settle_by", "It cannot be due for settlement before it is given.");
        }

        return new EmployeeAdvance(companyId, date)
        {
            EmployeeId = employeeId, EmployeeName = employeeName, Purpose = purpose.Trim(), Amount = amount, SettleBy = settleBy,
        };
    }

    public void Approve(string by, DateTimeOffset at, EmployeeAdvance? overdueOther)
    {
        EnsurePending();
        if (overdueOther is not null)
        {
            throw new DomainException("hr.advance_overdue", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{EmployeeName} has not yet accounted for {overdueOther.Name} ({overdueOther.Outstanding:N2} birr, due {overdueOther.SettleBy:yyyy-MM-dd}): settle it first."));
        }

        (Approval, ApprovedBy, ApprovedAt) = (ClaimApproval.Approved, by, at);
    }

    public void Reject(string by, DateTimeOffset at, string reason)
    {
        EnsurePending();
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("hr.advance_reject", "Say why the advance is rejected.");
        }

        (Approval, ApprovedBy, ApprovedAt, RejectReason) = (ClaimApproval.Rejected, by, at, reason.Trim());
    }

    /// <summary>Pays the approved advance; the payment journal is Dr 1400 Employee Advances / Cr the cash or bank account.</summary>
    public void Pay(DateOnly date, string fromAccountCode, string? reference)
    {
        if (DocStatus != DocStatus.Submitted || Approval != ClaimApproval.Approved || IsPaid)
        {
            throw new DomainException("hr.advance_pay", "Only an approved advance not yet paid can be paid.");
        }

        if (string.IsNullOrWhiteSpace(fromAccountCode))
        {
            throw new DomainException("hr.advance_pay", "Choose the cash or bank account it is paid from.");
        }

        if (date < PostingDate)
        {
            throw new DomainException("hr.advance_pay", "An advance cannot be paid before it was requested.");
        }

        (PaidOn, PaidFromAccountCode, PaymentReference, PaymentId) = (date, fromAccountCode.Trim(), Trim(reference), Guid.CreateVersion7());
    }

    public IReadOnlyList<(string AccountCode, decimal Debit, decimal Credit)> PaymentLines() => [(AdvancesAccount, Amount, 0m), (PaidFromAccountCode!, 0m, Amount)];

    /// <summary>A claim paid out of the advance: at most what is outstanding. Returns the part taken from the advance.</summary>
    public decimal ApplyClaim(Guid claimId, string claimNumber, DateOnly date, decimal claimTotal, Guid employeeId)
    {
        EnsureOpen(date);
        if (employeeId != EmployeeId)
        {
            throw new DomainException("hr.advance_employee", $"{Name} was given to another employee.");
        }

        var part = Math.Min(claimTotal, Outstanding);
        _settlements = [.. _settlements, new AdvanceSettlement(Guid.CreateVersion7(), date, AdvanceSettlementKind.Claim, part, claimNumber, claimId, null)];
        return part;
    }

    /// <summary>
    /// A supplier's invoice paid out of the advance, recorded once per payment. The money is already spent, so it is recorded even beyond what was
    /// outstanding (Accounting checks first); a negative outstanding then shows what the company owes the employee.
    /// </summary>
    public void ApplyInvoice(Guid paymentId, string reference, DateOnly date, decimal amount)
    {
        if (_settlements.Any(s => s.SourceId == paymentId))
        {
            return;
        }

        if (!IsPaid || DocStatus != DocStatus.Submitted)
        {
            throw new DomainException("hr.advance_closed", $"{Name} is not a paid advance.");
        }

        _settlements = [.. _settlements, new AdvanceSettlement(Guid.CreateVersion7(), date, AdvanceSettlementKind.SupplierInvoice, amount, reference, paymentId, AdvancesAccount)];
    }

    public void RemoveInvoice(Guid paymentId) =>
        _settlements = _settlements.Where(s => !(s.Kind == AdvanceSettlementKind.SupplierInvoice && s.SourceId == paymentId)).ToList();

    /// <summary>A claim paid out of the advance was cancelled: the advance is open again for that part.</summary>
    public void RemoveClaim(Guid claimId) => _settlements = _settlements.Where(s => !(s.Kind == AdvanceSettlementKind.Claim && s.SourceId == claimId)).ToList();

    /// <summary>The unused part returned; the journal is Dr the cash or bank account / Cr 1400. Returns the settlement (its id is the journal's source).</summary>
    public AdvanceSettlement ReturnCash(DateOnly date, decimal amount, string toAccountCode, string? reference)
    {
        EnsureOpen(date);
        if (amount <= 0m || amount > Outstanding || Rounding.ToCurrency(amount) != amount)
        {
            throw new DomainException("hr.advance_return", string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"The amount returned must be between 0 and the {Outstanding:N2} still outstanding."));
        }

        if (string.IsNullOrWhiteSpace(toAccountCode))
        {
            throw new DomainException("hr.advance_return", "Choose the cash or bank account it was returned to.");
        }

        var settlement = new AdvanceSettlement(Guid.CreateVersion7(), date, AdvanceSettlementKind.CashReturned, amount, Trim(reference), null, toAccountCode.Trim());
        _settlements = [.. _settlements, settlement];
        return settlement;
    }

    /// <summary>What is still outstanding goes to Payroll to deduct from salary; Payroll's loan instalments credit 1400 as they are deducted.</summary>
    public AdvanceSettlement RecoverFromSalary(DateOnly date)
    {
        EnsureOpen(date);
        var settlement = new AdvanceSettlement(Guid.CreateVersion7(), date, AdvanceSettlementKind.Salary, Outstanding, null, null, null);
        _settlements = [.. _settlements, settlement];
        return settlement;
    }

    protected override void OnCancel()
    {
        if (_settlements.Count > 0)
        {
            throw new DomainException("hr.advance_cancel", $"{Name} has been partly accounted for and cannot be cancelled.");
        }
    }

    private void EnsureOpen(DateOnly date)
    {
        if (Outstanding <= 0m)
        {
            throw new DomainException("hr.advance_closed", $"{Name} has nothing outstanding.");
        }

        if (date < PaidOn)
        {
            throw new DomainException("hr.advance_date", $"{Name} cannot be settled before it was paid.");
        }
    }

    private void EnsurePending()
    {
        if (DocStatus != DocStatus.Submitted || Approval != ClaimApproval.Pending)
        {
            throw new DomainException("hr.advance_not_pending", $"{Name} is not waiting for approval.");
        }
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public interface IEmployeeAdvanceRepository
{
    Task<EmployeeAdvance?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<EmployeeAdvance>> ListAsync(Guid companyId, CancellationToken cancellationToken);
    Task<IReadOnlyList<EmployeeAdvance>> OfEmployeeAsync(Guid employeeId, CancellationToken cancellationToken);
    void Add(EmployeeAdvance advance);
}
