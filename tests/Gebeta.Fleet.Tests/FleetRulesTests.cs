using Gebeta.Fleet.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Fleet.Tests;

public class FleetRulesTests
{
    private static readonly Guid Company = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 12, 1);

    private static Vehicle Pickup(decimal? tank = 80m) =>
        Vehicle.Create(Company, new VehicleDetails("3-a12345  aa", "Toyota", "Hilux", 2019, VehicleKind.Pickup, FuelType.Diesel, tank, null, null, null, null, null, null, null), 50_000);

    private static Driver Driver(DateOnly licenceExpires) => Domain.Driver.Create(Company, null, "Abebe Kebede", "0911000000", "aa-123456", "Public 1", licenceExpires);

    private static FuelEntry Fill(Vehicle v, DateOnly date, int km, decimal litres = 50m, PaymentMethod payment = PaymentMethod.Cash, string number = "FUE-1")
    {
        var entry = FuelEntry.Create(v, null, date, litres, litres * 110m, km, true, "Total Bole", "R-1", payment, null, null, null);
        entry.AssignName(number);
        return entry;
    }

    [Theory]
    [InlineData("3-a12345  aa", "3-A12345 AA")]
    [InlineData(" 2 - B 98765 or ", "2-B 98765 OR")]
    [InlineData("ET 4-01234", "ET 4-01234")]
    public void Plates_are_kept_as_written_on_the_plate_upper_case_with_single_spaces(string typed, string kept) =>
        Assert.Equal(kept, Vehicle.NormalizePlate(typed));

    [Fact]
    public void A_plate_too_short_is_refused() => Assert.Throws<DomainException>(() => Vehicle.NormalizePlate(" 3 "));

    [Fact]
    public void A_cash_fill_posts_fuel_expense_against_cash_on_hand_and_one_on_account_posts_nothing()
    {
        var v = Pickup();
        var cash = Fill(v, Day, 50_400);
        Assert.Equal(5_500m, cash.Total);
        Assert.Equal(110m, cash.PricePerLitre);
        Assert.Equal([new FleetJournalLine("6460", 5_500m, 0m), new FleetJournalLine("1110", 0m, 5_500m)], cash.JournalLines());

        var coupon = Fill(v, Day, 50_400, payment: PaymentMethod.OnAccount);
        Assert.False(coupon.Posts);
        Assert.Null(coupon.PaidFromAccountCode);
        Assert.Empty(coupon.JournalLines());
    }

    [Fact]
    public void A_fill_bigger_than_the_tank_is_refused_as_a_mistake()
    {
        var v = Pickup(tank: 80m);
        Assert.Equal(84m, Fill(v, Day, 50_100, litres: 84m).Litres); // 5% margin
        var ex = Assert.Throws<DomainException>(() => Fill(v, Day, 50_100, litres: 85m));
        Assert.Equal("fleet.over_tank", ex.Code);
    }

    [Fact]
    public void Readings_must_rise_with_the_dates_of_the_fills()
    {
        var v = Pickup();
        var earlier = Fill(v, Day, 50_400, number: "FUE-1");
        var later = Fill(v, Day.AddDays(10), 51_000, number: "FUE-2");

        Fill(v, Day.AddDays(5), 50_700).CheckReadingAgainst([earlier, later]);
        Assert.Equal("fleet.reading_back", Assert.Throws<DomainException>(() => Fill(v, Day.AddDays(5), 50_300).CheckReadingAgainst([earlier, later])).Code);
        Assert.Equal("fleet.reading_ahead", Assert.Throws<DomainException>(() => Fill(v, Day.AddDays(5), 51_200).CheckReadingAgainst([earlier, later])).Code);
    }

    [Fact]
    public void Consumption_is_the_distance_between_the_first_and_last_reading_over_the_fuel_put_in_after_the_first()
    {
        var v = Pickup();
        var fills = new[] { Fill(v, Day, 50_000, 60m), Fill(v, Day.AddDays(3), 50_450, 45m), Fill(v, Day.AddDays(6), 50_900, 45m) };
        Assert.Equal(10m, FuelEconomy.KmPerLitre(fills)); // 900 km on 90 litres
        Assert.Null(FuelEconomy.KmPerLitre(fills.Take(1)));
    }

    [Fact]
    public void A_vehicle_keeps_its_highest_reading()
    {
        var v = Pickup();
        v.RecordReading(50_500, Day);
        v.RecordReading(50_200, Day.AddDays(1)); // a backdated record does not wind it back
        Assert.Equal((50_500, Day), (v.OdometerKm, v.OdometerReadOn));
    }

    [Fact]
    public void A_trip_is_approved_only_for_a_driver_with_a_valid_licence_and_a_vehicle_in_service()
    {
        var v = Pickup();
        var expired = Driver(Day.AddDays(-1));
        var trip = Trip.Request(v, expired, Day, Day.AddDays(2), "Deliver to Adama branch", "Addis Ababa", "Adama", "Sales", null);
        trip.AssignName("TRP-1");
        Assert.Equal("fleet.licence_expired", Assert.Throws<DomainException>(() => trip.Approve(v, expired, "Fleet manager")).Code);

        var valid = Driver(Day.AddYears(1));
        v.ChangeStatus(VehicleStatus.OutOfService);
        Assert.Equal("fleet.out_of_service", Assert.Throws<DomainException>(() => trip.Approve(v, valid, "Fleet manager")).Code);

        v.ChangeStatus(VehicleStatus.Active);
        trip.Approve(v, valid, "Fleet manager");
        Assert.Equal(("Approved", "Fleet manager"), (trip.State, trip.ApprovedBy));
    }

    [Fact]
    public void A_completed_trip_gives_its_distance_and_can_no_longer_be_cancelled()
    {
        var v = Pickup();
        var driver = Driver(Day.AddYears(1));
        var trip = Trip.Request(v, driver, Day, null, "Collect spare parts", null, "Merkato", null, null);
        trip.AssignName("TRP-2");
        trip.Approve(v, driver, null);
        Assert.Throws<DomainException>(() => trip.Complete(Day, 50_100, 50_050, null)); // back below out
        trip.Complete(Day, 50_000, 50_036, "Parts collected");
        Assert.Equal(("Completed", 36), (trip.State, trip.DistanceKm));
        Assert.Equal("fleet.trip_completed", Assert.Throws<DomainException>(trip.Cancel).Code);
    }

    [Fact]
    public void A_service_needs_a_cost_and_its_next_service_comes_after_it()
    {
        var v = Pickup();
        ServiceRecord Service(decimal parts, decimal labour, int? nextKm = null) =>
            ServiceRecord.Create(v, Day, ServiceKind.Service, "Moenco", 50_000, "10,000 km service", parts, labour, PaymentMethod.Cash, "1120", null, "INV-9", nextKm, null, null);

        Assert.Throws<DomainException>(() => Service(0m, 0m));
        Assert.Throws<DomainException>(() => Service(3_000m, 1_000m, nextKm: 49_000));
        var s = Service(3_000m, 1_000m, nextKm: 60_000);
        Assert.Equal([new FleetJournalLine("6500", 4_000m, 0m), new FleetJournalLine("1120", 0m, 4_000m)], s.JournalLines());
    }

    [Fact]
    public void Nothing_new_is_recorded_on_a_retired_vehicle()
    {
        var v = Pickup();
        v.ChangeStatus(VehicleStatus.Retired);
        Assert.Equal("fleet.retired", Assert.Throws<DomainException>(() => Fill(v, Day, 50_100)).Code);
    }
}
