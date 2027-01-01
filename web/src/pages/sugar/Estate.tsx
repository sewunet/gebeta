import { useState, type ReactNode } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { Trash2 } from "lucide-react";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney } from "../../lib/ethiopian";
import { can } from "../../lib/types";
import { DynamicPage, MessageStrip, ObjectStatus, type Tone, PageLoading } from "../../ui/fiori";
import { Editor, active } from "./Setup";
import { STAGES, fieldsOf, ha, num, plain, useCaneFields, useSugarSetup, type CaneFieldDto, type CropDto, type DocStatus, type Stage, type WorkUnit } from "./shared";

/** The estate step (docs/modules/sugar.md, section 5): what the API sends. */
export type ProcedureCrop = "PlantCane" | "Ratoon";
export type ProcedureLineDto = { sequence: number; operationId: string; operationCode: string; operationName: string; stage: Stage; unit: WorkUnit; qtyPerHa: number;
  costPerUnit: number; costPerHa: number; startDay: number; days: number };
export type OperationProcedureDto = { id: string; companyId: string; code: string; name: string; forCrop: ProcedureCrop; remark?: string | null; isActive: boolean;
  lines: ProcedureLineDto[]; costPerHa: number; crops: number };
export type MachineRateDto = { id: string; companyId: string; machineId: string; machineCode: string; operationId: string; operationCode: string; implementId?: string | null;
  implementCode?: string | null; machinePart: number; consumablePart: number; maintenancePart: number; ratePerHour: number; haPerHour?: number | null; ratePerHa?: number | null;
  fuelLitresPerHour?: number | null; isActive: boolean };
export type CanalLevel = "Main" | "Secondary" | "Tertiary" | "Quaternary" | "FieldDitch";
export type CanalBank = "None" | "Left" | "Right";
export type CanalDto = { id: string; companyId: string; code: string; name: string; level: CanalLevel; parentId?: string | null; bank: CanalBank; lengthKm?: number | null;
  commandAreaHa?: number | null; isActive: boolean; fields: number; fieldsNetHa: number };
export type WeatherStationDto = { id: string; companyId: string; code: string; name: string; fieldId?: string | null; fieldNumber?: string | null; latitude?: number | null;
  longitude?: number | null; isActive: boolean };
export type EstateSetupDto = { procedures: OperationProcedureDto[]; machineRates: MachineRateDto[]; canals: CanalDto[]; stations: WeatherStationDto[] };
export type PlanStatus = "NotStarted" | "InProgress" | "Done" | "Late";
export type PlannedOperationDto = { id: string; sequence: number; operationId: string; operationCode: string; operationName: string; stage: Stage; unit: WorkUnit; qty: number;
  cost: number; from: string; to: string; doneQty: number; actualCost: number; firstDone?: string | null; lastDone?: string | null; status: PlanStatus };
export type StagePlanDto = { stage: Stage; plannedCost: number; actualCost: number; operations: number; done: number; late: number };
export type CropPlanDto = { fieldId: string; fieldNumber: string; cropId: string; cropLabel: string; areaHa: number; startedOn: string; procedureId?: string | null;
  procedureCode?: string | null; operations: PlannedOperationDto[]; unplanned: { operationId: string; operationCode: string; operationName: string; stage: Stage;
  unit: WorkUnit; qty: number; cost: number }[]; stages: StagePlanDto[]; plannedCost: number; actualCost: number; plannedHarvest: string };

type Amendments = { amendedFromId?: string | null; amendedFromNumber?: string | null; amendedById?: string | null; amendedByNumber?: string | null };
export type DowntimeReason = "Breakdown" | "ScheduledMaintenance" | "WaitingForParts" | "PreventiveUpkeep" | "Refuelling" | "Service" | "Transport" | "NoWork"
  | "NoOperator" | "Weather" | "NoFuel" | "NoTransport" | "FieldCondition" | "Other";
