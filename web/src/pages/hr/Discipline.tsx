import { Link } from "@tanstack/react-router";
import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { rightsOn, type DisciplinaryActionDto, type DisciplinaryActionTypeDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { SearchSelect } from "../../ui/SearchSelect";

const KINDS = ["OralWarning", "WrittenWarning", "FinalWarning", "SuspensionWithoutPay", "Dismissal", "Other"] as const;
const TONE: Record<DisciplinaryActionDto["state"], Tone> = { Draft: "critical", InForce: "negative", Expired: "neutral", Cancelled: "neutral" };

/** Disciplinary actions under the work rules: warnings on record for a time, suspensions without pay, dismissals within the legal time limit. */
export function Discipline() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const [employeeId, setEmployeeId] = useState("");
  const [state, setState] = useState("");
  const [taking, setTaking] = useState(false);
  // Taking a measure anew, finishing a draft (same number), or taking a cancelled one again (a new number that shows what it replaces).
  const [basis, setBasis] = useState<{ mode: "edit" | "amend"; a: DisciplinaryActionDto } | null>(null);
  const was = basis?.a;
  const startTaking = (from?: { mode: "edit" | "amend"; a: DisciplinaryActionDto }) => { take.reset(); setBasis(from ?? null); setTypeId(from?.a.typeId ?? ""); setTaking(true); };
  const [typeId, setTypeId] = useState("");
  const [measures, setMeasures] = useState(false);
  const [editing, setEditing] = useState<DisciplinaryActionTypeDto | "new" | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const may = rightsOn(me, "hr.discipline");
  const types = useQuery({ queryKey: ["disciplinary-types", company?.id],
    queryFn: () => api<DisciplinaryActionTypeDto[]>(`/api/hr/disciplinary-types?companyId=${company!.id}`), enabled: !!company });
  const actions = useQuery({ queryKey: ["disciplinary-actions", company?.id],
    queryFn: () => api<DisciplinaryActionDto[]>(`/api/hr/disciplinary-actions?companyId=${company!.id}`), enabled: !!company });
  const refresh = (message: string) => { setNotice(message); void queryClient.invalidateQueries({ queryKey: ["disciplinary-actions"] }); };
  const take = useMutation({
    mutationFn: async (body: object) => {
      const draft = basis?.mode === "edit" ? await put<DisciplinaryActionDto>(`/api/hr/disciplinary-actions/${basis.a.id}`, body)
        : await post<DisciplinaryActionDto>("/api/hr/disciplinary-actions", basis?.mode === "amend" ? { ...body, amendedFromId: basis.a.id } : body);
      return post<DisciplinaryActionDto>(`/api/hr/disciplinary-actions/${draft.id}/submit`);
    },
    onSuccess: (a) => { setTaking(false); refresh(t("discipline.taken", { number: a.number, employee: a.employeeName })); },
  });
  const cancel = useMutation({ mutationFn: (id: string) => post<DisciplinaryActionDto>(`/api/hr/disciplinary-actions/${id}/cancel`),
    onSuccess: (a) => refresh(`${a.number}: ${t("discipline.states.Cancelled")}`) });
  const saveType = useMutation({
    mutationFn: (body: object) => editing === "new"
      ? post<DisciplinaryActionTypeDto>("/api/hr/disciplinary-types", { companyId: company!.id, type: body })
      : put<DisciplinaryActionTypeDto>(`/api/hr/disciplinary-types/${(editing as DisciplinaryActionTypeDto).id}`, body),
    onSuccess: () => { setEditing(null); void queryClient.invalidateQueries({ queryKey: ["disciplinary-types"] }); },
  });
  const rows = useMemo(() => (actions.data ?? []).filter((a) => (!employeeId || a.employeeId === employeeId) && (!state || a.state === state)), [actions.data, employeeId, state]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const chosen = types.data?.find((x) => x.id === typeId);

  const onTake = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    take.mutate({
      employeeId: f.get("employeeId"), typeId, date: f.get("date") || null, incidentDate: f.get("incidentDate"), knownOn: f.get("knownOn"), description: f.get("description"),
      suspensionFrom: f.get("suspensionFrom") || null, suspensionTo: f.get("suspensionTo") || null,
    });
  };
  const onType = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    saveType.mutate({ name: f.get("name"), kind: f.get("kind"), validityMonths: f.get("validityMonths") ? Number(f.get("validityMonths")) : null,
      isActive: editing === "new" || f.get("isActive") === "on" });
  };

  return (
    <>
      <ListReport
        title={t("nav.discipline")}
        filters={
          <FilterBar>
            <FilterField label={t("fields.employee")}>
              <SearchSelect value={employeeId} onChange={(e) => setEmployeeId(e.target.value)}>
                <option value="">{t("ui.all")}</option>
                {employees.data?.map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}</option>)}
              </SearchSelect>
            </FilterField>
            <FilterField label={t("fields.status")}>
              <select value={state} onChange={(e) => setState(e.target.value)}>
                <option value="">{t("ui.all")}</option>
                {(Object.keys(TONE) as DisciplinaryActionDto["state"][]).map((s) => <option key={s} value={s}>{t(`discipline.states.${s}`)}</option>)}
              </select>
            </FilterField>
          </FilterBar>
        }
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {cancel.isError && <MessageStrip tone="negative">{cancel.error.message}</MessageStrip>}
        </>}
        tableTitle={t("nav.discipline")}
        count={rows.length}
        toolbar={<>
          {may.create && <button onClick={() => startTaking()} disabled={!types.data?.length}>{t("discipline.take")}</button>}
          <button className="secondary" onClick={() => setMeasures(true)}>{t("discipline.measures")}</button>
        </>}
      >
        {!types.data?.length && !types.isPending && <MessageStrip tone="information">{t("discipline.setUpFirst")}</MessageStrip>}
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th>{t("discipline.measure")}</th><th>{t("attendance.date")}</th>
              <th>{t("discipline.what")}</th><th>{t("discipline.onRecordUntil")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{rows.map((a) => (
              <tr key={a.id}>
                <td data-label={t("fields.number")} className="mono">{a.number}<AmendmentTag doc={a} /></td>
                <td data-label={t("fields.employee")}>{a.employeeName}</td>
                <td data-label={t("discipline.measure")}>{a.typeName}
                  {a.suspensionFrom && <div className="muted small">{date(a.suspensionFrom)} – {date(a.suspensionTo!)}</div>}</td>
                <td data-label={t("attendance.date")}>{date(a.date)}</td>
                <td data-label={t("discipline.what")}>{a.description}<div className="muted small">{t("discipline.incident", { on: date(a.incidentDate), known: date(a.knownOn) })}</div></td>
                <td data-label={t("discipline.onRecordUntil")}>{a.expiresOn ? date(a.expiresOn) : t("discipline.noExpiry")}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[a.state]}>{t(`discipline.states.${a.state}`)}</ObjectStatus></td>
                <td className="actions">
                  <LifecycleActions doc={a} canWrite={may.create} open={(mode) => startTaking({ mode, a })} deletePath={`/api/hr/disciplinary-actions/${a.id}`}
                    onDeleted={() => void queryClient.invalidateQueries({ queryKey: ["disciplinary-actions"] })} />
                  {a.status !== "Draft" && <Link to="/print/discipline/$id" params={{ id: a.id }} className="link-button">{t("print.letter")}</Link>}
                  {may.cancel && a.status === "Submitted" &&
                  <button data-confirm={t("ui.confirmCancel")} className="link-button" onClick={() => cancel.mutate(a.id)} disabled={cancel.isPending}>{t("cancelDoc.measure")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{actions.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={taking} title={was && basis ? t(`lifecycle.${basis.mode}Title`, { number: was.number ?? "" }) : t("discipline.take")} onClose={() => setTaking(false)}
        footer={<><button type="submit" form="discipline-take" disabled={take.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setTaking(false)}>{t("common.cancel")}</button></>}>
        <form id="discipline-take" className="dialog-form" onSubmit={onTake} key={was ? `${basis?.mode}-${was.id}` : "new"}>
          {was && basis && <FormModeNote mode={basis.mode} number={was.number} />}
          <label>{t("fields.employee")}<span className="required" aria-hidden>*</span>
            <SearchSelect name="employeeId" required defaultValue={was?.employeeId ?? ""}><option value="" disabled>—</option>
              {employees.data?.filter((x) => x.status === "Active" || x.id === was?.employeeId).map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}</option>)}</SearchSelect>
          </label>
          <label>{t("discipline.measure")}<span className="required" aria-hidden>*</span>
            <select value={typeId} onChange={(e) => setTypeId(e.target.value)} required><option value="" disabled>—</option>
              {types.data?.filter((x) => x.isActive).map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}</select>
          </label>
          <label>{t("discipline.incidentDate")}<span className="required" aria-hidden>*</span><DateField name="incidentDate" required defaultValue={was?.incidentDate} /></label>
          <label>{t("discipline.knownOn")}<span className="required" aria-hidden>*</span><DateField name="knownOn" required defaultValue={was?.knownOn} /></label>
          <label>{t("discipline.decidedOn")}<DateField name="date" defaultValue={was?.date ?? todayIso()} /></label>
          {chosen?.kind === "SuspensionWithoutPay" && <>
            <label>{t("discipline.suspendedFrom")}<span className="required" aria-hidden>*</span><DateField name="suspensionFrom" required defaultValue={was?.suspensionFrom} /></label>
            <label>{t("discipline.suspendedTo")}<span className="required" aria-hidden>*</span><DateField name="suspensionTo" required defaultValue={was?.suspensionTo} /></label>
          </>}
          <label>{t("discipline.what")}<span className="required" aria-hidden>*</span><textarea name="description" rows={3} maxLength={1000} required defaultValue={was?.description ?? ""} /></label>
          {chosen?.kind === "Dismissal" && <MessageStrip tone="critical">{t("discipline.dismissalHint")}</MessageStrip>}
          {chosen?.kind === "SuspensionWithoutPay" && <p className="muted small">{t("discipline.suspensionHint")}</p>}
          {take.isError && <MessageStrip tone="negative">{take.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={measures} title={t("discipline.measures")} onClose={() => { setMeasures(false); setEditing(null); }}
        footer={<button className="secondary" onClick={() => { setMeasures(false); setEditing(null); }}>{t("common.close")}</button>}>
        {editing ? (
          <form className="dialog-form" onSubmit={onType} key={editing === "new" ? "new" : editing.id}>
            <label>{t("fields.name")}<input name="name" defaultValue={editing === "new" ? "" : editing.name} maxLength={140} required /></label>
            <label>{t("fields.type")}
              <select name="kind" defaultValue={editing === "new" ? "WrittenWarning" : editing.kind}>{KINDS.map((k) => <option key={k} value={k}>{t(`discipline.kinds.${k}`)}</option>)}</select>
            </label>
            <label>{t("discipline.validityMonths")}<input type="number" name="validityMonths" min={1} max={120}
              defaultValue={editing === "new" ? 12 : editing.validityMonths ?? ""} placeholder={t("discipline.noExpiry")} /></label>
            {editing !== "new" && <label className="check"><input type="checkbox" name="isActive" defaultChecked={editing.isActive} /> {t("grades.active")}</label>}
            <div><button type="submit" disabled={saveType.isPending}>{t("common.save")}</button>{" "}
              <button type="button" className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></div>
            {saveType.isError && <MessageStrip tone="negative">{saveType.error.message}</MessageStrip>}
          </form>
        ) : <>
          <ul className="help-list">{types.data?.map((x) => (
            <li key={x.id}><strong>{x.name}</strong> <span className="muted small">{t(`discipline.kinds.${x.kind}`)} · {x.validityMonths
              ? t("discipline.months", { count: x.validityMonths }) : t("discipline.noExpiry")}{x.isActive ? "" : ` · ${t("grades.inactive")}`}</span>
              {may.edit && <button className="link-button" onClick={() => setEditing(x)}>{t("ui.edit")}</button>}</li>
          ))}</ul>
          {may.create && <button onClick={() => setEditing("new")}>{t("discipline.newMeasure")}</button>}
        </>}
      </Dialog>
    </>
  );
}
