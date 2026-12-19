import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate } from "../../lib/ethiopian";
import { can, rightsOn, type AddressDto, type EmployeeRecordDto, type EmployeeRecordSummaryDto } from "../../lib/types";
import { Dialog, Fields, FilterBar, FilterField, ListReport, MessageStrip } from "../../ui/fiori";
import { DateField } from "../../app/DateField";

const LEVELS = ["Below grade 10", "Grade 10", "Grade 12", "TVET Level I", "TVET Level II", "TVET Level III", "TVET Level IV", "TVET Level V", "Diploma", "Degree", "Masters", "PhD"];
const MARITAL = ["NeverMarried", "Married", "Divorced", "Widowed"];
const MISSING = ["DateOfBirth", "Fayda", "Pension", "Phone", "Emergency", "Education"];
const REGIONS = ["Addis Ababa", "Afar", "Amhara", "Benishangul-Gumuz", "Central Ethiopia", "Dire Dawa", "Gambela", "Harari", "Oromia", "Sidama", "Somali", "South Ethiopia",
  "South West Ethiopia Peoples'", "Tigray"];
type Panel = "personal" | "contact" | "children" | "education" | "experience" | null;

const addressText = (a: AddressDto, t: (k: string) => string) =>
  [a.region, a.subCity, a.town, a.woreda && `${t("guarantees.woreda")} ${a.woreda}`, a.kebele && `${t("guarantees.kebele")} ${a.kebele}`, a.houseNumber && `${t("guarantees.houseNumber")} ${a.houseNumber}`]
    .filter(Boolean).join(", ") || "—";

/** Personal records of the active employees: what is missing, education, age and retirement, experience. */
export function Records() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const [missing, setMissing] = useState("");
  const [education, setEducation] = useState("");
  const list = useQuery({ queryKey: ["employee-records", company?.id], queryFn: () => api<EmployeeRecordSummaryDto[]>(`/api/hr/employee-records?companyId=${company!.id}`), enabled: !!company });
  const rows = useMemo(() => (list.data ?? []).filter((r) => (!missing || r.missing.includes(missing)) && (!education || r.highestEducation === education)), [list.data, missing, education]);
  const retiring = (list.data ?? []).filter((r) => r.retiresOn && Date.parse(r.retiresOn) - Date.now() < 365 * 86_400_000).length;
  const complete = (list.data ?? []).filter((r) => r.missing.length === 0).length;
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  return (
    <ListReport title={t("nav.records")}
      filters={<FilterBar>
        <FilterField label={t("records.missingFilter")}><select value={missing} onChange={(e) => setMissing(e.target.value)}><option value="">{t("ui.all")}</option>
          {MISSING.map((m) => <option key={m} value={m}>{t(`records.missing.${m}`)}</option>)}</select></FilterField>
        <FilterField label={t("records.highest")}><select value={education} onChange={(e) => setEducation(e.target.value)}><option value="">{t("ui.all")}</option>
          {LEVELS.map((l) => <option key={l}>{l}</option>)}</select></FilterField>
      </FilterBar>}
      messages={list.data && <div className="kpis kpis-gap">
        <div className="kpi"><div className="kpi-label">{t("records.complete")}</div><div className="kpi-value">{complete} / {list.data.length}</div></div>
        <div className="kpi"><div className="kpi-label">{t("records.retiringSoon")}</div><div className="kpi-value">{retiring}</div><div className="muted small">{t("records.withinYear")}</div></div>
        <div className="kpi"><div className="kpi-label">{t("records.unverified")}</div><div className="kpi-value">{list.data.reduce((a, r) => a + r.unverifiedEducation, 0)}</div></div>
      </div>}
      tableTitle={t("nav.records")} count={rows.length}>
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th>{t("jobs.department")}</th><th className="num">{t("records.age")}</th><th>{t("records.retires")}</th>
            <th>{t("records.highest")}</th><th className="num">{t("records.experience")}</th><th className="num">{t("records.children")}</th><th>{t("records.missingFilter")}</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.employeeId}>
              <td data-label={t("fields.number")} className="mono"><Link to="/employees/$id" params={{ id: r.employeeId }}>{r.employeeNumber}</Link></td>
              <td data-label={t("fields.employee")}>{r.employeeName}</td>
              <td data-label={t("jobs.department")}>{r.department ?? "—"}</td>
              <td data-label={t("records.age")} className="num">{r.age ?? "—"}</td>
              <td data-label={t("records.retires")}>{r.retiresOn ? date(r.retiresOn) : "—"}</td>
              <td data-label={t("records.highest")}>{r.highestEducation ?? "—"}{r.unverifiedEducation > 0 && <span className="muted small"> · {t("records.toVerify", { count: r.unverifiedEducation })}</span>}</td>
              <td data-label={t("records.experience")} className="num">{(r.priorYears + r.serviceYears).toFixed(1)} <span className="muted small">({r.priorYears} + {r.serviceYears})</span></td>
              <td data-label={t("records.children")} className="num">{r.children}</td>
              <td data-label={t("records.missingFilter")} className={r.missing.length ? "neg small" : "small"}>{r.missing.length ? r.missing.map((m) => t(`records.missing.${m}`)).join(", ") : t("records.none")}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