export type DowntimeKind = "Mechanical" | "Operational" | "NonOperational";
/** The reasons a machine stands, by the kind of down time they are (as the domain counts them). */
export const DOWNTIME_REASONS: Record<DowntimeKind, DowntimeReason[]> = {
  Mechanical: ["Breakdown", "ScheduledMaintenance", "WaitingForParts"],
  Operational: ["PreventiveUpkeep", "Refuelling", "Service", "Transport"],
  NonOperational: ["NoWork", "NoOperator", "Weather", "NoFuel", "NoTransport", "FieldCondition", "Other"],
};
export const KIND_TONE: Record<DowntimeKind, Tone> = { Mechanical: "negative", Operational: "information", NonOperational: "critical" };
export type DowntimeLineDto = { reason: DowntimeReason; kind: DowntimeKind; from: string; to: string; hours: number; note?: string | null };
export type MachineDowntimeDto = Amendments & { id: string; companyId: string; number?: string | null; status: DocStatus; date: string; machineId: string; machineCode: string;
  remark?: string | null; lines: DowntimeLineDto[]; hours: number; mechanicalHours: number; operationalHours: number; nonOperationalHours: number; workedHours: number };
export type IrrigationLineDto = { date: string; start: string; end: string; areaHa: number; hours: number };
export type IrrigationRecordDto = Amendments & { id: string; companyId: string; number?: string | null; status: DocStatus; date: string; lastDate: string; fieldId: string;
  fieldNumber: string; cropId?: string | null; cropLabel?: string | null; canalId?: string | null; canalCode?: string | null; method: string; irrigator?: string | null;
  remark?: string | null; lines: IrrigationLineDto[]; areaHa: number; hours: number; fieldNetHa: number; round?: number | null; daysSincePrevious?: number | null };
export type ObservationKind = "YieldEstimate" | "Growth" | "Weather" | "SoilMoisture" | "Smut";
export const OBSERVATION_KINDS: ObservationKind[] = ["YieldEstimate", "Growth", "Weather", "SoilMoisture", "Smut"];
export type FieldObservationDto = { id: string; companyId: string; kind: ObservationKind; date: string; fieldId?: string | null; fieldNumber?: string | null;
  cropId?: string | null; cropLabel?: string | null; cropAgeMonths?: number | null; stationId?: string | null; stationCode?: string | null; observedBy?: string | null;
  remark?: string | null; rowSpacingM?: number | null; sampleLengthM?: number | null; sampleRows?: number | null; stalkCount?: number | null; stalkWeightKg?: number | null;
  tch?: number | null; stalksPerHa?: number | null; pickets: { number: number; heightCm: number; stalks?: number | null }[]; standardHeightCm?: number | null;
  averageHeightCm?: number | null; averageStalks?: number | null; rainfallMm?: number | null; tempMaxC?: number | null; tempMinC?: number | null;
  humidityPercent?: number | null; evaporationMm?: number | null; windKmh?: number | null; depthCm?: number | null; moisture?: "Dry" | "Moist" | "Wet" | null;
  moisturePercent?: number | null; areaInspectedHa?: number | null; stoolsUprooted?: number | null; whipsUprooted?: number | null; labourers?: number | null;
  whipsPerHa?: number | null };

export const PLAN_TONE: Record<PlanStatus, Tone> = { NotStarted: "neutral", InProgress: "information", Done: "positive", Late: "negative" };
export const CANAL_LEVELS: CanalLevel[] = ["Main", "Secondary", "Tertiary", "Quaternary", "FieldDitch"];

/** Procedures, machine rates, canals and stations, for the pickers and the setup page. */
export function useEstateSetup() {
  const { company } = useSession();
  return useQuery({
    queryKey: ["sugar-estate-setup", company?.id],
    queryFn: () => api<EstateSetupDto>(`/api/sugar/estate-setup?companyId=${company!.id}`),
    enabled: !!company,
  });
}

/** The rate a job card is costed at: the machine's on the operation with its implement, else on its own (as the API picks it). */
export function machineRateFor(rates: MachineRateDto[], machineId: string, operationId: string, implementId: string | null) {
  const usable = rates.filter((r) => r.isActive && r.machineId === machineId && r.operationId === operationId);
  return usable.find((r) => (r.implementId ?? null) === implementId) ?? usable.find((r) => !r.implementId);
}

/** A time of day the API sends (hh:mm:ss) as hh:mm. */
export const hm = (time: string) => time.slice(0, 5);

/** The hours from one time of day (hh:mm) to a later one. */
export function hoursBetween(from: string, to: string) {
  const minutes = (time: string) => {
    const [h = 0, m = 0] = time.split(":").map(Number);
    return h * 60 + m;
  };
  return Math.max(0, (minutes(to) - minutes(from)) / 60);
}

/** A time typed (hh:mm) as the API takes it. */
export const toTime = (time: string) => (time.length === 5 ? `${time}:00` : time);

