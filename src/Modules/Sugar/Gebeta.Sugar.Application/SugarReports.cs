using Gebeta.Application;
using Gebeta.SharedKernel;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

/// <param name="CampaignId">The current campaign when left out.</param>
public sealed record YieldReportQuery(Guid CompanyId, Guid? CampaignId) : IQuery<YieldReportDto>;

public sealed record CaneSupplyQuery(Guid CompanyId, DateOnly From, DateOnly To) : IQuery<CaneSupplyReportDto>;

public sealed record FieldCostQuery(Guid CompanyId, Guid? CampaignId) : IQuery<FieldCostReportDto>;

/// <summary>Yield by campaign, the daily cane supply and the field costs (docs/modules/sugar.md, "Reports").</summary>
public sealed class SugarReportsHandler(ISugarRepository sugar, ICompanyAccess access, TimeProvider clock)
    : IQueryHandler<YieldReportQuery, YieldReportDto>,
      IQueryHandler<CaneSupplyQuery, CaneSupplyReportDto>,
      IQueryHandler<FieldCostQuery, FieldCostReportDto>
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(WeighbridgeTicket.AddisAbaba).DateTime);

    public async Task<Result<YieldReportDto>> Handle(YieldReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var campaign = await CampaignAsync(query.CompanyId, query.CampaignId, cancellationToken).ConfigureAwait(false);
        if (campaign.IsFailure)
        {
            return campaign.Error!;
        }

        var c = campaign.Value;
        var sections = (await sugar.SectionsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Id, s => s.Code);
        var rows = new List<(YieldRowDto Row, Crop Crop)>();
        foreach (var field in await sugar.FieldsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            // A crop belongs to the campaign its harvest finished in, or, while it is being cut, the one its harvest started in.
            foreach (var crop in field.Crops.Where(cr => cr.HarvestEndedOn is { } end ? c.Covers(end) : cr.HarvestStartedOn is { } start && c.Covers(start)))
            {
                var difference = crop.Tch is { } tch && crop.EstimatedTch is { } est ? tch - est : (decimal?)null;
                rows.Add((new YieldRowDto(field.Id, field.Number, sections.GetValueOrDefault(field.SectionId, "?"), crop.Id, crop.VarietyCode, crop.Cycle,
                    SugarMapping.LabelOf(crop), crop.AreaHa, crop.StartedOn, crop.HarvestEndedOn, crop.AgeMonths(Today), crop.Tonnes, crop.Tch, crop.Tchm,
                    crop.EstimatedTch, difference, crop.TotalCost, crop.CostPerHa, crop.CostPerTonne, crop.Status.ToString()), crop));
            }
        }

        var ordered = rows.OrderBy(r => r.Row.SectionCode, StringComparer.Ordinal).ThenBy(r => r.Row.FieldNumber, StringComparer.Ordinal).ToList();
        return new YieldReportDto(c.Id, c.Name, ordered.Select(r => r.Row).ToList(),
            ordered.GroupBy(r => r.Crop.VarietyCode).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => Total(g.Key, g.Select(r => r.Crop))).ToList(),
            ordered.GroupBy(r => r.Crop.Cycle).OrderBy(g => g.Key).Select(g => Total(SugarMapping.LabelOf(g.First().Crop), g.Select(r => r.Crop))).ToList(),
            Total("Total", ordered.Select(r => r.Crop)));
    }

    public async Task<Result<CaneSupplyReportDto>> Handle(CaneSupplyQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await access.CanAccessAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", query.CompanyId);
        }

        if (query.To < query.From || query.To.DayNumber - query.From.DayNumber > 400)
        {
            return Error.Validation("Give a period of at most 400 days, ending on or after it starts.");
        }

        var sections = (await sugar.SectionsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Id, s => s.Code);
        var fieldSections = (await sugar.FieldsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .ToDictionary(f => f.Id, f => sections.GetValueOrDefault(f.SectionId, "?"));
        var tickets = (await sugar.TicketsAsync(query.CompanyId, query.From, query.To, null, cancellationToken).ConfigureAwait(false))
            .Where(t => t.DocStatus == DocStatus.Submitted).ToList();
        var rows = tickets.GroupBy(t => (t.PostingDate, Section: fieldSections.GetValueOrDefault(t.FieldId, "?"), t.Method))
            .OrderBy(g => g.Key.PostingDate).ThenBy(g => g.Key.Section, StringComparer.Ordinal).ThenBy(g => g.Key.Method)
            .Select(g => new CaneSupplyRowDto(g.Key.PostingDate, g.Key.Section, g.Key.Method.ToString(), g.Count(), g.Sum(t => t.NetTonnes),
                g.Where(t => t.IsStale).Sum(t => t.NetTonnes)))
            .ToList();
        var days = tickets.GroupBy(t => t.PostingDate).OrderBy(g => g.Key)
            .Select(g => new CaneSupplyDayDto(g.Key, g.Count(), g.Sum(t => t.NetTonnes), g.Where(t => t.IsStale).Sum(t => t.NetTonnes))).ToList();
        return new CaneSupplyReportDto(query.From, query.To, rows, days, tickets.Count, tickets.Sum(t => t.NetTonnes), tickets.Where(t => t.IsStale).Sum(t => t.NetTonnes));
    }

    public async Task<Result<FieldCostReportDto>> Handle(FieldCostQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var campaign = await CampaignAsync(query.CompanyId, query.CampaignId, cancellationToken).ConfigureAwait(false);
        if (campaign.IsFailure)
        {
            return campaign.Error!;
        }

        var c = campaign.Value;
        var sections = (await sugar.SectionsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Id, s => s.Code);
        var fieldSections = (await sugar.FieldsAsync(query.CompanyId, cancellationToken).ConfigureAwait(false))
            .ToDictionary(f => f.Id, f => sections.GetValueOrDefault(f.SectionId, "?"));
        var cards = (await sugar.JobCardsAsync(query.CompanyId, c.StartsOn, c.EndsOn, null, cancellationToken).ConfigureAwait(false))
            .Where(j => j.DocStatus == DocStatus.Submitted).ToList();
        var rows = cards.GroupBy(j => (j.FieldId, j.FieldNumber, j.Stage))
            .Select(g => new FieldCostRowDto(g.Key.FieldId, g.Key.FieldNumber, fieldSections.GetValueOrDefault(g.Key.FieldId, "?"), g.Key.Stage.ToString(), g.Count(),
                g.Sum(j => j.Quantity), g.Sum(j => j.MachineCost), g.Sum(j => j.FuelCost), g.Sum(j => j.LabourCost), g.Sum(j => j.MaterialCost), g.Sum(j => j.TotalCost)))
            .OrderBy(r => r.SectionCode, StringComparer.Ordinal).ThenBy(r => r.FieldNumber, StringComparer.Ordinal).ThenBy(r => Enum.Parse<OperationStage>(r.Stage))
            .ToList();
        return new FieldCostReportDto(c.Id, c.Name, rows, rows.Sum(r => r.MachineCost), rows.Sum(r => r.FuelCost), rows.Sum(r => r.LabourCost), rows.Sum(r => r.MaterialCost),
            rows.Sum(r => r.TotalCost));
    }

    private static YieldTotalDto Total(string group, IEnumerable<Crop> crops)
    {
        var list = crops.ToList();
        var area = list.Sum(c => c.AreaHa);
        var tonnes = list.Sum(c => c.Tonnes);
        var cost = list.Sum(c => c.TotalCost);
        return new YieldTotalDto(group, list.Count, area, tonnes, area > 0m && tonnes > 0m ? Math.Round(tonnes / area, 2, MidpointRounding.AwayFromZero) : null, cost,
            tonnes > 0m && cost > 0m ? Rounding.ToCurrency(cost / tonnes) : null);
    }

    private async Task<Result<Campaign>> CampaignAsync(Guid companyId, Guid? campaignId, CancellationToken cancellationToken)
    {
        if (!await access.CanAccessAsync(companyId, cancellationToken).ConfigureAwait(false))
        {
            return Error.NotFound("Company", companyId);
        }

        var campaigns = await sugar.CampaignsAsync(companyId, cancellationToken).ConfigureAwait(false);
        var campaign = campaignId is { } id ? campaigns.FirstOrDefault(x => x.Id == id) : campaigns.FirstOrDefault(x => x.IsCurrent);
        return campaign is null
            ? campaignId is { } missing ? Error.NotFound("Campaign", missing) : Error.Validation("Set up the estate's campaigns first, and make one the current one.")
            : campaign;
    }
}
