using Gebeta.Application;
using Gebeta.Sugar.Contracts;
using Gebeta.Sugar.Domain;

namespace Gebeta.Sugar.Application;

internal static class SugarMapping
{
    public static CampaignDto ToDto(Campaign c) => new(c.Id, c.CompanyId, c.Name, c.StartsOn, c.EndsOn, c.IsCurrent);

    public static FarmSectionDto ToDto(FarmSection s, IReadOnlyList<CaneField> fields)
    {
        var mine = fields.Where(f => f.SectionId == s.Id && f.IsActive).ToList();
        return new(s.Id, s.CompanyId, s.Code, s.Name, s.Supervisor, s.IsActive, mine.Count, mine.Sum(f => f.NetHa));
    }

    public static VarietyDto ToDto(Variety v) => new(v.Id, v.CompanyId, v.Code, v.Name, v.Remark, v.IsActive);

    public static FieldOperationDto ToDto(FieldOperation o) =>
        new(o.Id, o.CompanyId, o.Code, o.Name, o.Stage.ToString(), o.Unit.ToString(), o.IsMachineWork, o.StandardRate, o.IsActive);

    public static MachineDto ToDto(Machine m) =>
        new(m.Id, m.CompanyId, m.Code, m.Name, m.Kind.ToString(), m.PlateNumber, m.AssetNumber, m.RatePerHour, m.FuelLitresPerHour, m.IsActive);

    public static SugarSettingsDto ToDto(SugarSettings s) =>
        new(s.CompanyId, s.FuelPricePerLitre, s.StaleAfterHours, s.MaterialsAccountCode ?? SugarAccounts.GrowingCane,
            new SugarAccountsDto(s.CaneAccount, s.GrowerPayableAccount, s.GrowerAdvancesAccount, s.ServicesIncomeAccount, s.LevyPayableAccount, s.WithholdingAccount, s.SalesAccount,
                s.CostOfSalesAccount), s.MachineHoursPerDay, s.DryOffDays, s.PlantCaneMonths, s.RatoonMonths);

    public static string LabelOf(Crop c) => c.Cycle == 0 ? "Plant cane" : $"Ratoon {c.Cycle}";

    public static CropDto ToDto(Crop c, DateOnly today) =>
        new(c.Id, c.FieldId, c.Cycle, LabelOf(c), c.VarietyId, c.VarietyCode, c.StartedOn, c.AreaHa, c.EstimatedTch, c.Status.ToString(), c.HarvestStartedOn,
            c.HarvestEndedOn, c.AbandonedOn, c.AbandonReason, c.AgeMonths(today), c.Tonnes, c.Loads, c.Tch, c.Tchm, c.MachineCost, c.FuelCost, c.LabourCost,
            c.MaterialCost, c.TotalCost, c.CostPerHa, c.CostPerTonne, c.ProcedureCode, c.PlannedCost);

    public static CaneFieldDto ToDto(CaneField f, string sectionCode, DateOnly today)
    {
        var crops = f.Crops.OrderByDescending(c => c.Cycle).ThenByDescending(c => c.StartedOn).Select(c => ToDto(c, today)).ToList();
        return new(f.Id, f.CompanyId, f.Number, f.SectionId, sectionCode, f.GrossHa, f.NetHa, f.SoilType, f.Irrigation.ToString(), f.Canal, f.Village, f.Latitude,
            f.Longitude, f.Supervisor, f.Remark, f.IsActive, f.CurrentCrop is { } current ? ToDto(current, today) : null, crops, f.GrowerId, f.GrowerName, f.CanalId);
    }

    public static FieldJobCardDto ToDto(FieldJobCard j, string? cropLabel, DocumentLink? amendedFrom, DocumentLink? amendedBy) =>
        new(j.Id, j.CompanyId, j.Name, j.DocStatus.ToString(), j.PostingDate, j.FieldId, j.FieldNumber, j.CropId, cropLabel, j.OperationId, j.OperationCode,
            j.OperationName, j.Stage.ToString(), j.Unit.ToString(), j.Quantity, j.MachineId, j.MachineCode, j.MeterStart, j.MeterEnd, j.Hours, j.MachineRate,
            j.FuelLitres, j.FuelPricePerLitre,
            j.Labour.Select(l => new LabourLineDto(l.Description, l.Workers, l.Quantity, l.Basis.ToString(), l.Rate, l.Amount)).ToList(),
            j.Materials.Select(m => new MaterialLineDto(m.ItemId, m.ItemCode, m.ItemName, m.Uom, m.Qty, m.Rate, m.WarehouseId, m.Amount)).ToList(),
            j.MachineCost, j.FuelCost, j.LabourCost, j.MaterialCost, j.TotalCost, j.Supervisor, j.Remark, j.StockEntryId, j.StockEntryNumber, amendedFrom?.Id,
            amendedFrom?.Number, amendedBy?.Id, amendedBy?.Number, j.GrowerId, j.ChargeToGrower, j.PaymentRunId, j.ImplementId, j.ImplementCode, j.MachineRateId,
            j.ExpectedHours);