/** The canal network as a tree from the main canals down, each canal with what the caller shows beside it. */
export function CanalTree({ canals, extra }: { canals: CanalDto[]; extra?: (canal: CanalDto) => ReactNode }) {
  const { t } = useTranslation();
  const ids = new Set(canals.map((c) => c.id));
  const roots = canals.filter((c) => !c.parentId || !ids.has(c.parentId));
  const branch = (c: CanalDto): ReactNode => {
    const children = canals.filter((x) => x.parentId === c.id);
    return (
      <li key={c.id} className={c.isActive ? undefined : "muted"}>
        <div className="canal-node">
          <span className={`canal-level level-${c.level}`}>{t(`sugar.canalLevels.${c.level}`)}</span>
          <span className="mono strong">{c.code}</span> <span>{c.name}</span>
          {c.bank !== "None" && <span className="muted small"> · {t(`sugar.banks.${c.bank}`)}</span>}
          {c.fields > 0 && <span className="muted small"> · {t("sugar.canalFields", { count: c.fields, ha: plain(c.fieldsNetHa) })}</span>}
          {extra?.(c)}
        </div>
        {children.length > 0 && <ul>{children.map(branch)}</ul>}
      </li>
    );
  };
  return canals.length ? <ul className="canal-tree">{roots.map(branch)}</ul> : <div className="empty">{t("sugar.noCanals")}</div>;
}

type ProcLine = { key: number; operationId: string; qtyPerHa: string; costPerUnit: string; startDay: string; days: string };
let nextKey = 1;

