using Gebeta.SharedKernel;

namespace Gebeta.Payroll.Domain.Piecework;

/// <summary>
/// What a unit of work pays (the Labour Proclamation 1156/2019 lets wages be fixed by time or by output): birr per unit of an operation, matched by the
/// operation's name on job cards ("Sewing", "Stitching uppers", "Weaving").
/// </summary>
public sealed class PieceRate : Entity, IAudited
{
    private PieceRate()
    {
        Operation = string.Empty;
        Uom = string.Empty;
    }

    public Guid CompanyId { get; private set; }
    public string Operation { get; private set; }
    public string Uom { get; private set; }
    public decimal Rate { get; private set; }
    public bool IsActive { get; private set; }

    public static PieceRate Create(Guid companyId, string operation, string uom, decimal rate)
    {
        var r = new PieceRate { CompanyId = companyId, IsActive = true };
        r.Define(operation, uom, rate, true);
        return r;
    }

    public void Define(string operation, string uom, decimal rate, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(operation) || string.IsNullOrWhiteSpace(uom))
        {
            throw new DomainException("payroll.pr_name", "A piece rate needs the operation and its unit.");
        }

        if (rate <= 0m || decimal.Round(rate, 4) != rate)
        {
            throw new DomainException("payroll.pr_rate", "A piece rate is above zero, with at most four decimals.");
        }

        (Operation, Uom, Rate, IsActive) = (operation.Trim(), uom.Trim(), rate, isActive);
    }

    public bool Matches(string operation) => string.Equals(Operation, operation.Trim(), StringComparison.OrdinalIgnoreCase);
}

/// <summary>Units of one operation an employee completed on one day, at the piece rate.</summary>
public sealed record PieceworkLine(Guid EmployeeId, string EmployeeNumber, string EmployeeName, DateOnly Date, string Operation, string Uom, decimal Quantity, decimal Rate,
    string? Source)
{
    public decimal Amount => Rounding.ToCurrency(Quantity * Rate);
}

/// <summary>
/// The piece work of a payroll month (PW-&lt;FY&gt;-#####): units per employee, day and operation at the piece rates. Submitting it pays each employee's total
/// as a taxable "Piece Work" additional salary with that month's slip.
/// </summary>
public sealed class PieceworkSheet : DocumentBase
{
    public const string Type = "Piecework Sheet";

    private List<PieceworkLine> _lines = [];

    private PieceworkSheet()
    {
    }

    private PieceworkSheet(Guid companyId, DateOnly payrollDate) : base(companyId, payrollDate)
    {
    }

    public override string DocumentType => Type;

    public string? Remark { get; private set; }
    public IReadOnlyList<PieceworkLine> Lines => _lines;
    public decimal Total => _lines.Sum(l => l.Amount);
    public Guid? AdditionalSalaryId { get; private set; }
    public string? AdditionalSalaryNumber { get; private set; }

    public static PieceworkSheet Create(Guid companyId, DateOnly payrollDate, IReadOnlyList<PieceworkLine> lines, string? remark)
    {
        var sheet = new PieceworkSheet(companyId, payrollDate);
        sheet.SetLines(lines, payrollDate, remark);
        return sheet;
    }

    public void SetLines(IReadOnlyList<PieceworkLine> lines, DateOnly payrollDate, string? remark)
    {
        ArgumentNullException.ThrowIfNull(lines);
        EnsureDraft();
        if (lines.Count == 0)
        {
            throw new DomainException("payroll.pw_lines", "A piece-work sheet needs at least one line.");
        }

        if (lines.Any(l => l.Quantity <= 0m || decimal.Round(l.Quantity, 4) != l.Quantity || l.Rate <= 0m))
        {
            throw new DomainException("payroll.pw_qty", "Quantities and rates are above zero.");
        }

        if (lines.Any(l => l.Date > payrollDate))
        {
            throw new DomainException("payroll.pw_date", "Piece work is paid in the month it was done or later, not before.");
        }

        if (lines.GroupBy(l => (l.EmployeeId, l.Date, Operation: l.Operation.ToUpperInvariant())).Any(g => g.Count() > 1))
        {
            throw new DomainException("payroll.pw_twice", "Each employee has one line per day and operation.");
        }

        _lines = lines.OrderBy(l => l.EmployeeNumber, StringComparer.Ordinal).ThenBy(l => l.Date).ThenBy(l => l.Operation, StringComparer.Ordinal).ToList();
        ChangePostingDate(payrollDate);
        Remark = string.IsNullOrWhiteSpace(remark) ? null : remark.Trim();
    }

    /// <summary>Per employee, the amount to pay and the units.</summary>
    public IReadOnlyList<(Guid EmployeeId, decimal Amount, string Summary)> Totals() =>
        _lines.GroupBy(l => l.EmployeeId).Select(g => (g.Key, g.Sum(l => l.Amount),
            string.Join(", ", g.GroupBy(l => (l.Operation, l.Uom)).Select(o => $"{o.Sum(l => l.Quantity):0.####} {o.Key.Uom} {o.Key.Operation}")))).ToList();

    /// <summary>Whether this sheet already pays the same employee, day and operation as <paramref name="line"/> (so it is not paid twice).</summary>
    public bool Pays(PieceworkLine line) => DocStatus != DocStatus.Cancelled
        && _lines.Any(l => l.EmployeeId == line.EmployeeId && l.Date == line.Date && string.Equals(l.Operation, line.Operation, StringComparison.OrdinalIgnoreCase));

    public void PaidBy(Guid additionalSalaryId, string number) => (AdditionalSalaryId, AdditionalSalaryNumber) = (additionalSalaryId, number);
}

public interface IPieceworkRepository
{
    Task<PieceworkSheet?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<PieceworkSheet>> ListAsync(Guid companyId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    void Add(PieceworkSheet sheet);
    Task<IReadOnlyList<PieceRate>> RatesAsync(Guid companyId, CancellationToken cancellationToken);
    Task<PieceRate?> GetRateAsync(Guid id, CancellationToken cancellationToken);
    void Add(PieceRate rate);
}
