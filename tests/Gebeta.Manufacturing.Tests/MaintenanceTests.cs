using Gebeta.Manufacturing.Domain.Maintenance;
using Gebeta.SharedKernel;

namespace Gebeta.Manufacturing.Tests;

public class MaintenanceTests
{
    private static readonly DateTimeOffset Stopped = new(2026, 11, 20, 8, 30, 0, TimeSpan.FromHours(3));

    private static MaintenanceRequest Breakdown() => MaintenanceRequest.Create(Guid.CreateVersion7(), "MR-1", new DateOnly(2026, 11, 20), MaintenanceType.Breakdown,
        MaintenancePriority.Urgent, null, "Mill 3 gearbox", null, "Gearbox bearing overheating; mill stopped.", "shift.a", Stopped);

    [Fact]
    public void Downtime_runs_from_the_stop_until_the_machine_runs_again()
    {
        var request = Breakdown();
        Assert.Null(request.DowntimeHours);
        request.Complete(Stopped.AddHours(6.5), "Bearing replaced.");
        Assert.Equal((MaintenanceStatus.Completed, 6.5m), (request.Status, request.DowntimeHours));
        Assert.Throws<DomainException>(() => request.LogLabour(new MaintenanceLabour(Guid.CreateVersion7(), "Abebe", new DateOnly(2026, 11, 20), 1m, null)));
    }

    [Fact]
    public void Technicians_log_at_most_24_hours_a_day_and_a_request_with_work_is_completed_not_cancelled()
    {
        var request = Breakdown();
        var abebe = Guid.CreateVersion7();
        request.LogLabour(new MaintenanceLabour(abebe, "Abebe Kebede", new DateOnly(2026, 11, 20), 12m, "Night shift"));
        Assert.Equal(MaintenanceStatus.InProgress, request.Status);
        Assert.Throws<DomainException>(() => request.LogLabour(new MaintenanceLabour(abebe, "Abebe Kebede", new DateOnly(2026, 11, 20), 13m, null)));
        request.LogLabour(new MaintenanceLabour(abebe, "Abebe Kebede", new DateOnly(2026, 11, 21), 4m, null));
        Assert.Equal(16m, request.LabourHours);
        Assert.Throws<DomainException>(() => request.Cancel());
        Assert.Throws<DomainException>(() => request.Complete(Stopped.AddHours(-1), null)); // ran again before it stopped
    }

    [Fact]
    public void A_request_needs_the_equipment_and_a_description()
    {
        Assert.Throws<DomainException>(() => MaintenanceRequest.Create(Guid.CreateVersion7(), "MR-2", new DateOnly(2026, 11, 20), MaintenanceType.Preventive,
            MaintenancePriority.Normal, null, " ", null, "Grease", null, null));
        var nothingDone = MaintenanceRequest.Create(Guid.CreateVersion7(), "MR-3", new DateOnly(2026, 11, 20), MaintenanceType.Overhaul, MaintenancePriority.Low, null,
            "Boiler 2", null, "Off-crop overhaul: retube.", null, null);
        nothingDone.Cancel();
        Assert.Equal(MaintenanceStatus.Cancelled, nothingDone.Status);
    }
}

public class MaintenancePlanTests
{
    private static readonly DateOnly Start = new(2026, 7, 8); // Hamle 1, the fiscal year's first day

    private static MaintenancePlan Plan(int? days, decimal? hours) => MaintenancePlan.Create(Guid.CreateVersion7(), "Mill 3 gearbox service", Guid.CreateVersion7(), "Mill 3",
        null, MaintenanceType.Preventive, MaintenancePriority.Normal, "Change oil; check bearings.", days, hours, Start);

    [Fact]
    public void A_plan_is_due_by_days_or_by_running_hours_whichever_comes_first()
    {
        var plan = Plan(90, 500m);
        Assert.Equal((false, 0.5m), (plan.Status(Start.AddDays(45), 100m).Due, plan.Status(Start.AddDays(45), 100m).Progress));
        Assert.True(plan.Status(Start.AddDays(45), 520m).Due);   // the hours came first
        Assert.True(plan.Status(Start.AddDays(90), 10m).Due);    // the days came first
        Assert.Equal(Start.AddDays(90), plan.Status(Start, 0m).NextDate);
    }

    [Fact]
    public void A_raised_plan_waits_for_its_request_and_completing_it_restarts_the_count()
    {
        var plan = Plan(90, null);
        var request = Guid.CreateVersion7();
        plan.Raised(request, "MR-1");
        Assert.False(plan.Status(Start.AddDays(120), 0m).Due); // one request at a time
        Assert.Throws<DomainException>(() => plan.Raised(Guid.CreateVersion7(), "MR-2"));
        var done = new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(3));
        plan.RequestClosed(request, done);
        Assert.Null(plan.OpenRequestId);
        Assert.Equal(new DateOnly(2027, 2, 18), plan.Status(new DateOnly(2026, 11, 21), 0m).NextDate); // 90 days from the service
    }

    [Fact]
    public void A_plan_needs_an_interval_and_running_hours_need_a_workstation()
    {
        Assert.Throws<DomainException>(() => Plan(null, null));
        Assert.Throws<DomainException>(() => MaintenancePlan.Create(Guid.CreateVersion7(), "Boiler", null, "Boiler 2", null, MaintenanceType.Overhaul, MaintenancePriority.High,
            "Retube", null, 1000m, Start));
        var overhaul = MaintenancePlan.Create(Guid.CreateVersion7(), "Off-crop overhaul", null, "Boiler 2", null, MaintenanceType.Overhaul, MaintenancePriority.High, "Retube",
            365, null, Start);
        Assert.True(overhaul.Status(Start.AddDays(365), 0m).Due);
    }
}