/** The operation procedures: the standard operations of a plant cane or ratoon crop, each with its day from the crop's start, its passes and its cost. */
function ProcedureEditor({ procedures, editable }: { procedures: OperationProcedureDto[]; editable: boolean }) {
  const { t } = useTranslation();
  const { company } = useSession();
  const queryClient = useQueryClient();
  const setup = useSugarSetup();
  const [open, setOpen] = useState<OperationProcedureDto | "new" | null>(null);
  const [lines, setLines] = useState<ProcLine[]>([]);
  const save = useMutation({
    mutationFn: (b: { id?: string } & Record<string, unknown>) => (b.id ? put(`/api/sugar/procedures/${b.id}`, b) : post("/api/sugar/procedures", b)),
    onSuccess: () => { void queryClient.invalidateQueries({ queryKey: ["sugar-estate-setup"] }); setOpen(null); },
  });
  const operations = setup.data?.operations ?? [];
  const row = open === "new" || open === null ? undefined : open;
  const start = (p: OperationProcedureDto | "new") => {
    save.reset();
    setLines(p === "new" ? [{ key: nextKey++, operationId: "", qtyPerHa: "1", costPerUnit: "", startDay: "0", days: "7" }]
      : p.lines.map((l) => ({ key: nextKey++, operationId: l.operationId, qtyPerHa: String(l.qtyPerHa), costPerUnit: String(l.costPerUnit), startDay: String(l.startDay), days: String(l.days) })));
    setOpen(p);
  };
  const setL = (key: number, change: Partial<ProcLine>) => setLines(lines.map((l) => (l.key === key ? { ...l, ...change } : l)));
  const perHa = lines.reduce((a, l) => {
    const op = operations.find((o) => o.id === l.operationId);
    return a + (Number(l.qtyPerHa) || 0) * (l.costPerUnit === "" ? op?.standardRate ?? 0 : Number(l.costPerUnit) || 0);
  }, 0);

  return (
    <section className="card" id="setup-procedures">
      <div className="card-head">
        <h2>{t("sugar.procedures")} <span className="muted small">({procedures.length})</span></h2>
        {editable && open === null && <button className="secondary" onClick={() => start("new")}>{t("ui.add")}</button>}
      </div>
      <p className="muted small">{t("sugar.proceduresHint")}</p>
      {open !== null && (
        <form className="inline-step" key={row?.id ?? "new"} onSubmit={(e) => {
          e.preventDefault();
          const f = fieldsOf(e.currentTarget);
          save.mutate({ id: row?.id, companyId: company!.id, code: f.code, name: f.name, forCrop: f.forCrop, remark: f.remark ?? null, isActive: row ? f.isActive === "on" : true,
            lines: lines.filter((l) => l.operationId).map((l) => ({ operationId: l.operationId, qtyPerHa: Number(l.qtyPerHa), costPerUnit: l.costPerUnit === "" ? null : Number(l.costPerUnit),
              startDay: Number(l.startDay), days: Number(l.days) })) });
        }}>
          <div className="form-columns">
            <label>{t("sugar.code")}<span className="required" aria-hidden>*</span><input name="code" required maxLength={30} defaultValue={row?.code ?? ""} placeholder="PC-STD" /></label>
            <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} defaultValue={row?.name ?? ""} /></label>
            <label>{t("sugar.forCrop")}<select name="forCrop" defaultValue={row?.forCrop ?? "PlantCane"}>
              <option value="PlantCane">{t("sugar.plantCane")}</option><option value="Ratoon">{t("sugar.ratoon")}</option></select></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={row?.remark ?? ""} /></label>
            {active(t, row)}
          </div>
          <table className="table lines procedure-lines">
            <thead><tr><th>{t("sugar.operation")}</th><th className="num">{t("sugar.qtyPerHa")}</th><th className="num">{t("sugar.costPerUnit")}</th>
              <th className="num">{t("sugar.startDay")}</th><th className="num">{t("sugar.daysN")}</th><th className="num">{t("sugar.costPerHa")}</th><th /></tr></thead>
            <tbody>{lines.map((l) => {
              const op = operations.find((o) => o.id === l.operationId);
              const cost = (Number(l.qtyPerHa) || 0) * (l.costPerUnit === "" ? op?.standardRate ?? 0 : Number(l.costPerUnit) || 0);
              return (
                <tr key={l.key}>
                  <td><select value={l.operationId} onChange={(e) => setL(l.key, { operationId: e.target.value })} aria-label={t("sugar.operation")}>
                    <option value="">—</option>{operations.filter((o) => o.isActive || o.id === l.operationId).map((o) => <option key={o.id} value={o.id}>{o.code} · {o.name} ({t(`sugar.units.${o.unit}`)})</option>)}
                  </select></td>
                  <td className="num"><input type="number" min="0.001" max="1000" step="0.001" value={l.qtyPerHa} onChange={(e) => setL(l.key, { qtyPerHa: e.target.value })} aria-label={t("sugar.qtyPerHa")} /></td>
                  <td className="num"><input type="number" min="0" step="0.01" value={l.costPerUnit} placeholder={op ? String(op.standardRate) : ""} onChange={(e) => setL(l.key, { costPerUnit: e.target.value })} aria-label={t("sugar.costPerUnit")} /></td>
                  <td className="num"><input type="number" min="-365" max="730" step="1" value={l.startDay} onChange={(e) => setL(l.key, { startDay: e.target.value })} aria-label={t("sugar.startDay")} /></td>
                  <td className="num"><input type="number" min="1" max="365" step="1" value={l.days} onChange={(e) => setL(l.key, { days: e.target.value })} aria-label={t("sugar.daysN")} /></td>
                  <td className="num">{formatMoney(cost)}</td>
                  <td><button type="button" className="icon-button" onClick={() => setLines(lines.filter((x) => x.key !== l.key))} aria-label={t("ui.remove")}><Trash2 size={16} /></button></td>
                </tr>
              );
            })}</tbody>
            <tfoot><tr className="strong"><td colSpan={5}>{t("sugar.costPerHa")}</td><td className="num">{formatMoney(perHa)}</td><td /></tr></tfoot>
          </table>
          <button type="button" className="secondary" onClick={() => setLines([...lines, { key: nextKey++, operationId: "", qtyPerHa: "1", costPerUnit: "", startDay: String((Number(lines.at(-1)?.startDay) || 0) + (Number(lines.at(-1)?.days) || 0)), days: "7" }])}>{t("sugar.addOperation")}</button>
          <p className="muted small">{t("sugar.startDayHint")}</p>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
          <div className="button-row">
            <button type="submit" disabled={save.isPending}>{t("common.save")}</button>
            <button type="button" className="secondary" onClick={() => setOpen(null)}>{t("common.cancel")}</button>
          </div>
        </form>
      )}
      {procedures.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("sugar.code")}</th><th>{t("fields.name")}</th><th>{t("sugar.forCrop")}</th><th className="num">{t("sugar.operations")}</th>
            <th className="num">{t("sugar.costPerHa")}</th><th className="num">{t("sugar.cropsPlanned")}</th>{editable && <th />}</tr></thead>
          <tbody>{procedures.map((p) => (
            <tr key={p.id} className={p.isActive ? undefined : "muted"}>
              <td data-label={t("sugar.code")}><span className="mono">{p.code}</span></td>
              <td data-label={t("fields.name")}>{p.name}<div className="muted small">{p.lines.map((l) => l.operationCode).join(" → ")}</div></td>
              <td data-label={t("sugar.forCrop")}>{p.forCrop === "PlantCane" ? t("sugar.plantCane") : t("sugar.ratoon")}</td>
              <td data-label={t("sugar.operations")} className="num">{p.lines.length}</td>
              <td data-label={t("sugar.costPerHa")} className="num">{formatMoney(p.costPerHa)}</td>
              <td data-label={t("sugar.cropsPlanned")} className="num">{p.crops}</td>
              {editable && <td><button className="link-button" onClick={() => start(p)}>{t("ui.edit")}</button></td>}
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{t("common.empty")}</div>}
    </section>
  );
}

/** The estate's planning setup: operation procedures, machine rates, canals and weather stations. */
export function EstatePlanningSetup() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const setup = useSugarSetup();
  const estate = useEstateSetup();
  const fields = useCaneFields();
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (setup.isPending || estate.isPending) return <PageLoading />;
  if (estate.isError) return <MessageStrip tone="negative">{estate.error.message}</MessageStrip>;
  const e = estate.data;
  const s = setup.data;
  const editable = can(me, "sugar.setup.edit");
  const on = (f: Record<string, string | undefined>, row: { isActive?: boolean } | undefined) => (row ? f.isActive === "on" : true);
  const machines = s?.machines.filter((m) => m.kind !== "Implement") ?? [];
  const implementsList = s?.machines.filter((m) => m.kind === "Implement") ?? [];

  return (
    <DynamicPage title={t("nav.estatePlanning")} subtitle={company.name}>
      {!s?.operations.length && <MessageStrip tone="information">{t("sugar.operationsFirst")} <Link to="/sugar/setup">{t("nav.estateSetup")}</Link></MessageStrip>}
      <ProcedureEditor procedures={e.procedures} editable={editable} />

      <Editor id="rates" title={t("sugar.machineRates")} hint={t("sugar.machineRatesHint")} rows={e.machineRates} path="machine-rates" editable={editable && machines.length > 0}
        queryKey="sugar-estate-setup"
        columns={[
          { label: t("sugar.machine"), render: (x) => <span className="mono">{x.machineCode}{x.implementCode ? ` + ${x.implementCode}` : ""}</span> },
          { label: t("sugar.operation"), render: (x) => x.operationCode },
          { label: t("sugar.rateParts"), render: (x) => `${formatMoney(x.machinePart)} + ${formatMoney(x.consumablePart)} + ${formatMoney(x.maintenancePart)}`, num: true },
          { label: t("sugar.ratePerHour"), render: (x) => <span className="strong">{formatMoney(x.ratePerHour)}</span>, num: true },
          { label: t("sugar.haPerHour"), render: (x) => plain(x.haPerHour, 3), num: true },
          { label: t("sugar.ratePerHa"), render: (x) => (x.ratePerHa != null ? formatMoney(x.ratePerHa) : "—"), num: true },
          { label: t("sugar.litresPerHour"), render: (x) => plain(x.fuelLitresPerHour), num: true },
        ]}
        form={(x) => <>
          <label>{t("sugar.machine")}<span className="required" aria-hidden>*</span>
            <select name="machineId" required defaultValue={x?.machineId ?? ""}><option value="">—</option>{machines.map((m) => <option key={m.id} value={m.id}>{m.code} · {m.name}</option>)}</select></label>
          <label>{t("sugar.operation")}<span className="required" aria-hidden>*</span>
            <select name="operationId" required defaultValue={x?.operationId ?? ""}><option value="">—</option>
              {s?.operations.filter((o) => o.isMachineWork || o.id === x?.operationId).map((o) => <option key={o.id} value={o.id}>{o.code} · {o.name}</option>)}</select></label>
          <label>{t("sugar.implement")}
            <select name="implementId" defaultValue={x?.implementId ?? ""}><option value="">—</option>{implementsList.map((m) => <option key={m.id} value={m.id}>{m.code} · {m.name}</option>)}</select></label>
          <label>{t("sugar.machinePart")}<span className="required" aria-hidden>*</span><input type="number" name="machinePart" step="0.01" min="0" required defaultValue={x?.machinePart ?? ""} /></label>
          <label>{t("sugar.consumablePart")}<input type="number" name="consumablePart" step="0.01" min="0" defaultValue={x?.consumablePart ?? ""} /></label>
          <label>{t("sugar.maintenancePart")}<input type="number" name="maintenancePart" step="0.01" min="0" defaultValue={x?.maintenancePart ?? ""} /></label>
          <label>{t("sugar.haPerHour")}<input type="number" name="haPerHour" step="0.001" min="0.001" defaultValue={x?.haPerHour ?? ""} /></label>
          <label>{t("sugar.litresPerHour")}<input type="number" name="fuelLitresPerHour" step="0.01" min="0" defaultValue={x?.fuelLitresPerHour ?? ""} /></label>
          {active(t, x)}
        </>}
        body={(f, x) => ({ machineId: f.machineId, operationId: f.operationId, implementId: f.implementId ?? null, machinePart: Number(f.machinePart ?? 0),
          consumablePart: Number(f.consumablePart ?? 0), maintenancePart: Number(f.maintenancePart ?? 0), haPerHour: num(f.haPerHour), fuelLitresPerHour: num(f.fuelLitresPerHour),
          isActive: on(f, x) })} />

      <Editor id="canals" title={t("sugar.canals")} hint={t("sugar.canalsHint")} rows={e.canals} path="canals" editable={editable} queryKey="sugar-estate-setup"
        columns={[
          { label: t("sugar.code"), render: (x) => <span className="mono">{x.code}</span> },
          { label: t("fields.name"), render: (x) => x.name },
          { label: t("sugar.canalLevel"), render: (x) => t(`sugar.canalLevels.${x.level}`) },
          { label: t("sugar.fedBy"), render: (x) => e.canals.find((c) => c.id === x.parentId)?.code ?? "—" },
          { label: t("sugar.bank"), render: (x) => t(`sugar.banks.${x.bank}`) },
          { label: t("sugar.lengthKm"), render: (x) => plain(x.lengthKm), num: true },
          { label: t("sugar.commandArea"), render: (x) => ha(x.commandAreaHa), num: true },
          { label: t("sugar.fields"), render: (x) => (x.fields ? `${x.fields} · ${ha(x.fieldsNetHa)}` : "—"), num: true },
        ]}
        form={(x) => <>
          <label>{t("sugar.code")}<span className="required" aria-hidden>*</span><input name="code" required maxLength={30} defaultValue={x?.code ?? ""} placeholder="SC-3" /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} defaultValue={x?.name ?? ""} /></label>
          <label>{t("sugar.canalLevel")}<select name="level" defaultValue={x?.level ?? "Secondary"}>{CANAL_LEVELS.map((l) => <option key={l} value={l}>{t(`sugar.canalLevels.${l}`)}</option>)}</select></label>
          <label>{t("sugar.fedBy")}<select name="parentId" defaultValue={x?.parentId ?? ""}><option value="">—</option>
            {e.canals.filter((c) => c.id !== x?.id).map((c) => <option key={c.id} value={c.id}>{c.code} · {t(`sugar.canalLevels.${c.level}`)}</option>)}</select></label>
          <label>{t("sugar.bank")}<select name="bank" defaultValue={x?.bank ?? "None"}>{(["None", "Left", "Right"] as const).map((b) => <option key={b} value={b}>{t(`sugar.banks.${b}`)}</option>)}</select></label>
          <label>{t("sugar.lengthKm")}<input type="number" name="lengthKm" step="0.01" min="0" defaultValue={x?.lengthKm ?? ""} /></label>
          <label>{t("sugar.commandArea")}<input type="number" name="commandAreaHa" step="0.01" min="0" defaultValue={x?.commandAreaHa ?? ""} /></label>
          {active(t, x)}
        </>}
        body={(f, x) => ({ code: f.code, name: f.name, level: f.level, parentId: f.parentId ?? null, bank: f.bank, lengthKm: num(f.lengthKm), commandAreaHa: num(f.commandAreaHa),
          isActive: on(f, x) })} />
      {e.canals.length > 0 && <section className="card"><h2>{t("sugar.canalNetwork")}</h2><CanalTree canals={e.canals} /></section>}

      <Editor id="stations" title={t("sugar.stations")} hint={t("sugar.stationsHint")} rows={e.stations} path="stations" editable={editable} queryKey="sugar-estate-setup"
        columns={[
          { label: t("sugar.code"), render: (x) => <span className="mono">{x.code}</span> },
          { label: t("fields.name"), render: (x) => x.name },
          { label: t("sugar.nearField"), render: (x) => x.fieldNumber ?? "—" },
          { label: t("sugar.location"), render: (x) => (x.latitude != null && x.longitude != null ? `${x.latitude}, ${x.longitude}` : "—") },
        ]}
        form={(x) => <>
          <label>{t("sugar.code")}<span className="required" aria-hidden>*</span><input name="code" required maxLength={30} defaultValue={x?.code ?? ""} /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} defaultValue={x?.name ?? ""} /></label>
          <label>{t("sugar.nearField")}<select name="fieldId" defaultValue={x?.fieldId ?? ""}><option value="">—</option>
            {fields.data?.map((f) => <option key={f.id} value={f.id}>{f.number} · {f.sectionCode}</option>)}</select></label>
          <label>{t("sugar.latitude")}<input type="number" name="latitude" step="0.000001" min="-90" max="90" defaultValue={x?.latitude ?? ""} /></label>
          <label>{t("sugar.longitude")}<input type="number" name="longitude" step="0.000001" min="-180" max="180" defaultValue={x?.longitude ?? ""} /></label>
          {active(t, x)}
        </>}
        body={(f, x) => ({ code: f.code, name: f.name, fieldId: f.fieldId ?? null, latitude: num(f.latitude), longitude: num(f.longitude), isActive: on(f, x) })} />
    </DynamicPage>
  );
}

