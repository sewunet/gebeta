import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { Droplets, Sprout, Trash2 } from "lucide-react";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, todayIso } from "../../lib/ethiopian";
import { formSource, keepsParticulars, submitOrKeepDraft, documentSteps } from "../../lib/lifecycle";
import { can, rightsOn } from "../../lib/types";
import { DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, type Tone, useStepFlow, PageLoading } from "../../ui/fiori";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { DOC_TONE, cropName, fieldsOf, ha, plain, useCaneFields } from "./shared";
import { CanalTree, hm, hoursBetween, toTime, useEstateSetup, type IrrigationRecordDto } from "./Estate";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["sugar-irrigation", "sugar-irrigation-one", "sugar-irrigation-report", "sugar-dry-list"]) void queryClient.invalidateQueries({ queryKey: [key] });
};

const monthAgo = () => {
  const d = new Date();
  d.setDate(d.getDate() - 30);
  return d.toISOString().slice(0, 10);
};

/** The rounds of water given: each field, its sets and the hectares and hours of each. */
export function IrrigationList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const fields = useCaneFields();
  const [fieldId, setFieldId] = useState("");
  const [from, setFrom] = useState(monthAgo());
  const [to, setTo] = useState("");
  const list = useQuery({
    queryKey: ["sugar-irrigation", company?.id, fieldId, from, to],
    queryFn: () => api<IrrigationRecordDto[]>(`/api/sugar/irrigation?companyId=${company!.id}${fieldId ? `&fieldId=${fieldId}` : ""}${from ? `&from=${from}` : ""}${to ? `&to=${to}` : ""}`),
    enabled: !!company,
  });
  const rows = list.data ?? [];
  const done = rows.filter((r) => r.status === "Submitted");
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const date = (iso: string) => formatDate(iso, me.calendar, am);

  return (
    <ListReport
      title={t("nav.irrigation")}
      filters={
        <FilterBar>
          <FilterField label={t("sugar.field")}>
            <select value={fieldId} onChange={(e) => setFieldId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{fields.data?.filter((f) => f.irrigation !== "Rainfed").map((f) => <option key={f.id} value={f.id}>{f.number} · {f.sectionCode}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
        </FilterBar>
      }
      messages={done.length > 0 && <MessageStrip tone="information">{t("sugar.irrigationTotals", { count: done.length, ha: plain(done.reduce((a, r) => a + r.areaHa, 0)),
        hours: plain(done.reduce((a, r) => a + r.hours, 0)) })}</MessageStrip>}
      tableTitle={t("nav.irrigation")}
      count={rows.length}
      toolbar={<>
        <Link to="/sugar/dry-list" className="button secondary">{t("nav.dryList")}</Link>
        {can(me, "sugar.irrigation.create") && <button onClick={() => void navigate({ to: "/sugar/irrigation/new" })}>{t("sugar.newIrrigation")}</button>}
      </>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("sugar.field")}</th><th>{t("sugar.crop")}</th><th>{t("sugar.canal")}</th>
            <th className="num">{t("sugar.round")}</th><th className="num">{t("sugar.area")}</th><th className="num">{t("sugar.hours")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.id} className="navigable" onClick={() => void navigate({ to: "/sugar/irrigation/$id", params: { id: r.id } })}>
              <td data-label={t("fields.number")}><Link to="/sugar/irrigation/$id" params={{ id: r.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{r.number ?? t("status.Draft")}</span></Link></td>
              <td data-label={t("fleet.date")}>{date(r.date)}{r.lastDate !== r.date && ` – ${date(r.lastDate)}`}</td>
              <td data-label={t("sugar.field")} className="mono">{r.fieldNumber}</td>
              <td data-label={t("sugar.crop")}>{cropName(t, r.cropLabel) || "—"}</td>
              <td data-label={t("sugar.canal")}>{r.canalCode ?? "—"}</td>
              <td data-label={t("sugar.round")} className="num">{r.round ?? "—"}</td>
              <td data-label={t("sugar.area")} className="num">{ha(r.areaHa)}</td>
              <td data-label={t("sugar.hours")} className="num">{plain(r.hours)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[r.status]}>{t(`status.${r.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

type Line = { key: number; date: string; start: string; end: string; areaHa: string };
let nextKey = 1;

/** A round of water on a field, in sets: new, a draft edited, or a cancelled record corrected under a new number. */
export function IrrigationForm() {
  const { t } = useTranslation();
  const flow = useStepFlow("irrigation-form");
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/sugar/irrigation/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["sugar-irrigation-one", sourceId], queryFn: () => api<IrrigationRecordDto>(`/api/sugar/irrigation/${sourceId}`), enabled: !!sourceId });
  const fields = useCaneFields();
  const s = source.data;
  const [lines, setLines] = useState<Line[] | null>(null);
  const [fieldId, setFieldId] = useState<string | null>(null);
  const mayPost = can(me, "sugar.irrigation.submit");
  const save = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = mode === "edit" ? await put<IrrigationRecordDto>(`/api/sugar/irrigation/${sourceId}`, body)
        : await post<IrrigationRecordDto>("/api/sugar/irrigation", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
      return submit ? submitOrKeepDraft(mode, () => post<IrrigationRecordDto>(`/api/sugar/irrigation/${draft.id}/submit`),
        () => { invalidate(queryClient); void navigate({ to: "/sugar/irrigation/new", search: { edit: draft.id }, replace: true }); }) : draft;
    },
    onSuccess: (x) => { invalidate(queryClient); void navigate({ to: "/sugar/irrigation/$id", params: { id: x.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  if (fields.isPending) return <PageLoading />;
  const fId = fieldId ?? s?.fieldId ?? search.field ?? "";
  const field = fields.data?.find((f) => f.id === fId);
  const rows = lines ?? (s && keeps ? s.lines : [{ date: todayIso(), start: "06:00:00", end: "18:00:00", areaHa: field?.netHa ?? 0, hours: 0 }])
    .map((l) => ({ key: nextKey++, date: l.date, start: hm(l.start), end: hm(l.end), areaHa: l.areaHa ? String(l.areaHa) : "" }));
  const setL = (key: number, change: Partial<Line>) => setLines(rows.map((l) => (l.key === key ? { ...l, ...change } : l)));
  const area = rows.reduce((a, l) => a + (Number(l.areaHa) || 0), 0);
  const hours = rows.reduce((a, l) => a + hoursBetween(l.start, l.end), 0);

  const submit = (postIt: boolean) => {
    const form = document.getElementById("irrigation-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({ submit: postIt, body: {
      companyId: company.id, fieldId: fId, irrigator: f.irrigator ?? null, remark: f.remark ?? null,
      lines: rows.map((l) => ({ date: l.date, start: toTime(l.start), end: toTime(l.end), areaHa: Number(l.areaHa) })),
    } });
  };
  const back = () => void (keeps && sourceId ? navigate({ to: "/sugar/irrigation/$id", params: { id: sourceId } }) : navigate({ to: "/sugar/irrigation" }));
  const disabled = save.isPending || (mode === "edit" && s?.status !== "Draft");

  return (
    <DynamicPage
      title={keeps ? t(`lifecycle.${mode}Title`, { number: s?.number ?? "" }) : t("sugar.newIrrigation")}
      breadcrumb={<Link to="/sugar/irrigation">{t("nav.irrigation")}</Link>}
      footer={flow.footer({ onCancel: back, before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <>{mayPost && <button onClick={() => submit(true)} disabled={disabled}>{t("fleet.saveAndSubmit")}</button>}
        <button className={mayPost ? "secondary" : undefined} onClick={() => submit(false)} disabled={disabled}>{t("inv.saveDraft")}</button></> })}
    >
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {flow.stepper}
      <form id="irrigation-form" onSubmit={(e) => { e.preventDefault(); submit(mayPost); }} key={s?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("sugar.field")}<span className="required" aria-hidden>*</span>
              <select required value={fId} onChange={(e) => setFieldId(e.target.value)}>
                <option value="">—</option>
                {fields.data?.filter((f) => (f.isActive && f.irrigation !== "Rainfed") || f.id === fId).map((f) => (
                  <option key={f.id} value={f.id}>{f.number} · {f.sectionCode} · {ha(f.netHa)}{f.canal ? ` · ${f.canal}` : ""}</option>
                ))}
              </select>
            </label>
            <label>{t("sugar.irrigator")}<input name="irrigator" maxLength={140} defaultValue={s?.irrigator ?? ""} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={s?.remark ?? ""} /></label>
          </div>
          {field && <p className="muted small">{t("sugar.irrigationFieldHint", { method: t(`sugar.irrigations.${field.irrigation}`), net: ha(field.netHa), canal: field.canal ?? "—" })}</p>}
        </section>
        <section className="object-section">
          <h2>{t("sugar.sets")}</h2>
          <table className="table lines">
            <thead><tr><th>{t("fleet.date")}</th><th>{t("sugar.start")}</th><th>{t("sugar.end")}</th><th className="num">{t("sugar.area")}</th><th className="num">{t("sugar.hours")}</th><th /></tr></thead>
            <tbody>{rows.map((l) => (
              <tr key={l.key}>
                <td><DateField required value={l.date} onChange={(e) => setL(l.key, { date: e.target.value })} aria-label={t("fleet.date")} /></td>
                <td><input type="time" required value={l.start} onChange={(e) => setL(l.key, { start: e.target.value })} aria-label={t("sugar.start")} /></td>
                <td><input type="time" required value={l.end} onChange={(e) => setL(l.key, { end: e.target.value })} aria-label={t("sugar.end")} /></td>
                <td className="num"><input type="number" min="0.01" step="0.01" max={field?.netHa} required value={l.areaHa} onChange={(e) => setL(l.key, { areaHa: e.target.value })} aria-label={t("sugar.area")} /></td>
                <td className="num">{plain(hoursBetween(l.start, l.end))}</td>
                <td><button type="button" className="icon-button" onClick={() => setLines(rows.filter((x) => x.key !== l.key))} aria-label={t("ui.remove")}><Trash2 size={16} /></button></td>
              </tr>
            ))}</tbody>
            <tfoot><tr className="strong"><td colSpan={3}>{t("common.total")}</td><td className={`num${field && area > field.netHa ? " error" : ""}`}>{ha(area)}</td><td className="num">{plain(hours)}</td><td /></tr></tfoot>
          </table>
          <button type="button" className="secondary" onClick={() => setLines([...rows, { key: nextKey++, date: rows.at(-1)?.date ?? todayIso(), start: rows.at(-1)?.end ?? "06:00", end: "", areaHa: "" }])}>{t("sugar.addSet")}</button>
          <p className="muted small">{t("sugar.setsHint")}</p>
        </section>
      </form>
    </DynamicPage>
  );
}

/** A round of water: its sets, the round of the crop it is, and the days since the last. */
export function IrrigationDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/sugar/irrigation/$id" });
  const record = useQuery({ queryKey: ["sugar-irrigation-one", id], queryFn: () => api<IrrigationRecordDto>(`/api/sugar/irrigation/${id}`) });
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<IrrigationRecordDto>(`/api/sugar/irrigation/${id}/${action}`),
    onSuccess: (x) => { queryClient.setQueryData(["sugar-irrigation-one", id], x); invalidate(queryClient); } });
  if (record.isPending) return <PageLoading />;
  if (record.isError) return <MessageStrip tone="negative">{record.error.message}</MessageStrip>;
  const r = record.data;
  const may = rightsOn(me, "sugar.irrigation");
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");

  return (
    <ObjectPage
      steps={documentSteps(t, r.status)}
      breadcrumb={<Link to="/sugar/irrigation">{t("nav.irrigation")}</Link>}
      title={r.number ?? t("status.Draft")}
      subtitle={`${r.fieldNumber} · ${date(r.date)}${r.lastDate !== r.date ? ` – ${date(r.lastDate)}` : ""}`}
      status={<ObjectStatus tone={DOC_TONE[r.status]}>{t(`status.${r.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("sugar.round"), value: r.round != null ? String(r.round) : "—" },
        { label: t("sugar.area"), value: ha(r.areaHa) },
        { label: t("sugar.hours"), value: plain(r.hours) },
        { label: t("sugar.daysSinceLast"), value: r.daysSincePrevious != null ? String(r.daysSincePrevious) : "—" },
      ]}
      quickActions={[
        { key: "field", label: t("sugar.field"), icon: Sprout, tone: "green", link: (className, content) => <Link to="/sugar/fields/$id" params={{ id: r.fieldId }} className={className}>{content}</Link> },
        { key: "next", label: t("sugar.nextRound"), icon: Droplets, tone: "blue", hidden: !may.create,
          link: (className, content) => <Link to="/sugar/irrigation/new" search={{ field: r.fieldId }} className={className}>{content}</Link> },
      ]}
      actions={<>
        {r.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("fleet.submit")}</button>}
        <LifecycleActions doc={r} canWrite={may.create} open={(mode) => void navigate({ to: "/sugar/irrigation/new", search: { [mode]: id } })}
          deletePath={`/api/sugar/irrigation/${id}`} onDeleted={() => void navigate({ to: "/sugar/irrigation" }).then(() => invalidate(queryClient))} />
        <More>
          {r.status === "Submitted" && may.cancel && <button className="secondary" data-confirm={t("sugar.confirmCancelIrrigation")} onClick={() => act.mutate("cancel")}
            disabled={act.isPending}>{t("sugar.cancelIrrigation")}</button>}
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={r} link={(to, number) => <Link to="/sugar/irrigation/$id" params={{ id: to }}>{number}</Link>} />
      </>}
      sections={[
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("sugar.field"), value: <Link to="/sugar/fields/$id" params={{ id: r.fieldId }}>{r.fieldNumber}</Link> },
            { label: t("sugar.crop"), value: cropName(t, r.cropLabel) || "—" },
            { label: t("sugar.canal"), value: r.canalCode ?? "—" },
            { label: t("sugar.irrigation"), value: t(`sugar.irrigations.${r.method}`) },
            { label: t("sugar.irrigator"), value: r.irrigator, hidden: !r.irrigator },
            { label: t("sugar.ofField"), value: `${plain(r.fieldNetHa ? r.areaHa / r.fieldNetHa * 100 : 0, 0)} % · ${ha(r.fieldNetHa)}` },
            { label: t("fleet.remark"), value: r.remark, hidden: !r.remark },
          ]} />
        ) },
        { id: "sets", title: t("sugar.sets"), content: (
          <table className="table responsive">
            <thead><tr><th>{t("fleet.date")}</th><th>{t("sugar.start")}</th><th>{t("sugar.end")}</th><th className="num">{t("sugar.area")}</th><th className="num">{t("sugar.hours")}</th></tr></thead>
            <tbody>{r.lines.map((l, i) => (
              <tr key={i}><td data-label={t("fleet.date")}>{date(l.date)}</td><td data-label={t("sugar.start")}>{hm(l.start)}</td><td data-label={t("sugar.end")}>{hm(l.end)}</td>
                <td data-label={t("sugar.area")} className="num">{ha(l.areaHa)}</td><td data-label={t("sugar.hours")} className="num">{plain(l.hours)}</td></tr>
            ))}</tbody>
            <tfoot><tr className="strong"><td colSpan={3}>{t("common.total")}</td><td className="num">{ha(r.areaHa)}</td><td className="num">{plain(r.hours)}</td></tr></tfoot>
          </table>
        ) },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "IrrigationRecord"),
      ]}
    />
  );
}