    public static WeighbridgeTicketDto ToDto(WeighbridgeTicket t, string? cropLabel, DocumentLink? amendedFrom, DocumentLink? amendedBy) =>
        new(t.Id, t.CompanyId, t.Name, t.DocStatus.ToString(), t.PostingDate, t.WeighedAt.ToOffset(WeighbridgeTicket.AddisAbaba), t.FieldId, t.FieldNumber, t.CropId,
            cropLabel, t.Method.ToString(), t.BurntAt?.ToOffset(WeighbridgeTicket.AddisAbaba), t.HoursSinceBurn, t.IsStale, t.HaulageMachineId, t.Haulage, t.Trailer,
            t.Driver, t.GrossKg, t.TareKg, t.NetKg, t.NetTonnes, t.Remark, amendedFrom?.Id, amendedFrom?.Number, amendedBy?.Id, amendedBy?.Number, t.GrowerId, t.FactoryCut,
            t.FactoryHauled, t.Pol, t.PaymentRunId);

    public static GrowerDto ToDto(Grower g, IReadOnlyDictionary<Guid, Grower> growers, IReadOnlyList<CaneField> fields, decimal advanceBalance, decimal unpaid)
    {
        var plots = fields.Where(f => f.GrowerId == g.Id && f.IsActive).ToList();
        return new(g.Id, g.CompanyId, g.PartyId, g.Code, g.Name, g.Tin, g.IsSubjectToWithholding, g.Kind.ToString(), g.CooperativeId,
            g.CooperativeId is { } c && growers.TryGetValue(c, out var coop) ? coop.Name : null, g.LevyPerTonne, g.PayToCooperative, g.ContractNumber, g.ContractDate, g.LandHa,
            g.Village, g.BankName, g.BankAccount, g.Remark, g.IsActive, plots.Count, plots.Sum(f => f.NetHa), advanceBalance, unpaid);
    }

    public static CanePriceDto ToDto(CanePrice p, string campaignName) =>
        new(p.Id, p.CompanyId, p.CampaignId, campaignName, p.EffectiveFrom, p.PricePerTonne, p.BasePol, p.PremiumPerPoint, p.DeductionPerPoint, p.CuttingPerTonne,
            p.HaulagePerTonne, p.Remark);

    public static GrowerAdvanceDto ToDto(GrowerAdvance a, DocumentLink? amendedFrom, DocumentLink? amendedBy) =>
        new(a.Id, a.CompanyId, a.Name, a.DocStatus.ToString(), a.PostingDate, a.GrowerId, a.GrowerCode, a.GrowerName, a.Kind.ToString(), a.Description, a.Amount,
            a.PaidFromAccount, a.Recovered, a.Balance, a.FromRunId, amendedFrom?.Id, amendedFrom?.Number, amendedBy?.Id, amendedBy?.Number);

    public static PaymentLineDto ToDto(PaymentLine l) =>
        new(l.GrowerId, l.GrowerCode, l.GrowerName, l.Tin, l.CooperativeId, l.CooperativeName, l.PayTo, l.BankName, l.BankAccount, l.Loads, l.Tonnes, l.CaneValue, l.Quality,
            l.Gross, l.Cutting, l.Haulage, l.Services, l.Charges, l.Levy, l.WithholdingRatePercent, l.Withholding, l.AdvancesRecovered, l.CarriedForward, l.Net, l.TicketIds,
            l.CardIds, l.Recoveries.Select(r => new AdvanceRecoveryDto(r.AdvanceId, r.Amount)).ToList());

    public static CanePaymentRunDto ToDto(CanePaymentRun r, DocumentLink? amendedFrom, DocumentLink? amendedBy) =>
        new(r.Id, r.CompanyId, r.Name, r.DocStatus.ToString(), r.PostingDate, r.CampaignId, r.CampaignName, r.PeriodTo, r.Remark, r.Lines.Select(ToDto).ToList(), r.Tonnes,
            r.Gross, r.Charges, r.Levy, r.Withholding, r.AdvancesRecovered, r.CarriedForward, r.Net, r.PaidOn, r.PaidFromAccount, r.PaymentReference, amendedFrom?.Id,
            amendedFrom?.Number, amendedBy?.Id, amendedBy?.Number);
}
