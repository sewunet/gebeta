import { useState } from "react";
import { Check } from "lucide-react";
import { useTranslation } from "react-i18next";
import { toggle, toggleArea, type Picked, type RightsArea, type RightsRow } from "../lib/rights";

/**
 * A role's rights: one row for each kind of record, with what may be done to it. With onChange the rights are ticked; without, the grid only shows what
 * is allowed. Every area folds, open where the role (as it was opened) allows something.
 */
export function RightsGrid({ areas, picked, onChange }: { areas: RightsArea[]; picked: Picked; onChange?: (next: Picked) => void }) {
  const { t } = useTranslation();
  const [search, setSearch] = useState("");
  const [opened] = useState(() => new Set(picked.rights.map((r) => r.split(".")[0])));
  const has = new Set(picked.rights);
  const nameOf = (resource: string) => t(`rights.of.${resource}`);
  const actionOf = (resource: string, action: string) => t([`rights.special.${resource}.${action}`, `rights.action.${action}`]);
  const wanted = search.trim().toLowerCase();

  const cell = (row: RightsRow, action: string | false | undefined, whole: boolean, label?: string) => {
    if (!action) return <span className="muted" aria-hidden="true">–</span>;
    const right = `${row.resource}.${action}`, name = actionOf(row.resource, action);
    if (!onChange) return has.has(right) ? <span className="right-held"><Check className="icon" role="img" aria-label={name} />{label}</span> : <span className="muted" aria-hidden="true">–</span>;
    return <label className="check right-tick"><input type="checkbox" aria-label={`${nameOf(row.resource)}: ${name}`} checked={has.has(right)} disabled={whole}
      onChange={(e) => onChange(toggle(picked, right, e.target.checked, areas))} />{label}</label>;
  };

  const shown = areas.map((a) => ({
    ...a, rows: a.rows.filter((r) => (onChange || a.rights.some((x) => x.startsWith(`${r.resource}.`) && has.has(x))) && (!wanted || nameOf(r.resource).toLowerCase().includes(wanted))),
  })).filter((a) => a.rows.length > 0);

  return (
    <>
      {onChange && <label className="rights-find">{t("roles.find")}<input type="search" data-helper value={search} onChange={(e) => setSearch(e.target.value)} /></label>}
      {shown.map((a) => {
        const whole = picked.whole.includes(a.area), count = a.rights.filter((r) => has.has(r)).length;
        return (
          <details key={`${a.area}${wanted ? "-found" : ""}`} className="check-group rights" open={!!wanted || opened.has(a.area)}>
            <summary><strong>{t(`rights.area.${a.area}`)}</strong><span className="muted small">{t("roles.count", { count, total: a.rights.length })}</span></summary>
            {onChange && !wanted && <label className="check rights-whole"><input type="checkbox" checked={whole} onChange={(e) => onChange(toggleArea(picked, a, e.target.checked))} />
              {t("roles.everything", { area: t(`rights.area.${a.area}`) })}</label>}
            <table className="table responsive">
              <thead><tr><th>{t("roles.record")}</th><th>{t("rights.action.read")}</th><th>{t("rights.action.create")}</th><th>{t("rights.action.edit")}</th><th>{t("roles.deleteOrCancel")}</th><th>{t("roles.other")}</th></tr></thead>
              <tbody>
                {a.rows.map((r) => {
                  const others = onChange ? r.others : r.others.filter((x) => has.has(`${r.resource}.${x}`));
                  return (
                    <tr key={r.resource}>
                      <td data-label={t("roles.record")}>{nameOf(r.resource)}</td>
                      <td data-label={t("rights.action.read")}>{cell(r, r.read && "read", whole)}</td>
                      <td data-label={t("rights.action.create")}>{cell(r, r.create && "create", whole)}</td>
                      <td data-label={t("rights.action.edit")}>{cell(r, r.edit && "edit", whole)}</td>
                      <td data-label={t("roles.deleteOrCancel")}>{cell(r, r.remove, whole, r.remove && actionOf(r.resource, r.remove))}</td>
                      <td data-label={t("roles.other")}>{others.length ? <div className="rights-others">{others.map((x) => <span key={x}>{cell(r, x, whole, actionOf(r.resource, x))}</span>)}</div> : <span className="muted" aria-hidden="true">–</span>}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </details>
        );
      })}
      {shown.length === 0 && <div className="empty">{wanted ? t("common.empty") : t("roles.noRights")}</div>}
    </>
  );
}
