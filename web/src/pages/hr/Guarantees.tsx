import { Link } from "@tanstack/react-router";
import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { rightsOn, type CollateralTypeDto, type EmployeeGuaranteeDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { SearchSelect } from "../../ui/SearchSelect";

const TONE: Record<EmployeeGuaranteeDto["state"], Tone> = { Draft: "critical", Active: "information", Released: "positive", Cancelled: "neutral" };
const text = (f: FormData, name: string) => (f.get(name) as string | null)?.trim() || null;
const number = (f: FormData, name: string) => (f.get(name) ? Number(f.get(name)) : null);

/** Employee guarantees (ዋስትና): guarantees employees give for others, and guarantors standing for employees who handle cash or goods. */
export function Guarantees() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const [employeeId, setEmployeeId] = useState("");
  const [state, setState] = useState("");
  const [recording, setRecording] = useState<EmployeeGuaranteeDto["kind"] | null>(null);
  // Recording anew, editing a draft (same number), or recording a cancelled one again (a new number that shows what it replaces).
  const [basis, setBasis] = useState<{ mode: "edit" | "amend"; g: EmployeeGuaranteeDto } | null>(null);
  const was = basis?.g;
  const [subject, setSubject] = useState("");
  const [witnesses, setWitnesses] = useState<string[]>([]);
  const [releasing, setReleasing] = useState<EmployeeGuaranteeDto | null>(null);
  const [collaterals, setCollaterals] = useState(false);
  const [editing, setEditing] = useState<CollateralTypeDto | "new" | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const may = rightsOn(me, "hr.guarantees");
  const types = useQuery({ queryKey: ["collateral-types", company?.id],
    queryFn: () => api<CollateralTypeDto[]>(`/api/hr/collateral-types?companyId=${company!.id}`), enabled: !!company });
  const guarantees = useQuery({ queryKey: ["guarantees", company?.id],
    queryFn: () => api<EmployeeGuaranteeDto[]>(`/api/hr/guarantees?companyId=${company!.id}`), enabled: !!company });
  const refresh = (message: string) => { setNotice(message); void queryClient.invalidateQueries({ queryKey: ["guarantees"] }); };
  const record = useMutation({
    mutationFn: async (body: object) => {
      const draft = basis?.mode === "edit" ? await put<EmployeeGuaranteeDto>(`/api/hr/guarantees/${basis.g.id}`, body)
        : await post<EmployeeGuaranteeDto>("/api/hr/guarantees", basis?.mode === "amend" ? { ...body, amendedFromId: basis.g.id } : body);
      return may.submit ? post<EmployeeGuaranteeDto>(`/api/hr/guarantees/${draft.id}/submit`) : draft;
    },
    onSuccess: (g) => { setRecording(null); refresh(t("guarantees.recorded", { number: g.number, employee: g.employeeName })); },
    onSettled: () => void queryClient.invalidateQueries({ queryKey: ["guarantees"] }),
  });
  const act = useMutation({ mutationFn: ({ id, action }: { id: string; action: "submit" | "cancel" }) => post<EmployeeGuaranteeDto>(`/api/hr/guarantees/${id}/${action}`),
    onSuccess: (g) => refresh(`${g.number}: ${t(`guarantees.states.${g.state}`)}`) });
  const release = useMutation({ mutationFn: (body: object) => post<EmployeeGuaranteeDto>(`/api/hr/guarantees/${releasing!.id}/release`, body),
    onSuccess: (g) => { setReleasing(null); refresh(`${g.number}: ${t("guarantees.states.Released")}`); } });
  const saveType = useMutation({
    mutationFn: (body: object) => editing === "new"
      ? post<CollateralTypeDto>("/api/hr/collateral-types", { companyId: company!.id, type: body })
      : put<CollateralTypeDto>(`/api/hr/collateral-types/${(editing as CollateralTypeDto).id}`, body),
    onSuccess: () => { setEditing(null); void queryClient.invalidateQueries({ queryKey: ["collateral-types"] }); },
  });
  const rows = useMemo(() => (guarantees.data ?? []).filter((g) => (!employeeId || g.employeeId === employeeId) && (!state || g.state === state)),
    [guarantees.data, employeeId, state]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const active = employees.data?.filter((x) => x.status === "Active") ?? [];
  const open = (kind: EmployeeGuaranteeDto["kind"], from?: { mode: "edit" | "amend"; g: EmployeeGuaranteeDto }) => {
    setSubject(from?.g.employeeId ?? "");
    setWitnesses(from?.g.witnesses.map((w) => w.employeeId) ?? []);
    setBasis(from ?? null);
    record.reset();
    setRecording(kind);
  };

  const onRecord = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const common = { employeeId: subject, kind: recording, date: f.get("date") || null, remark: text(f, "remark") };
    record.mutate(recording === "ForOthers"
      ? { ...common, beneficiary: text(f, "beneficiary"), beneficiaryAddress: text(f, "beneficiaryAddress"), guaranteedPerson: text(f, "guaranteedPerson"), amount: number(f, "amount") }
      : {
        ...common,
        guarantor: {
          fullName: text(f, "fullName"), dateOfBirth: f.get("dateOfBirth"), subCity: text(f, "subCity"), woreda: text(f, "woreda"), kebele: text(f, "kebele"),
          houseNumber: text(f, "houseNumber"), phone: text(f, "phone"), placeOfWork: text(f, "placeOfWork"), monthlyIncome: number(f, "monthlyIncome"),
        },
        collateralTypeId: f.get("collateralTypeId") || null, collateralValue: number(f, "collateralValue"), collateralDescription: text(f, "collateralDescription"),
        witnesses: witnesses.filter(Boolean).map((id) => ({ employeeId: id })),
      });
  };
  const onRelease = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    release.mutate({ date: f.get("date") || null, reason: f.get("reason") });
  };
  const onType = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    saveType.mutate({ name: f.get("name"), isActive: editing === "new" || f.get("isActive") === "on" });
  };

  return (
    <>
      <ListReport
        title={t("nav.guarantees")}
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
                {(Object.keys(TONE) as EmployeeGuaranteeDto["state"][]).map((s) => <option key={s} value={s}>{t(`guarantees.states.${s}`)}</option>)}
              </select>
            </FilterField>
          </FilterBar>
        }
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
        tableTitle={t("nav.guarantees")}
        count={rows.length}
        toolbar={<>
          {may.create && <button onClick={() => open("OfEmployee")}>{t("guarantees.newOfEmployee")}</button>}
          {may.create && <button className="secondary" onClick={() => open("ForOthers")}>{t("guarantees.newForOthers")}</button>}
          <button className="secondary" onClick={() => setCollaterals(true)}>{t("guarantees.collateralTypes")}</button>
        </>}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th>{t("fields.type")}</th><th>{t("guarantees.details")}</th>
              <th>{t("attendance.date")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{rows.map((g) => (
              <tr key={g.id}>
                <td data-label={t("fields.number")} className="mono">{g.number}<AmendmentTag doc={g} /></td>
                <td data-label={t("fields.employee")}>{g.employeeName}</td>
                <td data-label={t("fields.type")}>{t(`guarantees.kinds.${g.kind}`)}</td>
                <td data-label={t("guarantees.details")}>
                  {g.kind === "ForOthers" ? <>
                    {t("guarantees.forPerson", { person: g.guaranteedPerson, beneficiary: g.beneficiary })}
                    {g.amount != null && <div className="muted small">{formatMoney(g.amount)}</div>}
                  </> : <>
                    {g.guarantor?.fullName}{g.guarantor?.placeOfWork && <span className="muted small"> · {g.guarantor.placeOfWork}</span>}
                    {g.collateralTypeName && <div className="muted small">{g.collateralTypeName}{g.collateralValue != null && ` · ${formatMoney(g.collateralValue)}`}</div>}
                    {g.witnesses.length > 0 && <div className="muted small">{t("guarantees.witnessedBy", { names: g.witnesses.map((w) => w.employeeName).join(", ") })}</div>}
                  </>}
                  {g.releasedOn && <div className="muted small">{t("guarantees.releasedOn", { on: date(g.releasedOn), reason: g.releaseReason })}</div>}
                </td>
                <td data-label={t("attendance.date")}>{date(g.date)}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[g.state]}>{t(`guarantees.states.${g.state}`)}</ObjectStatus></td>
                <td className="actions"><Link to="/print/guarantee/$id" params={{ id: g.id }} className="link-button">{t("print.print")}</Link>
                  <LifecycleActions doc={g} canWrite={may.create} open={(mode) => open(g.kind, { mode, g })} deletePath={`/api/hr/guarantees/${g.id}`}
                    onDeleted={() => void queryClient.invalidateQueries({ queryKey: ["guarantees"] })} />
                  {may.submit && g.state === "Draft" && <button className="link-button" onClick={() => act.mutate({ id: g.id, action: "submit" })} disabled={act.isPending}>{t("guarantees.activate")}</button>}
                  {may.edit && g.state === "Active" && <button className="link-button" onClick={() => { release.reset(); setReleasing(g); }}>{t("guarantees.release")}</button>}
                  {may.cancel && g.state === "Active" && <button data-confirm={t("ui.confirmCancel")} className="link-button" onClick={() => act.mutate({ id: g.id, action: "cancel" })} disabled={act.isPending}>{t("cancelDoc.guarantee")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{guarantees.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={recording !== null} title={was && basis ? t(`lifecycle.${basis.mode}Title`, { number: was.number ?? "" })
        : recording ? t(recording === "ForOthers" ? "guarantees.newForOthers" : "guarantees.newOfEmployee") : ""}
        onClose={() => setRecording(null)}
        footer={<><button type="submit" form="guarantee-record" disabled={record.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setRecording(null)}>{t("common.cancel")}</button></>}>
        <form id="guarantee-record" className="dialog-form" onSubmit={onRecord} key={`${recording ?? "none"}-${was?.id ?? "new"}`}>
          {was && basis && <FormModeNote mode={basis.mode} number={was.number} />}
          <p className="muted small">{t(recording === "ForOthers" ? "guarantees.forOthersHint" : "guarantees.ofEmployeeHint")}</p>
          <label>{t("fields.employee")}<span className="required" aria-hidden>*</span>
            <select value={subject} onChange={(e) => setSubject(e.target.value)} required><option value="" disabled>—</option>
              {active.map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}</option>)}</select>
          </label>
          <label>{t("attendance.date")}<DateField name="date" defaultValue={was?.date ?? todayIso()} /></label>
          {recording === "ForOthers" ? <>
            <label>{t("guarantees.beneficiary")}<span className="required" aria-hidden>*</span><input name="beneficiary" maxLength={200} required defaultValue={was?.beneficiary ?? ""} /></label>
            <label>{t("guarantees.beneficiaryAddress")}<input name="beneficiaryAddress" maxLength={300} defaultValue={was?.beneficiaryAddress ?? ""} /></label>
            <label>{t("guarantees.guaranteedPerson")}<span className="required" aria-hidden>*</span><input name="guaranteedPerson" maxLength={200} required defaultValue={was?.guaranteedPerson ?? ""} /></label>
            <label>{t("fields.amount")}<input type="number" name="amount" min={0.01} step="0.01" defaultValue={was?.amount ?? ""} /></label>
          </> : <>
            <h3>{t("guarantees.guarantor")}</h3>
            <label>{t("guarantees.fullName")}<span className="required" aria-hidden>*</span><input name="fullName" maxLength={200} required defaultValue={was?.guarantor?.fullName ?? ""} /></label>
            <label>{t("guarantees.dateOfBirth")}<span className="required" aria-hidden>*</span><DateField name="dateOfBirth" required defaultValue={was?.guarantor?.dateOfBirth} /></label>
            <label>{t("guarantees.subCity")}<input name="subCity" maxLength={100} defaultValue={was?.guarantor?.subCity ?? ""} /></label>
            <label>{t("guarantees.woreda")}<input name="woreda" maxLength={50} defaultValue={was?.guarantor?.woreda ?? ""} /></label>
            <label>{t("guarantees.kebele")}<input name="kebele" maxLength={50} defaultValue={was?.guarantor?.kebele ?? ""} /></label>
            <label>{t("guarantees.houseNumber")}<input name="houseNumber" maxLength={50} defaultValue={was?.guarantor?.houseNumber ?? ""} /></label>
            <label>{t("guarantees.phone")}<input name="phone" type="tel" maxLength={30} defaultValue={was?.guarantor?.phone ?? ""} /></label>
            <label>{t("guarantees.placeOfWork")}<input name="placeOfWork" maxLength={200} defaultValue={was?.guarantor?.placeOfWork ?? ""} /></label>
            <label>{t("guarantees.monthlyIncome")}<input type="number" name="monthlyIncome" min={0} step="0.01" defaultValue={was?.guarantor?.monthlyIncome ?? ""} /></label>
            <h3>{t("guarantees.collateral")}</h3>
            <label>{t("fields.type")}
              <select name="collateralTypeId" defaultValue={was?.collateralTypeId ?? ""}><option value="">{t("guarantees.noCollateral")}</option>
                {types.data?.filter((x) => x.isActive).map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}</select>
            </label>
            <label>{t("guarantees.collateralValue")}<input type="number" name="collateralValue" min={0} step="0.01" defaultValue={was?.collateralValue ?? ""} /></label>
            <label>{t("guarantees.collateralDescription")}<input name="collateralDescription" maxLength={300} defaultValue={was?.collateralDescription ?? ""} /></label>
            <h3>{t("guarantees.witnesses")}</h3>
            {witnesses.map((w, i) => (
              <label key={i}>{t("guarantees.witness", { n: i + 1 })}
                <span className="inline-fields">
                  <SearchSelect value={w} onChange={(e) => setWitnesses(witnesses.map((x, j) => (j === i ? e.target.value : x)))}><option value="">—</option>
                    {active.filter((x) => x.id !== subject && (x.id === w || !witnesses.includes(x.id))).map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}</option>)}</SearchSelect>
                  <button type="button" className="link-button" onClick={() => setWitnesses(witnesses.filter((_, j) => j !== i))}>{t("ui.remove")}</button>
                </span>
              </label>
            ))}
            <div><button type="button" className="secondary" onClick={() => setWitnesses([...witnesses, ""])}>{t("guarantees.addWitness")}</button></div>
          </>}
          <label>{t("guarantees.remark")}<textarea name="remark" rows={2} maxLength={1000} defaultValue={was?.remark ?? ""} /></label>
          {record.isError && <MessageStrip tone="negative">{record.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={releasing !== null} title={`${t("guarantees.release")} ${releasing?.number ?? ""}`} onClose={() => setReleasing(null)}
        footer={<><button type="submit" form="guarantee-release" disabled={release.isPending}>{t("guarantees.release")}</button>
          <button className="secondary" onClick={() => setReleasing(null)}>{t("common.cancel")}</button></>}>
        <form id="guarantee-release" className="dialog-form" onSubmit={onRelease}>
          <label>{t("attendance.date")}<DateField name="date" defaultValue={todayIso()} /></label>
          <label>{t("guarantees.releaseReason")}<span className="required" aria-hidden>*</span><textarea name="reason" rows={2} maxLength={500} required /></label>
          {release.isError && <MessageStrip tone="negative">{release.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={collaterals} title={t("guarantees.collateralTypes")} onClose={() => { setCollaterals(false); setEditing(null); }}
        footer={<button className="secondary" onClick={() => { setCollaterals(false); setEditing(null); }}>{t("common.close")}</button>}>
        {editing ? (
          <form className="dialog-form" onSubmit={onType} key={editing === "new" ? "new" : editing.id}>
            <label>{t("fields.name")}<input name="name" defaultValue={editing === "new" ? "" : editing.name} maxLength={140} required /></label>
            {editing !== "new" && <label className="check"><input type="checkbox" name="isActive" defaultChecked={editing.isActive} /> {t("grades.active")}</label>}
            <div><button type="submit" disabled={saveType.isPending}>{t("common.save")}</button>{" "}
              <button type="button" className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></div>
            {saveType.isError && <MessageStrip tone="negative">{saveType.error.message}</MessageStrip>}
          </form>
        ) : <>
          <ul className="help-list">{types.data?.map((x) => (
            <li key={x.id}><strong>{x.name}</strong>{!x.isActive && <span className="muted small"> · {t("grades.inactive")}</span>}
              {may.edit && <button className="link-button" onClick={() => setEditing(x)}>{t("ui.edit")}</button>}</li>
          ))}</ul>
          {may.create && <button onClick={() => setEditing("new")}>{t("guarantees.newType")}</button>}
        </>}
      </Dialog>
    </>
  );
}
