import { useMemo, useState } from "react";
import { useNavigate } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { NewParty } from "../../app/NewParty";
import { can, type PartyDto } from "../../lib/types";
import { FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { useParties } from "../../lib/queries";

/** List report of customers and suppliers; a row opens the party's object page. */
export function Parties() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [creating, setCreating] = useState(false);
  const [search, setSearch] = useState("");
  const [type, setType] = useState("");
  const [notice, setNotice] = useState<string | null>(null);
  const parties = useParties();
  const rows = useMemo(() => (parties.data ?? []).filter((p) => {
    if (type && p.type !== type && !(p.type === "Both" && type !== "Both")) return false;
    const q = search.trim().toLowerCase();
    return !q || [p.name, p.tin, p.phone, p.vatRegistrationNumber].some((v) => v?.toLowerCase().includes(q));
  }), [parties.data, search, type]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const open = (p: PartyDto) => void navigate({ to: "/accounting/parties/$id", params: { id: p.id } });

  return (
    <ListReport
      title={t("nav.parties")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t("inv.partySearchHint")} /></FilterField>
          <FilterField label={t("fields.type")}>
            <select value={type} onChange={(e) => setType(e.target.value)}>
              <option value="">{t("ui.all")}</option>
              {(["Customer", "Supplier", "Both"] as const).map((k) => <option key={k} value={k}>{t(`inv.partyType.${k}`)}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      tableTitle={t("nav.parties")}
      count={rows.length}
      messages={notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
      toolbar={can(me, "core.parties.create") && <button onClick={() => setCreating(true)}>{t("inv.newParty")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.name")}</th><th>{t("fields.type")}</th><th>{t("fields.tin")}</th><th>{t("inv.vat")}</th><th>{t("inv.phone")}</th></tr></thead>
          <tbody>
            {rows.map((p) => (
              <tr key={p.id} className="navigable" onClick={() => open(p)}>
                <td data-label={t("fields.name")}><span className="strong-link">{p.name}</span></td>
                <td data-label={t("fields.type")}>{t(`inv.partyType.${p.type}`)}</td>
                <td data-label={t("fields.tin")} className="mono">{p.tin}</td>
                <td data-label={t("inv.vat")}>{p.vatRegistrationNumber ? <ObjectStatus tone="positive">{p.vatRegistrationNumber}</ObjectStatus> : <span className="muted">—</span>}</td>
                <td data-label={t("inv.phone")}>{p.phone}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : <div className="empty">{parties.isPending ? t("common.loading") : t("common.empty")}</div>}

      <NewParty open={creating} onClose={() => setCreating(false)} onSaved={(p) => { setCreating(false); setNotice(t("inv.partySaved", { name: p.name })); }} />
    </ListReport>
  );
}
