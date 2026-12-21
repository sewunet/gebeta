import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { rightsOn, type BranchOfficeDto } from "../../lib/types";
import { Dialog, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";

/** The selected company's branch offices. */
export function useBranchOffices() {
  const { company } = useSession();
  return useQuery({ queryKey: ["branch-offices", company?.id], queryFn: () => api<BranchOfficeDto[]>(`/api/hr/branch-offices?companyId=${company!.id}`),
    enabled: !!company });
}

/** Suggestions for a work-location input (<c>list="branch-offices"</c>): the active branches. Once a company has branches, only these are accepted. */
export function BranchOptions() {
  const branches = useBranchOffices();
  return <datalist id="branch-offices">{branches.data?.filter((b) => b.isActive).map((b) => <option key={b.id} value={b.name} />)}</datalist>;
}

/** Branch offices: where employees work. Once listed, jobs, transfers and vacancies take their location from here. */
export function BranchOffices() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const branches = useBranchOffices();
  const [editing, setEditing] = useState<BranchOfficeDto | "new" | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const may = rightsOn(me, "hr.jobs");
  const current = editing && editing !== "new" ? editing : null;
  const save = useMutation({
    mutationFn: (branch: object) => current
      ? put<BranchOfficeDto>(`/api/hr/branch-offices/${current.id}`, branch)
      : post<BranchOfficeDto>("/api/hr/branch-offices", { companyId: company!.id, branch }),
    onSuccess: () => { setEditing(null); setNotice(t("ui.saved")); void queryClient.invalidateQueries({ queryKey: ["branch-offices"] }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const onSave = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    save.mutate({ name: f.get("name"), address: f.get("address") || null, phone: f.get("phone") || null, isActive: current ? f.get("isActive") === "on" : true });
  };

  return (
    <>
      <ListReport title={t("nav.branchOffices")}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          <MessageStrip tone="information">{t("branches.hint")}</MessageStrip>
        </>}
        tableTitle={t("nav.branchOffices")} count={branches.data?.length ?? 0}
        toolbar={may.create && <button onClick={() => { save.reset(); setEditing("new"); }}>{t("branches.new")}</button>}>
        {branches.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.name")}</th><th>{t("branches.address")}</th><th>{t("branches.phone")}</th><th className="num">{t("branches.employees")}</th>
              <th>{t("fields.status")}</th></tr></thead>
            <tbody>{branches.data.map((b) => (
              <tr key={b.id} className={may.edit ? "navigable" : ""} onClick={() => { if (may.edit) { save.reset(); setEditing(b); } }}>
                <td data-label={t("fields.name")}>{b.name}</td><td data-label={t("branches.address")}>{b.address ?? "—"}</td>
                <td data-label={t("branches.phone")}>{b.phone ?? "—"}</td><td data-label={t("branches.employees")} className="num">{b.employees}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={b.isActive ? "positive" : "neutral"}>{t(b.isActive ? "grades.active" : "grades.inactive")}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{branches.isPending ? t("common.loading") : t("branches.none")}</div>}
      </ListReport>

      <Dialog open={!!editing} title={current ? current.name : t("branches.new")} onClose={() => setEditing(null)}
        footer={<><button type="submit" form="branch" disabled={save.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></>}>
        <form id="branch" className="dialog-form" onSubmit={onSave} key={current?.id ?? "new"}>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" defaultValue={current?.name} maxLength={140} required
            placeholder={t("branches.example")} /></label>
          {current && current.employees > 0 && <p className="muted small">{t("branches.renameHint", { count: current.employees })}</p>}
          <label>{t("branches.address")}<input name="address" defaultValue={current?.address ?? ""} maxLength={300} /></label>
          <label>{t("branches.phone")}<input name="phone" type="tel" defaultValue={current?.phone ?? ""} maxLength={30} /></label>
          {current && <label className="check"><input type="checkbox" name="isActive" defaultChecked={current.isActive} /> {t("grades.active")}</label>}
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}
