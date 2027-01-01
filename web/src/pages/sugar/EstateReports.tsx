import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { DynamicPage, FilterBar, FilterField, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { cropName, ha, plain, type Stage, type WorkUnit } from "./shared";
import { KIND_TONE, StageTable, type DowntimeKind, type DowntimeReason, type StagePlanDto } from "./Estate";

const daysAgo = (n: number) => {
  const d = new Date();
  d.setDate(d.getDate() - n);
  return d.toISOString().slice(0, 10);
};

type PlantationReportDto = { from: string; to: string; weeks: { weekStart: string; plannedHa: number; doneHa: number; plannedCost: number; actualCost: number }[];
  stages: StagePlanDto[]; late: { fieldId: string; fieldNumber: string; cropId: string; cropLabel: string; operationCode: string; operationName: string; stage: Stage;
  plannedTo: string; remainingQty: number; unit: WorkUnit }[]; cropsPlanned: number; cropsUnplanned: number };

/** The plantation card: hectares and cost planned each week against the job cards, each stage, and the operations that are late. */
export function PlantationReport() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const [from, setFrom] = useState(daysAgo(56));
  const [to, setTo] = useState(daysAgo(-28));
  const report = useQuery({
    queryKey: ["sugar-plantation", company?.id, from, to],
    queryFn: () => api<PlantationReportDto>(`/api/sugar/reports/plantation?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && !!from && !!to,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const r = report.data;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const most = Math.max(1, ...(r?.weeks.flatMap((w) => [w.plannedHa, w.doneHa]) ?? [1]));
  const today = todayIso();

  return (
    <DynamicPage title={t("nav.plantation")} subtitle={r ? t("sugar.cropsPlannedOf", { planned: r.cropsPlanned, unplanned: r.cropsUnplanned }) : undefined}>
      <FilterBar>
        <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
        <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
      </FilterBar>
      {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
      {r && r.cropsUnplanned > 0 && <MessageStrip tone="information">{t("sugar.unplannedCrops", { count: r.cropsUnplanned })} <Link to="/sugar/fields">{t("nav.caneFields")}</Link></MessageStrip>}
      {r && <>
        <section className="card">
          <h2>{t("sugar.byWeek")}</h2>
          <div className="table-scroll">
            <table className="table">
              <thead><tr><th>{t("sugar.weekOf")}</th><th className="num">{t("sugar.plannedHa")}</th><th className="num">{t("sugar.doneHa")}</th><th style={{ width: "28%" }} />
                <th className="num">{t("sugar.plannedCost")}</th><th className="num">{t("sugar.actualCost")}</th></tr></thead>
              <tbody>{r.weeks.map((w) => (
                <tr key={w.weekStart} className={w.weekStart > today ? "muted" : undefined}>
                  <td>{date(w.weekStart)}</td><td className="num">{plain(w.plannedHa)}</td>
                  <td className={`num${w.weekStart <= today && w.doneHa < w.plannedHa * 0.8 ? " error" : ""}`}>{plain(w.doneHa)}</td>
                  <td><div className="bar plan-bar"><span className="planned" style={{ width: `${w.plannedHa / most * 100}%` }} /><span style={{ width: `${w.doneHa / most * 100}%` }} /></div></td>
                  <td className="num">{formatMoney(w.plannedCost)}</td><td className="num">{formatMoney(w.actualCost)}</td>
                </tr>
              ))}</tbody>
            </table>
          </div>
          <p className="muted small">{t("sugar.plantationHint")}</p>
        </section>
        <section className="card">
          <h2>{t("sugar.byStage")}</h2>
          {r.stages.length ? <StageTable stages={r.stages} /> : <div className="empty">{t("sugar.noPlansInPeriod")}</div>}
        </section>
        <section className="card">
          <h2>{t("sugar.lateOperations")} <span className="muted small">({r.late.length})</span></h2>
          {r.late.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("sugar.field")}</th><th>{t("sugar.crop")}</th><th>{t("sugar.operation")}</th><th>{t("sugar.stage")}</th><th>{t("sugar.dueBy")}</th><th className="num">{t("sugar.stillToDo")}</th></tr></thead>
              <tbody>{r.late.map((l, i) => (
                <tr key={i}>
                  <td data-label={t("sugar.field")}><Link to="/sugar/fields/$id" params={{ id: l.fieldId }} className="mono">{l.fieldNumber}</Link></td>
                  <td data-label={t("sugar.crop")}>{cropName(t, l.cropLabel)}</td>
                  <td data-label={t("sugar.operation")}><span className="mono">{l.operationCode}</span> {l.operationName}</td>
                  <td data-label={t("sugar.stage")}>{t(`sugar.stages.${l.stage}`)}</td>
                  <td data-label={t("sugar.dueBy")}>{date(l.plannedTo)}</td>
                  <td data-label={t("sugar.stillToDo")} className="num">{plain(l.remainingQty, 2)} {t(`sugar.unitsShort.${l.unit}`)}</td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("sugar.nothingLate")}</div>}
        </section>
      </>}
    </DynamicPage>
  );
}

type MachineryReportDto = {
  from: string; to: string; machineHoursPerDay: number;
  machines: { machineId: string; machineCode: string; machineName: string; kind: string; daysWorked: number; cards: number; hours: number; expectedHours?: number | null; ha: number;
    fuelLitres: number; litresPerHour?: number | null; standardLitresPerHour?: number | null; mechanicalHours: number; operationalHours: number; nonOperationalHours: number;
    plannedHours: number; utilization?: number | null; availability?: number | null; cost: number }[];
  operations: { operationId: string; operationCode: string; operationName: string; unit: WorkUnit; cards: number; hours: number; qty: number; cost: number;
    costPerUnit?: number | null; qtyPerHour?: number | null; standardQtyPerHour?: number | null }[];
  fields: { fieldId: string; fieldNumber: string; hours: number; fuelLitres: number; cost: number }[];
  months: { month: string; machineId: string; machineCode: string; hours: number; fuelLitres: number }[];
  downtime: { reason: DowntimeReason; kind: DowntimeKind; hours: number; machines: number }[];
};

const pct = (v: number | null | undefined) => (v == null ? "—" : `${plain(v, 1)} %`);

/** The machinery report: each machine's hours, fuel and down time against what it was meant to work; each operation's output; fields and months. */
export function MachineryReport() {
  const { t } = useTranslation();
  const { company } = useSession();
  const [from, setFrom] = useState(daysAgo(30));
  const [to, setTo] = useState(todayIso());
  const report = useQuery({
    queryKey: ["sugar-machinery", company?.id, from, to],
    queryFn: () => api<MachineryReportDto>(`/api/sugar/reports/machinery?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && !!from && !!to,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const r = report.data;
  const worst = Math.max(1, ...(r?.downtime.map((d) => d.hours) ?? [1]));
  const months = [...new Set(r?.months.map((m) => m.month) ?? [])];
  const machineCodes = [...new Set(r?.months.map((m) => m.machineCode) ?? [])];

  return (
    <DynamicPage title={t("nav.machineryReport")} subtitle={r ? t("sugar.machineryHint", { hours: r.machineHoursPerDay }) : undefined}>
      <FilterBar>
        <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
        <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
      </FilterBar>
      {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
      {r && <>
        <section className="card">
          <h2>{t("sugar.byMachine")}</h2>
          <div className="table-scroll">
            <table className="table responsive">
              <thead><tr><th>{t("sugar.machine")}</th><th className="num">{t("sugar.daysWorked")}</th><th className="num">{t("sugar.hours")}</th><th className="num">{t("sugar.expectedHours")}</th>
                <th className="num">{t("sugar.area")}</th><th className="num">{t("sugar.fuelLitres")}</th><th className="num">{t("sugar.litresPerHour")}</th>
                <th className="num">{t("sugar.mechanical")}</th><th className="num">{t("sugar.operational")}</th><th className="num">{t("sugar.nonOperational")}</th>
                <th className="num">{t("sugar.utilization")}</th><th className="num">{t("sugar.availability")}</th><th className="num">{t("sugar.cost")}</th></tr></thead>
              <tbody>{r.machines.map((m) => (
                <tr key={m.machineId}>
                  <td data-label={t("sugar.machine")} style={{ minWidth: "12rem" }}><span className="mono">{m.machineCode}</span> {m.machineName}<div className="muted small">{t(`sugar.machineKinds.${m.kind}`)}</div></td>
                  <td data-label={t("sugar.daysWorked")} className="num">{m.daysWorked}</td>
                  <td data-label={t("sugar.hours")} className="num">{plain(m.hours, 1)}</td>
                  <td data-label={t("sugar.expectedHours")} className={`num${m.expectedHours != null && m.hours > m.expectedHours * 1.1 ? " error" : ""}`}>{plain(m.expectedHours, 1)}</td>
                  <td data-label={t("sugar.area")} className="num">{ha(m.ha)}</td>
                  <td data-label={t("sugar.fuelLitres")} className="num">{plain(m.fuelLitres, 0)}</td>
                  <td data-label={t("sugar.litresPerHour")} className={`num${m.litresPerHour != null && m.standardLitresPerHour != null && m.litresPerHour > m.standardLitresPerHour * 1.1 ? " error" : ""}`}>
                    {plain(m.litresPerHour)}{m.standardLitresPerHour != null && <div className="muted small">{t("sugar.standardIs", { value: plain(m.standardLitresPerHour) })}</div>}</td>
                  <td data-label={t("sugar.mechanical")} className="num">{plain(m.mechanicalHours, 1)}</td>
                  <td data-label={t("sugar.operational")} className="num">{plain(m.operationalHours, 1)}</td>
                  <td data-label={t("sugar.nonOperational")} className="num">{plain(m.nonOperationalHours, 1)}</td>
                  <td data-label={t("sugar.utilization")} className="num">{pct(m.utilization)}</td>
                  <td data-label={t("sugar.availability")} className="num">{pct(m.availability)}</td>
                  <td data-label={t("sugar.cost")} className="num">{formatMoney(m.cost)}</td>
                </tr>
              ))}</tbody>
            </table>
          </div>
        </section>
        <div className="two-columns">
          <section className="card">
            <h2>{t("sugar.downtimeByReason")}</h2>
            {r.downtime.length ? (
              <table className="table">
                <thead><tr><th>{t("sugar.reason")}</th><th className="num">{t("sugar.hours")}</th><th className="num">{t("sugar.machines")}</th><th style={{ width: "35%" }} /></tr></thead>
                <tbody>{r.downtime.map((d) => (
                  <tr key={d.reason}><td>{t(`sugar.downtimeReasons.${d.reason}`)} <ObjectStatus tone={KIND_TONE[d.kind]}>{t(`sugar.downtimeKinds.${d.kind}`)}</ObjectStatus></td>
                    <td className="num">{plain(d.hours, 1)}</td><td className="num">{d.machines}</td><td><div className="bar"><span style={{ width: `${d.hours / worst * 100}%` }} /></div></td></tr>
                ))}</tbody>
              </table>
            ) : <div className="empty">{t("sugar.noDowntime")}</div>}
          </section>
          <section className="card">
            <h2>{t("sugar.byField")}</h2>
            {r.fields.length ? (
              <table className="table">
                <thead><tr><th>{t("sugar.field")}</th><th className="num">{t("sugar.hours")}</th><th className="num">{t("sugar.fuelLitres")}</th><th className="num">{t("sugar.cost")}</th></tr></thead>
                <tbody>{r.fields.map((f) => <tr key={f.fieldId}><td><Link to="/sugar/fields/$id" params={{ id: f.fieldId }} className="mono">{f.fieldNumber}</Link></td>
                  <td className="num">{plain(f.hours, 1)}</td><td className="num">{plain(f.fuelLitres, 0)}</td><td className="num">{formatMoney(f.cost)}</td></tr>)}</tbody>
              </table>
            ) : <div className="empty">{t("common.empty")}</div>}
          </section>
        </div>
        <section className="card">
          <h2>{t("sugar.byOperation")}</h2>
          {r.operations.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("sugar.operation")}</th><th className="num">{t("sugar.cards")}</th><th className="num">{t("sugar.hours")}</th><th className="num">{t("sugar.workDone")}</th>
                <th className="num">{t("sugar.perHourDone")}</th><th className="num">{t("sugar.standardPerHour")}</th><th className="num">{t("sugar.cost")}</th><th className="num">{t("sugar.costPerUnit")}</th></tr></thead>
              <tbody>{r.operations.map((o) => (
                <tr key={o.operationId}>
                  <td data-label={t("sugar.operation")}><span className="mono">{o.operationCode}</span> {o.operationName}</td>
                  <td data-label={t("sugar.cards")} className="num">{o.cards}</td>
                  <td data-label={t("sugar.hours")} className="num">{plain(o.hours, 1)}</td>
                  <td data-label={t("sugar.workDone")} className="num">{plain(o.qty, 2)} {t(`sugar.unitsShort.${o.unit}`)}</td>
                  <td data-label={t("sugar.perHourDone")} className={`num${o.qtyPerHour != null && o.standardQtyPerHour != null && o.qtyPerHour < o.standardQtyPerHour * 0.9 ? " error" : ""}`}>{plain(o.qtyPerHour, 3)}</td>
                  <td data-label={t("sugar.standardPerHour")} className="num">{plain(o.standardQtyPerHour, 3)}</td>
                  <td data-label={t("sugar.cost")} className="num">{formatMoney(o.cost)}</td>
                  <td data-label={t("sugar.costPerUnit")} className="num">{o.costPerUnit != null ? formatMoney(o.costPerUnit) : "—"}</td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("common.empty")}</div>}
        </section>
        {months.length > 0 && (
          <section className="card">
            <h2>{t("sugar.fuelByMonth")}</h2>
            <div className="table-scroll">
              <table className="table">
                <thead><tr><th>{t("sugar.machine")}</th>{months.map((m) => <th key={m} className="num">{m}</th>)}</tr></thead>
                <tbody>{machineCodes.map((code) => (
                  <tr key={code}><td className="mono">{code}</td>{months.map((m) => {
                    const x = r.months.find((y) => y.machineCode === code && y.month === m);
                    return <td key={m} className="num">{x ? <>{plain(x.fuelLitres, 0)} l<div className="muted small">{plain(x.hours, 1)} h</div></> : "—"}</td>;
                  })}</tr>
                ))}</tbody>
              </table>
            </div>
          </section>
        )}
      </>}
    </DynamicPage>
  );
}
