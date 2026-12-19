import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, put } from "../../lib/api";
import { rightsOn, type MarginPolicyDto } from "../../lib/types";
import { ListReport, MessageStrip } from "../../ui/fiori";

type Row = { itemGroup: string; min: string };

/** The company's minimum margins: a default and one per item group (product line). Quotations and tender bids under them wait for a manager's approval. */
export function Margins() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const may = rightsOn(me, "selling.margins");
  const policy = useQuery({ queryKey: ["margin-policy", company?.id], queryFn: () => api<MarginPolicyDto>(`/api/selling/margin-policy?companyId=${company!.id}`), enabled: !!company });
  const [edit, setEdit] = useState<{ def: string; rows: Row[] } | null>(null);
  const save = useMutation({
    mutationFn: (body: object) => put<MarginPolicyDto>("/api/selling/margin-policy", body),
    onSuccess: () => { setEdit(null); void queryClient.invalidateQueries({ queryKey: ["margin-policy"] }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const p = policy.data;
  const start = () => { save.reset(); setEdit({ def: p?.defaultMinPercent != null ? String(p.defaultMinPercent) : "", rows: (p?.rules ?? []).map((r) => ({ itemGroup: r.itemGroup, min: String(r.minMarginPercent) })) }); };
  const unruled = (p?.itemGroups ?? []).filter((g) => !p?.rules.some((r) => r.itemGroup.toLowerCase() === g.toLowerCase()));

  return (
    <ListReport title={t("nav.margins")} tableTitle={t("margins.byGroup")} count={p?.rules.length}
      messages={<MessageStrip tone="information">{t("margins.hint")}</MessageStrip>}
      toolbar={may.edit && !edit && <button onClick={start}>{t("ui.edit")}</button>}>
      {edit ? (
        <form className="dialog-form" onSubmit={(e) => { e.preventDefault();
          save.mutate({ companyId: company.id, defaultMinPercent: edit.def === "" ? null : Number(edit.def),
            rules: edit.rows.filter((r) => r.itemGroup.trim()).map((r) => ({ itemGroup: r.itemGroup, minMarginPercent: Number(r.min || 0) })) }); }}>
          <label>{t("margins.default")}<input type="number" min={0} max={99.99} step="0.01" value={edit.def} onChange={(e) => setEdit({ ...edit, def: e.target.value })} placeholder={t("margins.none")} /></label>
          <table className="table">
            <thead><tr><th>{t("margins.group")}</th><th className="num">{t("margins.minimum")}</th><th /></tr></thead>
            <tbody>{edit.rows.map((r, i) => (
              <tr key={i}>
                <td><input list="item-groups" value={r.itemGroup} onChange={(e) => setEdit({ ...edit, rows: edit.rows.map((x, j) => (j === i ? { ...x, itemGroup: e.target.value } : x)) })} aria-label={t("margins.group")} /></td>
                <td className="num"><input type="number" min={0} max={99.99} step="0.01" required value={r.min} style={{ width: 90 }}
                  onChange={(e) => setEdit({ ...edit, rows: edit.rows.map((x, j) => (j === i ? { ...x, min: e.target.value } : x)) })} aria-label={t("margins.minimum")} /> %</td>
                <td><button type="button" className="link-button" onClick={() => setEdit({ ...edit, rows: edit.rows.filter((_, j) => j !== i) })}>{t("ui.remove")}</button></td>
              </tr>
            ))}</tbody>
          </table>
          <datalist id="item-groups">{p?.itemGroups.map((g) => <option key={g} value={g} />)}</datalist>
          <div className="toolbar">
            <button type="button" className="secondary" onClick={() => setEdit({ ...edit, rows: [...edit.rows, { itemGroup: "", min: "" }] })}>{t("ui.add")}</button>
            <button type="submit" disabled={save.isPending}>{t("common.save")}</button>
            <button type="button" className="secondary" onClick={() => setEdit(null)}>{t("common.cancel")}</button>
          </div>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>
      ) : p ? (
        <>
          <p>{t("margins.default")}: <strong>{p.defaultMinPercent != null ? `${p.defaultMinPercent}%` : t("margins.none")}</strong></p>
          {p.rules.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("margins.group")}</th><th className="num">{t("margins.minimum")}</th></tr></thead>
              <tbody>{p.rules.map((r) => <tr key={r.itemGroup}><td data-label={t("margins.group")}>{r.itemGroup}</td><td data-label={t("margins.minimum")} className="num">{r.minMarginPercent}%</td></tr>)}</tbody>
            </table>
          ) : <div className="empty">{t("margins.noRules")}</div>}
          {unruled.length > 0 && <p className="muted small">{t("margins.unruled", { groups: unruled.join(", ") })}</p>}
        </>
      ) : <div className="empty">{t("common.loading")}</div>}
    </ListReport>
  );
}
