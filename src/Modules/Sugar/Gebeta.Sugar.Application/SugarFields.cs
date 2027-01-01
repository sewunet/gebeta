using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

public sealed record FieldInput(string Number, Guid SectionId, decimal GrossHa, decimal NetHa, string? SoilType, IrrigationMethod Irrigation, string? Canal, string? Village,
    decimal? Latitude, decimal? Longitude, string? Supervisor, string? Remark, Guid? GrowerId = null, Guid? CanalId = null)
{
    internal FieldDetails ToDetails() => new(Number, SectionId, GrossHa, NetHa, SoilType, Irrigation, Canal, Village, Latitude, Longitude, Supervisor, Remark, CanalId);
}

public sealed record ListFieldsQuery(Guid CompanyId, Guid? SectionId = null) : IQuery<IReadOnlyList<CaneFieldDto>>;

public sealed record GetFieldQuery(Guid Id) : IQuery<CaneFieldDto>;

public sealed record CreateFieldCommand(Guid CompanyId, FieldInput Field) : ICommand<CaneFieldDto>;

public sealed record UpdateFieldCommand(Guid Id, FieldInput Field) : ICommand<CaneFieldDto>;

public sealed record SetFieldActiveCommand(Guid Id, bool IsActive) : ICommand<CaneFieldDto>;

/// <param name="AreaHa">The area planted; the field's net area when left out.</param>
/// <param name="ProcedureId">A plant cane procedure to plan the crop from.</param>
public sealed record PlantFieldCommand(Guid Id, Guid VarietyId, DateOnly PlantedOn, decimal? AreaHa, decimal? EstimatedTch, Guid? ProcedureId = null) : ICommand<CaneFieldDto>;

/// <param name="StartedOn">The day the stools started again; the day the harvest finished when left out.</param>
public sealed record RatoonFieldCommand(Guid Id, DateOnly? StartedOn, decimal? EstimatedTch, Guid? ProcedureId = null) : ICommand<CaneFieldDto>;

/// <summary>Plans a crop from a procedure, or takes its plan off (none).</summary>
public sealed record PlanCropCommand(Guid Id, Guid CropId, Guid? ProcedureId) : ICommand<CaneFieldDto>;

public sealed record FinishHarvestCommand(Guid Id, DateOnly EndedOn) : ICommand<CaneFieldDto>;

public sealed record ReopenHarvestCommand(Guid Id) : ICommand<CaneFieldDto>;

public sealed record AbandonCropCommand(Guid Id, DateOnly On, string Reason) : ICommand<CaneFieldDto>;

public sealed record EstimateCropCommand(Guid Id, decimal? EstimatedTch) : ICommand<CaneFieldDto>;

