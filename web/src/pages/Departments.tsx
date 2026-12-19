import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../app/context";
import { api, post, put } from "../lib/api";
import { rightsOn } from "../lib/types";
import { Dialog, ListReport, MessageStrip, ObjectStatus } from "../ui/fiori";

type Department = { id: string; code: string; name: string; nameAmharic?: string; managerId?: string; managerName?: string; deputyId?: string; deputyName?: string; isActive: boolean };

/** Departments and who leads them. Letters sent to a department reach its manager and deputy. */
export function Departments() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState<Department | "new" | null>(null);
  const may = rightsOn(me, "core.departments");
  const list = useQuery({ queryKey: ["departments", company?.id], queryFn: () => api<Department[]>(`/api/core/departments?companyId=${company!.id}`), enabled: !!company });
  const leaders = useQuery({ queryKey: ["department-leaders", company?.id], enabled: !!company && (may.create || may.edit),
    queryFn: () => api<{ id: string; username: string; name: string }[]>(`/api/core/departments/leaders?companyId=${company!.id}`) });
  const save = useMutation({
    mutationFn: (body: object) => editing === "new" ? post<Department>("/api/core/departments", { companyId: company!.id, ...body }) : put<Department>(`/api/core/departments/${(editing as Department).id}`, body),
    onSuccess: () => { setEditing(null); for (const key of ["departments", "letter-recipients"]) void queryClient.invalidateQueries({ queryKey: [key] }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const rows = list.data ?? [];
  const current = editing === "new" || !editing ? undefined : editing;
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    save.mutate({ code: f.get("code"), name: f.get("name"), nameAmharic: f.get("nameAmharic") || null, managerId: f.get("managerId") || null, deputyId: f.get("deputyId") || null,
      isActive: !current || f.get("isActive") === "on" });
  };
  // Whoever leads it now stays in the list even after leaving the company, until someone else is chosen.
  const people = (id?: string, name?: string) => <><option value="">—</option>
    {id && leaders.data && !leaders.data.some((p) => p.id === id) && <option value={id}>{name}</option>}
    {leaders.data?.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</>;

  return (
    <>
      <ListReport title={t("nav.departments")} tableTitle={t("nav.departments")} count={rows.length}
        messages={<><MessageStrip tone="information">{t("departments.explain")}</MessageStrip>{list.isError && <MessageStrip tone="negative">{list.error.message}</MessageStrip>}</>}
        toolbar={may.create && <button onClick={() => { save.reset(); setEditing("new"); }}>{t("departments.add")}</button>}>
        {rows.length ? <table className="table responsive">
          <thead><tr><th>{t("acc.code")}</th><th>{t("fields.name")}</th><th>{t("departments.manager")}</th><th>{t("departments.deputy")}</th><th>{t("fields.status")}</th>{may.edit && <th />}</tr></thead>
          <tbody>{rows.map((d) => (
            <tr key={d.id}>
              <td data-label={t("acc.code")} className="mono">{d.code}</td>
              <td data-label={t("fields.name")}>{d.name}{d.nameAmharic && <div className="muted small" lang="am">{d.nameAmharic}</div>}</td>
              <td data-label={t("departments.manager")}>{d.managerName ?? <ObjectStatus tone="critical">{t("departments.noManager")}</ObjectStatus>}</td>
              <td data-label={t("departments.deputy")}>{d.deputyName ?? "—"}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={d.isActive ? "positive" : "neutral"}>{t(d.isActive ? "status.Active" : "status.Inactive")}</ObjectStatus></td>
              {may.edit && <td className="num"><button className="link-button" onClick={() => { save.reset(); setEditing(d); }}>{t("ui.edit")}</button></td>}
            </tr>))}</tbody>
        </table> : <div className="empty">{list.isPending ? t("common.loading") : t("departments.none")}</div>}
      </ListReport>
      <Dialog open={!!editing} title={current ? current.name : t("departments.add")} onClose={() => setEditing(null)}
        footer={<><button type="submit" form="department-form" disabled={save.isPending || !leaders.isSuccess}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></>}>
        {editing && leaders.isSuccess && <form id="department-form" key={current?.id ?? "new"} className="dialog-form" onSubmit={onSubmit}>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
          {!current && <label>{t("acc.code")}<span className="required" aria-hidden>*</span><input name="code" required maxLength={20} pattern="[A-Za-z0-9_\-]+" className="mono" placeholder="FIN" /></label>}
          <label>{t("departments.nameEnglish")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} defaultValue={current?.name} /></label>
          <label>{t("departments.nameAmharic")}<input name="nameAmharic" lang="am" maxLength={140} defaultValue={current?.nameAmharic} /></label>
          <label>{t("departments.manager")}<select name="managerId" defaultValue={current?.managerId ?? ""}>{people(current?.managerId, current?.managerName)}</select></label>
          <label>{t("departments.deputy")}<select name="deputyId" defaultValue={current?.deputyId ?? ""}>{people(current?.deputyId, current?.deputyName)}</select></label>
          {current && <label className="check"><input type="checkbox" name="isActive" defaultChecked={current.isActive} /> {t("status.Active")}</label>}
        </form>}
      </Dialog>
    </>
  );
}
