using Gebeta.Application;
using Gebeta.Manufacturing.Contracts;
using Gebeta.Manufacturing.Domain.Maintenance;
using Gebeta.Manufacturing.Domain.Workstations;
using Gebeta.Manufacturing.Domain.WorkOrders;
using Gebeta.SharedKernel;

namespace Gebeta.Manufacturing.Application;

public sealed record CreateDepartmentCommand(Guid CompanyId, string Code, string Name) : ICommand<MaintenanceDepartmentDto>;

public sealed record UpdateDepartmentCommand(Guid Id, string Code, string Name, bool IsActive) : ICommand<MaintenanceDepartmentDto>;

public sealed record ListDepartmentsQuery(Guid CompanyId) : IQuery<IReadOnlyList<MaintenanceDepartmentDto>>;

/// <param name="WorkstationId">The machine, when it is a workstation; <paramref name="Equipment"/> otherwise (or as well, e.g. "Mill 3, gearbox").</param>
/// <param name="DownFrom">When the machine stopped, if it did.</param>
public sealed record CreateMaintenanceRequestCommand(Guid CompanyId, DateOnly RequestDate, MaintenanceType Type, MaintenancePriority Priority, Guid? WorkstationId,
    string? Equipment, Guid? DepartmentId, string Description, DateTimeOffset? DownFrom) : ICommand<MaintenanceRequestDto>;

public sealed record LogMaintenanceLabourCommand(Guid Id, Guid EmployeeId, DateOnly Date, decimal Hours, string? Note) : ICommand<MaintenanceRequestDto>;

public sealed record PartInput(Guid ItemId, decimal Qty);

/// <summary>Spare parts used: with Stock, issued from <paramref name="WarehouseId"/> to 6500 Repairs and Maintenance; without, recorded by quantity.</summary>
public sealed record UseMaintenancePartsCommand(Guid Id, DateOnly Date, Guid? WarehouseId, IReadOnlyList<PartInput> Parts) : ICommand<MaintenanceRequestDto>;

public sealed record CompleteMaintenanceCommand(Guid Id, DateTimeOffset? DownTo, string? Note) : ICommand<MaintenanceRequestDto>;

public sealed record CancelMaintenanceCommand(Guid Id) : ICommand<MaintenanceRequestDto>;

public sealed record GetMaintenanceRequestQuery(Guid Id) : IQuery<MaintenanceRequestDto>;

public sealed record MaintenancePlanInput(string Name, Guid? WorkstationId, string? Equipment, Guid? DepartmentId, MaintenanceType Type, MaintenancePriority Priority,
    string Work, int? EveryDays, decimal? EveryRunningHours, DateOnly StartDate, bool IsActive);

public sealed record CreateMaintenancePlanCommand(Guid CompanyId, MaintenancePlanInput Input) : ICommand<MaintenancePlanDto>;

public sealed record UpdateMaintenancePlanCommand(Guid Id, MaintenancePlanInput Input) : ICommand<MaintenancePlanDto>;

public sealed record ListMaintenancePlansQuery(Guid CompanyId) : IQuery<IReadOnlyList<MaintenancePlanDto>>;

/// <summary>Raises a request from a plan now (due or not), or from every due plan of the company when <paramref name="PlanId"/> is null.</summary>
public sealed record RaiseFromPlansCommand(Guid CompanyId, Guid? PlanId) : ICommand<IReadOnlyList<MaintenanceRequestDto>>;

/// <param name="OpenOnly">Only requests not yet completed or cancelled, whatever their date.</param>
public sealed record ListMaintenanceRequestsQuery(Guid CompanyId, DateOnly From, DateOnly To, bool OpenOnly) : IQuery<IReadOnlyList<MaintenanceRequestDto>>;

