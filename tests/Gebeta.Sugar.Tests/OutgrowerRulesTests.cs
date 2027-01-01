using Gebeta.SharedKernel;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Tests;

public class OutgrowerRulesTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly TimeSpan Eat = TimeSpan.FromHours(3);
    private static readonly Variety N14 = Variety.Create(Company, "N14", "N14", null);

    /// <summary>1,200 birr a tonne at 12 pol; 30 birr a tonne for each point above, 40 for each point below; cutting 150 and haulage 100 a tonne.</summary>
    private static readonly PriceTerms Terms = new(1_200m, 12m, 30m, 40m, 150m, 100m);

    private static GrowerDetails Details(string code, GrowerKind kind = GrowerKind.Individual, Guid? coop = null, decimal? levy = null, bool payToCoop = false) =>
        new(code, kind, coop, levy, payToCoop, "OG-2018-014", new DateOnly(2025, 9, 1), 4.5m, "Wonji Gefersa", "CBE", $"1000{code}", null);

    private static Grower Cooperative(decimal levy = 20m) =>
        Grower.Create(Company, Guid.NewGuid(), "Wonji Outgrowers Cooperative", "0012345678", true, Details("COOP", GrowerKind.Cooperative, levy: levy), null);

    /// <summary>A smallholder farmer (B2C): not withheld on.</summary>
    private static Grower Farmer(Grower? coop = null, bool payToCoop = false) =>
        Grower.Create(Company, Guid.NewGuid(), "Ayele Bekele", null, false, Details("OG-014", coop: coop?.Id, payToCoop: payToCoop), coop);

    private static Campaign Campaign2019() => Campaign.Create(Company, "2019/20", new DateOnly(2026, 9, 11), new DateOnly(2027, 9, 10));

    private static LoadToPay Load(decimal tonnes, decimal? pol, bool cut = false, bool haul = false) => new(Guid.NewGuid(), tonnes, pol, cut, haul, Terms);

    [Fact]
    public void Cane_is_paid_at_the_price_with_the_pol_premium_or_deduction_less_cutting_haulage_services_levy_and_advances()
    {
        var coop = Cooperative();
        var farmer = Farmer(coop);
        var oldest = new AdvanceOwed(Guid.NewGuid(), 10_000m);
        var next = new AdvanceOwed(Guid.NewGuid(), 5_000m);
        var line = CanePayment.Calculate(farmer, coop, [Load(20.25m, 13.5m, cut: true, haul: true), Load(18m, 11m, haul: true)], [(Guid.NewGuid(), 5_000m)],
            [oldest, next], WithholdingTerms.EthiopianDefault);

        Assert.Equal(38.25m, line.Tonnes);
        Assert.Equal(45_900m, line.CaneValue);   // 20.25 × 1,200 + 18 × 1,200
        Assert.Equal(191.25m, line.Quality);     // 20.25 × 1.5 points × 30 − 18 × 1 point × 40
        Assert.Equal(46_091.25m, line.Gross);
        Assert.Equal(3_037.50m, line.Cutting);   // 20.25 × 150: only the load the factory cut
        Assert.Equal(3_825m, line.Haulage);      // 38.25 × 100
        Assert.Equal(5_000m, line.Services);
        Assert.Equal(765m, line.Levy);           // 38.25 × 20 for the cooperative
        Assert.Equal(0m, line.Withholding);      // a farmer: not withheld on
        Assert.Equal(15_000m, line.AdvancesRecovered);
        Assert.Equal([new AdvanceRecovery(oldest.AdvanceId, 10_000m), new AdvanceRecovery(next.AdvanceId, 5_000m)], line.Recoveries);
        Assert.Equal(18_463.75m, line.Net);      // 46,091.25 − 11,862.50 − 765 − 15,000
        Assert.Equal(0m, line.CarriedForward);
        Assert.Equal("Ayele Bekele", line.PayTo);
    }

    [Fact]
    public void Withholding_is_taken_from_a_business_above_the_threshold_and_at_30_percent_without_a_tin()
    {
        var coop = Cooperative();
        var withTin = CanePayment.Calculate(coop, null, [Load(20m, null)], [], [], WithholdingTerms.EthiopianDefault);
        Assert.Equal(24_000m, withTin.Gross);
        Assert.Equal(3m, withTin.WithholdingRatePercent);
        Assert.Equal(720m, withTin.Withholding);
        Assert.Equal(23_280m, withTin.Net);

        var noTin = Grower.Create(Company, Guid.NewGuid(), "Metehara Farmers Union", null, true, Details("UNION", GrowerKind.Cooperative), null);
        Assert.Equal(7_200m, CanePayment.Calculate(noTin, null, [Load(20m, null)], [], [], WithholdingTerms.EthiopianDefault).Withholding);

        Assert.Equal(0m, CanePayment.Calculate(coop, null, [Load(16m, null)], [], [], WithholdingTerms.EthiopianDefault).Withholding); // 19,200: below 20,000
    }

    [Fact]
    public void Services_the_cane_does_not_cover_are_carried_forward_and_no_advance_is_recovered()
    {
        var line = CanePayment.Calculate(Farmer(), null, [Load(2m, null)], [(Guid.NewGuid(), 5_000m)], [new AdvanceOwed(Guid.NewGuid(), 1_000m)],
            WithholdingTerms.EthiopianDefault);

        Assert.Equal(2_400m, line.Gross);
        Assert.Equal(0m, line.AdvancesRecovered);
        Assert.Equal(2_600m, line.CarriedForward);
        Assert.Equal(0m, line.Net);
    }

    [Fact]
    public void A_member_can_be_paid_through_the_cooperatives_bank_account()
    {
        var coop = Cooperative();
        var line = CanePayment.Calculate(Farmer(coop, payToCoop: true), coop, [Load(1m, null)], [], [], WithholdingTerms.EthiopianDefault);
        Assert.Equal("Wonji Outgrowers Cooperative", line.PayTo);
        Assert.Equal("1000COOP", line.BankAccount);
    }

    [Fact]
    public void A_cooperative_is_not_a_member_and_only_a_cooperative_takes_a_levy()
    {
        var coop = Cooperative();
        Assert.Throws<DomainException>(() => Grower.Create(Company, Guid.NewGuid(), "X", null, false, Details("X", GrowerKind.Cooperative, coop.Id), coop));
        Assert.Throws<DomainException>(() => Grower.Create(Company, Guid.NewGuid(), "X", null, false, Details("X", levy: 5m), null));
        Assert.Throws<DomainException>(() => Grower.Create(Company, Guid.NewGuid(), "X", null, false, Details("X", payToCoop: true), null));
        var member = Farmer();
        Assert.Throws<DomainException>(() => Grower.Create(Company, Guid.NewGuid(), "Y", null, false, Details("Y", coop: member.Id), member)); // not a cooperative
    }

    [Fact]
    public void A_load_is_paid_at_the_price_in_force_on_the_day_it_was_weighed()
    {
        var campaign = Campaign2019();
        var first = CanePrice.Create(campaign, new DateOnly(2026, 9, 11), Terms, null);
        var revised = CanePrice.Create(campaign, new DateOnly(2027, 1, 1), Terms with { PricePerTonne = 1_350m }, "Revised by the board");

        Assert.Null(CanePrice.On([first, revised], new DateOnly(2026, 9, 10)));
        Assert.Equal(1_200m, CanePrice.On([first, revised], new DateOnly(2026, 12, 31))!.PricePerTonne);
        Assert.Equal(1_350m, CanePrice.On([first, revised], new DateOnly(2027, 1, 1))!.PricePerTonne);
        Assert.Throws<DomainException>(() => CanePrice.Create(campaign, new DateOnly(2027, 9, 11), Terms, null)); // after the campaign
        Assert.Equal(0m, CanePrice.Create(campaign, new DateOnly(2026, 10, 1), Terms with { BasePol = null }, null).PremiumPerPoint); // no base, no adjustment
    }

    [Fact]
    public void An_advance_is_recovered_up_to_its_balance_and_is_not_cancelled_once_recovered()
    {
        var advance = GrowerAdvance.Create(Farmer(), new DateOnly(2026, 10, 1), AdvanceKind.Cash, "Land preparation advance", 10_000m, "1110");
        advance.AssignName("GAD-1");
        Assert.Throws<DomainException>(() => advance.Recover(1m)); // a draft
        advance.Submit();
        advance.Recover(4_000m);
        Assert.Equal(6_000m, advance.Balance);
        Assert.Throws<DomainException>(() => advance.Recover(6_000.01m));
        Assert.Throws<DomainException>(() => advance.EnsureCancellable());
        advance.Unrecover(4_000m);
        advance.EnsureCancellable();
        Assert.Throws<DomainException>(() => GrowerAdvance.Create(Farmer(), new DateOnly(2026, 10, 1), AdvanceKind.CarriedForward, "x", 1m, null));
        Assert.Throws<DomainException>(() => GrowerAdvance.Create(Farmer(), new DateOnly(2026, 10, 1), AdvanceKind.Cash, "x", 1m, null)); // paid from where?
    }

    [Fact]
    public void A_plot_changes_owner_only_between_crops_and_each_load_and_card_keeps_the_owner_of_its_crop()
    {
        var farmer = Farmer();
        var field = CaneField.Create(Company, new FieldDetails("OG-7", Guid.NewGuid(), 5m, 4.5m, null, IrrigationMethod.Furrow, null, "Wonji", null, null, null, null));
        field.SetOwner(farmer);
        field.Plant(N14, new DateOnly(2025, 3, 1), null, 120m);
        Assert.Equal(farmer.Id, field.CurrentCrop!.GrowerId);
        Assert.Throws<DomainException>(() => field.SetOwner(null));

        var weighed = new DateTimeOffset(2026, 12, 20, 9, 0, 0, Eat);
        var ticket = WeighbridgeTicket.Create(new TicketDetails(field, weighed, HarvestMethod.BurntManual, weighed.AddHours(-10), null, "3-B1234", null, null, 30_000m,
            11_000m, 48, null, FactoryCut: true, FactoryHauled: false));
        ticket.AssignName("WBT-9");
        Assert.Equal(farmer.Id, ticket.GrowerId);
        Assert.True(ticket.FactoryCut);
        Assert.Throws<DomainException>(() => ticket.PayIn(Guid.NewGuid())); // a draft is not paid
        ticket.RecordPol(13.24m);
        ticket.Submit();
        var run = Guid.NewGuid();
        ticket.PayIn(run);
        Assert.Throws<DomainException>(() => ticket.PayIn(Guid.NewGuid()));
        Assert.Throws<DomainException>(() => ticket.RecordPol(12m)); // paid: the pol stays
        ticket.Unpay(run);
        ticket.RecordPol(12m);
        Assert.Throws<DomainException>(() => ticket.RecordPol(45m));

        var estate = CaneField.Create(Company, new FieldDetails("W-1", Guid.NewGuid(), 22m, 20m, null, IrrigationMethod.Furrow, null, null, null, null, null, null));
        estate.Plant(N14, new DateOnly(2025, 3, 1), null, null);
        var own = WeighbridgeTicket.Create(new TicketDetails(estate, weighed, HarvestMethod.Mechanical, null, null, "3-B1", null, null, 30_000m, 11_000m, 48, null,
            FactoryCut: true));
        Assert.Null(own.GrowerId);
        Assert.False(own.FactoryCut); // only outgrower cane is charged for cutting
    }

    [Fact]
    public void A_run_pays_up_to_its_own_date_and_its_payment_is_recorded_once_after_submitting()
    {
        var campaign = Campaign2019();
        var line = CanePayment.Calculate(Farmer(), null, [Load(10m, null)], [], [], WithholdingTerms.EthiopianDefault);
        Assert.Throws<DomainException>(() => CanePaymentRun.Create(Company, campaign, new DateOnly(2027, 1, 31), new DateOnly(2027, 1, 30), [line], null));
        Assert.Throws<DomainException>(() => CanePaymentRun.Create(Company, campaign, new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 1), [], null));

        var run = CanePaymentRun.Create(Company, campaign, new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 1), [line], null);
        run.AssignName("CPR-1");
        Assert.Throws<DomainException>(() => run.RecordPayment(new DateOnly(2027, 2, 2), "1120", null)); // a draft
        run.Submit();
        Assert.Throws<DomainException>(() => run.RecordPayment(new DateOnly(2027, 1, 31), "1120", null)); // before the run
        run.RecordPayment(new DateOnly(2027, 2, 3), "1120", "CBE transfer 7781");
        Assert.NotNull(run.PaymentId);
        Assert.Equal(12_000m, run.Net);
        Assert.Throws<DomainException>(() => run.RecordPayment(new DateOnly(2027, 2, 4), "1120", null));
    }
}
