using Gebeta.Application;
using Gebeta.Fleet.Contracts;
using Gebeta.Fleet.Domain;
using Gebeta.SharedKernel;

namespace Gebeta.Fleet.Application;

/// <param name="Payment">Cash posts the fill (expense against <paramref name="PaidFromAccountCode"/>, cash on hand by default); OnAccount posts nothing.</param>
/// <param name="AmendedFromId">A cancelled fill this one corrects: it gets the next number and shows what it replaces.</param>
public sealed record CreateFuelCommand(Guid CompanyId, Guid VehicleId, Guid? DriverId, DateOnly Date, decimal Litres, decimal Amount, int OdometerKm, bool FullTank,
    string? Station, string? ReceiptNumber, PaymentMethod Payment, string? PaidFromAccountCode, string? ExpenseAccountCode, string? Remark, Guid? AmendedFromId = null,
    TimeOnly? Time = null)
    : ICommand<FuelEntryDto>;

public sealed record UpdateFuelCommand(Guid Id, CreateFuelCommand Body) : ICommand<FuelEntryDto>;

public sealed record DeleteFuelCommand(Guid Id) : ICommand<FuelEntryDto>;

public sealed record SubmitFuelCommand(Guid Id) : ICommand<FuelEntryDto>;

public sealed record CancelFuelCommand(Guid Id) : ICommand<FuelEntryDto>;

public sealed record GetFuelQuery(Guid Id) : IQuery<FuelEntryDto>;

public sealed record ListFuelQuery(Guid CompanyId, DateOnly? From, DateOnly? To, Guid? VehicleId) : IQuery<IReadOnlyList<FuelEntryDto>>;

public sealed record CreateServiceCommand(Guid CompanyId, Guid VehicleId, DateOnly Date, ServiceKind Kind, string? Garage, int? OdometerKm, string Description,
    decimal PartsCost, decimal LabourCost, PaymentMethod Payment, string? PaidFromAccountCode, string? ExpenseAccountCode, string? ReceiptNumber, int? NextServiceKm,
    DateOnly? NextServiceDate, string? Remark, Guid? AmendedFromId = null) : ICommand<ServiceRecordDto>;

public sealed record UpdateServiceCommand(Guid Id, CreateServiceCommand Body) : ICommand<ServiceRecordDto>;

public sealed record DeleteServiceCommand(Guid Id) : ICommand<ServiceRecordDto>;

public sealed record SubmitServiceCommand(Guid Id) : ICommand<ServiceRecordDto>;

public sealed record CancelServiceCommand(Guid Id) : ICommand<ServiceRecordDto>;

public sealed record GetServiceQuery(Guid Id) : IQuery<ServiceRecordDto>;

public sealed record ListServicesQuery(Guid CompanyId, DateOnly? From, DateOnly? To, Guid? VehicleId) : IQuery<IReadOnlyList<ServiceRecordDto>>;

public sealed record CreateTripCommand(Guid CompanyId, Guid VehicleId, Guid DriverId, DateOnly Departure, DateOnly? ExpectedReturn, string Purpose, string? Origin,
    string Destination, string? RequestedBy, string? Passengers, Guid? AmendedFromId = null) : ICommand<TripDto>;

public sealed record UpdateTripCommand(Guid Id, CreateTripCommand Body) : ICommand<TripDto>;

public sealed record DeleteTripCommand(Guid Id) : ICommand<TripDto>;

public sealed record ApproveTripCommand(Guid Id) : ICommand<TripDto>;

public sealed record CompleteTripCommand(Guid Id, DateOnly ReturnedOn, int OdometerOut, int OdometerIn, string? Remark) : ICommand<TripDto>;

public sealed record CancelTripCommand(Guid Id) : ICommand<TripDto>;

public sealed record GetTripQuery(Guid Id) : IQuery<TripDto>;

public sealed record ListTripsQuery(Guid CompanyId, DateOnly? From, DateOnly? To, Guid? VehicleId) : IQuery<IReadOnlyList<TripDto>>;