function AddressFields({ prefix, value }: { prefix: string; value?: AddressDto }) {
  const { t } = useTranslation();
  return (
    <div className="form-columns">
      <label>{t("records.region")}<select name={`${prefix}Region`} defaultValue={value?.region ?? ""}><option value="">—</option>{REGIONS.map((r) => <option key={r}>{r}</option>)}</select></label>
      <label>{t("records.subCity")}<input name={`${prefix}SubCity`} maxLength={100} defaultValue={value?.subCity ?? ""} /></label>
      <label>{t("records.town")}<input name={`${prefix}Town`} maxLength={100} defaultValue={value?.town ?? ""} /></label>
      <label>{t("guarantees.woreda")}<input name={`${prefix}Woreda`} maxLength={30} defaultValue={value?.woreda ?? ""} /></label>
      <label>{t("guarantees.kebele")}<input name={`${prefix}Kebele`} maxLength={30} defaultValue={value?.kebele ?? ""} /></label>
      <label>{t("guarantees.houseNumber")}<input name={`${prefix}House`} maxLength={30} defaultValue={value?.houseNumber ?? ""} /></label>
    </div>
  );
}

const readAddress = (f: FormData, p: string): AddressDto => ({
  region: (f.get(`${p}Region`) as string) || null, subCity: (f.get(`${p}SubCity`) as string) || null, town: (f.get(`${p}Town`) as string) || null,
  woreda: (f.get(`${p}Woreda`) as string) || null, kebele: (f.get(`${p}Kebele`) as string) || null, houseNumber: (f.get(`${p}House`) as string) || null,
});

/** Contacts dialog body, shared by HR and self-service. */
function ContactFields({ r }: { r?: EmployeeRecordDto }) {
  const { t } = useTranslation();
  return <>
    <div className="form-columns">
      <label>{t("records.phone")}<input name="phone" maxLength={20} placeholder="09…" defaultValue={r?.phone ?? ""} /></label>
      <label>{t("records.email")}<input type="email" name="personalEmail" maxLength={140} defaultValue={r?.personalEmail ?? ""} /></label>
    </div>
    <h4>{t("records.address")}</h4>
    <AddressFields prefix="a" value={r?.address} />
    <h4>{t("records.emergency")}</h4>
    <div className="form-columns">
      <label>{t("training.fullName")}<input name="eName" maxLength={140} defaultValue={r?.emergency?.name ?? ""} /></label>
      <label>{t("records.relationship")}<input name="eRelationship" maxLength={60} defaultValue={r?.emergency?.relationship ?? ""} /></label>
      <label>{t("records.phone")}<input name="ePhone" maxLength={20} defaultValue={r?.emergency?.phone ?? ""} /></label>
    </div>
  </>;
}
const readContact = (f: FormData) => ({
  phone: (f.get("phone") as string) || null, personalEmail: (f.get("personalEmail") as string) || null, address: readAddress(f, "a"),
  emergency: f.get("eName") ? { name: f.get("eName"), relationship: f.get("eRelationship"), phone: f.get("ePhone") } : null,
});

