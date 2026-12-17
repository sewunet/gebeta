using Gebeta.Accounting.Domain.Recurring;
using Gebeta.SharedKernel;
using Gebeta.SharedKernel.Ethiopia;

namespace Gebeta.Accounting.Tests;

public class RecurringTests
{
    private static readonly Guid Company = Guid.CreateVersion7();

    private static DateOnly Eth(int year, int month, int day) => new EthiopianDate(year, month, day).ToGregorian();

    private static RecurringDocument Rent(RecurrenceCalendar calendar, RecurrenceFrequency frequency, int day, DateOnly start, DateOnly? end = null) =>
        RecurringDocument.Create(Company, "Office rent", RecurringKind.PurchaseInvoice, calendar, frequency, day, start, end, Guid.CreateVersion7(), "Bole Properties",
            false, 30, null, null, [new RecurringInvoiceLine("Office rent {month}", 1m, 45_000m, "6200", true, true, null)]);

    [Fact]
    public void An_ethiopian_month_skips_pagume_so_day_30_of_nehase_is_followed_by_day_30_of_meskerem()
    {
        Assert.Equal(Eth(2019, 1, 30), RecurrenceSchedule.Next(Eth(2018, 12, 30), RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Monthly, 30));
        Assert.Equal(Eth(2018, 3, 5), RecurrenceSchedule.Next(Eth(2018, 2, 5), RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Monthly, 5));
        // Starting in Pagume: the first date is in Meskerem.
        Assert.Equal(Eth(2019, 1, 1), RecurrenceSchedule.First(Eth(2018, 13, 3), RecurrenceCalendar.Ethiopian, 1));
        Assert.Equal(Eth(2018, 4, 10), RecurrenceSchedule.First(Eth(2018, 3, 11), RecurrenceCalendar.Ethiopian, 10)); // day 10 already passed in Hidar
    }

    [Fact]
    public void Quarters_from_hamle_follow_the_ethiopian_fiscal_year()
    {
        var dates = new List<DateOnly> { Eth(2018, 11, 1) }; // Hamle 1: the fiscal year starts
        for (var i = 0; i < 4; i++)
        {
            dates.Add(RecurrenceSchedule.Next(dates[^1], RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Quarterly, 1));
        }

        Assert.Equal([Eth(2018, 11, 1), Eth(2019, 2, 1), Eth(2019, 5, 1), Eth(2019, 8, 1), Eth(2019, 11, 1)], dates); // Hamle, Tikimt, Tir, Miyazia, Hamle
    }

    [Fact]
    public void A_gregorian_day_the_month_lacks_is_its_last_day_and_the_next_month_keeps_the_day()
    {
        var jan = RecurrenceSchedule.First(new DateOnly(2027, 1, 15), RecurrenceCalendar.Gregorian, 31);
        Assert.Equal(new DateOnly(2027, 1, 31), jan);
        var feb = RecurrenceSchedule.Next(jan, RecurrenceCalendar.Gregorian, RecurrenceFrequency.Monthly, 31);
        Assert.Equal(new DateOnly(2027, 2, 28), feb);
        Assert.Equal(new DateOnly(2027, 3, 31), RecurrenceSchedule.Next(feb, RecurrenceCalendar.Gregorian, RecurrenceFrequency.Monthly, 31));
    }

    [Fact]
    public void Missed_months_are_due_together_oldest_first_and_the_schedule_stops_at_the_end_date()
    {
        var rent = Rent(RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Monthly, 1, Eth(2019, 1, 1), Eth(2019, 4, 1));
        Assert.Equal([Eth(2019, 1, 1), Eth(2019, 2, 1), Eth(2019, 3, 1)], rent.DueDates(Eth(2019, 3, 15)));
        rent.MarkGenerated(Eth(2019, 1, 1), "PINV-1");
        Assert.Throws<DomainException>(() => rent.MarkGenerated(Eth(2019, 3, 1), "PINV-2")); // in order only
        rent.MarkGenerated(Eth(2019, 2, 1), "PINV-2");
        rent.MarkGenerated(Eth(2019, 3, 1), "PINV-3");
        rent.MarkGenerated(Eth(2019, 4, 1), "PINV-4");
        Assert.Null(rent.NextDate); // Ginbot 1 is after the end
        Assert.Empty(rent.DueDates(Eth(2020, 1, 1)));
        Assert.Equal((4, "PINV-4"), (rent.GeneratedCount, rent.LastNumber));

        var paused = Rent(RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Monthly, 1, Eth(2019, 1, 1));
        paused.SetActive(false);
        Assert.Empty(paused.DueDates(Eth(2019, 3, 15)));
    }

    [Fact]
    public void Changing_the_schedule_never_repeats_a_month_already_made()
    {
        var rent = Rent(RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Monthly, 1, Eth(2019, 1, 1));
        rent.MarkGenerated(Eth(2019, 1, 1), "PINV-1");
        rent.Define("Office rent (new rate)", RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Monthly, 5, Eth(2019, 1, 1), null, rent.PartyId, rent.PartyName,
            false, 30, null, null, [new RecurringInvoiceLine("Office rent {month}", 1m, 50_000m, "6200", true, true, null)]);
        Assert.Equal(Eth(2019, 1, 5), rent.NextDate); // the 5th of Meskerem is still after the 1st, already made
        rent.Define("Office rent", RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Monthly, 1, Eth(2019, 1, 1), null, rent.PartyId, rent.PartyName,
            false, 30, null, null, rent.InvoiceLines);
        Assert.Equal(Eth(2019, 2, 1), rent.NextDate);
    }

    [Fact]
    public void The_month_in_a_description_is_named_in_the_schedules_calendar()
    {
        var rent = Rent(RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Monthly, 1, Eth(2019, 3, 1));
        Assert.Equal("Office rent Hidar 2019", rent.Fill(rent.InvoiceLines[0].Description, Eth(2019, 3, 1)));
        Assert.Equal("November 2026", RecurrenceSchedule.PeriodName(new DateOnly(2026, 11, 20), RecurrenceCalendar.Gregorian));
    }

    [Fact]
    public void A_template_is_checked_when_saved()
    {
        Assert.Throws<DomainException>(() => Rent(RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Monthly, 31, Eth(2019, 1, 1))); // no 31st in an Ethiopian month
        Assert.Throws<DomainException>(() => Rent(RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Monthly, 1, Eth(2019, 2, 1), Eth(2019, 1, 1)));
        Assert.Throws<DomainException>(() => RecurringDocument.Create(Company, "Accrual", RecurringKind.Journal, RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Monthly,
            30, Eth(2019, 1, 30), null, null, null, false, 0, "Electricity accrual {month}",
            [new RecurringJournalLine("6300", 12_000m, 0m, null, null), new RecurringJournalLine("2200", 0m, 11_000m, null, null)], null)); // unbalanced
        var accrual = RecurringDocument.Create(Company, "Accrual", RecurringKind.Journal, RecurrenceCalendar.Ethiopian, RecurrenceFrequency.Monthly,
            30, Eth(2019, 1, 30), null, Guid.CreateVersion7(), "ignored", true, 0, "Electricity accrual {month}",
            [new RecurringJournalLine("6300", 12_000m, 0m, null, null), new RecurringJournalLine("2200", 0m, 12_000m, null, null)], null);
        Assert.Equal((null, false), (accrual.PartyId, accrual.CustomerWithholds)); // a journal has no party
    }
}
