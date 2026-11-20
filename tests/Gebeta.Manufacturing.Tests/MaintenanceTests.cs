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
