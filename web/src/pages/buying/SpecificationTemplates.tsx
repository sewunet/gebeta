import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { api, put } from "../../lib/api";
import { useItems } from "../../lib/queries";
import type { SpecificationTemplateDto } from "../../lib/types";
import { Dialog, MessageStrip } from "../../ui/fiori";
import { SearchSelect } from "../../ui/SearchSelect";

type Row = { component: string; recommendedSpec: string; meritPoints: string };
const blank = (): Row => ({ component: "", recommendedSpec: "", meritPoints: "" });

/** Item specification templates: the components each item is judged on in a tender, with the specification wanted and the merit points. */
export function SpecificationTemplates({ companyId, open, manage, onClose }: { companyId: string; open: boolean; manage: boolean; onClose: () => void }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const items = useItems();
  const [itemId, setItemId] = useState<string | null>(null); // the item being edited
  const [rows, setRows] = useState<Row[]>([blank()]);
  const list = useQuery({ queryKey: ["specifications", companyId], enabled: open,
    queryFn: () => api<SpecificationTemplateDto[]>(`/api/buying/specifications?companyId=${companyId}`) });
  const save = useMutation({
    mutationFn: (components: object[]) => put<SpecificationTemplateDto[]>("/api/buying/specifications", { companyId, itemId, components }),
    onSuccess: (data) => { queryClient.setQueryData(["specifications", companyId], data); setItemId(null); },
  });
  const edit = (id: string) => {
    const existing = list.data?.find((x) => x.itemId === id);
    setRows(existing ? existing.components.map((c) => ({ component: c.component, recommendedSpec: c.recommendedSpec ?? "", meritPoints: String(c.meritPoints) })) : [blank()]);
    save.reset();
    setItemId(id);
  };
  const change = (i: number, patch: Partial<Row>) => setRows((rs) => rs.map((r, j) => (j === i ? { ...r, ...patch } : r)));
  const editing = itemId !== null;
  const close = () => { setItemId(null); onClose(); };

  return (
    <Dialog open={open} wide title={t("specs.title")} onClose={close}
      footer={editing ? <>
        <button type="submit" form="spec-form" disabled={save.isPending}>{t("common.save")}</button>
        {list.data?.some((x) => x.itemId === itemId) && <button className="danger" disabled={save.isPending} data-confirm={t("specs.confirmRemove")}
          onClick={() => save.mutate([])}>{t("ui.remove")}</button>}
        <button className="secondary" onClick={() => setItemId(null)}>{t("common.back")}</button>
      </> : <button className="secondary" onClick={close}>{t("common.close")}</button>}>
      {!editing && <>
        <p className="muted small">{t("specs.hint")}</p>
        {list.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("nav.items")}</th><th>{t("specs.components")}</th><th className="num">{t("tenders.pointsTotal")}</th></tr></thead>
            <tbody>{list.data.map((x) => (
              <tr key={x.id} className={manage ? "navigable" : undefined} tabIndex={manage ? 0 : undefined} onClick={() => manage && edit(x.itemId)}
                onKeyDown={(e) => { if (manage && e.key === "Enter") edit(x.itemId); }}>
                <td data-label={t("nav.items")}><span className="mono">{x.itemCode}</span> · {x.itemName}</td>
                <td data-label={t("specs.components")}>{x.components.map((c) => c.component).join(", ")}</td>
                <td data-label={t("tenders.pointsTotal")} className="num">{x.totalPoints}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("specs.none")}</div>}
        {manage && <div><button className="secondary" onClick={() => edit("")}>{t("specs.add")}</button></div>}
      </>}
      {editing && (
        <form id="spec-form" className="dialog-form" onSubmit={(e) => {
          e.preventDefault();
          save.mutate(rows.filter((r) => r.component.trim())
            .map((r) => ({ component: r.component, recommendedSpec: r.recommendedSpec || null, meritPoints: Number(r.meritPoints) })));
        }}>
          <label>{t("nav.items")}<span className="required" aria-hidden>*</span>
            <SearchSelect value={itemId} required onChange={(e) => edit(e.target.value)}>
              <option value="" disabled>—</option>
              {items.data?.filter((x) => x.isActive || x.id === itemId).map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name}
                {list.data?.some((s) => s.itemId === x.id) ? ` (${t("specs.hasOne")})` : ""}</option>)}
            </SearchSelect></label>
          <table className="table edit-table">
            <thead><tr><th>{t("specs.component")}</th><th>{t("tenders.recommended")}</th><th className="num">{t("tenders.points")}</th><th /></tr></thead>
            <tbody>{rows.map((r, i) => (
              <tr key={i}>
                <td><input aria-label={t("specs.component")} value={r.component} maxLength={150} onChange={(e) => change(i, { component: e.target.value })} /></td>
                <td><input aria-label={t("tenders.recommended")} value={r.recommendedSpec} maxLength={500} onChange={(e) => change(i, { recommendedSpec: e.target.value })} /></td>
                <td><input aria-label={t("tenders.points")} className="num" type="number" min="0.01" step="0.01" value={r.meritPoints}
                  required={!!r.component.trim()} onChange={(e) => change(i, { meritPoints: e.target.value })} /></td>
                <td>{rows.length > 1 && <button type="button" className="link-button" aria-label={t("ui.remove")}
                  onClick={() => setRows((rs) => rs.filter((_, j) => j !== i))}>×</button>}</td>
              </tr>
            ))}</tbody>
            <tfoot><tr><td colSpan={2}>{t("tenders.pointsTotal")}</td><td className="num">{rows.reduce((a, r) => a + Number(r.meritPoints || 0), 0)}</td><td /></tr></tfoot>
          </table>
          <div><button type="button" className="secondary" onClick={() => setRows((rs) => [...rs, blank()])}>{t("specs.addComponent")}</button></div>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>
      )}
    </Dialog>
  );
}
