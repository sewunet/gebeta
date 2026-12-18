using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Restaurant.Domain;

/// <summary>A fasting day (ጾም): which fast it belongs to.</summary>
public sealed record FastingDay(DateOnly Date, string Name, string AmharicName);

/// <summary>
/// The fasts of the Ethiopian Orthodox Tewahedo Church, when many guests eat no meat, milk, butter or eggs, so a restaurant offers its fasting dishes:
/// Wednesdays and Fridays (except from Easter to Pentecost, and when Christmas or Epiphany falls on one), the Great Lent, Nineveh, the Apostles',
/// the Assumption and the Advent fast, and the eve of Epiphany. Dates to be verified with the church calendar (docs/ethiopia.md).
/// </summary>
public static class FastingCalendar
{
    public static FastingDay? On(DateOnly date)
    {
        var easter = EthiopianHolidays.OrthodoxEaster(date.Year);
        if (date >= easter.AddDays(-55) && date < easter)
        {
            return new(date, "Great Lent", "ዐቢይ ጾም");
        }

        if (date >= easter.AddDays(-69) && date <= easter.AddDays(-67))
        {
            return new(date, "Fast of Nineveh", "ጾመ ነነዌ");
        }

        var ethiopian = EthiopianDate.FromGregorian(date);
        var (month, day) = (ethiopian.MonthName, ethiopian.Day);
        if (date >= easter.AddDays(50) && (month == EthiopianMonth.Sene || month == EthiopianMonth.Ginbot || (month == EthiopianMonth.Hamle && day <= 4)))
        {
            return new(date, "Fast of the Apostles", "ጾመ ሐዋርያት");
        }

        if (month == EthiopianMonth.Nehase && day <= 15)
        {
            return new(date, "Fast of the Assumption", "ጾመ ፍልሰታ");
        }

        // Christmas is 7 January (Tahsas 29, or 28 after a leap year); the fast starts on Hidar 15.
        var christmas = date is { Month: 1, Day: 7 };
        if ((month == EthiopianMonth.Hidar && day >= 15) || (month == EthiopianMonth.Tahsas && !christmas && date < ChristmasAfter(ethiopian.Year)))
        {
            return new(date, "Fast of the Prophets (Advent)", "ጾመ ነቢያት");
        }

        if (month == EthiopianMonth.Tir && day == 10)
        {
            return new(date, "Eve of Epiphany", "ጾመ ገሃድ");
        }

        var feast = christmas || (month == EthiopianMonth.Tir && day == 11);
        var easterSeason = date >= easter && date < easter.AddDays(50);
        return feast || easterSeason
            ? null
            : date.DayOfWeek switch
            {
                DayOfWeek.Wednesday => new(date, "Wednesday fast", "የረቡዕ ጾም"),
                DayOfWeek.Friday => new(date, "Friday fast", "የዓርብ ጾም"),
                _ => null,
            };
    }

    public static IReadOnlyList<FastingDay> Between(DateOnly from, DateOnly to)
    {
        var days = new List<FastingDay>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (On(d) is { } fast)
            {
                days.Add(fast);
            }
        }

        return days;
    }

    /// <summary>Christmas in Tahsas of the Ethiopian year.</summary>
    private static DateOnly ChristmasAfter(int ethiopianYear) => new(ethiopianYear + 8, 1, 7);
}