/** The record's read-only view, with edit buttons where allowed. */
function RecordView({ r, onEdit, onVerify }: { r: EmployeeRecordDto; onEdit?: (p: Panel) => void; onVerify?: (i: number) => void }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const date = (iso?: string | null) => (iso ? formatDate(iso, me.calendar, i18n.language === "am") : "—");
  const edit = (p: Panel) => onEdit && <button className="link-button" onClick={() => onEdit(p)}>{t("ui.edit")}</button>;
  return <>
    <h4>{t("records.personal")} {edit("personal")}</h4>
    <Fields items={[
      { label: t("records.dateOfBirth"), value: r.dateOfBirth && <>{date(r.dateOfBirth)} <span className="muted small">· {t("records.ageYears", { age: r.age })}</span></> },
      { label: t("records.retires"), value: date(r.retiresOn) },
      { label: t("records.birthPlace"), value: addressText(r.birthPlace, t) },
      { label: t("records.nationality"), value: r.nationality },
      { label: t("records.marital"), value: r.maritalStatus && t(`records.maritalStates.${r.maritalStatus}`) },
      { label: t("records.mother"), value: r.motherName },
      { label: t("records.spouse"), value: r.spouseName, hidden: !r.spouseName },
      { label: t("records.fayda"), value: r.faydaNumber && <span className="mono">{r.faydaNumber}</span> },
      { label: t("records.pension"), value: r.pensionNumber && <span className="mono">{r.pensionNumber}</span> },
    ]} />
    <h4>{t("records.contact")} {edit("contact")}</h4>
    <Fields items={[
      { label: t("records.phone"), value: r.phone && <span className="mono">{r.phone}</span> },
      { label: t("records.email"), value: r.personalEmail },
      { label: t("records.address"), value: addressText(r.address, t) },
      { label: t("records.emergency"), value: r.emergency && `${r.emergency.name} (${r.emergency.relationship}) · ${r.emergency.phone}` },
    ]} />
    <h4>{t("records.children")} {edit("children")}</h4>
    {r.children.length ? <p>{r.children.map((c) => `${c.name} (${t(`records.sex.${c.sex}`)}, ${t("records.ageYears", { age: c.age })})`).join(" · ")}</p> : <p className="muted">—</p>}
    <h4>{t("records.education")} {edit("education")}</h4>
    {r.education.length ? (
      <table className="table responsive">
        <thead><tr><th>{t("records.level")}</th><th>{t("records.field")}</th><th>{t("training.institution")}</th><th className="num">{t("records.year")}</th><th className="num">CGPA</th><th>{t("records.verified")}</th></tr></thead>
        <tbody>{r.education.map((x, i) => (
          <tr key={i}>
            <td data-label={t("records.level")}>{x.level}</td><td data-label={t("records.field")}>{x.field || "—"}</td><td data-label={t("training.institution")}>{x.institution}</td>
            <td data-label={t("records.year")} className="num">{x.yearCompleted}</td><td data-label="CGPA" className="num">{x.cgpa ?? "—"}</td>
            <td data-label={t("records.verified")}>{x.verified ? <span className="positive small">✓ {x.verifiedBy} · {date(x.verifiedOn)}</span>
              : onVerify ? <button className="link-button" data-confirm={t("records.confirmVerify")} onClick={() => onVerify(i)}>{t("records.verify")}</button> : t("records.notVerified")}</td>
          </tr>
        ))}</tbody>
      </table>
    ) : <p className="muted">—</p>}
    <h4>{t("records.experienceBefore")} {edit("experience")} <span className="muted small">{t("records.totals", { prior: r.priorYears, service: r.serviceYears })}</span></h4>
    {r.experience.length ? (
      <table className="table responsive">
        <thead><tr><th>{t("records.employer")}</th><th>{t("records.position")}</th><th>{t("leave.from")}</th><th>{t("leave.to")}</th></tr></thead>
        <tbody>{r.experience.map((x, i) => <tr key={i}><td>{x.employer}</td><td>{x.position}</td><td>{date(x.from)}</td><td>{date(x.to)}</td></tr>)}</tbody>
      </table>
    ) : <p className="muted">—</p>}
  </>;
}