type IrrigationWeekDto = { weekStart: string; records: number; fields: number; areaHa: number; hours: number };
type IrrigationFieldDto = { fieldId: string; fieldNumber: string; sectionId: string; sectionCode: string; canalId?: string | null; canal?: string | null; netHa: number;
  irrigation: string; cropLabel?: string | null; rounds: number; areaHa: number; hours: number; lastIrrigated?: string | null; daysSince?: number | null;
  averageIntervalDays?: number | null; longestGapDays?: number | null };
type IrrigationReportDto = { from: string; to: string; weeks: IrrigationWeekDto[]; sections: { sectionId: string; sectionCode: string; records: number; areaHa: number; hours: number }[];
  fields: IrrigationFieldDto[] };

/** How dry a field is by the days since its last water, for the report and the canal diagram. */
const thirst = (days: number | null | undefined): Tone => (days == null ? "neutral" : days <= 10 ? "positive" : days <= 16 ? "critical" : "negative");

/** The weekly irrigation report: each week, section and field, and the canal network with how long each field has gone without water. */
export function IrrigationReport() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const estate = useEstateSetup();
  const [from, setFrom] = useState(monthAgo());
  const [to, setTo] = useState(todayIso());
  const report = useQuery({
    queryKey: ["sugar-irrigation-report", company?.id, from, to],
    queryFn: () => api<IrrigationReportDto>(`/api/sugar/reports/irrigation?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && !!from && !!to,
  });
  const r = report.data;
  const byCanal = useMemo(() => {
    const map = new Map<string, IrrigationFieldDto[]>();
    for (const f of r?.fields ?? []) if (f.canalId) map.set(f.canalId, [...(map.get(f.canalId) ?? []), f]);
    return map;
  }, [r]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso?: string | null) => (iso ? formatDate(iso, me.calendar, i18n.language === "am") : "—");
  const most = Math.max(1, ...(r?.weeks.map((w) => w.areaHa) ?? [1]));
  const offCanal = r?.fields.filter((f) => !f.canalId) ?? [];

  return (
    <DynamicPage title={t("nav.irrigationReport")}>
      <FilterBar>
        <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
        <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
      </FilterBar>
      {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
      {r && <>
        <section className="card">
          <h2>{t("sugar.byWeek")}</h2>
          <table className="table">
            <thead><tr><th>{t("sugar.weekOf")}</th><th className="num">{t("sugar.rounds")}</th><th className="num">{t("sugar.fields")}</th><th className="num">{t("sugar.area")}</th>
              <th className="num">{t("sugar.hours")}</th><th style={{ width: "35%" }} /></tr></thead>
            <tbody>{r.weeks.map((w) => (
              <tr key={w.weekStart}><td>{date(w.weekStart)}</td><td className="num">{w.records}</td><td className="num">{w.fields}</td><td className="num">{ha(w.areaHa)}</td>
                <td className="num">{plain(w.hours)}</td><td><div className="bar"><span style={{ width: `${w.areaHa / most * 100}%` }} /></div></td></tr>
            ))}</tbody>
          </table>
        </section>
        {estate.data && estate.data.canals.length > 0 && (
          <section className="card">
            <h2>{t("sugar.canalNetwork")}</h2>
            <p className="muted small">{t("sugar.canalDiagramHint")}</p>
            <CanalTree canals={estate.data.canals} extra={(c) => (byCanal.get(c.id)?.length ? (
              <span className="canal-fields">{byCanal.get(c.id)!.map((f) => (
                <Link key={f.fieldId} to="/sugar/fields/$id" params={{ id: f.fieldId }} className={`field-chip tone-${thirst(f.daysSince)}`}
                  title={t("sugar.lastWatered", { date: date(f.lastIrrigated), days: f.daysSince ?? "—" })}>
                  {f.fieldNumber} <span className="small">{f.daysSince != null ? `${f.daysSince}d` : "—"}</span>
                </Link>
              ))}</span>
            ) : null)} />
            {offCanal.length > 0 && <p className="muted small">{t("sugar.offCanal", { fields: offCanal.map((f) => f.fieldNumber).join(", ") })}</p>}
          </section>
        )}
        <section className="card">
          <h2>{t("sugar.byField")}</h2>
          <div className="table-scroll">
            <table className="table responsive">
              <thead><tr><th>{t("sugar.field")}</th><th>{t("sugar.section")}</th><th>{t("sugar.canal")}</th><th>{t("sugar.crop")}</th><th className="num">{t("sugar.rounds")}</th>
                <th className="num">{t("sugar.area")}</th><th className="num">{t("sugar.hours")}</th><th>{t("sugar.lastIrrigated")}</th><th className="num">{t("sugar.daysSince")}</th>
                <th className="num">{t("sugar.averageInterval")}</th><th className="num">{t("sugar.longestGap")}</th></tr></thead>
              <tbody>{r.fields.map((f) => (
                <tr key={f.fieldId}>
                  <td data-label={t("sugar.field")}><Link to="/sugar/fields/$id" params={{ id: f.fieldId }} className="mono">{f.fieldNumber}</Link></td>
                  <td data-label={t("sugar.section")}>{f.sectionCode}</td>
                  <td data-label={t("sugar.canal")}>{f.canal ?? "—"}</td>
                  <td data-label={t("sugar.crop")}>{cropName(t, f.cropLabel) || "—"}</td>
                  <td data-label={t("sugar.rounds")} className="num">{f.rounds}</td>
                  <td data-label={t("sugar.area")} className="num">{ha(f.areaHa)}</td>
                  <td data-label={t("sugar.hours")} className="num">{plain(f.hours)}</td>
                  <td data-label={t("sugar.lastIrrigated")}>{date(f.lastIrrigated)}</td>
                  <td data-label={t("sugar.daysSince")} className="num"><ObjectStatus tone={thirst(f.daysSince)}>{f.daysSince ?? "—"}</ObjectStatus></td>
                  <td data-label={t("sugar.averageInterval")} className="num">{plain(f.averageIntervalDays, 1)}</td>
                  <td data-label={t("sugar.longestGap")} className="num">{f.longestGapDays ?? "—"}</td>
                </tr>
              ))}</tbody>
            </table>
          </div>
        </section>
        {r.sections.length > 0 && (
          <section className="card">
            <h2>{t("sugar.bySection")}</h2>
            <table className="table">
              <thead><tr><th>{t("sugar.section")}</th><th className="num">{t("sugar.rounds")}</th><th className="num">{t("sugar.area")}</th><th className="num">{t("sugar.hours")}</th></tr></thead>
              <tbody>{r.sections.map((s) => <tr key={s.sectionId}><td>{s.sectionCode}</td><td className="num">{s.records}</td><td className="num">{ha(s.areaHa)}</td><td className="num">{plain(s.hours)}</td></tr>)}</tbody>
            </table>
          </section>
        )}
      </>}
    </DynamicPage>
  );
}

type DryStatus = "Due" | "DryingOff" | "IrrigatedAfterDryOff" | "HarvestDue";
type DryListDto = { asOf: string; daysAhead: number; dryOffDays: number; rows: { fieldId: string; fieldNumber: string; sectionCode: string; cropId: string; cropLabel: string;
  varietyCode: string; areaHa: number; ageMonths: number; plannedHarvest: string; harvestFromPlan: boolean; dryOffFrom: string; lastIrrigated?: string | null;
  daysSinceIrrigated?: number | null; status: DryStatus }[] };
const DRY_TONE: Record<DryStatus, Tone> = { Due: "information", DryingOff: "positive", IrrigatedAfterDryOff: "negative", HarvestDue: "critical" };

/** The dry list: the crops whose water is to stop before harvest, and those still watered after it should have stopped. */
export function DryList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const [asOf, setAsOf] = useState(todayIso());
  const [ahead, setAhead] = useState("21");
  const list = useQuery({
    queryKey: ["sugar-dry-list", company?.id, asOf, ahead],
    queryFn: () => api<DryListDto>(`/api/sugar/reports/dry-list?companyId=${company!.id}&asOf=${asOf}&daysAhead=${Number(ahead) || 0}`),
    enabled: !!company && !!asOf,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const d = list.data;
  const date = (iso?: string | null) => (iso ? formatDate(iso, me.calendar, i18n.language === "am") : "—");
  const watered = d?.rows.filter((r) => r.status === "IrrigatedAfterDryOff").length ?? 0;

  return (
    <DynamicPage title={t("nav.dryList")} subtitle={d ? t("sugar.dryListSubtitle", { days: d.dryOffDays }) : undefined}>
      <FilterBar>
        <FilterField label={t("sugar.asOf")}><DateField value={asOf} onChange={(e) => setAsOf(e.target.value)} /></FilterField>
        <FilterField label={t("sugar.daysAhead")}><input type="number" min="0" max="180" value={ahead} onChange={(e) => setAhead(e.target.value)} /></FilterField>
      </FilterBar>
      {list.isError && <MessageStrip tone="negative">{list.error.message}</MessageStrip>}
      {watered > 0 && <MessageStrip tone="negative">{t("sugar.wateredAfterDryOff", { count: watered })}</MessageStrip>}
      {d && (
        <section className="card">
          {d.rows.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("sugar.field")}</th><th>{t("sugar.section")}</th><th>{t("sugar.crop")}</th><th className="num">{t("sugar.area")}</th><th className="num">{t("sugar.age")}</th>
                <th>{t("sugar.dryOffFrom")}</th><th>{t("sugar.harvestDue")}</th><th>{t("sugar.lastIrrigated")}</th><th>{t("fields.status")}</th></tr></thead>
              <tbody>{d.rows.map((r) => (
                <tr key={r.cropId}>
                  <td data-label={t("sugar.field")}><Link to="/sugar/fields/$id" params={{ id: r.fieldId }} className="mono">{r.fieldNumber}</Link></td>
                  <td data-label={t("sugar.section")}>{r.sectionCode}</td>
                  <td data-label={t("sugar.crop")}>{cropName(t, r.cropLabel)} · {r.varietyCode}</td>
                  <td data-label={t("sugar.area")} className="num">{ha(r.areaHa)}</td>
                  <td data-label={t("sugar.age")} className="num">{t("sugar.months", { n: plain(r.ageMonths, 1) })}</td>
                  <td data-label={t("sugar.dryOffFrom")}>{date(r.dryOffFrom)}</td>
                  <td data-label={t("sugar.harvestDue")}>{date(r.plannedHarvest)}{!r.harvestFromPlan && <div className="muted small">{t("sugar.byAge")}</div>}</td>
                  <td data-label={t("sugar.lastIrrigated")}>{date(r.lastIrrigated)}{r.daysSinceIrrigated != null && <div className="muted small">{t("sugar.daysAgo", { n: r.daysSinceIrrigated })}</div>}</td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={DRY_TONE[r.status]}>{t(`sugar.dryStatus.${r.status}`)}</ObjectStatus></td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("sugar.nothingToDry")}</div>}
          <p className="muted small">{t("sugar.dryListHint")}</p>
        </section>
      )}
    </DynamicPage>
  );
}
