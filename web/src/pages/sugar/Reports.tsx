import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { ethiopianMonthOf, formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { DynamicPage, FilterBar, FilterField, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { CROP_TONE, cropName, ha, plain, tonnes, useSugarSetup, type CaneSupplyReportDto, type FieldCostReportDto, type YieldReportDto, type YieldTotalDto } from "./shared";

function CampaignFilter({ value, onChange }: { value: string; onChange: (id: string) => void }) {
  const { t } = useTranslation();
  const setup = useSugarSetup();
  return (
    <FilterField label={t("sugar.campaign")}>
      <select value={value} onChange={(e) => onChange(e.target.value)}>
        <option value="">{t("sugar.currentCampaign")}</option>
        {setup.data?.campaigns.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
      </select>
    </FilterField>
  );
}

function Totals({ title, rows, label }: { title: string; rows: YieldTotalDto[]; label: (group: string) => string }) {
  const { t } = useTranslation();
  if (!rows.length) return null;
  return (
    <section className="card">
      <h2>{title}</h2>
      <table className="table responsive">
        <thead><tr><th /><th className="num">{t("sugar.crops")}</th><th className="num">{t("sugar.cropArea")}</th><th className="num">{t("sugar.caneTonnes")}</th>
          <th className="num">{t("sugar.tch")}</th><th className="num">{t("sugar.cost")}</th><th className="num">{t("sugar.costPerTonne")}</th></tr></thead>
        <tbody>{rows.map((r) => (
          <tr key={r.group}><td className="strong">{label(r.group)}</td><td className="num">{r.crops}</td><td className="num">{ha(r.areaHa)}</td><td className="num">{tonnes(r.tonnes)}</td>
            <td className="num">{plain(r.tch)}</td><td className="num">{formatMoney(r.totalCost)}</td><td className="num">{r.costPerTonne != null ? formatMoney(r.costPerTonne) : "—"}</td></tr>
        ))}</tbody>
      </table>
    </section>
  );
}

/** Yield by campaign: tonnes of cane per hectare of each crop harvested, against the estimate, and what a tonne cost. */
export function YieldReport() {
  const { t } = useTranslation();
  const { company } = useSession();
  const [campaignId, setCampaignId] = useState("");
  const report = useQuery({
    queryKey: ["sugar-yield", company?.id, campaignId],
    queryFn: () => api<YieldReportDto>(`/api/sugar/reports/yield?companyId=${company!.id}${campaignId ? `&campaignId=${campaignId}` : ""}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const r = report.data;
  const cycleLabel = (g: string) => cropName(t, g);

  return (
    <DynamicPage title={t("nav.caneYield")} subtitle={r?.campaignName} header={<FilterBar><CampaignFilter value={campaignId} onChange={setCampaignId} /></FilterBar>}>
      {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
      {r && <>
        <div className="kpis">
          <div className="kpi"><div className="kpi-label">{t("sugar.cropArea")}</div><div className="kpi-value">{ha(r.total.areaHa)}</div></div>
          <div className="kpi"><div className="kpi-label">{t("sugar.caneTonnes")}</div><div className="kpi-value">{tonnes(r.total.tonnes)}</div></div>
          <div className="kpi"><div className="kpi-label">{t("sugar.tch")}</div><div className="kpi-value">{plain(r.total.tch)}</div></div>
          <div className="kpi"><div className="kpi-label">{t("sugar.costPerTonne")}</div><div className="kpi-value">{r.total.costPerTonne != null ? formatMoney(r.total.costPerTonne) : "—"}</div></div>
        </div>
        <section className="card">
          <h2>{t("sugar.byCrop")}</h2>
          {r.rows.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("sugar.field")}</th><th>{t("sugar.section")}</th><th>{t("sugar.variety")}</th><th>{t("sugar.crop")}</th><th className="num">{t("sugar.cropArea")}</th>
                <th className="num">{t("sugar.age")}</th><th className="num">{t("sugar.caneTonnes")}</th><th className="num">{t("sugar.tch")}</th><th className="num">{t("sugar.estTch")}</th>
                <th className="num">{t("sugar.difference")}</th><th className="num">{t("sugar.tchm")}</th><th className="num">{t("sugar.costPerTonne")}</th><th>{t("fields.status")}</th></tr></thead>
              <tbody>{r.rows.map((x) => (
                <tr key={x.cropId}>
                  <td data-label={t("sugar.field")}><Link to="/sugar/fields/$id" params={{ id: x.fieldId }} className="mono">{x.fieldNumber}</Link></td>
                  <td data-label={t("sugar.section")}>{x.sectionCode}</td>
                  <td data-label={t("sugar.variety")}>{x.varietyCode}</td>
                  <td data-label={t("sugar.crop")}>{cycleLabel(x.label)}</td>
                  <td data-label={t("sugar.cropArea")} className="num">{ha(x.areaHa)}</td>
                  <td data-label={t("sugar.age")} className="num">{plain(x.ageMonths, 1)}</td>
                  <td data-label={t("sugar.caneTonnes")} className="num">{tonnes(x.tonnes)}</td>
                  <td data-label={t("sugar.tch")} className="num strong">{plain(x.tch)}</td>
                  <td data-label={t("sugar.estTch")} className="num">{plain(x.estimatedTch)}</td>
                  <td data-label={t("sugar.difference")} className={`num ${x.tchDifference != null && x.tchDifference < 0 ? "error" : ""}`}>{x.tchDifference != null ? `${x.tchDifference > 0 ? "+" : ""}${plain(x.tchDifference)}` : "—"}</td>
                  <td data-label={t("sugar.tchm")} className="num">{plain(x.tchm)}</td>
                  <td data-label={t("sugar.costPerTonne")} className="num">{x.costPerTonne != null ? formatMoney(x.costPerTonne) : "—"}</td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={CROP_TONE[x.status]}>{t(`sugar.cropStatus.${x.status}`)}</ObjectStatus></td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("sugar.noHarvest")}</div>}
        </section>
        <Totals title={t("sugar.byVariety")} rows={r.byVariety} label={(g) => g} />
        <Totals title={t("sugar.byCycle")} rows={r.byCycle} label={cycleLabel} />
      </>}
    </DynamicPage>
  );
}

/** The cane the mill receives: net tonnes a day, by section and harvest method, with the stale cane. */
export function CaneSupply() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const month = ethiopianMonthOf(todayIso());
  const [from, setFrom] = useState(month.from);
  const [to, setTo] = useState(month.to);
  const report = useQuery({
    queryKey: ["sugar-supply", company?.id, from, to],
    queryFn: () => api<CaneSupplyReportDto>(`/api/sugar/reports/cane-supply?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const r = report.data;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");

  return (
    <DynamicPage title={t("nav.caneSupply")} header={<FilterBar>
      <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
      <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
    </FilterBar>}>
      {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
      {r && <>
        <div className="kpis">
          <div className="kpi"><div className="kpi-label">{t("sugar.loads")}</div><div className="kpi-value">{r.loads.toLocaleString("en-US")}</div></div>
          <div className="kpi"><div className="kpi-label">{t("sugar.caneTonnes")}</div><div className="kpi-value">{tonnes(r.tonnes)}</div></div>
          <div className="kpi"><div className="kpi-label">{t("sugar.perDayAvg")}</div><div className="kpi-value">{r.days.length ? tonnes(Math.round((r.tonnes / r.days.length) * 1000) / 1000) : "—"}</div></div>
          <div className="kpi"><div className="kpi-label">{t("sugar.staleTonnes")}</div><div className="kpi-value">{tonnes(r.staleTonnes)}</div></div>
        </div>
        <section className="card">
          <h2>{t("sugar.byDay")}</h2>
          {r.rows.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("fleet.date")}</th><th>{t("sugar.section")}</th><th>{t("sugar.method")}</th><th className="num">{t("sugar.loads")}</th><th className="num">{t("sugar.caneTonnes")}</th>
                <th className="num">{t("sugar.staleTonnes")}</th></tr></thead>
              <tbody>{r.rows.map((x, i) => (
                <tr key={i}>
                  <td data-label={t("fleet.date")}>{date(x.date)}</td><td data-label={t("sugar.section")}>{x.sectionCode}</td>
                  <td data-label={t("sugar.method")}>{t(`sugar.methods.${x.method}`)}</td><td data-label={t("sugar.loads")} className="num">{x.loads}</td>
                  <td data-label={t("sugar.caneTonnes")} className="num">{tonnes(x.tonnes)}</td>
                  <td data-label={t("sugar.staleTonnes")} className={`num ${x.staleTonnes > 0 ? "error" : ""}`}>{x.staleTonnes > 0 ? tonnes(x.staleTonnes) : "—"}</td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("common.empty")}</div>}
        </section>
      </>}
    </DynamicPage>
  );
}

/** What the work on each field cost in a campaign, by stage. */
export function FieldCosts() {
  const { t } = useTranslation();
  const { company } = useSession();
  const [campaignId, setCampaignId] = useState("");
  const report = useQuery({
    queryKey: ["sugar-costs", company?.id, campaignId],
    queryFn: () => api<FieldCostReportDto>(`/api/sugar/reports/field-costs?companyId=${company!.id}${campaignId ? `&campaignId=${campaignId}` : ""}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const r = report.data;

  return (
    <DynamicPage title={t("nav.fieldCosts")} subtitle={r?.campaignName} header={<FilterBar><CampaignFilter value={campaignId} onChange={setCampaignId} /></FilterBar>}>
      {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
      {r && <>
        <div className="kpis">
          <div className="kpi"><div className="kpi-label">{t("sugar.machineCost")}</div><div className="kpi-value">{formatMoney(r.machineCost + r.fuelCost)}</div></div>
          <div className="kpi"><div className="kpi-label">{t("sugar.labourCost")}</div><div className="kpi-value">{formatMoney(r.labourCost)}</div></div>
          <div className="kpi"><div className="kpi-label">{t("sugar.materialCost")}</div><div className="kpi-value">{formatMoney(r.materialCost)}</div></div>
          <div className="kpi"><div className="kpi-label">{t("sugar.cost")}</div><div className="kpi-value">{formatMoney(r.totalCost)}</div></div>
        </div>
        <section className="card">
          <h2>{t("sugar.byFieldStage")}</h2>
          {r.rows.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("sugar.field")}</th><th>{t("sugar.section")}</th><th>{t("sugar.stage")}</th><th className="num">{t("sugar.cards")}</th><th className="num">{t("sugar.machineCost")}</th>
                <th className="num">{t("sugar.fuelCost")}</th><th className="num">{t("sugar.labourCost")}</th><th className="num">{t("sugar.materialCost")}</th><th className="num">{t("sugar.cost")}</th></tr></thead>
              <tbody>{r.rows.map((x) => (
                <tr key={`${x.fieldId}-${x.stage}`}>
                  <td data-label={t("sugar.field")}><Link to="/sugar/fields/$id" params={{ id: x.fieldId }} className="mono">{x.fieldNumber}</Link></td>
                  <td data-label={t("sugar.section")}>{x.sectionCode}</td><td data-label={t("sugar.stage")}>{t(`sugar.stages.${x.stage}`)}</td>
                  <td data-label={t("sugar.cards")} className="num">{x.cards}</td><td data-label={t("sugar.machineCost")} className="num">{formatMoney(x.machineCost)}</td>
                  <td data-label={t("sugar.fuelCost")} className="num">{formatMoney(x.fuelCost)}</td><td data-label={t("sugar.labourCost")} className="num">{formatMoney(x.labourCost)}</td>
                  <td data-label={t("sugar.materialCost")} className="num">{formatMoney(x.materialCost)}</td><td data-label={t("sugar.cost")} className="num strong">{formatMoney(x.totalCost)}</td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("common.empty")}</div>}
        </section>
      </>}
    </DynamicPage>
  );
}