/** Rows editor for a list (children, education, experience): one row per item, add and remove. */
function useRows<T>(initial: T[]) {
  const [rows, setRows] = useState(initial);
  return { rows, set: (i: number, patch: Partial<T>) => setRows(rows.map((r, j) => (j === i ? { ...r, ...patch } : r))), add: (row: T) => setRows([...rows, row]),
    remove: (i: number) => setRows(rows.filter((_, j) => j !== i)), reset: setRows };
}

/** The personal record on the employee page. */
export function EmployeeRecord({ employeeId }: { employeeId: string }) {
  const { t } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const [panel, setPanel] = useState<Panel>(null);
  const url = `/api/hr/employees/${employeeId}/record`;
  const record = useQuery({ queryKey: ["employee-record", employeeId], queryFn: () => api<EmployeeRecordDto>(url) });
  const save = useMutation({ mutationFn: ({ part, body }: { part: string; body: unknown }) => part === "verify" ? post<EmployeeRecordDto>(`${url}/education/${body}/verify`) : put<EmployeeRecordDto>(`${url}/${part}`, body),
    onSuccess: (r) => { setPanel(null); queryClient.setQueryData(["employee-record", employeeId], r); void queryClient.invalidateQueries({ queryKey: ["employee-records"] }); } });
  const children = useRows<{ name: string; sex: string; dateOfBirth: string }>([]);
  const education = useRows<{ level: string; field: string; institution: string; yearCompleted: string; cgpa: string }>([]);
  const experience = useRows<{ employer: string; position: string; from: string; to: string }>([]);
  if (record.isError) return <MessageStrip tone="negative">{record.error.message}</MessageStrip>;
  if (!record.data) return <p className="muted">{t("common.loading")}</p>;
  const r = record.data;
  const may = rightsOn(me, "hr.records");
  const open = (p: Panel) => {
    save.reset();
    if (p === "children") children.reset(r.children.map((c) => ({ name: c.name ?? "", sex: c.sex ?? "Female", dateOfBirth: c.dateOfBirth })));
    if (p === "education") education.reset(r.education.map((x) => ({ level: x.level ?? "Degree", field: x.field ?? "", institution: x.institution ?? "", yearCompleted: String(x.yearCompleted), cgpa: x.cgpa == null ? "" : String(x.cgpa) })));
    if (p === "experience") experience.reset(r.experience.map((x) => ({ employer: x.employer ?? "", position: x.position ?? "", from: x.from, to: x.to })));
    setPanel(p);
  };
  const footer = (form: string) => <><button type="submit" form={form} disabled={save.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setPanel(null)}>{t("common.cancel")}</button></>;
  const error = save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>;
  const submit = (part: string, body: () => unknown) => (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); save.mutate({ part, body: body() }); };
  return (
    <>
      <RecordView r={r} onEdit={may.edit ? open : undefined} onVerify={may.edit ? (i) => save.mutate({ part: "verify", body: i }) : undefined} />

      <Dialog open={panel === "personal"} wide title={t("records.personal")} onClose={() => setPanel(null)} footer={footer("record-personal")}>
        <form id="record-personal" className="dialog-form" onSubmit={(e) => { e.preventDefault(); const f = new FormData(e.currentTarget); save.mutate({ part: "personal", body: {
          dateOfBirth: f.get("dateOfBirth") || null, birthPlace: readAddress(f, "b"), nationality: f.get("nationality") || null, maritalStatus: f.get("maritalStatus") || null,
          motherName: f.get("motherName") || null, spouseName: f.get("spouseName") || null, faydaNumber: f.get("faydaNumber") || null, pensionNumber: f.get("pensionNumber") || null } }); }}>
          <div className="form-columns">
            <label>{t("records.dateOfBirth")}<DateField name="dateOfBirth" defaultValue={r.dateOfBirth ?? ""} /></label>
            <label>{t("records.nationality")}<input name="nationality" maxLength={60} defaultValue={r.nationality} /></label>
            <label>{t("records.marital")}<select name="maritalStatus" defaultValue={r.maritalStatus ?? ""}><option value="">—</option>{MARITAL.map((m) => <option key={m} value={m}>{t(`records.maritalStates.${m}`)}</option>)}</select></label>
            <label>{t("records.mother")}<input name="motherName" maxLength={140} defaultValue={r.motherName ?? ""} /></label>
            <label>{t("records.spouse")}<input name="spouseName" maxLength={140} defaultValue={r.spouseName ?? ""} /></label>
            <label>{t("records.fayda")}<input name="faydaNumber" maxLength={24} inputMode="numeric" defaultValue={r.faydaNumber ?? ""} /></label>
            <label>{t("records.pension")}<input name="pensionNumber" maxLength={30} defaultValue={r.pensionNumber ?? ""} /></label>
          </div>
          <h4>{t("records.birthPlace")}</h4>
          <AddressFields prefix="b" value={r.birthPlace} />
          <p className="muted small">{t("records.privacy")}</p>
          {error}
        </form>
      </Dialog>

      <Dialog open={panel === "contact"} wide title={t("records.contact")} onClose={() => setPanel(null)} footer={footer("record-contact")}>
        <form id="record-contact" className="dialog-form" onSubmit={(e) => { e.preventDefault(); save.mutate({ part: "contact", body: readContact(new FormData(e.currentTarget)) }); }}>
          <ContactFields r={r} />{error}
        </form>
      </Dialog>

      <Dialog open={panel === "children"} wide title={t("records.children")} onClose={() => setPanel(null)} footer={footer("record-children")}>
        <form id="record-children" className="dialog-form" onSubmit={submit("children", () => children.rows)}>
          {children.rows.map((c, i) => (
            <div className="inline-fields" key={i}>
              <input value={c.name} onChange={(e) => children.set(i, { name: e.target.value })} placeholder={t("training.fullName")} aria-label={t("training.fullName")} required />
              <select value={c.sex} onChange={(e) => children.set(i, { sex: e.target.value })} aria-label={t("records.sexLabel")}>{["Female", "Male"].map((s) => <option key={s} value={s}>{t(`records.sex.${s}`)}</option>)}</select>
              <DateField value={c.dateOfBirth} onChange={(e) => children.set(i, { dateOfBirth: e.target.value })} aria-label={t("records.dateOfBirth")} required />
              <button type="button" className="link-button" onClick={() => children.remove(i)}>{t("ui.remove")}</button>
            </div>
          ))}
          <div><button type="button" className="secondary" onClick={() => children.add({ name: "", sex: "Female", dateOfBirth: "" })}>{t("ui.add")}</button></div>
          {error}
        </form>
      </Dialog>

      <Dialog open={panel === "education"} wide title={t("records.education")} onClose={() => setPanel(null)} footer={footer("record-education")}>
        <form id="record-education" className="dialog-form" onSubmit={submit("education", () => education.rows.map((x) => ({ ...x, yearCompleted: Number(x.yearCompleted), cgpa: x.cgpa ? Number(x.cgpa) : null })))}>
          <p className="muted small">{t("records.educationHint")}</p>
          {education.rows.map((x, i) => (
            <div className="inline-fields" key={i}>
              <select value={x.level} onChange={(e) => education.set(i, { level: e.target.value })} aria-label={t("records.level")}>{LEVELS.map((l) => <option key={l}>{l}</option>)}</select>
              <input value={x.field} onChange={(e) => education.set(i, { field: e.target.value })} placeholder={t("records.field")} aria-label={t("records.field")} />
              <input value={x.institution} onChange={(e) => education.set(i, { institution: e.target.value })} placeholder={t("training.institution")} aria-label={t("training.institution")} required />
              <input type="number" value={x.yearCompleted} min={1950} max={2100} onChange={(e) => education.set(i, { yearCompleted: e.target.value })} placeholder={t("records.year")} aria-label={t("records.year")} required style={{ width: 90 }} />
              <input type="number" value={x.cgpa} min={0} max={4} step="0.01" onChange={(e) => education.set(i, { cgpa: e.target.value })} placeholder="CGPA" aria-label="CGPA" style={{ width: 80 }} />
              <button type="button" className="link-button" onClick={() => education.remove(i)}>{t("ui.remove")}</button>
            </div>
          ))}
          <div><button type="button" className="secondary" onClick={() => education.add({ level: "Degree", field: "", institution: "", yearCompleted: "", cgpa: "" })}>{t("ui.add")}</button></div>
          {error}
        </form>
      </Dialog>

      <Dialog open={panel === "experience"} wide title={t("records.experienceBefore")} onClose={() => setPanel(null)} footer={footer("record-experience")}>
        <form id="record-experience" className="dialog-form" onSubmit={submit("experience", () => experience.rows)}>
          {experience.rows.map((x, i) => (
            <div className="inline-fields" key={i}>
              <input value={x.employer} onChange={(e) => experience.set(i, { employer: e.target.value })} placeholder={t("records.employer")} aria-label={t("records.employer")} required />
              <input value={x.position} onChange={(e) => experience.set(i, { position: e.target.value })} placeholder={t("records.position")} aria-label={t("records.position")} required />
              <DateField value={x.from} onChange={(e) => experience.set(i, { from: e.target.value })} aria-label={t("leave.from")} required />
              <DateField value={x.to} onChange={(e) => experience.set(i, { to: e.target.value })} aria-label={t("leave.to")} required />
              <button type="button" className="link-button" onClick={() => experience.remove(i)}>{t("ui.remove")}</button>
            </div>
          ))}
          <div><button type="button" className="secondary" onClick={() => experience.add({ employer: "", position: "", from: "", to: "" })}>{t("ui.add")}</button></div>
          {error}
        </form>
      </Dialog>
    </>
  );
}

