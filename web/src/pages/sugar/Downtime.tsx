import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { ChartColumn, Trash2 } from "lucide-react";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, todayIso } from "../../lib/ethiopian";
import { formSource, keepsParticulars, submitOrKeepDraft, documentSteps } from "../../lib/lifecycle";
import { can, rightsOn } from "../../lib/types";
import { DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, useStepFlow, PageLoading } from "../../ui/fiori";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { DOC_TONE, fieldsOf, plain, useSugarSetup } from "./shared";
import { DOWNTIME_REASONS, KIND_TONE, hm, hoursBetween, toTime, type DowntimeKind, type DowntimeReason, type MachineDowntimeDto } from "./Estate";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["sugar-downtime", "sugar-downtime-one", "sugar-machinery"]) void queryClient.invalidateQueries({ queryKey: [key] });
};

const kindOf = (reason: DowntimeReason): DowntimeKind =>
  (Object.keys(DOWNTIME_REASONS) as DowntimeKind[]).find((k) => DOWNTIME_REASONS[k].includes(reason)) ?? "NonOperational";

/** The hours machines stood: each day a machine was down, why, and the kind of down time it is. */
export function DowntimeList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const setup = useSugarSetup();
  const [machineId, setMachineId] = useState("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const list = useQuery({
    queryKey: ["sugar-downtime", company?.id, machineId, from, to],
    queryFn: () => api<MachineDowntimeDto[]>(`/api/sugar/machine-downtime?companyId=${company!.id}${machineId ? `&machineId=${machineId}` : ""}${from ? `&from=${from}` : ""}${to ? `&to=${to}` : ""}`),
    enabled: !!company,
  });
  const rows = list.data ?? [];
  const totals = useMemo(() => rows.filter((r) => r.status === "Submitted").reduce((a, r) => ({ m: a.m + r.mechanicalHours, o: a.o + r.operationalHours, n: a.n + r.nonOperationalHours }),
    { m: 0, o: 0, n: 0 }), [rows]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.machineDowntime")}
      filters={
        <FilterBar>
          <FilterField label={t("sugar.machine")}>
            <select value={machineId} onChange={(e) => setMachineId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{setup.data?.machines.filter((m) => m.kind !== "Implement").map((m) => <option key={m.id} value={m.id}>{m.code} · {m.name}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
        </FilterBar>
      }
      messages={rows.length > 0 && <MessageStrip tone="information">{t("sugar.downtimeTotals", { m: plain(totals.m), o: plain(totals.o), n: plain(totals.n) })}</MessageStrip>}
      tableTitle={t("nav.machineDowntime")}
      count={rows.length}
      toolbar={<>
        <Link to="/sugar/machinery" className="button secondary">{t("nav.machineryReport")}</Link>
        {can(me, "sugar.downtime.create") && <button onClick={() => void navigate({ to: "/sugar/downtime/new" })}>{t("sugar.newDowntime")}</button>}
      </>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("sugar.machine")}</th><th>{t("sugar.reasons")}</th><th className="num">{t("sugar.mechanical")}</th>
            <th className="num">{t("sugar.operational")}</th><th className="num">{t("sugar.nonOperational")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.id} className="navigable" onClick={() => void navigate({ to: "/sugar/downtime/$id", params: { id: r.id } })}>
              <td data-label={t("fields.number")}><Link to="/sugar/downtime/$id" params={{ id: r.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{r.number ?? t("status.Draft")}</span></Link></td>
              <td data-label={t("fleet.date")}>{formatDate(r.date, me.calendar, am)}</td>
              <td data-label={t("sugar.machine")} className="mono">{r.machineCode}</td>
              <td data-label={t("sugar.reasons")}>{r.lines.map((l) => t(`sugar.downtimeReasons.${l.reason}`)).join(", ")}</td>
              <td data-label={t("sugar.mechanical")} className="num">{plain(r.mechanicalHours)}</td>
              <td data-label={t("sugar.operational")} className="num">{plain(r.operationalHours)}</td>
              <td data-label={t("sugar.nonOperational")} className="num">{plain(r.nonOperationalHours)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[r.status]}>{t(`status.${r.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

type Line = { key: number; reason: DowntimeReason; from: string; to: string; note: string };
let nextKey = 1;

/** A machine's down time on a day: new, a draft edited, or a cancelled record corrected under a new number. */
export function DowntimeForm() {
  const { t } = useTranslation();
  const flow = useStepFlow("downtime-form");
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/sugar/downtime/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["sugar-downtime-one", sourceId], queryFn: () => api<MachineDowntimeDto>(`/api/sugar/machine-downtime/${sourceId}`), enabled: !!sourceId });
  const setup = useSugarSetup();
  const s = source.data;
  const [lines, setLines] = useState<Line[] | null>(null);
  const mayPost = can(me, "sugar.downtime.submit");
  const save = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = mode === "edit" ? await put<MachineDowntimeDto>(`/api/sugar/machine-downtime/${sourceId}`, body)
        : await post<MachineDowntimeDto>("/api/sugar/machine-downtime", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
      return submit ? submitOrKeepDraft(mode, () => post<MachineDowntimeDto>(`/api/sugar/machine-downtime/${draft.id}/submit`),
        () => { invalidate(queryClient); void navigate({ to: "/sugar/downtime/new", search: { edit: draft.id }, replace: true }); }) : draft;
    },
    onSuccess: (x) => { invalidate(queryClient); void navigate({ to: "/sugar/downtime/$id", params: { id: x.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  if (setup.isPending) return <PageLoading />;
  const rows = lines ?? (s?.lines ?? [{ reason: "Breakdown" as DowntimeReason, from: "08:00:00", to: "10:00:00", note: null }])
    .map((l) => ({ key: nextKey++, reason: l.reason, from: hm(l.from), to: hm(l.to), note: l.note ?? "" }));
  const setL = (key: number, change: Partial<Line>) => setLines(rows.map((l) => (l.key === key ? { ...l, ...change } : l)));
  const byKind = (kind: DowntimeKind) => rows.filter((l) => kindOf(l.reason) === kind).reduce((a, l) => a + hoursBetween(l.from, l.to), 0);
  const machines = setup.data?.machines.filter((m) => (m.isActive && m.kind !== "Implement") || m.id === s?.machineId) ?? [];

  const submit = (postIt: boolean) => {
    const form = document.getElementById("downtime-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({ submit: postIt, body: {
      companyId: company.id, machineId: f.machineId, date: f.date, remark: f.remark ?? null,
      lines: rows.map((l) => ({ reason: l.reason, from: toTime(l.from), to: toTime(l.to), note: l.note || null })),
    } });
  };
  const back = () => void (keeps && sourceId ? navigate({ to: "/sugar/downtime/$id", params: { id: sourceId } }) : navigate({ to: "/sugar/downtime" }));
  const disabled = save.isPending || (mode === "edit" && s?.status !== "Draft");

  return (
    <DynamicPage
      title={keeps ? t(`lifecycle.${mode}Title`, { number: s?.number ?? "" }) : t("sugar.newDowntime")}
      breadcrumb={<Link to="/sugar/downtime">{t("nav.machineDowntime")}</Link>}
      footer={flow.footer({ onCancel: back, before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <>{mayPost && <button onClick={() => submit(true)} disabled={disabled}>{t("fleet.saveAndSubmit")}</button>}
        <button className={mayPost ? "secondary" : undefined} onClick={() => submit(false)} disabled={disabled}>{t("inv.saveDraft")}</button></> })}
    >
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {flow.stepper}
      <form id="downtime-form" onSubmit={(e) => { e.preventDefault(); submit(mayPost); }} key={s?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("sugar.machine")}<span className="required" aria-hidden>*</span>
              <select name="machineId" required defaultValue={s?.machineId ?? search.machine ?? ""}>
                <option value="">—</option>{machines.map((m) => <option key={m.id} value={m.id}>{m.code} · {m.name}</option>)}
              </select>
            </label>
            <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={keeps && s ? s.date : todayIso()} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={s?.remark ?? ""} /></label>
          </div>
        </section>
        <section className="object-section">
          <h2>{t("sugar.stoodFor")}</h2>
          <table className="table lines">
            <thead><tr><th>{t("sugar.reason")}</th><th>{t("sugar.kind")}</th><th>{t("fleet.from")}</th><th>{t("fleet.to")}</th><th className="num">{t("sugar.hours")}</th><th>{t("sugar.note")}</th><th /></tr></thead>
            <tbody>{rows.map((l) => {
              const kind = kindOf(l.reason);
              return (
                <tr key={l.key}>
                  <td><select value={l.reason} onChange={(e) => setL(l.key, { reason: e.target.value as DowntimeReason })} aria-label={t("sugar.reason")}>
                    {(Object.keys(DOWNTIME_REASONS) as DowntimeKind[]).map((k) => (
                      <optgroup key={k} label={t(`sugar.downtimeKinds.${k}`)}>{DOWNTIME_REASONS[k].map((r) => <option key={r} value={r}>{t(`sugar.downtimeReasons.${r}`)}</option>)}</optgroup>
                    ))}
                  </select></td>
                  <td><ObjectStatus tone={KIND_TONE[kind]}>{t(`sugar.downtimeKinds.${kind}`)}</ObjectStatus></td>
                  <td><input type="time" required value={l.from} onChange={(e) => setL(l.key, { from: e.target.value })} aria-label={t("fleet.from")} /></td>
                  <td><input type="time" required value={l.to} onChange={(e) => setL(l.key, { to: e.target.value })} aria-label={t("fleet.to")} /></td>
                  <td className="num">{plain(hoursBetween(l.from, l.to))}</td>
                  <td><input value={l.note} maxLength={140} onChange={(e) => setL(l.key, { note: e.target.value })} aria-label={t("sugar.note")} /></td>
                  <td><button type="button" className="icon-button" onClick={() => setLines(rows.filter((x) => x.key !== l.key))} aria-label={t("ui.remove")}><Trash2 size={16} /></button></td>
                </tr>
              );
            })}</tbody>
          </table>
          <button type="button" className="secondary" onClick={() => setLines([...rows, { key: nextKey++, reason: "NoWork", from: rows.at(-1)?.to ?? "08:00", to: "", note: "" }])}>{t("sugar.addSpell")}</button>
          <p className="muted small">{t("sugar.downtimeSplit", { m: plain(byKind("Mechanical")), o: plain(byKind("Operational")), n: plain(byKind("NonOperational")) })}</p>
          <p className="muted small">{t("sugar.downtimeHint")}</p>
        </section>
      </form>
    </DynamicPage>
  );
}

/** A machine's down time on a day: the spells, their kinds, and the hours it worked on job cards that day. */
export function DowntimeDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/sugar/downtime/$id" });
  const record = useQuery({ queryKey: ["sugar-downtime-one", id], queryFn: () => api<MachineDowntimeDto>(`/api/sugar/machine-downtime/${id}`) });
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<MachineDowntimeDto>(`/api/sugar/machine-downtime/${id}/${action}`),
    onSuccess: (x) => { queryClient.setQueryData(["sugar-downtime-one", id], x); invalidate(queryClient); } });
  if (record.isPending) return <PageLoading />;
  if (record.isError) return <MessageStrip tone="negative">{record.error.message}</MessageStrip>;
  const r = record.data;
  const may = rightsOn(me, "sugar.downtime");
  const idle = Math.max(0, 24 - r.hours - r.workedHours);

  return (
    <ObjectPage
      steps={documentSteps(t, r.status)}
      breadcrumb={<Link to="/sugar/downtime">{t("nav.machineDowntime")}</Link>}
      title={r.number ?? t("status.Draft")}
      subtitle={`${r.machineCode} · ${formatDate(r.date, me.calendar, i18n.language === "am")}`}
      status={<ObjectStatus tone={DOC_TONE[r.status]}>{t(`status.${r.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("sugar.mechanical"), value: `${plain(r.mechanicalHours)} h` },
        { label: t("sugar.operational"), value: `${plain(r.operationalHours)} h` },
        { label: t("sugar.nonOperational"), value: `${plain(r.nonOperationalHours)} h` },
        { label: t("sugar.workedThatDay"), value: `${plain(r.workedHours)} h` },
      ]}
      quickActions={[
        { key: "machinery", label: t("nav.machineryReport"), icon: ChartColumn, tone: "purple",
          link: (className, content) => <Link to="/sugar/machinery" className={className}>{content}</Link> },
      ]}
      actions={<>
        {r.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("fleet.submit")}</button>}
        <LifecycleActions doc={r} canWrite={may.create} open={(mode) => void navigate({ to: "/sugar/downtime/new", search: { [mode]: id } })}
          deletePath={`/api/sugar/machine-downtime/${id}`} onDeleted={() => void navigate({ to: "/sugar/downtime" }).then(() => invalidate(queryClient))} />
        <More>
          {r.status === "Submitted" && may.cancel && <button className="secondary" data-confirm={t("sugar.confirmCancelDowntime")} onClick={() => act.mutate("cancel")}
            disabled={act.isPending}>{t("sugar.cancelDowntime")}</button>}
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={r} link={(to, number) => <Link to="/sugar/downtime/$id" params={{ id: to }}>{number}</Link>} />
      </>}
      sections={[
        { id: "spells", title: t("sugar.stoodFor"), content: (
          <table className="table responsive">
            <thead><tr><th>{t("sugar.reason")}</th><th>{t("sugar.kind")}</th><th>{t("fleet.from")}</th><th>{t("fleet.to")}</th><th className="num">{t("sugar.hours")}</th><th>{t("sugar.note")}</th></tr></thead>
            <tbody>{r.lines.map((l, i) => (
              <tr key={i}><td data-label={t("sugar.reason")}>{t(`sugar.downtimeReasons.${l.reason}`)}</td>
                <td data-label={t("sugar.kind")}><ObjectStatus tone={KIND_TONE[l.kind]}>{t(`sugar.downtimeKinds.${l.kind}`)}</ObjectStatus></td>
                <td data-label={t("fleet.from")}>{hm(l.from)}</td><td data-label={t("fleet.to")}>{hm(l.to)}</td>
                <td data-label={t("sugar.hours")} className="num">{plain(l.hours)}</td><td data-label={t("sugar.note")}>{l.note ?? ""}</td></tr>
            ))}</tbody>
            <tfoot><tr className="strong"><td colSpan={4}>{t("common.total")}</td><td className="num">{plain(r.hours)}</td><td /></tr></tfoot>
          </table>
        ) },
        { id: "day", title: t("sugar.theDay"), content: (
          <Fields items={[
            { label: t("sugar.workedThatDay"), value: `${plain(r.workedHours)} h` },
            { label: t("sugar.stood"), value: `${plain(r.hours)} h` },
            { label: t("sugar.notAccounted"), value: `${plain(idle)} h` },
            { label: t("fleet.remark"), value: r.remark, hidden: !r.remark },
          ]} />
        ) },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "MachineDowntime"),
      ]}
    />
  );
}
