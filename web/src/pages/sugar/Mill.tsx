import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { ChartColumn, Factory, Trash2 } from "lucide-react";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { formSource, keepsParticulars, submitOrKeepDraft, documentSteps } from "../../lib/lifecycle";
import { can, rightsOn } from "../../lib/types";
import { DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, useStepFlow, PageLoading } from "../../ui/fiori";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import {
  DOC_TONE, STOPPAGE_CAUSES, fieldsOf, num, plain, tonnes, useSugarSetup, type DailyMillReportDto, type MillDayDto, type SeasonReportDto, type StoppageCause,
} from "./shared";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["sugar-mill-reports", "sugar-mill-report", "sugar-mill-day", "sugar-season-report", "sugar-setup"]) void queryClient.invalidateQueries({ queryKey: [key] });
};

const pct = (value: number | null | undefined) => (value == null ? "—" : `${plain(value)} %`);

/** The crushing season of the current campaign, else the latest. */
function useCurrentSeason() {
  const setup = useSugarSetup();
  const current = setup.data?.campaigns.find((c) => c.isCurrent);
  return { setup, season: setup.data?.seasons.find((s) => s.campaignId === current?.id) ?? setup.data?.seasons[0] };
}

/** Daily mill reports: what the mill crushed and made each day of the season. */
export function MillReportList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const { setup, season } = useCurrentSeason();
  const [seasonId, setSeasonId] = useState<string | null>(null);
  const sid = seasonId ?? season?.id ?? "";
  const reports = useQuery({
    queryKey: ["sugar-mill-reports", company?.id, sid],
    queryFn: () => api<DailyMillReportDto[]>(`/api/sugar/mill-reports?companyId=${company!.id}${sid ? `&seasonId=${sid}` : ""}`),
    enabled: !!company && !setup.isPending,
  });
  const rows = reports.data ?? [];
  const done = rows.filter((r) => r.status === "Submitted");
  const cane = done.reduce((s, r) => s + r.caneCrushed, 0);
  const sugar = done.reduce((s, r) => s + r.sugarTonnes, 0);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.millReports")}
      filters={
        <FilterBar>
          <FilterField label={t("sugar.season")}>
            <select value={sid} onChange={(e) => setSeasonId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{setup.data?.seasons.map((s) => <option key={s.id} value={s.id}>{s.campaignName}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={<>
        {setup.data && !setup.data.seasons.length && <MessageStrip tone="critical">{t("sugar.noSeason")} <Link to="/sugar/setup">{t("nav.estateSetup")}</Link></MessageStrip>}
        {done.length > 0 && <MessageStrip tone="information">{t("sugar.millTotals", { count: done.length, cane: plain(cane, 3), sugar: plain(sugar, 3), recovery: cane ? plain(sugar / cane * 100) : "—" })}</MessageStrip>}
      </>}
      tableTitle={t("nav.millReports")}
      count={rows.length}
      toolbar={can(me, "sugar.mill.create") && <button onClick={() => void navigate({ to: "/sugar/mill-reports/new" })}>{t("sugar.newMillReport")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th className="num">{t("sugar.caneReceived")}</th><th className="num">{t("sugar.caneCrushed")}</th>
            <th className="num">{t("sugar.yard")}</th><th className="num">{t("sugar.hoursCrushed")}</th><th className="num">{t("sugar.tcd")}</th><th className="num">{t("sugar.sugarMade")}</th>
            <th className="num">{t("sugar.recovery")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.id} className="navigable" onClick={() => void navigate({ to: "/sugar/mill-reports/$id", params: { id: r.id } })}>
              <td data-label={t("fields.number")}><Link to="/sugar/mill-reports/$id" params={{ id: r.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{r.number ?? t("status.Draft")}</span></Link></td>
              <td data-label={t("fleet.date")}>{formatDate(r.date, me.calendar, am)}</td>
              <td data-label={t("sugar.caneReceived")} className="num">{plain(r.caneReceived, 3)}</td>
              <td data-label={t("sugar.caneCrushed")} className="num">{plain(r.caneCrushed, 3)}</td>
              <td data-label={t("sugar.yard")} className="num">{plain(r.closingYard, 3)}</td>
              <td data-label={t("sugar.hoursCrushed")} className="num">{plain(r.hoursCrushed)}{r.stoppageHours > 0 && <div className="muted small">{t("sugar.stoppedH", { h: plain(r.stoppageHours) })}</div>}</td>
              <td data-label={t("sugar.tcd")} className="num">{plain(r.tcd, 1)}</td>
              <td data-label={t("sugar.sugarMade")} className="num">{plain(r.sugarTonnes, 3)}</td>
              <td data-label={t("sugar.recovery")} className="num">{pct(r.recovery)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[r.status]}>{t(`status.${r.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{reports.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

type StopRow = { key: number; cause: StoppageCause; hours: string; remark: string };
let nextKey = 1;

/** A day of the mill: new, a draft edited, or a cancelled report corrected under a new number. */
export function MillReportForm() {
  const { t } = useTranslation();
  const flow = useStepFlow("mill-form");
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/sugar/mill-reports/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["sugar-mill-report", sourceId], queryFn: () => api<DailyMillReportDto>(`/api/sugar/mill-reports/${sourceId}`), enabled: !!sourceId });
  const setup = useSugarSetup();
  const s = source.data;
  const [date, setDate] = useState<string | null>(null);
  const [crushed, setCrushed] = useState<string | null>(null);
  const [hours, setHours] = useState<string | null>(null);
  const [opening, setOpening] = useState<string | null>(null);
  const [stops, setStops] = useState<StopRow[] | null>(null);
  const [made, setMade] = useState<Record<string, string> | null>(null);
  const d = date ?? (s && keeps ? s.date : todayIso());
  const day = useQuery({ queryKey: ["sugar-mill-day", company?.id, d], queryFn: () => api<MillDayDto>(`/api/sugar/mill-reports/day?companyId=${company!.id}&date=${d}`),
    enabled: !!company && !!d });
  const mayPost = can(me, "sugar.mill.submit");
  const save = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = mode === "edit" ? await put<DailyMillReportDto>(`/api/sugar/mill-reports/${sourceId}`, body)
        : await post<DailyMillReportDto>("/api/sugar/mill-reports", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
      return submit ? submitOrKeepDraft(mode, () => post<DailyMillReportDto>(`/api/sugar/mill-reports/${draft.id}/submit`),
        () => { invalidate(queryClient); void navigate({ to: "/sugar/mill-reports/new", search: { edit: draft.id }, replace: true }); }) : draft;
    },
    onSuccess: (x) => { invalidate(queryClient); void navigate({ to: "/sugar/mill-reports/$id", params: { id: x.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  if (setup.isPending) return <PageLoading />;

  const products = setup.data?.products.filter((p) => p.isActive || s?.outputs.some((o) => o.productId === p.id)) ?? [];
  const stopRows = stops ?? (s?.stoppages ?? []).map((x) => ({ key: nextKey++, cause: x.cause, hours: String(x.hours), remark: x.remark ?? "" }));
  const madeQty = made ?? Object.fromEntries((s?.outputs ?? []).map((o) => [o.productId, String(o.qty)]));
  const crushedT = Number(crushed ?? (s ? s.caneCrushed : 0)) || 0;
  const hoursN = Number(hours ?? (s ? s.hoursCrushed : 0)) || 0;
  const firstDay = !!day.data && !day.data.problem && !day.data.openingFrom;
  const openingT = firstDay ? Number(opening ?? (s ? s.openingYard : 0)) || 0 : day.data?.openingYard ?? 0;
  const received = day.data?.caneReceived ?? 0;
  const closing = openingT + received - crushedT;
  const stopped = stopRows.reduce((a, x) => a + (Number(x.hours) || 0), 0);
  const sugar = products.filter((p) => p.kind === "Sugar").reduce((a, p) => a + (Number(madeQty[p.id]) || 0) * p.unitKg / 1000, 0);
  const sameDay = day.data?.reportId && day.data.reportId !== sourceId && mode !== "amend" ? day.data : null;
  const setStop = (key: number, change: Partial<StopRow>) => setStops(stopRows.map((x) => (x.key === key ? { ...x, ...change } : x)));

  const submit = (postIt: boolean) => {
    const form = document.getElementById("mill-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({ submit: postIt, body: {
      companyId: company.id, date: d, caneCrushed: crushedT, hoursCrushed: hoursN, openingYard: firstDay ? openingT : null,
      stoppages: stopRows.filter((x) => Number(x.hours) > 0).map((x) => ({ cause: x.cause, hours: Number(x.hours), remark: x.remark || null })),
      polPercentCane: num(f.polPercentCane), purity: num(f.purity), fibrePercent: num(f.fibrePercent), remark: f.remark ?? null,
      outputs: products.filter((p) => Number(madeQty[p.id]) > 0).map((p) => ({ productId: p.id, qty: Number(madeQty[p.id]) })),
    } });
  };
  const back = () => void (keeps && sourceId ? navigate({ to: "/sugar/mill-reports/$id", params: { id: sourceId } }) : navigate({ to: "/sugar/mill-reports" }));
  const disabled = save.isPending || (mode === "edit" && s?.status !== "Draft") || !!day.data?.problem || !!sameDay;

  return (
    <DynamicPage
      title={mode === "edit" && s ? t("sugar.editMillReport", { number: s.number ?? t("status.Draft") }) : t("sugar.newMillReport")}
      breadcrumb={<Link to="/sugar/mill-reports">{t("nav.millReports")}</Link>}
      footer={flow.footer({ onCancel: back, before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <>{mayPost && <button onClick={() => submit(true)} disabled={disabled}>{t("fleet.saveAndSubmit")}</button>}
        <button className={mayPost ? "secondary" : undefined} onClick={() => submit(false)} disabled={disabled}>{t("inv.saveDraft")}</button></> })}
    >
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {day.data?.problem && <MessageStrip tone="critical">{day.data.problem} <Link to="/sugar/setup">{t("nav.estateSetup")}</Link></MessageStrip>}
      {sameDay && <MessageStrip tone="critical">{t("sugar.dayTaken")} <Link to="/sugar/mill-reports/$id" params={{ id: sameDay.reportId! }}>{sameDay.reportNumber}</Link></MessageStrip>}
      {flow.stepper}
      <form id="mill-form" onSubmit={(e) => { e.preventDefault(); submit(mayPost); }} key={s?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("sugar.cane")}</h2>
          <div className="form-columns">
            <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField required value={d} onChange={(e) => setDate(e.target.value)} disabled={mode === "amend"} /></label>
            <label>{t("sugar.openingYard")}
              {firstDay ? <input type="number" step="0.001" min="0" value={opening ?? (s ? s.openingYard : "")} onChange={(e) => setOpening(e.target.value)} />
                : <output className="field-value">{plain(openingT, 3)} t{day.data?.openingFrom && <span className="muted small"> · {day.data.openingFrom}</span>}</output>}
            </label>
            <label>{t("sugar.caneReceived")}<output className="field-value">{plain(received, 3)} t</output></label>
            <label>{t("sugar.caneCrushed")} (t)<span className="required" aria-hidden>*</span>
              <input type="number" step="0.001" min="0" required value={crushed ?? (s ? s.caneCrushed : "")} onChange={(e) => setCrushed(e.target.value)} /></label>
            <label>{t("sugar.hoursCrushed")}<span className="required" aria-hidden>*</span>
              <input type="number" step="0.01" min="0" max="24" required value={hours ?? (s ? s.hoursCrushed : "")} onChange={(e) => setHours(e.target.value)} /></label>
            <label>{t("sugar.closingYard")}<output className={`field-value${closing < 0 ? " error" : ""}`}>{plain(closing, 3)} t</output></label>
          </div>
          <p className="muted small">{firstDay ? t("sugar.firstDayHint") : t("sugar.receivedHint")}</p>
        </section>
        <section className="object-section">
          <h2>{t("sugar.stoppages")}</h2>
          <table className="table lines">
            <thead><tr><th>{t("sugar.cause")}</th><th className="num">{t("sugar.hours")}</th><th>{t("fleet.remark")}</th><th /></tr></thead>
            <tbody>{stopRows.map((x) => (
              <tr key={x.key}>
                <td><select value={x.cause} onChange={(e) => setStop(x.key, { cause: e.target.value as StoppageCause })} aria-label={t("sugar.cause")}>
                  {STOPPAGE_CAUSES.map((c) => <option key={c} value={c}>{t(`sugar.causes.${c}`)}</option>)}</select></td>
                <td className="num"><input type="number" min="0.01" max="24" step="0.01" value={x.hours} onChange={(e) => setStop(x.key, { hours: e.target.value })} aria-label={t("sugar.hours")} /></td>
                <td><input value={x.remark} maxLength={140} onChange={(e) => setStop(x.key, { remark: e.target.value })} aria-label={t("fleet.remark")} /></td>
                <td><button type="button" className="icon-button" onClick={() => setStops(stopRows.filter((y) => y.key !== x.key))} aria-label={t("ui.remove")}><Trash2 size={16} /></button></td>
              </tr>
            ))}</tbody>
          </table>
          <button type="button" className="secondary" onClick={() => setStops([...stopRows, { key: nextKey++, cause: "Mechanical", hours: "", remark: "" }])}>{t("sugar.addStoppage")}</button>
          <p className={hoursN + stopped > 24 ? "error small" : "muted small"}>{t("sugar.dayHours", { crushed: plain(hoursN), stopped: plain(stopped), idle: plain(Math.max(0, 24 - hoursN - stopped)) })}</p>
        </section>
        <section className="object-section">
          <h2>{t("sugar.made")}</h2>
          {products.length ? (
            <table className="table lines">
              <thead><tr><th>{t("sugar.product")}</th><th className="num">{t("sugar.qty")}</th><th className="num">{t("sugar.tonnesShort")}</th><th>{t("sugar.receivedInto")}</th></tr></thead>
              <tbody>{products.map((p) => (
                <tr key={p.id}>
                  <td>{p.code} · {p.name}<div className="muted small">{t(`sugar.productKinds.${p.kind}`)} · {t("sugar.unitOf", { kg: plain(p.unitKg) })}</div></td>
                  <td className="num"><input type="number" min="0" step="0.001" value={madeQty[p.id] ?? ""} onChange={(e) => setMade({ ...madeQty, [p.id]: e.target.value })} aria-label={p.name} /></td>
                  <td className="num">{plain((Number(madeQty[p.id]) || 0) * p.unitKg / 1000, 3)}</td>
                  <td>{p.warehouseId && setup.data?.stockInstalled ? p.itemCode : <span className="muted">{t("sugar.reportedOnly")}</span>}</td>
                </tr>
              ))}</tbody>
            </table>
          ) : <MessageStrip tone="critical">{t("sugar.noProducts")} <Link to="/sugar/setup">{t("nav.estateSetup")}</Link></MessageStrip>}
          {crushedT > 0 && <p className="strong">{t("sugar.liveFigures", { tcd: hoursN ? plain(crushedT / hoursN * 24, 1) : "—", recovery: plain(sugar / crushedT * 100), eff: plain(hoursN / 24 * 100, 1) })}</p>}
        </section>
        <section className="object-section">
          <h2>{t("sugar.laboratory")}</h2>
          <div className="form-columns">
            <label>{t("sugar.polCane")}<input type="number" name="polPercentCane" step="0.01" min="0" max="30" defaultValue={s?.polPercentCane ?? ""} /></label>
            <label>{t("sugar.purity")}<input type="number" name="purity" step="0.01" min="0" max="100" defaultValue={s?.purity ?? ""} /></label>
            <label>{t("sugar.fibre")}<input type="number" name="fibrePercent" step="0.01" min="0" max="40" defaultValue={s?.fibrePercent ?? ""} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={s?.remark ?? ""} /></label>
          </div>
        </section>
      </form>
    </DynamicPage>
  );
}

/** A day of the mill: the cane, the hours and stoppages, the laboratory, what was made and where it went. */
export function MillReportDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/sugar/mill-reports/$id" });
  const report = useQuery({ queryKey: ["sugar-mill-report", id], queryFn: () => api<DailyMillReportDto>(`/api/sugar/mill-reports/${id}`) });
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<DailyMillReportDto>(`/api/sugar/mill-reports/${id}/${action}`),
    onSuccess: (x) => { queryClient.setQueryData(["sugar-mill-report", id], x); invalidate(queryClient); } });
  if (report.isPending) return <PageLoading />;
  if (report.isError) return <MessageStrip tone="negative">{report.error.message}</MessageStrip>;
  const r = report.data;
  const may = rightsOn(me, "sugar.mill");
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");

  return (
    <ObjectPage
      steps={documentSteps(t, r.status)}
      breadcrumb={<Link to="/sugar/mill-reports">{t("nav.millReports")}</Link>}
      title={r.number ?? t("status.Draft")}
      subtitle={`${date(r.date)} · ${r.campaignName}`}
      status={<ObjectStatus tone={DOC_TONE[r.status]}>{t(`status.${r.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("sugar.caneCrushed"), value: tonnes(r.caneCrushed) },
        { label: t("sugar.tcd"), value: plain(r.tcd, 1) },
        { label: t("sugar.sugarMade"), value: tonnes(r.sugarTonnes) },
        { label: t("sugar.recovery"), value: pct(r.recovery) },
        { label: t("sugar.timeEfficiency"), value: pct(r.timeEfficiency) },
      ]}
      quickActions={[
        { key: "season", label: t("nav.seasonReport"), icon: ChartColumn, tone: "purple",
          link: (className, content) => <Link to="/sugar/season" search={{ season: r.seasonId }} className={className}>{content}</Link> },
        { key: "made", label: t("sugar.made"), icon: Factory, tone: "green", section: "made" },
      ]}
      actions={<>
        {r.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("fleet.submit")}</button>}
        <LifecycleActions doc={r} canWrite={may.create} open={(mode) => void navigate({ to: "/sugar/mill-reports/new", search: { [mode]: id } })}
          deletePath={`/api/sugar/mill-reports/${id}`} onDeleted={() => void navigate({ to: "/sugar/mill-reports" }).then(() => invalidate(queryClient))} />
        <More>
          {r.status === "Submitted" && may.cancel && <button className="secondary" data-confirm={t("sugar.confirmCancelMill")} onClick={() => act.mutate("cancel")}
            disabled={act.isPending}>{t("sugar.cancelMillReport")}</button>}
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={r} link={(to, number) => <Link to="/sugar/mill-reports/$id" params={{ id: to }}>{number}</Link>} />
        {r.status === "Draft" && <MessageStrip tone="information">{t("sugar.draftMillNote")}</MessageStrip>}
      </>}
      sections={[
        { id: "cane", title: t("sugar.cane"), content: (
          <Fields items={[
            { label: t("sugar.openingYard"), value: tonnes(r.openingYard) },
            { label: t("sugar.caneReceived"), value: tonnes(r.caneReceived) },
            { label: t("sugar.caneCrushed"), value: tonnes(r.caneCrushed) },
            { label: t("sugar.closingYard"), value: tonnes(r.closingYard) },
            { label: t("sugar.hoursCrushed"), value: `${plain(r.hoursCrushed)} h` },
            { label: t("sugar.tcTs"), value: plain(r.tcTs) },
          ]} />
        ) },
        { id: "stoppages", title: t("sugar.stoppages"), content: r.stoppages.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("sugar.cause")}</th><th className="num">{t("sugar.hours")}</th><th>{t("fleet.remark")}</th></tr></thead>
            <tbody>{r.stoppages.map((x, i) => <tr key={i}><td data-label={t("sugar.cause")}>{t(`sugar.causes.${x.cause}`)}</td><td data-label={t("sugar.hours")} className="num">{plain(x.hours)}</td>
              <td data-label={t("fleet.remark")}>{x.remark ?? ""}</td></tr>)}</tbody>
            <tfoot><tr className="strong"><td>{t("common.total")}</td><td className="num">{plain(r.stoppageHours)}</td><td /></tr></tfoot>
          </table>
        ) : <div className="empty">{t("sugar.noStoppages")}</div> },
        { id: "made", title: t("sugar.made"), content: (
          <>
            {r.outputs.length ? (
              <table className="table responsive">
                <thead><tr><th>{t("sugar.product")}</th><th className="num">{t("sugar.qty")}</th><th className="num">{t("sugar.tonnesShort")}</th><th className="num">{t("sugar.ofCane")}</th>
                  <th className="num">{t("sugar.standardCost")}</th><th className="num">{t("fields.amount")}</th></tr></thead>
                <tbody>{r.outputs.map((o) => (
                  <tr key={o.productId}><td data-label={t("sugar.product")}>{o.productCode} · {o.productName}</td><td data-label={t("sugar.qty")} className="num">{plain(o.qty, 3)}</td>
                    <td data-label={t("sugar.tonnesShort")} className="num">{plain(o.tonnes, 3)}</td>
                    <td data-label={t("sugar.ofCane")} className="num">{r.caneCrushed ? pct(o.tonnes / r.caneCrushed * 100) : "—"}</td>
                    <td data-label={t("sugar.standardCost")} className="num">{formatMoney(o.rate)}</td><td data-label={t("fields.amount")} className="num">{formatMoney(o.value)}</td></tr>
                ))}</tbody>
              </table>
            ) : <div className="empty">{t("sugar.nothingMade")}</div>}
            {r.stockEntryId && <p>{t("sugar.receivedOn")} <Link to="/stock/entries/$id" params={{ id: r.stockEntryId }}>{r.stockEntryNumber}</Link></p>}
          </>
        ) },
        { id: "laboratory", title: t("sugar.laboratory"), content: (
          <Fields items={[
            { label: t("sugar.polCane"), value: pct(r.polPercentCane) },
            { label: t("sugar.purity"), value: pct(r.purity) },
            { label: t("sugar.fibre"), value: pct(r.fibrePercent) },
            { label: t("sugar.molassesPct"), value: pct(r.molassesPercent), hidden: r.molassesTonnes === 0 },
            { label: t("sugar.bagassePct"), value: pct(r.bagassePercent), hidden: r.bagasseTonnes === 0 },
            { label: t("fleet.remark"), value: r.remark, hidden: !r.remark },
          ]} />
        ) },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "DailyMillReport"),
      ]}
    />
  );
}

/** The season to date: each day and cumulated against the plan, the stoppages ranked, what was made. */
export function SeasonReport() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const search = useSearch({ from: "/sugar/season" });
  const { setup, season } = useCurrentSeason();
  const [seasonId, setSeasonId] = useState<string | null>(search.season ?? null);
  const sid = seasonId ?? season?.id ?? "";
  const report = useQuery({ queryKey: ["sugar-season-report", sid], queryFn: () => api<SeasonReportDto>(`/api/sugar/reports/season/${sid}`), enabled: !!sid });
  const r = report.data;
  const worst = useMemo(() => Math.max(1, ...(r?.stoppages.map((s) => s.hours) ?? [1])), [r]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <DynamicPage title={t("nav.seasonReport")} subtitle={r ? `${r.season.campaignName}${r.season.startedOn ? ` · ${t("sugar.since", { date: formatDate(r.season.startedOn, me.calendar, am) })}` : ""}` : undefined}>
      <FilterBar>
        <FilterField label={t("sugar.season")}>
          <select value={sid} onChange={(e) => setSeasonId(e.target.value)}>
            {!sid && <option value="">—</option>}{setup.data?.seasons.map((s) => <option key={s.id} value={s.id}>{s.campaignName}</option>)}
          </select>
        </FilterField>
      </FilterBar>
      {setup.data && !setup.data.seasons.length && <MessageStrip tone="critical">{t("sugar.noSeason")} <Link to="/sugar/setup">{t("nav.estateSetup")}</Link></MessageStrip>}
      {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
      {r && <>
        <div className="kpis card season-kpis">
          {[
            [t("sugar.caneCrushed"), tonnes(r.caneCrushed), r.canePlanPercent != null ? t("sugar.ofPlan", { pct: plain(r.canePlanPercent, 1) }) : null],
            [t("sugar.sugarMade"), tonnes(r.sugarTonnes), r.sugarPlanPercent != null ? t("sugar.ofPlan", { pct: plain(r.sugarPlanPercent, 1) }) : null],
            [t("sugar.recovery"), pct(r.recovery), r.season.planRecovery != null ? t("sugar.planIs", { value: pct(r.season.planRecovery) }) : null],
            [t("sugar.tcd"), plain(r.tcd, 1), r.season.planTcd != null ? t("sugar.planIs", { value: plain(r.season.planTcd, 1) }) : null],
            [t("sugar.timeEfficiency"), pct(r.timeEfficiency), t("sugar.stoppedH", { h: plain(r.stoppageHours) })],
            [t("sugar.tcTs"), plain(r.tcTs), null],
          ].map(([label, value, note]) => (
            <div className="kpi" key={label as string}><div className="kpi-label">{label}</div><div className="kpi-value">{value}</div>{note && <div className="muted small">{note}</div>}</div>
          ))}
        </div>
        <section className="card">
          <h2>{t("sugar.millDays")}</h2>
          {r.days.length ? (
            <div className="table-scroll">
              <table className="table responsive">
                <thead><tr><th>{t("fleet.date")}</th><th className="num">{t("sugar.caneCrushed")}</th><th className="num">{t("sugar.hoursCrushed")}</th><th className="num">{t("sugar.tcd")}</th>
                  <th className="num">{t("sugar.sugarMade")}</th><th className="num">{t("sugar.recovery")}</th><th className="num">{t("sugar.caneToDate")}</th>
                  <th className="num">{t("sugar.planToDate")}</th><th className="num">{t("sugar.sugarToDate")}</th><th className="num">{t("sugar.recoveryToDate")}</th></tr></thead>
                <tbody>{r.days.map((x) => (
                  <tr key={x.reportId}>
                    <td data-label={t("fleet.date")}><Link to="/sugar/mill-reports/$id" params={{ id: x.reportId }}>{formatDate(x.date, me.calendar, am)}</Link></td>
                    <td data-label={t("sugar.caneCrushed")} className="num">{plain(x.caneCrushed, 3)}</td>
                    <td data-label={t("sugar.hoursCrushed")} className="num">{plain(x.hoursCrushed)}</td>
                    <td data-label={t("sugar.tcd")} className="num">{plain(x.tcd, 1)}</td>
                    <td data-label={t("sugar.sugarMade")} className="num">{plain(x.sugarTonnes, 3)}</td>
                    <td data-label={t("sugar.recovery")} className="num">{pct(x.recovery)}</td>
                    <td data-label={t("sugar.caneToDate")} className="num">{plain(x.caneToDate, 3)}</td>
                    <td data-label={t("sugar.planToDate")} className={`num${x.planCaneToDate != null && x.caneToDate < x.planCaneToDate ? " error" : ""}`}>{plain(x.planCaneToDate, 0)}</td>
                    <td data-label={t("sugar.sugarToDate")} className="num">{plain(x.sugarToDate, 3)}</td>
                    <td data-label={t("sugar.recoveryToDate")} className="num">{pct(x.recoveryToDate)}</td>
                  </tr>
                ))}</tbody>
              </table>
            </div>
          ) : <div className="empty">{t("sugar.noReportsYet")}</div>}
        </section>
        <div className="two-columns">
          <section className="card">
            <h2>{t("sugar.stoppagesRanked")}</h2>
            {r.stoppages.length ? (
              <table className="table">
                <thead><tr><th>{t("sugar.cause")}</th><th className="num">{t("sugar.hours")}</th><th className="num">{t("sugar.daysN")}</th><th style={{ width: "40%" }} /></tr></thead>
                <tbody>{r.stoppages.map((x) => (
                  <tr key={x.cause}><td>{t(`sugar.causes.${x.cause}`)}</td><td className="num">{plain(x.hours)}<div className="muted small">{plain(x.percent, 1)} %</div></td>
                    <td className="num">{x.days}</td><td><div className="bar"><span style={{ width: `${x.hours / worst * 100}%` }} /></div></td></tr>
                ))}</tbody>
              </table>
            ) : <div className="empty">{t("sugar.noStoppages")}</div>}
          </section>
          <section className="card">
            <h2>{t("sugar.made")}</h2>
            {r.products.length ? (
              <table className="table">
                <thead><tr><th>{t("sugar.product")}</th><th className="num">{t("sugar.qty")}</th><th className="num">{t("sugar.tonnesShort")}</th><th className="num">{t("sugar.ofCane")}</th></tr></thead>
                <tbody>{r.products.map((p) => (
                  <tr key={p.productId}><td>{p.code} · {p.name}</td><td className="num">{plain(p.qty, 3)}</td><td className="num">{plain(p.tonnes, 3)}</td>
                    <td className="num">{r.caneCrushed ? pct(p.tonnes / r.caneCrushed * 100) : "—"}</td></tr>
                ))}</tbody>
              </table>
            ) : <div className="empty">{t("sugar.nothingMade")}</div>}
          </section>
        </div>
      </>}
    </DynamicPage>
  );
}
