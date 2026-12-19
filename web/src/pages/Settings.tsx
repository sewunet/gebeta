import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../app/context";
import { api, post, put } from "../lib/api";
import { formatDate, toEthiopian, todayIso } from "../lib/ethiopian";
import { can, rightsOn, type HolidayDto, type NamingSeriesDto } from "../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus } from "../ui/fiori";
import { DateField } from "../app/DateField";

/** The document types numbered by a naming series, for choosing one (any other name is allowed too). */
const DOCUMENT_TYPES = ["Journal Entry", "Sales Invoice", "Purchase Invoice", "Credit Note", "Debit Note", "Payment", "Withholding Receipt", "Stock Entry", "Landed Cost",
  "Purchase Order", "Blanket Agreement", "Sales Order", "Salary Slip", "Payroll Run", "Employee Loan", "Additional Salary", "Salary Back Payment", "Petty Cash Request",
  "Leave Application", "Work Order", "Job Card", "Maintenance Request", "Employee"];

/** Numbering of documents per company: a pattern per document type, e.g. SINV-.FY.-.##### (FY: the Ethiopian fiscal year). */
export function NamingSeries() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState<{ documentType: string; pattern: string } | null>(null);
  const list = useQuery({ queryKey: ["naming-series", company?.id], queryFn: () => api<NamingSeriesDto[]>(`/api/core/companies/${company!.id}/naming-series`), enabled: !!company });
  const save = useMutation({
    mutationFn: (body: { documentType: string; pattern: string }) => put<NamingSeriesDto>(`/api/core/companies/${company!.id}/naming-series`, body),
    onSuccess: () => { setEditing(null); void queryClient.invalidateQueries({ queryKey: ["naming-series"] }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const may = rightsOn(me, "core.naming-series");
  const onSave = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    save.mutate({ documentType: String(f.get("documentType")).trim(), pattern: String(f.get("pattern")).trim() });
  };

  return (
    <ListReport title={t("nav.namingSeries")} tableTitle={company.name} count={list.data?.length}
      toolbar={may.edit && <button onClick={() => setEditing({ documentType: "", pattern: "" })}>{t("naming.new")}</button>}
      messages={<MessageStrip tone="information">{t("naming.hint")}</MessageStrip>}>
      {list.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("naming.documentType")}</th><th>{t("naming.pattern")}</th><th>{t("naming.example")}</th></tr></thead>
          <tbody>{list.data.map((n) => (
            <tr key={n.id} className={may.edit ? "navigable" : undefined} onClick={() => may.edit && setEditing({ documentType: n.documentType, pattern: n.pattern })}>
              <td data-label={t("naming.documentType")} className="strong-link">{n.documentType}</td>
              <td data-label={t("naming.pattern")} className="mono">{n.pattern}</td>
              <td data-label={t("naming.example")} className="mono">{n.example}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("naming.none")}</div>}

      <Dialog open={!!editing} title={editing?.documentType || t("naming.new")} onClose={() => setEditing(null)}
        footer={<><button type="submit" form="naming-form" disabled={save.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></>}>
        {editing && (
          <form id="naming-form" className="dialog-form" onSubmit={onSave} key={editing.documentType || "new"}>
            <label>{t("naming.documentType")}<span className="required" aria-hidden>*</span>
              <input name="documentType" list="document-types" required defaultValue={editing.documentType} readOnly={!!editing.documentType} />
              <datalist id="document-types">{DOCUMENT_TYPES.map((d) => <option key={d} value={d} />)}</datalist>
            </label>
            <label>{t("naming.pattern")}<span className="required" aria-hidden>*</span><input name="pattern" className="mono" required defaultValue={editing.pattern} placeholder="SINV-.FY.-.#####" /></label>
            <p className="muted small">{t("naming.tokens")}</p>
            {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
          </form>
        )}
      </Dialog>
    </ListReport>
  );
}

/** Public holidays for an Ethiopian year: the fixed ones and Easter worked out by Gebeta; Islamic holidays and company days entered when announced. */
export function Holidays() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [year, setYear] = useState(() => toEthiopian(todayIso()).year);
  const [adding, setAdding] = useState(false);
  const list = useQuery({ queryKey: ["holidays", year, company?.id], queryFn: () => api<HolidayDto[]>(`/api/core/holidays/${year}${company ? `?companyId=${company.id}` : ""}`) });
  const add = useMutation({
    mutationFn: (body: object) => post<HolidayDto>("/api/core/holidays", body),
    onSuccess: () => { setAdding(false); void queryClient.invalidateQueries({ queryKey: ["holidays"] }); },
  });
  const am = i18n.language === "am";
  const onAdd = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    add.mutate({ date: f.get("date"), name: f.get("name"), amharicName: f.get("amharicName") || null, companyId: f.get("scope") === "company" ? company?.id ?? null : null });
  };

  return (
    <ListReport title={t("nav.holidays")} tableTitle={t("holidays.year", { year })} count={list.data?.length}
      filters={<FilterBar><FilterField label={t("holidays.ethiopianYear")}>
        <input type="number" min={1990} max={2100} value={year} onChange={(e) => setYear(Number(e.target.value))} />
      </FilterField></FilterBar>}
      toolbar={can(me, "core.holidays.create") && <button onClick={() => setAdding(true)}>{t("ui.add")}</button>}
      messages={<MessageStrip tone="information">{t("holidays.hint")}</MessageStrip>}>
      {list.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("attendance.date")}</th><th>{t("holidays.ethiopian")}</th><th>{t("fields.name")}</th><th>{t("fields.type")}</th></tr></thead>
          <tbody>{list.data.map((h) => (
            <tr key={`${h.date}${h.name}`}>
              <td data-label={t("attendance.date")}>{formatDate(h.date, "Gregorian", am)}</td>
              <td data-label={t("holidays.ethiopian")}>{h.ethiopianDate}</td>
              <td data-label={t("fields.name")}>{am && h.amharicName ? h.amharicName : h.name}{!am && h.amharicName && <span className="muted"> · {h.amharicName}</span>}</td>
              <td data-label={t("fields.type")}><ObjectStatus tone={h.companyId ? "information" : "neutral"}>{t(`holidays.kind.${h.kind}`, { defaultValue: h.kind })}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("holidays.none")}</div>}

      <Dialog open={adding} title={t("holidays.add")} onClose={() => setAdding(false)}
        footer={<><button type="submit" form="holiday-form" disabled={add.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setAdding(false)}>{t("common.cancel")}</button></>}>
        <form id="holiday-form" className="dialog-form" onSubmit={onAdd}>
          <label>{t("attendance.date")}<DateField name="date" required /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} placeholder={t("holidays.nameHint")} /></label>
          <label>{t("holidays.amharicName")}<input name="amharicName" maxLength={140} /></label>
          <label>{t("holidays.scope")}
            <select name="scope" defaultValue="national"><option value="national">{t("holidays.national")}</option>{company && <option value="company">{t("holidays.companyOnly", { company: company.name })}</option>}</select>
          </label>
          {add.isError && <MessageStrip tone="negative">{add.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </ListReport>
  );
}
