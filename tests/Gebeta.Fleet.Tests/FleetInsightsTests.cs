using Gebeta.Fleet.Application;
using Gebeta.Fleet.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Fleet.Tests;

public class FleetInsightsTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 24); // a Thursday

    private static Vehicle Truck() =>
        Vehicle.Create(Company, new VehicleDetails("3-B11111 AA", "Isuzu", "FSR", 2018, VehicleKind.Truck, FuelType.Diesel, 200m, null, null, null, null, null, null, null), 0);

    private static Driver Driver() => Domain.Driver.Create(Company, null, "Getachew Tadesse", null, "AA-3-118402", "Dry cargo 2", Today.AddYears(1));

    private static IncidentDetails Details(IncidentKind kind = IncidentKind.Accident, decimal? fine = null, decimal? repair = 40_000m, string? insurer = null,
        string? claim = null, ClaimStatus status = ClaimStatus.None, decimal? settled = null, decimal? recover = null, DateOnly? on = null) =>
        new(kind, on ?? Today.AddDays(-3), new TimeOnly(14, 30, 45), "Adama road, km 12", "Rear-ended at the Mojo junction", "TP-AD-2219", "3-A99881 OR, Nile Insurance",
            false, fine, repair, insurer, claim, status, repair, settled, recover, null);

    [Theory]
    [InlineData("2026-12-24 07:30", "2026-12-24 09:10", null)]        // a Thursday morning
    [InlineData("2026-12-24 05:10", "2026-12-24 06:20", "Night")]     // before the day starts
    [InlineData("2026-12-24 19:30", "2026-12-24 20:40", "Night")]     // after it ends
    [InlineData("2026-12-24 23:30", "2026-12-25 00:40", "Night")]     // into the next day
    [InlineData("2026-12-27 10:00", "2026-12-27 11:00", "Sunday")]
    [InlineData("2026-12-26 10:00", "2026-12-26 11:00", null)]        // Saturday is worked by default
    [InlineData("2027-01-07 10:00", "2027-01-07 11:00", "Holiday")]   // Genna
    public void A_drive_is_outside_work_at_night_on_sundays_and_on_holidays(string start, string end, string? reason)
    {
        var settings = FleetSettings.Defaults(Company);
        var holidays = new HashSet<DateOnly> { new(2027, 1, 7) };
        Assert.Equal(reason, OutsideUseRule.Reason(DateTime.Parse(start, System.Globalization.CultureInfo.InvariantCulture),
            DateTime.Parse(end, System.Globalization.CultureInfo.InvariantCulture), settings, holidays));
    }

    [Fact]
    public void A_saturday_off_and_other_hours_are_the_companys_choice()
    {
        var settings = FleetSettings.Defaults(Company);
        settings.Change(new TimeOnly(7, 30), new TimeOnly(17, 30), saturdayWorking: false, minimumKm: 5m);
        Assert.Equal("Saturday", OutsideUseRule.Reason(new DateTime(2026, 12, 26, 10, 0, 0), new DateTime(2026, 12, 26, 11, 0, 0), settings, new HashSet<DateOnly>()));
        Assert.Equal("Night", OutsideUseRule.Reason(new DateTime(2026, 12, 24, 17, 0, 0), new DateTime(2026, 12, 24, 18, 0, 0), settings, new HashSet<DateOnly>()));
        Assert.Throws<DomainException>(() => settings.Change(new TimeOnly(18, 0), new TimeOnly(6, 0), true, 2m));
        Assert.Throws<DomainException>(() => settings.Change(new TimeOnly(6, 0), new TimeOnly(18, 0), true, -1m));
    }

    [Fact]
    public void An_approved_trip_covers_its_days_and_an_open_one_runs_to_today()
    {
        var truck = Truck();
        var driver = Driver();
        var back = Trip.Request(truck, driver, Today.AddDays(-10), Today.AddDays(-8), "Flour to Addis", null, "Addis Ababa", null, null);
        back.Approve(truck, driver, "Fleet manager");
        back.Complete(Today.AddDays(-8), 100, 300, null);
        var open = Trip.Request(truck, driver, Today.AddDays(-2), Today.AddDays(1), "Hawassa", null, "Hawassa", null, null);
        open.Approve(truck, driver, "Fleet manager");
        var draft = Trip.Request(truck, driver, Today.AddDays(-5), null, "Not approved", null, "Bishoftu", null, null);
        Trip[] trips = [back, open, draft];

        Assert.True(OutsideUseRule.Covered(trips, truck.Id, Today.AddDays(-9), Today));
        Assert.False(OutsideUseRule.Covered(trips, truck.Id, Today.AddDays(-5), Today)); // only a request
        Assert.True(OutsideUseRule.Covered(trips, truck.Id, Today, Today));
        Assert.False(OutsideUseRule.Covered(trips, Guid.NewGuid(), Today, Today));
    }

    [Fact]
    public void A_driver_scores_100_less_10_for_each_event_per_1000_km()
    {
        Assert.Equal((0m, 100m), DriverScore.Of(0, 2_000));
        Assert.Equal((1.5m, 85m), DriverScore.Of(3, 2_000));
        Assert.Equal((20m, 0m), DriverScore.Of(10, 500)); // never below 0
        Assert.Equal((null, null), DriverScore.Of(1, 99)); // too little driving to judge
    }

    [Fact]
    public void The_tracker_is_asked_from_fill_to_fill_when_both_times_are_known()
    {
        var truck = Truck();
        FuelEntry Fill(DateOnly date, int km, TimeOnly? at) =>
            FuelEntry.Create(truck, null, date, 100m, 11_760m, km, true, null, null, PaymentMethod.Cash, null, null, null, at);
        var now = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.FromHours(3));

        var (from, to, exact) = FleetTrackingHandler.FillWindow([Fill(Today.AddDays(-7), 1_000, new TimeOnly(9, 15)), Fill(Today.AddDays(-2), 1_400, new TimeOnly(16, 40))], now);
        Assert.True(exact);
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 9, 15, 0, TimeSpan.FromHours(3)), from);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 16, 40, 0, TimeSpan.FromHours(3)), to);

        (from, to, exact) = FleetTrackingHandler.FillWindow([Fill(Today.AddDays(-7), 1_000, null), Fill(Today.AddDays(-2), 1_400, new TimeOnly(16, 40))], now);
        Assert.False(exact); // a time missing: the whole days
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.FromHours(3)), from);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 23, 59, 59, TimeSpan.FromHours(3)).AddTicks(9_999_999), to);
    }

    [Fact]
    public void The_fuel_quota_runs_by_ethiopian_month()
    {
        Assert.Equal(("Tahsas 2019", new DateOnly(2026, 12, 10), new DateOnly(2027, 1, 8)), FleetInsightsHandler.EthiopianMonth(Today));
        Assert.Equal(("Pagume 2018", new DateOnly(2026, 9, 6), new DateOnly(2026, 9, 10)), FleetInsightsHandler.EthiopianMonth(new DateOnly(2026, 9, 8)));
        Assert.Throws<DomainException>(() => Vehicle.Create(Company,
            new VehicleDetails("3-A1 AA", "Toyota", "Corolla", null, VehicleKind.Car, FuelType.Benzine, null, null, null, null, null, null, null, null, MonthlyFuelLitres: 0m), 0));
    }

    [Fact]
    public void An_accident_keeps_its_claim_and_closes_only_when_the_claim_is_settled_or_rejected()
    {
        var truck = Truck();
        var driver = Driver();
        var accident = VehicleIncident.Record(truck, driver, Details(insurer: "Nyala Insurance", claim: "NY-CL-7781", status: ClaimStatus.Lodged), Today);
        accident.AssignNumber("INC-2019-00001");
        Assert.Equal((new TimeOnly(14, 30), 40_000m, true), (accident.OccurredAt!.Value, accident.NetCost, accident.ClaimPending));
        Assert.Throws<DomainException>(() => accident.Close(Today)); // the claim is pending

        Assert.Throws<DomainException>(() => accident.Update(truck, driver, Details(insurer: "Nyala Insurance", claim: "NY-CL-7781", status: ClaimStatus.Settled), Today));
        accident.Update(truck, driver, Details(insurer: "Nyala Insurance", claim: "NY-CL-7781", status: ClaimStatus.Settled, settled: 35_000m, recover: 2_000m), Today);
        Assert.Equal(3_000m, accident.NetCost); // 40,000 less 35,000 from the insurer and 2,000 from the driver
        accident.Close(Today);
        Assert.Throws<DomainException>(() => accident.Update(truck, driver, Details(), Today));
        accident.Reopen();
        Assert.False(accident.IsClosed);
    }

    [Fact]
    public void A_fine_has_its_amount_and_the_driver_pays_back_at_most_it()
    {
        var truck = Truck();
        var driver = Driver();
        var fine = VehicleIncident.Record(truck, driver, Details(IncidentKind.TrafficFine, fine: 1_000m, repair: null, recover: 1_000m), Today);
        Assert.Equal(0m, fine.NetCost);
        Assert.Throws<DomainException>(() => VehicleIncident.Record(truck, driver, Details(IncidentKind.TrafficFine, fine: null, repair: null), Today));
        Assert.Throws<DomainException>(() => VehicleIncident.Record(truck, driver, Details(IncidentKind.TrafficFine, fine: 1_000m, repair: null, recover: 1_500m), Today));
        Assert.Throws<DomainException>(() => VehicleIncident.Record(truck, null, Details(IncidentKind.TrafficFine, fine: 1_000m, repair: null, recover: 500m), Today));
        Assert.Throws<DomainException>(() => VehicleIncident.Record(truck, driver, Details(fine: 500m), Today)); // an accident has no fine of its own
        Assert.Throws<DomainException>(() => VehicleIncident.Record(truck, driver, Details(status: ClaimStatus.Lodged), Today)); // a claim needs its number
        Assert.Throws<DomainException>(() => VehicleIncident.Record(truck, driver, Details(on: Today.AddDays(1)), Today));
    }
}
