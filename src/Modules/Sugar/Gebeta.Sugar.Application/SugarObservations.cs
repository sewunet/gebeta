using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

/// <summary>An observation as entered: its kind and place, and the reading of that kind (the others are left out).</summary>
/// <param name="UpdateCropEstimate">A yield estimate also becomes its crop's estimated TCH.</param>
public sealed record ObservationInput(Guid CompanyId, ObservationKind Kind, DateOnly Date, Guid? FieldId, Guid? StationId, string? ObservedBy, string? Remark,
    YieldSample? Yield = null, GrowthReading? Growth = null, WeatherReading? Weather = null, MoistureReading? Moisture = null, SmutReading? Smut = null,
    bool UpdateCropEstimate = false);

public sealed record CreateObservationCommand(ObservationInput Observation) : ICommand<FieldObservationDto>;

public sealed record UpdateObservationCommand(Guid Id, ObservationInput Observation) : ICommand<FieldObservationDto>;

public sealed record DeleteObservationCommand(Guid Id) : ICommand<FieldObservationDto>;

public sealed record GetObservationQuery(Guid Id) : IQuery<FieldObservationDto>;

public sealed record ListObservationsQuery(Guid CompanyId, ObservationKind? Kind, Guid? FieldId, DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<FieldObservationDto>>;

public sealed record ObservationReportQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<ObservationReportDto>;

/// <summary>Field observations and their report (docs/modules/sugar.md, "Field observations").</summary>
public sealed class SugarObservationsHandler(
    ISugarRepository sugar,
    ISugarEstateRepository estate,
    ICompanyAccess access,
    ICurrentUser currentUser,
    ISugarUnitOfWork unitOfWork,
    TimeProvider clock)
    : ICommandHandler<CreateObservationCommand, FieldObservationDto>,
      ICommandHandler<UpdateObservationCommand, FieldObservationDto>,
      ICommandHandler<DeleteObservationCommand, FieldObservationDto>,
      IQueryHandler<GetObservationQuery, FieldObservationDto>,
      IQueryHandler<ListObservationsQuery, IReadOnlyList<FieldObservationDto>>,
      IQueryHandler<ObservationReportQuery, ObservationReportDto>
{
    public const int MaxReportDays = 731;

    public async Task<Result<FieldObservationDto>> Handle(CreateObservationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var input = command.Observation;
        var place = await PlaceAsync(input, cancellationToken).ConfigureAwait(false);
        if (place.IsFailure)
        {
            return place.Error!;
        }

        FieldObservation observation;
        try
        {
            observation = FieldObservation.Create(input.CompanyId, Details(input), place.Value.Field, place.Value.Station);
            Estimate(observation, input, place.Value.Field);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        observation.CreatedAt = clock.GetUtcNow();
        observation.CreatedBy = currentUser.Username;
        estate.Add(observation);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(observation, place.Value.Field);
    }

    public async Task<Result<FieldObservationDto>> Handle(UpdateObservationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var observation = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (observation is null)
        {
            return Error.NotFound("Field observation", command.Id);
        }

        var input = command.Observation;
        if (input.CompanyId != observation.CompanyId)
        {
            return Error.Validation("A record stays with its company.");
        }

        var place = await PlaceAsync(input, cancellationToken).ConfigureAwait(false);
        if (place.IsFailure)
        {
            return place.Error!;
        }

        try
        {
            observation.Update(Details(input), place.Value.Field, place.Value.Station);
            Estimate(observation, input, place.Value.Field);
        }
        catch (DomainException ex)
        {
            return Error.Validation(ex.Message);
        }

        observation.ModifiedAt = clock.GetUtcNow();
        observation.ModifiedBy = currentUser.Username;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToDto(observation, place.Value.Field);
    }

    public async Task<Result<FieldObservationDto>> Handle(DeleteObservationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var observation = await AccessibleAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (observation is null)
        {
            return Error.NotFound("Field observation", command.Id);
        }

        var field = observation.FieldId is { } f ? await sugar.GetFieldAsync(f, cancellationToken).ConfigureAwait(false) : null;
        var dto = ToDto(observation, field);
        estate.Remove(observation);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return dto;
    }

    public async Task<Result<FieldObservationDto>> Handle(GetObservationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var observation = await AccessibleAsync(query.Id, cancellationToken).ConfigureAwait(false);
        if (observation is null)
        {
            return Error.NotFound("Field observation", query.Id);
        }

        var field = observation.FieldId is { } f ? await sugar.GetFieldAsync(f, cancellationToken).ConfigureAwait(false) : null;
        return ToDto(observation, field);
    }

    public async Task<Result<IReadOnlyList<FieldObservationDto>>> Handle(ListObservationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        var fields = (await sugar.FieldsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(f => f.Id);
        var list = await estate.ObservationsAsync(query.CompanyId, query.Kind, query.FieldId, query.From, query.To, cancellationToken).ConfigureAwait(false);
        return list.Select(o => ToDto(o, o.FieldId is { } f ? fields.GetValueOrDefault(f) : null)).ToList();
    }

    /// <summary>
    /// The period's weather by month and station (rainfall, rain days, temperatures, humidity, evaporation) and each day it rained; cane growth by age; each
    /// crop's yield estimate and the tonnes it gives; smut inspections; and soil moisture with the field's last irrigation.
    /// </summary>
    public async Task<Result<ObservationReportDto>> Handle(ObservationReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.To < query.From || query.To.DayNumber - query.From.DayNumber > MaxReportDays)
        {
            return Error.Validation($"Give a period of at most {MaxReportDays} days, the end after the start.");
        }

        var fields = (await sugar.FieldsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(f => f.Id);
        var all = await estate.ObservationsAsync(query.CompanyId, null, null, query.From, query.To, cancellationToken).ConfigureAwait(false);
        string StationOf(FieldObservation o) => o.StationCode ?? o.FieldNumber ?? "?";
        var weather = all.Where(o => o.Kind == ObservationKind.Weather).ToList();
        var months = weather.GroupBy(o => (Month: $"{o.Date:yyyy-MM}", Station: StationOf(o))).Select(g =>
        {
            var max = g.Where(o => o.TempMaxC is not null).Select(o => o.TempMaxC!.Value).ToList();
            var min = g.Where(o => o.TempMinC is not null).Select(o => o.TempMinC!.Value).ToList();
            var hum = g.Where(o => o.HumidityPercent is not null).Select(o => o.HumidityPercent!.Value).ToList();
            return new WeatherMonthDto(g.Key.Month, g.Key.Station, g.Count(), g.Sum(o => o.RainfallMm ?? 0m), g.Count(o => o.RainfallMm > 0m), Avg(max), Avg(min),
                Avg(hum), g.Sum(o => o.EvaporationMm ?? 0m));
        }).OrderBy(m => m.Month, StringComparer.Ordinal).ThenBy(m => m.Station, StringComparer.Ordinal).ToList();
        var rain = weather.Where(o => o.RainfallMm > 0m).OrderBy(o => o.Date).Select(o => new RainDayDto(o.Date, StationOf(o), o.RainfallMm!.Value)).ToList();

        (CaneField Field, Crop Crop)? CropOf(FieldObservation o) =>
            o.FieldId is { } f && fields.TryGetValue(f, out var field) && o.CropId is { } c && field.Crops.FirstOrDefault(x => x.Id == c) is { } crop
                ? (field, crop)
                : null;

        var growth = all.Where(o => o.Kind == ObservationKind.Growth).Select(o => (o, Of: CropOf(o))).Where(x => x.Of is not null).Select(x =>
                new GrowthPointDto(x.Of!.Value.Field.Id, x.Of.Value.Field.Number, x.Of.Value.Crop.Id, SugarMapping.LabelOf(x.Of.Value.Crop), x.Of.Value.Crop.VarietyCode,
                    x.o.Date, x.Of.Value.Crop.AgeMonths(x.o.Date), x.o.AverageHeightCm, x.o.AverageStalks, x.o.StandardHeightCm))
            .OrderBy(g => g.FieldNumber, StringComparer.Ordinal).ThenBy(g => g.Date).ToList();
        var yield = all.Where(o => o.Kind == ObservationKind.YieldEstimate && o.Tch is not null).Select(o => (o, Of: CropOf(o))).Where(x => x.Of is not null)
            .GroupBy(x => x.Of!.Value.Crop.Id).Select(g =>
            {
                var (field, crop) = g.First().Of!.Value;
                var tch = Math.Round(g.Average(x => x.o.Tch!.Value), 2, MidpointRounding.AwayFromZero);
                return new YieldEstimateRowDto(field.Id, field.Number, crop.Id, SugarMapping.LabelOf(crop), crop.AreaHa, g.Max(x => x.o.Date), g.Count(), tch,
                    Math.Round(tch * crop.AreaHa, 1, MidpointRounding.AwayFromZero), crop.EstimatedTch);
            }).OrderBy(y => y.FieldNumber, StringComparer.Ordinal).ToList();
        var smut = all.Where(o => o.Kind == ObservationKind.Smut).Select(o => new SmutRowDto(o.FieldId!.Value, o.FieldNumber!,
                CropOf(o) is { } x ? SugarMapping.LabelOf(x.Crop) : null, o.Date, o.AreaInspectedHa ?? 0m, o.StoolsUprooted ?? 0, o.WhipsUprooted ?? 0, o.WhipsPerHa))
            .OrderByDescending(s => s.WhipsPerHa).ToList();

        var moistures = all.Where(o => o.Kind == ObservationKind.SoilMoisture).ToList();
        var watered = moistures.Count == 0
            ? []
            : (await estate.IrrigationsAsync(query.CompanyId, null, null, query.To, cancellationToken).ConfigureAwait(false))
                .Where(r => r.DocStatus == DocStatus.Submitted).ToList();
        var moisture = moistures.Select(o => new MoistureRowDto(o.FieldId!.Value, o.FieldNumber!, o.Date, o.DepthCm ?? 0m, o.Moisture?.ToString() ?? "?",
                o.MoisturePercent, watered.Where(r => r.FieldId == o.FieldId && r.PostingDate <= o.Date).Select(r => (DateOnly?)(r.LastDate <= o.Date ? r.LastDate : o.Date)).Max()))
            .OrderBy(m => m.Date).ToList();
        return new ObservationReportDto(query.From, query.To, months, rain, growth, yield, smut, moisture);
    }

    private static decimal? Avg(List<decimal> values) => values.Count == 0 ? null : Math.Round(values.Average(), 1, MidpointRounding.AwayFromZero);

    private static ObservationDetails Details(ObservationInput i) =>
        new(i.Kind, i.Date, i.ObservedBy, i.Remark, i.Yield, i.Growth, i.Weather, i.Moisture, i.Smut);

    /// <summary>A yield estimate made the crop's estimate when asked for: the crop's TCH is what the estate expects to cut.</summary>
    private void Estimate(FieldObservation observation, ObservationInput input, CaneField? field)
    {
        if (!input.UpdateCropEstimate || observation.Tch is not { } tch || field is null || observation.CropId is not { } cropId)
        {
            return;
        }

        var crop = field.Crop(cropId);
        crop.Estimate(Math.Min(tch, 400m));
        crop.ModifiedAt = clock.GetUtcNow();
        crop.ModifiedBy = currentUser.Username;
    }

    private async Task<Result<(CaneField? Field, WeatherStation? Station)>> PlaceAsync(ObservationInput input, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(input.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", input.CompanyId);
        }

        CaneField? field = null;
        if (input.FieldId is { } f)
        {
            field = await sugar.GetFieldAsync(f, cancellationToken).ConfigureAwait(false);
            if (field is null || field.CompanyId != input.CompanyId)
            {
                return Error.Validation("Choose a field of this company.");
            }
        }

        WeatherStation? station = null;
        if (input.StationId is { } s)
        {
            station = await estate.GetStationAsync(s, cancellationToken).ConfigureAwait(false);
            if (station is null || station.CompanyId != input.CompanyId)
            {
                return Error.Validation("Choose a weather station of this company.");
            }
        }

        return (field, station);
    }

    private async Task<FieldObservation?> AccessibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var observation = await estate.GetObservationAsync(id, cancellationToken).ConfigureAwait(false);
        return observation is not null && await access.CanAccessAsync(observation.CompanyId, cancellationToken).ConfigureAwait(false) ? observation : null;
    }

    private static FieldObservationDto ToDto(FieldObservation o, CaneField? field)
    {
        var crop = o.CropId is { } id ? field?.Crops.FirstOrDefault(c => c.Id == id) : null;
        return new FieldObservationDto(o.Id, o.CompanyId, o.Kind.ToString(), o.Date, o.FieldId, o.FieldNumber, o.CropId, crop is null ? null : SugarMapping.LabelOf(crop),
            crop?.AgeMonths(o.Date), o.StationId, o.StationCode, o.ObservedBy, o.Remark, o.RowSpacingM, o.SampleLengthM, o.SampleRows, o.StalkCount, o.StalkWeightKg,
            o.Tch, o.StalksPerHa, o.Pickets.Select(p => new GrowthPicketDto(p.Number, p.HeightCm, p.Stalks)).ToList(), o.StandardHeightCm, o.AverageHeightCm,
            o.AverageStalks, o.RainfallMm, o.TempMaxC, o.TempMinC, o.HumidityPercent, o.EvaporationMm, o.WindKmh, o.DepthCm, o.Moisture?.ToString(), o.MoisturePercent,
            o.AreaInspectedHa, o.StoolsUprooted, o.WhipsUprooted, o.Labourers, o.WhipsPerHa);
    }
}
