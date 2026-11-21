using Gebeta.Payroll.Domain.Piecework;
using Gebeta.SharedKernel;

namespace Gebeta.Payroll.Tests;

public class PieceworkTests
{
    private static readonly Guid Company = Guid.CreateVersion7();
    private static readonly Guid Tigist = Guid.CreateVersion7();

    private static PieceworkLine Line(DateOnly date, string operation, decimal qty, decimal rate = 2.5m) =>
        new(Tigist, "EMP-0001", "Tigist Alemu", date, operation, "pcs", qty, rate, null);

    [Fact]
    public void Units_are_paid_at_the_piece_rate_and_summed_per_employee()
    {
        var sheet = PieceworkSheet.Create(Company, new DateOnly(2026, 11, 30),
            [Line(new DateOnly(2026, 11, 17), "Sewing", 120m), Line(new DateOnly(2026, 11, 18), "Sewing", 135m), Line(new DateOnly(2026, 11, 18), "Buttons", 200m, 0.75m)], null);
        Assert.Equal(787.5m, sheet.Total); // 255 × 2.50 + 200 × 0.75
        var (employee, amount, summary) = sheet.Totals().Single();
        Assert.Equal((Tigist, 787.5m), (employee, amount));
        Assert.Contains("255 pcs Sewing", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sheet_rejects_the_same_day_and_operation_twice_and_work_after_the_payroll_month()
    {
        var day = new DateOnly(2026, 11, 17);
        Assert.Throws<DomainException>(() => PieceworkSheet.Create(Company, new DateOnly(2026, 11, 30), [Line(day, "Sewing", 10m), Line(day, "sewing", 5m)], null));
        Assert.Throws<DomainException>(() => PieceworkSheet.Create(Company, new DateOnly(2026, 11, 10), [Line(day, "Sewing", 10m)], null));
        Assert.Throws<DomainException>(() => PieceworkSheet.Create(Company, new DateOnly(2026, 11, 30), [Line(day, "Sewing", 0m)], null));
    }

    [Fact]
    public void A_sheet_knows_it_pays_a_line_until_it_is_cancelled()
    {
        var day = new DateOnly(2026, 11, 17);
        var sheet = PieceworkSheet.Create(Company, new DateOnly(2026, 11, 30), [Line(day, "Sewing", 10m)], null);
        Assert.True(sheet.Pays(Line(day, "SEWING", 3m)));
        Assert.False(sheet.Pays(Line(day.AddDays(1), "Sewing", 3m)));
        sheet.Submit();
        sheet.Cancel();
        Assert.False(sheet.Pays(Line(day, "Sewing", 3m)));
    }

    [Fact]
    public void A_piece_rate_is_above_zero_and_matches_its_operation_by_name()
    {
        Assert.Throws<DomainException>(() => PieceRate.Create(Company, "Sewing", "pcs", 0m));
        Assert.Throws<DomainException>(() => PieceRate.Create(Company, " ", "pcs", 1m));
        Assert.True(PieceRate.Create(Company, "Stitching uppers", "pair", 4m).Matches(" stitching UPPERS "));
    }
}