/// <summary>
/// Fuel fills and services (docs/modules/fleet.md): drafts edited or deleted, submitted (a cash payment posts its journal through Accounting,
/// <see cref="FleetJournalRequested"/>), cancelled (the journal reversed) and amended with the next number.
/// </summary>
public sealed class FleetCostsHandler(
    IFleetRepository fleet,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IFleetNumbers numbers,
    IFleetUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateFuelCommand, FuelEntryDto>,
      ICommandHandler<UpdateFuelCommand, FuelEntryDto>,
      ICommandHandler<DeleteFuelCommand, FuelEntryDto>,
      ICommandHandler<SubmitFuelCommand, FuelEntryDto>,
      ICommandHandler<CancelFuelCommand, FuelEntryDto>,
      IQueryHandler<GetFuelQuery, FuelEntryDto>,
      IQueryHandler<ListFuelQuery, IReadOnlyList<FuelEntryDto>>,
      ICommandHandler<CreateServiceCommand, ServiceRecordDto>,
      ICommandHandler<UpdateServiceCommand, ServiceRecordDto>,
      ICommandHandler<DeleteServiceCommand, ServiceRecordDto>,
      ICommandHandler<SubmitServiceCommand, ServiceRecordDto>,
      ICommandHandler<CancelServiceCommand, ServiceRecordDto>,
      IQueryHandler<GetServiceQuery, ServiceRecordDto>,
      IQueryHandler<ListServicesQuery, IReadOnlyList<ServiceRecordDto>>
{
    public const string FuelPattern = "FUE-.FY.-.#####";
    public const string ServicePattern = "VSR-.FY.-.#####";

    // ---------------------------------------------------------------- fuel

    public async Task<Result<FuelEntryDto>> Handle(CreateFuelCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildFuelAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var entry = built.Value;
        if (await AmendAsync(entry, command.AmendedFromId, (Guid id, CancellationToken ct) => fleet.GetFuelAsync(id, ct), cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await SaveNewAsync(entry, FuelPattern, cancellationToken).ConfigureAwait(false);
        return await FuelDtoAsync(entry, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<FuelEntryDto>> Handle(UpdateFuelCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, (Guid id, CancellationToken ct) => fleet.GetFuelAsync(id, ct), cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Fuel entry", command.Id);
        }

        if (EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildFuelAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (await ReplaceAsync(draft, built.Value, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await FuelDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<FuelEntryDto>> Handle(DeleteFuelCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, (Guid id, CancellationToken ct) => fleet.GetFuelAsync(id, ct), cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Fuel entry", command.Id);
        }

        var shown = await FuelDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DeleteAsync(draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>Checks the reading against the vehicle's other fills, keeps the highest reading on the vehicle, and posts a cash fill.</summary>
    public async Task<Result<FuelEntryDto>> Handle(SubmitFuelCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var entry = await AccessibleAsync(command.Id, (Guid id, CancellationToken ct) => fleet.GetFuelAsync(id, ct), cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return Error.NotFound("Fuel entry", command.Id);
        }

        var vehicle = (await fleet.GetVehicleAsync(entry.VehicleId, cancellationToken).ConfigureAwait(false))!;
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            vehicle.EnsureInFleet();
            entry.CheckReadingAgainst(await fleet.SubmittedFuelAsync(vehicle.Id, cancellationToken).ConfigureAwait(false));
            entry.Submit();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        vehicle.RecordReading(entry.OdometerKm, entry.PostingDate);
        Touch(entry);
        PublishJournal(entry, $"Fuel {entry.VehiclePlate}: {entry.Litres:0.###} l{(entry.Station is { } s ? " at " + s : string.Empty)}");
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await FuelDtoAsync(entry, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<FuelEntryDto>> Handle(CancelFuelCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var entry = await AccessibleAsync(command.Id, (Guid id, CancellationToken ct) => fleet.GetFuelAsync(id, ct), cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return Error.NotFound("Fuel entry", command.Id);
        }

        if (await CancelAsync(entry, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await FuelDtoAsync(entry, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<FuelEntryDto>> Handle(GetFuelQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var entry = await AccessibleAsync(query.Id, (Guid id, CancellationToken ct) => fleet.GetFuelAsync(id, ct), cancellationToken).ConfigureAwait(false);
        return entry is null ? Error.NotFound("Fuel entry", query.Id) : await FuelDtoAsync(entry, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<FuelEntryDto>>> Handle(ListFuelQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await fleet.ListFuelAsync(query.CompanyId, query.From, query.To, query.VehicleId, cancellationToken).ConfigureAwait(false);

        // The distance since the vehicle's previous submitted fill in the list, and the consumption it shows.
        var previous = new Dictionary<Guid, FuelEntry>();
        foreach (var f in list.Where(f => f.DocStatus == DocStatus.Submitted).OrderBy(f => f.OdometerKm).ThenBy(f => f.PostingDate))
        {
            if (previous.TryGetValue(f.VehicleId, out var before))
            {
                previous[f.Id] = before;
            }

            previous[f.VehicleId] = f;
        }

        return list.Select(f => ToDto(f, previous.GetValueOrDefault(f.Id), null, null)).ToList();
    }

    private async Task<Result<FuelEntry>> BuildFuelAsync(CreateFuelCommand c, CancellationToken cancellationToken)
    {
        var vehicle = await CompanyVehicleAsync(c.CompanyId, c.VehicleId, cancellationToken).ConfigureAwait(false);
        if (vehicle.IsFailure)
        {
            return vehicle.Error!;
        }

        Driver? driver = null;
        if (c.DriverId is { } driverId)
        {
            driver = await fleet.GetDriverAsync(driverId, cancellationToken).ConfigureAwait(false);
            if (driver is null || driver.CompanyId != c.CompanyId)
            {
                return Error.Validation("Choose a driver of this company.");
            }
        }

        try
        {
            return FuelEntry.Create(vehicle.Value, driver, c.Date, c.Litres, c.Amount, c.OdometerKm, c.FullTank, c.Station, c.ReceiptNumber, c.Payment,
                c.PaidFromAccountCode, c.ExpenseAccountCode, c.Remark, c.Time);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    private async Task<FuelEntryDto> FuelDtoAsync(FuelEntry entry, CancellationToken cancellationToken)
    {
        var before = entry.DocStatus == DocStatus.Submitted
            ? (await fleet.SubmittedFuelAsync(entry.VehicleId, cancellationToken).ConfigureAwait(false))
                .Where(f => f.Id != entry.Id && f.OdometerKm <= entry.OdometerKm && f.PostingDate <= entry.PostingDate)
                .OrderByDescending(f => f.OdometerKm).ThenByDescending(f => f.PostingDate).FirstOrDefault()
            : null;
        var amendedFrom = entry.AmendedFromId is { } from ? await unitOfWork.DocumentAsync<FuelEntry>(from, cancellationToken).ConfigureAwait(false) : null;
        var amendedBy = entry.DocStatus == DocStatus.Cancelled ? await unitOfWork.AmendmentOfAsync<FuelEntry>(entry.Id, cancellationToken).ConfigureAwait(false) : null;
        return ToDto(entry, before, amendedFrom, amendedBy);
    }

    private static FuelEntryDto ToDto(FuelEntry f, FuelEntry? before, DocumentLink? amendedFrom, DocumentLink? amendedBy)
    {
        int? km = before is null ? null : f.OdometerKm - before.OdometerKm;
        return new FuelEntryDto(f.Id, f.Name, f.CompanyId, f.VehicleId, f.VehiclePlate, f.DriverId, f.DriverName, f.PostingDate, f.FuelType.ToString(), f.Litres, f.Amount,
            f.PricePerLitre, f.OdometerKm, f.FullTank, f.Station, f.ReceiptNumber, f.Payment.ToString(), f.PaidFromAccountCode, f.ExpenseAccountCode, f.Remark,
            f.DocStatus.ToString(), km, km is > 0 ? Math.Round(km.Value / f.Litres, 2, MidpointRounding.AwayFromZero) : null, f.AmendedFromId, amendedFrom?.Number,
            amendedBy?.Id, amendedBy?.Number, f.FilledAt);
    }

    // ---------------------------------------------------------------- services

    public async Task<Result<ServiceRecordDto>> Handle(CreateServiceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildServiceAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var record = built.Value;
        if (await AmendAsync(record, command.AmendedFromId, (Guid id, CancellationToken ct) => fleet.GetServiceAsync(id, ct), cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        await SaveNewAsync(record, ServicePattern, cancellationToken).ConfigureAwait(false);
        return await ServiceDtoAsync(record, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<ServiceRecordDto>> Handle(UpdateServiceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, (Guid id, CancellationToken ct) => fleet.GetServiceAsync(id, ct), cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Vehicle service", command.Id);
        }

        if (EditRefusal(draft, command.Body.CompanyId) is { } refused)
        {
            return refused;
        }

        var built = await BuildServiceAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        if (await ReplaceAsync(draft, built.Value, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await ServiceDtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<ServiceRecordDto>> Handle(DeleteServiceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, (Guid id, CancellationToken ct) => fleet.GetServiceAsync(id, ct), cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Vehicle service", command.Id);
        }

        var shown = await ServiceDtoAsync(draft, cancellationToken).ConfigureAwait(false);
        return await DeleteAsync(draft, cancellationToken).ConfigureAwait(false) is { } failed ? failed : shown;
    }

    /// <summary>Keeps the reading on the vehicle, takes the garage's advice on the next service, and posts a cash payment.</summary>
    public async Task<Result<ServiceRecordDto>> Handle(SubmitServiceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var record = await AccessibleAsync(command.Id, (Guid id, CancellationToken ct) => fleet.GetServiceAsync(id, ct), cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return Error.NotFound("Vehicle service", command.Id);
        }

        var vehicle = (await fleet.GetVehicleAsync(record.VehicleId, cancellationToken).ConfigureAwait(false))!;
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            vehicle.EnsureInFleet();
            record.Submit();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        if (record.OdometerKm is { } km)
        {
            vehicle.RecordReading(km, record.PostingDate);
        }

        if (record.NextServiceKm is not null || record.NextServiceDate is not null)
        {
            var latest = await fleet.LatestPlannedServiceAsync(vehicle.Id, cancellationToken).ConfigureAwait(false);
            if (latest is null || latest.PostingDate <= record.PostingDate)
            {
                vehicle.PlanNextService(record.NextServiceKm, record.NextServiceDate);
            }
        }

        Touch(record);
        PublishJournal(record, $"{record.Kind} of {record.VehiclePlate}{(record.Garage is { } g ? " at " + g : string.Empty)}: {record.Description}");
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ServiceDtoAsync(record, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reverses a cash payment; the vehicle's next service goes back to what the latest remaining service advised.</summary>
    public async Task<Result<ServiceRecordDto>> Handle(CancelServiceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var record = await AccessibleAsync(command.Id, (Guid id, CancellationToken ct) => fleet.GetServiceAsync(id, ct), cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return Error.NotFound("Vehicle service", command.Id);
        }

        if (await CancelAsync(record, cancellationToken, async () =>
            {
                var vehicle = (await fleet.GetVehicleAsync(record.VehicleId, cancellationToken).ConfigureAwait(false))!;
                var latest = await fleet.LatestPlannedServiceAsync(vehicle.Id, cancellationToken).ConfigureAwait(false);
                vehicle.PlanNextService(latest?.NextServiceKm, latest?.NextServiceDate); // the cancelled record is no longer submitted in the database
            }).ConfigureAwait(false) is { } failed)
        {
            return failed;
        }

        return await ServiceDtoAsync(record, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<ServiceRecordDto>> Handle(GetServiceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var record = await AccessibleAsync(query.Id, (Guid id, CancellationToken ct) => fleet.GetServiceAsync(id, ct), cancellationToken).ConfigureAwait(false);
        return record is null ? Error.NotFound("Vehicle service", query.Id) : await ServiceDtoAsync(record, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<ServiceRecordDto>>> Handle(ListServicesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return (await fleet.ListServicesAsync(query.CompanyId, query.From, query.To, query.VehicleId, cancellationToken).ConfigureAwait(false))
            .Select(s => ToDto(s, null, null)).ToList();
    }

    private async Task<Result<ServiceRecord>> BuildServiceAsync(CreateServiceCommand c, CancellationToken cancellationToken)
    {
        var vehicle = await CompanyVehicleAsync(c.CompanyId, c.VehicleId, cancellationToken).ConfigureAwait(false);
        if (vehicle.IsFailure)
        {
            return vehicle.Error!;
        }

        try
        {
            return ServiceRecord.Create(vehicle.Value, c.Date, c.Kind, c.Garage, c.OdometerKm, c.Description, c.PartsCost, c.LabourCost, c.Payment, c.PaidFromAccountCode,
                c.ExpenseAccountCode, c.ReceiptNumber, c.NextServiceKm, c.NextServiceDate, c.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    private async Task<ServiceRecordDto> ServiceDtoAsync(ServiceRecord record, CancellationToken cancellationToken)
    {
        var amendedFrom = record.AmendedFromId is { } from ? await unitOfWork.DocumentAsync<ServiceRecord>(from, cancellationToken).ConfigureAwait(false) : null;
        var amendedBy = record.DocStatus == DocStatus.Cancelled ? await unitOfWork.AmendmentOfAsync<ServiceRecord>(record.Id, cancellationToken).ConfigureAwait(false) : null;
        return ToDto(record, amendedFrom, amendedBy);
    }

    private static ServiceRecordDto ToDto(ServiceRecord s, DocumentLink? amendedFrom, DocumentLink? amendedBy) => new(s.Id, s.Name, s.CompanyId, s.VehicleId,
        s.VehiclePlate, s.PostingDate, s.Kind.ToString(), s.Garage, s.OdometerKm, s.Description, s.PartsCost, s.LabourCost, s.Total, s.Payment.ToString(),
        s.PaidFromAccountCode, s.ExpenseAccountCode, s.ReceiptNumber, s.NextServiceKm, s.NextServiceDate, s.Remark, s.DocStatus.ToString(), s.AmendedFromId,
        amendedFrom?.Number, amendedBy?.Id, amendedBy?.Number);

    // ---------------------------------------------------------------- shared

    private async Task<Result<Vehicle>> CompanyVehicleAsync(Guid companyId, Guid vehicleId, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(companyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", companyId);
        }

        var vehicle = await fleet.GetVehicleAsync(vehicleId, cancellationToken).ConfigureAwait(false);
        if (vehicle is null || vehicle.CompanyId != companyId)
        {
            return Error.Validation("Choose a vehicle of this company.");
        }

        return vehicle;
    }

    private async Task<T?> AccessibleAsync<T>(Guid id, Func<Guid, CancellationToken, Task<T?>> load, CancellationToken cancellationToken)
        where T : DocumentBase
    {
        var document = await load(id, cancellationToken).ConfigureAwait(false);
        return document is not null && await access.CanAccessAsync(document.CompanyId, cancellationToken).ConfigureAwait(false) ? document : null;
    }

    private static Error? EditRefusal(FleetCost draft, Guid companyId) =>
        draft.DocStatus != DocStatus.Draft
            ? Error.Validation($"{draft.Name} is {draft.DocStatus.ToString().ToLowerInvariant()}: only a draft is edited. Cancel it and amend it instead.")
            : draft.CompanyId != companyId ? Error.Validation("A record stays with its company.") : null;

    /// <summary>Marks a new record as the correction of a cancelled one of the same kind, which may be replaced once.</summary>
    private async Task<Error?> AmendAsync<T>(T record, Guid? amendedFromId, Func<Guid, CancellationToken, Task<T?>> load, CancellationToken cancellationToken)
        where T : DocumentBase
    {
        if (amendedFromId is not { } amends)
        {
            return null;
        }

        var cancelled = await AccessibleAsync(amends, load, cancellationToken).ConfigureAwait(false);
        if (cancelled is null || cancelled.CompanyId != record.CompanyId)
        {
            return Error.NotFound(record.DocumentType, amends);
        }

        if (await unitOfWork.AmendmentOfAsync<T>(amends, cancellationToken).ConfigureAwait(false) is { } already)
        {
            return Error.Validation($"{cancelled.Name} is already replaced by {already.Number}; amend that one instead.");
        }

        try
        {
            record.MarkAsAmendmentOf(cancelled);
            return null;
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    private async Task SaveNewAsync(DocumentBase document, string pattern, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        document.AssignName(await numbers.NextAsync(document.CompanyId, document.DocumentType, pattern, document.PostingDate, cancellationToken).ConfigureAwait(false));
        document.CreatedAt = clock.GetUtcNow();
        document.CreatedBy = currentUser.Username;
        switch (document)
        {
            case FuelEntry f:
                fleet.Add(f);
                break;
            case ServiceRecord s:
                fleet.Add(s);
                break;
            default:
                throw new InvalidOperationException($"{document.GetType().Name} is not a fleet cost.");
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<Error?> ReplaceAsync<T>(T draft, T rebuilt, CancellationToken cancellationToken)
        where T : DocumentBase
    {
        try
        {
            unitOfWork.ReplaceDraft(draft, rebuilt);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(draft);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    private async Task<Error?> DeleteAsync(DocumentBase draft, CancellationToken cancellationToken)
    {
        try
        {
            unitOfWork.DeleteDraft(draft);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    private async Task<Error?> CancelAsync(FleetCost record, CancellationToken cancellationToken, Func<Task>? after = null)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            record.Cancel();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(record);
        if (record.Posts)
        {
            unitOfWork.Publish(new FleetJournalCancelled(record.Id, record.ModifiedAt!.Value));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (after is not null)
        {
            await after().ConfigureAwait(false);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    private void PublishJournal(FleetCost record, string remark)
    {
        if (!record.Posts)
        {
            return;
        }

        unitOfWork.Publish(new FleetJournalRequested(record.Id, record.Name!, record.CompanyId, record.PostingDate, remark.Length > 500 ? remark[..500] : remark,
            record.JournalLines().Select(l => new Contracts.FleetJournalLine(l.AccountCode, l.Debit, l.Credit)).ToList(), record.ModifiedAt!.Value));
    }

    private void Touch(Entity entity)
    {
        entity.ModifiedAt = clock.GetUtcNow();
        entity.ModifiedBy = currentUser.Username;
    }
}

/// <summary>
/// Trips (docs/modules/fleet.md): requested as drafts (edited or deleted), approved by someone with the right to (the vehicle must be free and in
/// service, the driver's licence valid), completed with the readings, cancelled before they took place, and amended with the next number.
/// </summary>
public sealed class FleetTripsHandler(
    IFleetRepository fleet,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IFleetNumbers numbers,
    IFleetUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateTripCommand, TripDto>,
      ICommandHandler<UpdateTripCommand, TripDto>,
      ICommandHandler<DeleteTripCommand, TripDto>,
      ICommandHandler<ApproveTripCommand, TripDto>,
      ICommandHandler<CompleteTripCommand, TripDto>,
      ICommandHandler<CancelTripCommand, TripDto>,
      IQueryHandler<GetTripQuery, TripDto>,
      IQueryHandler<ListTripsQuery, IReadOnlyList<TripDto>>
{
    public const string TripPattern = "TRP-.FY.-.#####";

    public async Task<Result<TripDto>> Handle(CreateTripCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var built = await BuildAsync(command, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        var trip = built.Value;
        if (command.AmendedFromId is { } amends)
        {
            var cancelled = await AccessibleAsync(amends, cancellationToken).ConfigureAwait(false);
            if (cancelled is null || cancelled.CompanyId != command.CompanyId)
            {
                return Error.NotFound("Vehicle trip", amends);
            }

            if (await unitOfWork.AmendmentOfAsync<Trip>(amends, cancellationToken).ConfigureAwait(false) is { } already)
            {
                return Error.Validation($"{cancelled.Name} is already replaced by {already.Number}; amend that one instead.");
            }

            try
            {
                trip.MarkAsAmendmentOf(cancelled);
            }
            catch (DomainException ex)
            {
                return Error.Validation(ex.Message);
            }
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        trip.AssignName(await numbers.NextAsync(trip.CompanyId, trip.DocumentType, TripPattern, trip.PostingDate, cancellationToken).ConfigureAwait(false));
        trip.CreatedAt = clock.GetUtcNow();
        trip.CreatedBy = currentUser.Username;
        fleet.Add(trip);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(trip, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TripDto>> Handle(UpdateTripCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Vehicle trip", command.Id);
        }

        if (draft.DocStatus != DocStatus.Draft || draft.CompanyId != command.Body.CompanyId)
        {
            return Error.Validation(draft.DocStatus != DocStatus.Draft
                ? $"{draft.Name} is no longer a request: only a draft is edited. Cancel it and amend it instead."
                : "A trip stays with its company.");
        }

        var built = await BuildAsync(command.Body with { AmendedFromId = null }, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure)
        {
            return built.Error!;
        }

        try
        {
            unitOfWork.ReplaceDraft(draft, built.Value);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(draft);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TripDto>> Handle(DeleteTripCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var draft = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Error.NotFound("Vehicle trip", command.Id);
        }

        var shown = await DtoAsync(draft, cancellationToken).ConfigureAwait(false);
        try
        {
            unitOfWork.DeleteDraft(draft);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return shown;
    }

    public async Task<Result<TripDto>> Handle(ApproveTripCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var trip = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (trip is null)
        {
            return Error.NotFound("Vehicle trip", command.Id);
        }

        var vehicle = (await fleet.GetVehicleAsync(trip.VehicleId, cancellationToken).ConfigureAwait(false))!;
        var driver = (await fleet.GetDriverAsync(trip.DriverId, cancellationToken).ConfigureAwait(false))!;
        if (await fleet.OpenTripAsync(vehicle.Id, trip.Id, cancellationToken).ConfigureAwait(false) is { } other)
        {
            return Error.Conflict($"{vehicle.PlateNumber} is out on {other.Name} to {other.Destination}; record its return first.");
        }

        try
        {
            trip.Approve(vehicle, driver, currentUser.FullName ?? currentUser.Username);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(trip);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false); // one open trip per vehicle is also a unique index
        return await DtoAsync(trip, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TripDto>> Handle(CompleteTripCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var trip = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (trip is null)
        {
            return Error.NotFound("Vehicle trip", command.Id);
        }

        try
        {
            trip.Complete(command.ReturnedOn, command.OdometerOut, command.OdometerIn, command.Remark);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        var vehicle = (await fleet.GetVehicleAsync(trip.VehicleId, cancellationToken).ConfigureAwait(false))!;
        vehicle.RecordReading(command.OdometerIn, command.ReturnedOn);
        Touch(trip);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(trip, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TripDto>> Handle(CancelTripCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var trip = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (trip is null)
        {
            return Error.NotFound("Vehicle trip", command.Id);
        }

        try
        {
            trip.Cancel();
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(trip);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(trip, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<TripDto>> Handle(GetTripQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var trip = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return trip is null ? Error.NotFound("Vehicle trip", query.Id) : await DtoAsync(trip, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<TripDto>>> Handle(ListTripsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var today = FleetDue.Today(clock);
        return (await fleet.ListTripsAsync(query.CompanyId, query.From, query.To, query.VehicleId, cancellationToken).ConfigureAwait(false))
            .Select(t => ToDto(t, today, null, null)).ToList();
    }

    private async Task<Result<Trip>> BuildAsync(CreateTripCommand c, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(c.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", c.CompanyId);
        }

        var vehicle = await fleet.GetVehicleAsync(c.VehicleId, cancellationToken).ConfigureAwait(false);
        if (vehicle is null || vehicle.CompanyId != c.CompanyId)
        {
            return Error.Validation("Choose a vehicle of this company.");
        }

        var driver = await fleet.GetDriverAsync(c.DriverId, cancellationToken).ConfigureAwait(false);
        if (driver is null || driver.CompanyId != c.CompanyId)
        {
            return Error.Validation("Choose a driver of this company.");
        }

        try
        {
            return Trip.Request(vehicle, driver, c.Departure, c.ExpectedReturn, c.Purpose, c.Origin, c.Destination, c.RequestedBy, c.Passengers);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }
    }

    private async Task<Trip?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var trip = await fleet.GetTripAsync(id, cancellationToken).ConfigureAwait(false);
        return trip is not null && await access.CanAccessAsync(trip.CompanyId, cancellationToken).ConfigureAwait(false) ? trip : null;
    }

    private async Task<TripDto> DtoAsync(Trip trip, CancellationToken cancellationToken)
    {
        var amendedFrom = trip.AmendedFromId is { } from ? await unitOfWork.DocumentAsync<Trip>(from, cancellationToken).ConfigureAwait(false) : null;
        var amendedBy = trip.DocStatus == DocStatus.Cancelled ? await unitOfWork.AmendmentOfAsync<Trip>(trip.Id, cancellationToken).ConfigureAwait(false) : null;
        return ToDto(trip, FleetDue.Today(clock), amendedFrom, amendedBy);
    }

    /// <summary>An approved trip still out after its expected return is overdue.</summary>
    private static TripDto ToDto(Trip t, DateOnly today, DocumentLink? amendedFrom, DocumentLink? amendedBy) => new(t.Id, t.Name, t.CompanyId, t.VehicleId, t.VehiclePlate,
        t.DriverId, t.DriverName, t.PostingDate, t.ExpectedReturn, t.RequestedBy, t.Purpose, t.Origin, t.Destination, t.Passengers, t.ReturnedOn, t.OdometerOut,
        t.OdometerIn, t.DistanceKm, t.ReturnRemark, t.DocStatus.ToString(), t.State,
        t.DocStatus == DocStatus.Submitted && !t.IsCompleted && t.ExpectedReturn is { } back && today > back, t.ApprovedBy, t.AmendedFromId, amendedFrom?.Number,
        amendedBy?.Id, amendedBy?.Number);

    private void Touch(Entity entity)
    {
        entity.ModifiedAt = clock.GetUtcNow();
        entity.ModifiedBy = currentUser.Username;
    }
}