/** The procedures that may plan a crop: plant cane for a plant cane crop, ratoon for a ratoon. */
export function proceduresFor(procedures: OperationProcedureDto[], plantCane: boolean) {
  return procedures.filter((p) => p.isActive && (p.forCrop === "PlantCane") === plantCane);
}

/** A crop's plan against what the job cards did: each planned operation, its days and status, by stage; and a procedure applied or taken off. */
export function CropPlanSection({ field, crop }: { field: CaneFieldDto; crop: CropDto }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const estate = useEstateSetup();
  const plan = useQuery({ queryKey: ["sugar-crop-plan", crop.id, crop.procedureCode], queryFn: () => api<CropPlanDto>(`/api/sugar/fields/${field.id}/crops/${crop.id}/plan`) });
  const [procedureId, setProcedureId] = useState("");
  const apply = useMutation({
    mutationFn: (id: string | null) => post<CaneFieldDto>(`/api/sugar/fields/${field.id}/crops/${crop.id}/plan`, { procedureId: id }),
    onSuccess: (f) => {
      queryClient.setQueryData(["sugar-field", field.id], f);
      for (const key of ["sugar-crop-plan", "sugar-fields", "sugar-estate-setup"]) void queryClient.invalidateQueries({ queryKey: [key] });
      setProcedureId("");
    },
  });
  const date = (iso?: string | null) => (iso ? formatDate(iso, me.calendar, i18n.language === "am") : "—");
  const choices = proceduresFor(estate.data?.procedures ?? [], crop.cycle === 0);
  const p = plan.data;
  const mayEdit = can(me, "sugar.fields.edit") && (crop.status === "Growing" || crop.status === "Harvesting");

  return (
    <>
      {mayEdit && (
        <div className="filter-bar plan-apply">
          <label>{crop.procedureCode ? t("sugar.changeProcedure") : t("sugar.planFrom")}
            <select value={procedureId} onChange={(e) => setProcedureId(e.target.value)}>
              <option value="">—</option>{choices.map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name} · {formatMoney(x.costPerHa)}/ha</option>)}
            </select>
          </label>
          <button disabled={!procedureId || apply.isPending} data-confirm={crop.procedureCode ? t("sugar.confirmReplan") : undefined} onClick={() => apply.mutate(procedureId)}>{t("sugar.applyPlan")}</button>
          {crop.procedureCode && <button className="secondary" data-confirm={t("sugar.confirmClearPlan")} disabled={apply.isPending} onClick={() => apply.mutate(null)}>{t("sugar.clearPlan")}</button>}
          {!choices.length && estate.data && <span className="muted small">{t("sugar.noProcedures")} <Link to="/sugar/estate-planning">{t("nav.estatePlanning")}</Link></span>}
        </div>
      )}
      {apply.isError && <MessageStrip tone="negative">{apply.error.message}</MessageStrip>}
      {plan.isError && <MessageStrip tone="negative">{plan.error.message}</MessageStrip>}
      {p && (p.operations.length ? <>
        <p className="muted small">{t("sugar.planSummary", { procedure: p.procedureCode ?? "", planned: formatMoney(p.plannedCost), actual: formatMoney(p.actualCost), harvest: date(p.plannedHarvest) })}</p>
        <div className="table-scroll">
          <table className="table responsive">
            <thead><tr><th>{t("sugar.operation")}</th><th>{t("sugar.stage")}</th><th>{t("sugar.plannedDays")}</th><th className="num">{t("sugar.planned")}</th>
              <th className="num">{t("sugar.done")}</th><th className="num">{t("sugar.plannedCost")}</th><th className="num">{t("sugar.actualCost")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{p.operations.map((o) => (
              <tr key={o.id}>
                <td data-label={t("sugar.operation")}><span className="mono">{o.operationCode}</span> {o.operationName}</td>
                <td data-label={t("sugar.stage")}>{t(`sugar.stages.${o.stage}`)}</td>
                <td data-label={t("sugar.plannedDays")}>{date(o.from)} – {date(o.to)}{o.lastDone && <div className="muted small">{t("sugar.doneOn", { from: date(o.firstDone), to: date(o.lastDone) })}</div>}</td>
                <td data-label={t("sugar.planned")} className="num">{plain(o.qty, 3)} {t(`sugar.unitsShort.${o.unit}`)}</td>
                <td data-label={t("sugar.done")} className="num">{plain(o.doneQty, 3)}</td>
                <td data-label={t("sugar.plannedCost")} className="num">{formatMoney(o.cost)}</td>
                <td data-label={t("sugar.actualCost")} className={`num${o.actualCost > o.cost * 1.1 ? " error" : ""}`}>{formatMoney(o.actualCost)}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={PLAN_TONE[o.status]}>{t(`sugar.planStatus.${o.status}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        </div>
        <StageTable stages={p.stages} />
        {p.unplanned.length > 0 && <>
          <h3>{t("sugar.unplannedWork")}</h3>
          <table className="table">
            <thead><tr><th>{t("sugar.operation")}</th><th>{t("sugar.stage")}</th><th className="num">{t("sugar.done")}</th><th className="num">{t("sugar.actualCost")}</th></tr></thead>
            <tbody>{p.unplanned.map((u) => <tr key={u.operationId}><td><span className="mono">{u.operationCode}</span> {u.operationName}</td><td>{t(`sugar.stages.${u.stage}`)}</td>
              <td className="num">{plain(u.qty, 3)} {t(`sugar.unitsShort.${u.unit}`)}</td><td className="num">{formatMoney(u.cost)}</td></tr>)}</tbody>
          </table>
        </>}
      </> : <div className="empty">{t("sugar.noPlan")}</div>)}
    </>
  );
}

/** Each stage of the crops: planned cost against actual, and how many operations are done or late. */
export function StageTable({ stages }: { stages: StagePlanDto[] }) {
  const { t } = useTranslation();
  const ordered = [...stages].sort((a, b) => STAGES.indexOf(a.stage) - STAGES.indexOf(b.stage));
  const planned = ordered.reduce((a, s) => a + s.plannedCost, 0);
  const actual = ordered.reduce((a, s) => a + s.actualCost, 0);
  return ordered.length ? (
    <table className="table">
      <thead><tr><th>{t("sugar.stage")}</th><th className="num">{t("sugar.operations")}</th><th className="num">{t("sugar.done")}</th><th className="num">{t("sugar.late")}</th>
        <th className="num">{t("sugar.plannedCost")}</th><th className="num">{t("sugar.actualCost")}</th><th className="num">{t("sugar.ofPlanShort")}</th></tr></thead>
      <tbody>{ordered.map((s) => (
        <tr key={s.stage}><td>{t(`sugar.stages.${s.stage}`)}</td><td className="num">{s.operations}</td><td className="num">{s.done}</td>
          <td className={`num${s.late ? " error" : ""}`}>{s.late}</td><td className="num">{formatMoney(s.plannedCost)}</td><td className="num">{formatMoney(s.actualCost)}</td>
          <td className="num">{s.plannedCost ? `${plain(s.actualCost / s.plannedCost * 100, 0)} %` : "—"}</td></tr>
      ))}</tbody>
      <tfoot><tr className="strong"><td>{t("common.total")}</td><td colSpan={3} /><td className="num">{formatMoney(planned)}</td><td className="num">{formatMoney(actual)}</td>
        <td className="num">{planned ? `${plain(actual / planned * 100, 0)} %` : "—"}</td></tr></tfoot>
    </table>
  ) : null;
}