/// <summary>Fields and their crops (docs/modules/sugar.md, "Fields and crops").</summary>
public sealed class SugarFieldsHandler(
    ISugarRepository sugar,
    ISugarEstateRepository estate,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISugarUnitOfWork unitOfWork,
    TimeProvider clock)
    : IQueryHandler<ListFieldsQuery, IReadOnlyList<CaneFieldDto>>,
      ICommandHandler<PlanCropCommand, CaneFieldDto>,
      IQueryHandler<GetFieldQuery, CaneFieldDto>,
      ICommandHandler<CreateFieldCommand, CaneFieldDto>,
      ICommandHandler<UpdateFieldCommand, CaneFieldDto>,
      ICommandHandler<SetFieldActiveCommand, CaneFieldDto>,
      ICommandHandler<PlantFieldCommand, CaneFieldDto>,
      ICommandHandler<RatoonFieldCommand, CaneFieldDto>,
      ICommandHandler<FinishHarvestCommand, CaneFieldDto>,
      ICommandHandler<ReopenHarvestCommand, CaneFieldDto>,
      ICommandHandler<AbandonCropCommand, CaneFieldDto>,
      ICommandHandler<EstimateCropCommand, CaneFieldDto>
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(WeighbridgeTicket.AddisAbaba).DateTime);

    public async Task<Result<IReadOnlyList<CaneFieldDto>>> Handle(ListFieldsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var sections = (await sugar.SectionsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Id, s => s.Code);
        var fields = await sugar.FieldsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false);
        return fields.Where(f => query.SectionId is null || f.SectionId == query.SectionId)
            .Select(f => SugarMapping.ToDto(f, sections.GetValueOrDefault(f.SectionId, "?"), Today)).ToList();
    }

    public async Task<Result<CaneFieldDto>> Handle(GetFieldQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var field = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return field is null ? Error.NotFound("Field", query.Id) : await DtoAsync(field, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<CaneFieldDto>> Handle(CreateFieldCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await access.CanAccessAsync(command.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", command.CompanyId);
        }

        if (await CheckAsync(command.CompanyId, command.Field, null, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var owner = await OwnerAsync(command.CompanyId, command.Field.GrowerId, cancellationToken).ConfigureAwait(false);
        if (owner.IsFailure)
        {
            return owner.Error!;
        }

        var input = await WithCanalAsync(command.CompanyId, command.Field, cancellationToken).ConfigureAwait(false);
        if (input.IsFailure)
        {
            return input.Error!;
        }

        CaneField field;
        try
        {
            field = CaneField.Create(command.CompanyId, input.Value.ToDetails());
            field.SetOwner(owner.Value);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        field.CreatedAt = clock.GetUtcNow();
        field.CreatedBy = currentUser.Username;
        sugar.Add(field);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(field, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<CaneFieldDto>> Handle(UpdateFieldCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var field = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (field is null)
        {
            return Error.NotFound("Field", command.Id);
        }

        if (await CheckAsync(field.CompanyId, command.Field, field.Id, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var owner = await OwnerAsync(field.CompanyId, command.Field.GrowerId, cancellationToken).ConfigureAwait(false);
        if (owner.IsFailure)
        {
            return owner.Error!;
        }

        var input = await WithCanalAsync(field.CompanyId, command.Field, cancellationToken).ConfigureAwait(false);
        if (input.IsFailure)
        {
            return input.Error!;
        }

        return await ChangeAsync(field, f =>
        {
            f.Update(input.Value.ToDetails());
            f.SetOwner(owner.Value);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A field on a canal of the register takes its code as the canal it names.</summary>
    private async Task<Result<FieldInput>> WithCanalAsync(Guid companyId, FieldInput input, CancellationToken cancellationToken)
    {
        if (input.CanalId is not { } id)
        {
            return input;
        }

        var canal = await estate.GetCanalAsync(id, cancellationToken).ConfigureAwait(false);
        return canal is null || canal.CompanyId != companyId ? Error.Validation("Choose a canal of this company.") : input with { Canal = canal.Code };
    }

    /// <summary>The procedure a crop is planned from, checked to be the company's.</summary>
    private async Task<Result<OperationProcedure?>> ProcedureAsync(Guid companyId, Guid? procedureId, CancellationToken cancellationToken)
    {
        if (procedureId is not { } id)
        {
            return (OperationProcedure?)null;
        }

        var procedure = await estate.GetProcedureAsync(id, cancellationToken).ConfigureAwait(false);
        return procedure is null || procedure.CompanyId != companyId ? Error.Validation("Choose an operation procedure of this company.") : procedure;
    }

    public async Task<Result<CaneFieldDto>> Handle(PlanCropCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var field = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (field is null)
        {
            return Error.NotFound("Field", command.Id);
        }

        var procedure = await ProcedureAsync(field.CompanyId, command.ProcedureId, cancellationToken).ConfigureAwait(false);
        if (procedure.IsFailure)
        {
            return procedure.Error!;
        }

        return await ChangeAsync(field, f =>
        {
            var crop = f.Crop(command.CropId);
            if (procedure.Value is { } p)
            {
                crop.ApplyPlan(p);
            }
            else
            {
                crop.ClearPlan();
            }

            Touch(crop);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The outgrower who owns the plot; none for the estate's own field.</summary>
    private async Task<Result<Grower?>> OwnerAsync(Guid companyId, Guid? growerId, CancellationToken cancellationToken)
    {
        if (growerId is not { } id)
        {
            return (Grower?)null;
        }

        var grower = await sugar.GetGrowerAsync(id, cancellationToken).ConfigureAwait(false);
        return grower is null || grower.CompanyId != companyId ? Error.Validation("Choose a grower of this company.") : grower;
    }

    public Task<Result<CaneFieldDto>> Handle(SetFieldActiveCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, f => f.SetActive(command.IsActive), cancellationToken);
    }

    public async Task<Result<CaneFieldDto>> Handle(PlantFieldCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var field = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (field is null)
        {
            return Error.NotFound("Field", command.Id);
        }

        var variety = await sugar.GetVarietyAsync(command.VarietyId, cancellationToken).ConfigureAwait(false);
        if (variety is null || variety.CompanyId != field.CompanyId)
        {
            return Error.Validation("Choose a variety of this company.");
        }

        var procedure = await ProcedureAsync(field.CompanyId, command.ProcedureId, cancellationToken).ConfigureAwait(false);
        if (procedure.IsFailure)
        {
            return procedure.Error!;
        }

        return await ChangeAsync(field, f =>
        {
            var crop = f.Plant(variety, command.PlantedOn, command.AreaHa, command.EstimatedTch);
            if (procedure.Value is { } p)
            {
                crop.ApplyPlan(p);
            }

            Stamp(crop);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<CaneFieldDto>> Handle(RatoonFieldCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var field = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (field is null)
        {
            return Error.NotFound("Field", command.Id);
        }

        var procedure = await ProcedureAsync(field.CompanyId, command.ProcedureId, cancellationToken).ConfigureAwait(false);
        if (procedure.IsFailure)
        {
            return procedure.Error!;
        }

        return await ChangeAsync(field, f =>
        {
            var crop = f.Ratoon(command.StartedOn, command.EstimatedTch);
            if (procedure.Value is { } p)
            {
                crop.ApplyPlan(p);
            }

            Stamp(crop);
        }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<CaneFieldDto>> Handle(FinishHarvestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var field = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (field is null)
        {
            return Error.NotFound("Field", command.Id);
        }

        DateOnly? lastLoad = null;
        if (field.CurrentCrop is { } crop)
        {
            var tickets = await sugar.SubmittedTicketsOfCropAsync(crop.Id, cancellationToken).ConfigureAwait(false);
            lastLoad = tickets.Count == 0 ? null : tickets.Max(t => t.PostingDate);
        }

        return await ChangeAsync(field, f => Touch(f.FinishHarvest(command.EndedOn, lastLoad)), cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<CaneFieldDto>> Handle(ReopenHarvestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, f => Touch(f.ReopenHarvest()), cancellationToken);
    }

    public Task<Result<CaneFieldDto>> Handle(AbandonCropCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, f => Touch(f.Abandon(command.On, command.Reason)), cancellationToken);
    }

    public Task<Result<CaneFieldDto>> Handle(EstimateCropCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, f =>
        {
            var crop = f.CurrentCrop ?? throw new DomainException("sugar.no_crop", $"Field {f.Number} has no crop on it.");
            crop.Estimate(command.EstimatedTch);
            Touch(crop);
        }, cancellationToken);
    }

    private async Task<Error?> CheckAsync(Guid companyId, FieldInput input, Guid? exceptId, CancellationToken cancellationToken)
    {
        var section = await sugar.GetSectionAsync(input.SectionId, cancellationToken).ConfigureAwait(false);
        if (section is null || section.CompanyId != companyId)
        {
            return Error.Validation("Choose a farm section of this company.");
        }

        string number;
        try
        {
            number = CaneField.NormalizeNumber(input.Number);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        return await sugar.CodeTakenAsync<CaneField>(companyId, number, exceptId, cancellationToken).ConfigureAwait(false)
            ? Error.Conflict($"There is already a field {number}.")
            : null;
    }

    private async Task<CaneField?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var field = await sugar.GetFieldAsync(id, cancellationToken).ConfigureAwait(false);
        return field is not null && await access.CanAccessAsync(field.CompanyId, cancellationToken).ConfigureAwait(false) ? field : null;
    }

    private async Task<Result<CaneFieldDto>> ChangeAsync(Guid id, Action<CaneField> change, CancellationToken cancellationToken)
    {
        var field = await AccessibleAsync(id, cancellationToken).ConfigureAwait(false);
        return field is null ? Error.NotFound("Field", id) : await ChangeAsync(field, change, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<CaneFieldDto>> ChangeAsync(CaneField field, Action<CaneField> change, CancellationToken cancellationToken)
    {
        try
        {
            change(field);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        Touch(field);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(field, cancellationToken).ConfigureAwait(false);
    }

    private async Task<CaneFieldDto> DtoAsync(CaneField field, CancellationToken cancellationToken)
    {
        var section = await sugar.GetSectionAsync(field.SectionId, cancellationToken).ConfigureAwait(false);
        return SugarMapping.ToDto(field, section?.Code ?? "?", Today);
    }

    private void Stamp(Entity entity)
    {
        entity.CreatedAt = clock.GetUtcNow();
        entity.CreatedBy = currentUser.Username;
    }

    private void Touch(Entity entity)
    {
        entity.ModifiedAt = clock.GetUtcNow();
        entity.ModifiedBy = currentUser.Username;
    }
}