/// <summary>Maintenance requests and departments (replaces the custom maintenance_request, maintenance_department, maintenance_employee, maintenance_material_table).</summary>
public sealed class MaintenanceHandler(
    IMaintenanceRepository maintenance,
    IWorkstationRepository workstations,
    IItemDirectory items,
    IWorkOrderRepository workOrders,
    IEmployeeDirectory employees,
    IProductionStockAccess stock,
    ICompanyAccess access,
    ICurrentUser currentUser,
    IManufacturingNumbers numbers,
    IManufacturingUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateDepartmentCommand, MaintenanceDepartmentDto>, ICommandHandler<UpdateDepartmentCommand, MaintenanceDepartmentDto>,
      IQueryHandler<ListDepartmentsQuery, IReadOnlyList<MaintenanceDepartmentDto>>, ICommandHandler<CreateMaintenanceRequestCommand, MaintenanceRequestDto>,
      ICommandHandler<LogMaintenanceLabourCommand, MaintenanceRequestDto>, ICommandHandler<UseMaintenancePartsCommand, MaintenanceRequestDto>,
      ICommandHandler<CompleteMaintenanceCommand, MaintenanceRequestDto>, ICommandHandler<CancelMaintenanceCommand, MaintenanceRequestDto>,
      IQueryHandler<GetMaintenanceRequestQuery, MaintenanceRequestDto>, IQueryHandler<ListMaintenanceRequestsQuery, IReadOnlyList<MaintenanceRequestDto>>,
      ICommandHandler<CreateMaintenancePlanCommand, MaintenancePlanDto>, ICommandHandler<UpdateMaintenancePlanCommand, MaintenancePlanDto>,
      IQueryHandler<ListMaintenancePlansQuery, IReadOnlyList<MaintenancePlanDto>>, ICommandHandler<RaiseFromPlansCommand, IReadOnlyList<MaintenanceRequestDto>>
{
    public const string Pattern = "MR-.FY.-.#####";
    private const string DocumentType = "Maintenance Request";

    public async Task<Result<MaintenanceDepartmentDto>> Handle(CreateDepartmentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var code = command.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        if ((await maintenance.DepartmentsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Any(d => d.Code == code))
        {
            return Error.Conflict($"A department {code} already exists.");
        }

        MaintenanceDepartment department;
        try
        {
            department = MaintenanceDepartment.Create(command.CompanyId, command.Code ?? string.Empty, command.Name ?? string.Empty);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        department.CreatedAt = clock.GetUtcNow();
        department.CreatedBy = currentUser.Username;
        maintenance.Add(department);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(department);
    }

    public async Task<Result<MaintenanceDepartmentDto>> Handle(UpdateDepartmentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var department = await maintenance.GetDepartmentAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (department is null || !await access.CanAccessAsync(department.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Department", command.Id);
        }

        var code = command.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        if ((await maintenance.DepartmentsAsync(department.CompanyId, cancellationToken).ConfigureAwait(false)).Any(d => d.Code == code && d.Id != department.Id))
        {
            return Error.Conflict($"A department {code} already exists.");
        }

        try
        {
            department.Define(command.Code ?? string.Empty, command.Name ?? string.Empty, command.IsActive);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        department.ModifiedAt = clock.GetUtcNow();
        department.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(department);
    }

    public async Task<Result<IReadOnlyList<MaintenanceDepartmentDto>>> Handle(ListDepartmentsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        return Result.Success<IReadOnlyList<MaintenanceDepartmentDto>>((await maintenance.DepartmentsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .OrderBy(d => d.Code, StringComparer.Ordinal).Select(ToDto).ToList());
    }

    public async Task<Result<MaintenanceRequestDto>> Handle(CreateMaintenanceRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        Workstation? station = null;
        if (command.WorkstationId is { } stationId
            && ((station = await workstations.GetAsync(stationId, cancellationToken).ConfigureAwait(false)) is null || station.CompanyId != command.CompanyId))
        {
            return Error.Validation("The machine must be one of this company's workstations.");
        }

        if (command.DepartmentId is { } departmentId)
        {
            var department = await maintenance.GetDepartmentAsync(departmentId, cancellationToken).ConfigureAwait(false);
            if (department is null || department.CompanyId != command.CompanyId || !department.IsActive)
            {
                return Error.Validation("Choose an active maintenance department of this company.");
            }
        }

        // The number is taken inside the transaction; a request that fails its checks rolls it back, so no number is lost.
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        MaintenanceRequest named;
        try
        {
            var equipment = string.IsNullOrWhiteSpace(command.Equipment) ? station is null ? string.Empty : $"{station.Code} · {station.Name}" : command.Equipment;
            named = MaintenanceRequest.Create(command.CompanyId,
                await numbers.NextAsync(command.CompanyId, DocumentType, Pattern, command.RequestDate, cancellationToken).ConfigureAwait(false),
                command.RequestDate, command.Type, command.Priority, station?.Id, equipment, command.DepartmentId, command.Description ?? string.Empty, currentUser.Username,
                command.DownFrom);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        named.CreatedAt = clock.GetUtcNow();
        named.CreatedBy = currentUser.Username;
        maintenance.Add(named);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(named, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MaintenanceRequestDto>> Handle(LogMaintenanceLabourCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (request is null)
        {
            return Error.NotFound("Maintenance request", command.Id);
        }

        var employee = await employees.GetAsync(command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null || employee.CompanyId != request.CompanyId)
        {
            return Error.Validation("The technician must be an employee of this company.");
        }

        return await ChangeAsync(request, r => r.LogLabour(new MaintenanceLabour(employee.Id, employee.FullName, command.Date, command.Hours,
            string.IsNullOrWhiteSpace(command.Note) ? null : command.Note.Trim())), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MaintenanceRequestDto>> Handle(UseMaintenancePartsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (request is null)
        {
            return Error.NotFound("Maintenance request", command.Id);
        }

        if (request.Status is MaintenanceStatus.Completed or MaintenanceStatus.Cancelled)
        {
            return Error.Validation($"{request.Name} is {request.Status.ToString().ToLowerInvariant()}.");
        }

        var catalogue = (await items.ListAsync(request.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var wanted = (command.Parts ?? []).Where(p => p.Qty > 0m).ToList();
        if (wanted.Count == 0 || wanted.Any(p => !catalogue.ContainsKey(p.ItemId)))
        {
            return Error.Validation("Each spare part must be an item of this company, with a quantity.");
        }

        decimal value = 0m;
        (string Number, Guid Id)? entry = null;
        if (stock.Available)
        {
            if (command.WarehouseId is not { } warehouse)
            {
                return Error.Validation("Choose the store the spare parts are taken from.");
            }

            var (movement, problem) = await stock.IssueToExpenseAsync(request.CompanyId, request.Name, command.Date, ProductionAccounts.RepairsAndMaintenance,
                wanted.Select(p => new ProductionStockLine(p.ItemId, p.Qty, null, warehouse)).ToList(), cancellationToken).ConfigureAwait(false);
            if (movement is null)
            {
                return Error.Validation(problem ?? "Stock refused the issue.");
            }

            (value, entry) = (movement.Value, (movement.Number, movement.EntryId));
        }

        // The entry's value is shared among its lines by quantity × the item's share; one line takes it all.
        var total = wanted.Sum(p => p.Qty);
        var parts = wanted.Select((p, i) => new MaintenancePart(p.ItemId, catalogue[p.ItemId].Code, catalogue[p.ItemId].Name, catalogue[p.ItemId].Uom, p.Qty,
            i == wanted.Count - 1 ? value - wanted.Take(i).Sum(x => Rounding.ToCurrency(value * x.Qty / total)) : Rounding.ToCurrency(value * p.Qty / total),
            entry?.Number, entry?.Id)).ToList();
        return await ChangeAsync(request, r => r.UseParts(parts), cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MaintenanceRequestDto>> Handle(CompleteMaintenanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        return request is null
            ? Error.NotFound("Maintenance request", command.Id)
            : await ChangeAsync(request, r => r.Complete(command.DownTo, command.Note, clock.GetUtcNow()), cancellationToken, closesPlan: true).ConfigureAwait(false);
    }

    public async Task<Result<MaintenanceRequestDto>> Handle(CancelMaintenanceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        return request is null ? Error.NotFound("Maintenance request", command.Id) : await ChangeAsync(request, r => r.Cancel(), cancellationToken, closesPlan: true).ConfigureAwait(false);
    }

    public async Task<Result<MaintenanceRequestDto>> Handle(GetMaintenanceRequestQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var request = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return request is null ? Error.NotFound("Maintenance request", query.Id) : await ToDtoAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<MaintenanceRequestDto>>> Handle(ListMaintenanceRequestsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = await maintenance.ListAsync(query.CompanyId, query.OpenOnly ? DateOnly.MinValue : query.From, query.OpenOnly ? DateOnly.MaxValue : query.To, cancellationToken)
            .ConfigureAwait(false);
        var (stations, departments) = await LookupsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MaintenanceRequestDto>>(list
            .Where(r => !query.OpenOnly || r.Status is MaintenanceStatus.Open or MaintenanceStatus.InProgress)
            .OrderByDescending(r => r.Priority).ThenBy(r => r.RequestDate).ThenBy(r => r.Name, StringComparer.Ordinal)
            .Select(r => ToDto(r, stations, departments)).ToList());
    }

    private async Task<Result<MaintenanceRequestDto>> ChangeAsync(MaintenanceRequest request, Action<MaintenanceRequest> change, CancellationToken cancellationToken,
        bool closesPlan = false)
    {
        try
        {
            change(request);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        // A request raised from a plan frees the plan when it is completed (the count restarts) or cancelled.
        if (closesPlan && request.PlanId is { } planId && await maintenance.GetPlanAsync(planId, cancellationToken).ConfigureAwait(false) is { } plan)
        {
            plan.RequestClosed(request.Id, request.Status == MaintenanceStatus.Completed ? request.CompletedAt : null);
        }

        request.ModifiedAt = clock.GetUtcNow();
        request.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ToDtoAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MaintenancePlanDto>> Handle(CreateMaintenancePlanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var checkedInput = await CheckPlanAsync(command.CompanyId, command.Input, cancellationToken).ConfigureAwait(false);
        if (checkedInput.IsFailure)
        {
            return checkedInput.Error!;
        }

        MaintenancePlan plan;
        try
        {
            var i = command.Input;
            plan = MaintenancePlan.Create(command.CompanyId, i.Name ?? string.Empty, i.WorkstationId, checkedInput.Value, i.DepartmentId, i.Type, i.Priority, i.Work ?? string.Empty,
                i.EveryDays, i.EveryRunningHours, i.StartDate);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        plan.CreatedAt = clock.GetUtcNow();
        plan.CreatedBy = currentUser.Username;
        maintenance.Add(plan);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await PlanDtoAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<MaintenancePlanDto>> Handle(UpdateMaintenancePlanCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var plan = await maintenance.GetPlanAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (plan is null || !await access.CanAccessAsync(plan.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Maintenance plan", command.Id);
        }

        var checkedInput = await CheckPlanAsync(plan.CompanyId, command.Input, cancellationToken).ConfigureAwait(false);
        if (checkedInput.IsFailure)
        {
            return checkedInput.Error!;
        }

        try
        {
            var i = command.Input;
            plan.Define(i.Name ?? string.Empty, i.WorkstationId, checkedInput.Value, i.DepartmentId, i.Type, i.Priority, i.Work ?? string.Empty, i.EveryDays, i.EveryRunningHours,
                i.StartDate, i.IsActive);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        plan.ModifiedAt = clock.GetUtcNow();
        plan.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await PlanDtoAsync(plan, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<MaintenancePlanDto>>> Handle(ListMaintenancePlansQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var list = new List<MaintenancePlanDto>();
        foreach (var plan in (await maintenance.PlansAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            list.Add(await PlanDtoAsync(plan, cancellationToken).ConfigureAwait(false));
        }

        return list.OrderByDescending(p => p.Due).ThenByDescending(p => p.Progress).ToList();
    }

    public async Task<Result<IReadOnlyList<MaintenanceRequestDto>>> Handle(RaiseFromPlansCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        var plans = (await maintenance.PlansAsync(command.CompanyId, cancellationToken).ConfigureAwait(false)).Where(p => command.PlanId is null || p.Id == command.PlanId).ToList();
        if (command.PlanId is { } wanted && plans.Count == 0)
        {
            return Error.NotFound("Maintenance plan", wanted);
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(3)).DateTime);
        var raised = new List<MaintenanceRequest>();
        foreach (var plan in plans)
        {
            if (plan.OpenRequestId is not null || !plan.IsActive)
            {
                if (command.PlanId is not null)
                {
                    return Error.Validation(plan.OpenRequestId is not null ? $"{plan.Name} already has {plan.OpenRequestNumber} open." : $"{plan.Name} is paused.");
                }

                continue;
            }

            if (command.PlanId is null && !plan.Status(today, await RunningHoursAsync(plan, cancellationToken).ConfigureAwait(false)).Due)
            {
                continue;
            }

            // Each request is numbered and saved on its own, so one plan's failure leaves the others raised.
            await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            var request = MaintenanceRequest.Create(plan.CompanyId, await numbers.NextAsync(plan.CompanyId, DocumentType, Pattern, today, cancellationToken).ConfigureAwait(false),
                today, plan.Type, plan.Priority, plan.WorkstationId, plan.Equipment, plan.DepartmentId, $"{plan.Name}: {plan.Work}".Length > 2000 ? plan.Work : $"{plan.Name}: {plan.Work}",
                currentUser.Username, null);
            request.FromPlan(plan.Id);
            request.CreatedAt = clock.GetUtcNow();
            request.CreatedBy = currentUser.Username;
            maintenance.Add(request);
            plan.Raised(request.Id, request.Name);
            plan.ModifiedAt = clock.GetUtcNow();
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            raised.Add(request);
        }

        var (stations, departments) = await LookupsAsync(command.CompanyId, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MaintenanceRequestDto>>(raised.Select(r => ToDto(r, stations, departments)).ToList());
    }

    /// <summary>The equipment name (the workstation's when none is given), after checking the workstation and department belong to the company.</summary>
    private async Task<Result<string>> CheckPlanAsync(Guid companyId, MaintenancePlanInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        Workstation? station = null;
        if (input.WorkstationId is { } stationId
            && ((station = await workstations.GetAsync(stationId, cancellationToken).ConfigureAwait(false)) is null || station.CompanyId != companyId))
        {
            return Error.Validation("The machine must be one of this company's workstations.");
        }

        if (input.DepartmentId is { } departmentId)
        {
            var department = await maintenance.GetDepartmentAsync(departmentId, cancellationToken).ConfigureAwait(false);
            if (department is null || department.CompanyId != companyId)
            {
                return Error.Validation("Choose a maintenance department of this company.");
            }
        }

        return string.IsNullOrWhiteSpace(input.Equipment) ? station is null ? string.Empty : $"{station.Code} · {station.Name}" : input.Equipment.Trim();
    }

    private async Task<decimal> RunningHoursAsync(MaintenancePlan plan, CancellationToken cancellationToken)
    {
        if (plan.WorkstationId is not { } station || plan.EveryRunningHours is null)
        {
            return 0m;
        }

        var since = plan.LastDoneAt ?? new DateTimeOffset(plan.StartDate.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(3));
        return Math.Round(await workOrders.MinutesOnWorkstationAsync(plan.CompanyId, station, since, cancellationToken).ConfigureAwait(false) / 60m, 2);
    }

    private async Task<MaintenancePlanDto> PlanDtoAsync(MaintenancePlan p, CancellationToken cancellationToken)
    {
        var hours = await RunningHoursAsync(p, cancellationToken).ConfigureAwait(false);
        var (due, progress, next) = p.Status(DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromHours(3)).DateTime), hours);
        var (stations, departments) = await LookupsAsync(p.CompanyId, cancellationToken).ConfigureAwait(false);
        return new MaintenancePlanDto(p.Id, p.CompanyId, p.Name, p.WorkstationId, p.WorkstationId is { } w ? stations.GetValueOrDefault(w)?.Code : null, p.Equipment, p.DepartmentId,
            p.DepartmentId is { } d ? departments.GetValueOrDefault(d)?.Name : null, p.Type.ToString(), p.Priority.ToString(), p.Work, p.EveryDays, p.EveryRunningHours, p.StartDate,
            p.IsActive, p.LastDoneAt, p.OpenRequestId, p.OpenRequestNumber, hours, progress, due, next);
    }

    private async Task<MaintenanceRequest?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var request = await maintenance.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return request is not null && await access.CanAccessAsync(request.CompanyId, cancellationToken).ConfigureAwait(false) ? request : null;
    }

    private async Task<(Dictionary<Guid, Workstation>, Dictionary<Guid, MaintenanceDepartment>)> LookupsAsync(Guid companyId, CancellationToken cancellationToken) =>
        ((await workstations.ListAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id),
         (await maintenance.DepartmentsAsync(companyId, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id));

    private async Task<MaintenanceRequestDto> ToDtoAsync(MaintenanceRequest request, CancellationToken cancellationToken)
    {
        var (stations, departments) = await LookupsAsync(request.CompanyId, cancellationToken).ConfigureAwait(false);
        return ToDto(request, stations, departments);
    }

    private MaintenanceRequestDto ToDto(MaintenanceRequest r, Dictionary<Guid, Workstation> stations, Dictionary<Guid, MaintenanceDepartment> departments) =>
        new(r.Id, r.Name, r.CompanyId, r.RequestDate, r.Type.ToString(), r.Priority.ToString(), r.WorkstationId,
            r.WorkstationId is { } w ? stations.GetValueOrDefault(w)?.Code : null, r.Equipment, r.DepartmentId,
            r.DepartmentId is { } d ? departments.GetValueOrDefault(d)?.Name : null, r.Description, r.RequestedBy, r.Status.ToString(), r.DownFrom, r.DownTo, r.DowntimeHours,
            r.CompletionNote, r.Labour.Select(l => new MaintenanceLabourDto(l.EmployeeId, l.EmployeeName, l.Date, l.Hours, l.Note)).ToList(),
            r.Parts.Select(p => new MaintenancePartDto(p.ItemId, p.ItemCode, p.ItemName, p.Uom, p.Qty, p.Value, p.StockEntryNumber, p.StockEntryId)).ToList(),
            r.LabourHours, r.PartsValue, stock.Available, r.PlanId);

    private static MaintenanceDepartmentDto ToDto(MaintenanceDepartment d) => new(d.Id, d.CompanyId, d.Code, d.Name, d.IsActive);
}

/// <summary>Downtime per machine between two dates (inclusive, Addis Ababa time): a month, the crushing season or the fiscal year.</summary>
public sealed record DowntimeReportQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<DowntimeReportDto>;

/// <summary>The downtime report: maintenance requests' stops and job-card running hours per machine.</summary>
public sealed class DowntimeReportHandler(IMaintenanceRepository maintenance, IWorkstationRepository workstations, IWorkOrderRepository workOrders, ICompanyAccess access)
    : IQueryHandler<DowntimeReportQuery, DowntimeReportDto>
{
    private static readonly TimeSpan Addis = TimeSpan.FromHours(3);

    public async Task<Result<DowntimeReportDto>> Handle(DowntimeReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.To < query.From || query.To.DayNumber - query.From.DayNumber > 400)
        {
            return Error.Validation("Choose a period of at most a year (a fiscal year is Hamle 1 to Sene 30).");
        }

        var from = new DateTimeOffset(query.From.ToDateTime(TimeOnly.MinValue), Addis);
        var to = new DateTimeOffset(query.To.AddDays(1).ToDateTime(TimeOnly.MinValue), Addis);
        // A stop that began up to a year earlier can still run into the period.
        var requests = await maintenance.ListAsync(query.CompanyId, query.From.AddDays(-366), query.To, cancellationToken).ConfigureAwait(false);
        var names = (await workstations.ListAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id, w => $"{w.Code} · {w.Name}");
        var running = await workOrders.HoursByWorkstationAsync(query.CompanyId, from, to, cancellationToken).ConfigureAwait(false);
        var rows = DowntimeAnalysis.Build(requests, running, names, from, to, query.From, query.To);
        return new DowntimeReportDto(query.From, query.To,
            rows.Select(r => new MachineDowntimeDto(r.WorkstationId, r.Equipment, r.Breakdowns, r.BreakdownHours, r.PlannedHours, r.DowntimeHours, r.RunningHours, r.Mttr, r.Mtbf,
                r.Availability, r.Requests, r.LabourHours, r.PartsValue, r.StillDown)).ToList(),
            rows.Sum(r => r.Breakdowns), rows.Sum(r => r.BreakdownHours), rows.Sum(r => r.PlannedHours), rows.Sum(r => r.LabourHours), rows.Sum(r => r.PartsValue));
    }
}