/** Self-service: my record, and keeping my contacts up to date. */
export function MyRecord() {
  const { t } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState(false);
  const record = useQuery({ queryKey: ["my-record"], queryFn: () => api<EmployeeRecordDto>("/api/hr/me/record"), retry: false });
  const save = useMutation({ mutationFn: (body: object) => put<EmployeeRecordDto>("/api/hr/me/record/contact", body),
    onSuccess: (r) => { setEditing(false); queryClient.setQueryData(["my-record"], r); } });
  return (
    <ListReport title={t("nav.myRecord")} tableTitle={record.data ? `${record.data.employeeNumber} · ${record.data.employeeName}` : t("nav.myRecord")}
      toolbar={can(me, "hr.self.apply") && record.data && <button onClick={() => { save.reset(); setEditing(true); }}>{t("records.updateContacts")}</button>}
      messages={<>{record.isError && <MessageStrip tone="information">{record.error.message}</MessageStrip>}<p className="muted small">{t("records.selfHint")}</p></>}>
      {record.data && <div style={{ padding: "0 16px 16px" }}><RecordView r={record.data} /></div>}
      <Dialog open={editing} wide title={t("records.updateContacts")} onClose={() => setEditing(false)}
        footer={<><button type="submit" form="my-contact" disabled={save.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setEditing(false)}>{t("common.cancel")}</button></>}>
        <form id="my-contact" className="dialog-form" onSubmit={(e) => { e.preventDefault(); save.mutate(readContact(new FormData(e.currentTarget))); }}>
          <ContactFields r={record.data} />
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </ListReport>
  );
}
