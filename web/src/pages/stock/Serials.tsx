import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { SerialStatus, useSerials } from "../../app/Serials";
import { api } from "../../lib/api";
import { formatDate } from "../../lib/ethiopian";
import { useItems, useWarehouses } from "../../lib/queries";
import type { SerialDetailDto, SerialState } from "../../lib/types";
import { Fields, FilterBar, FilterField, ListReport, ObjectPage, ObjectStatus, PageLoading } from "../../ui/fiori";
import { SearchSelect } from "../../ui/SearchSelect";

const STATES: SerialState[] = ["InStock", "Delivered", "Consumed", "Removed"];

/** Serial numbers: found by their number, or listed by item, warehouse and where they are now. */
export function Serials() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const items = useItems();
  const warehouses = useWarehouses();
  const [search, setSearch] = useState("");
  const [itemId, setItemId] = useState("");
  const [warehouseId, setWarehouseId] = useState("");
  const [state, setState] = useState<SerialState | "">("");
  const serials = useSerials({ itemId, warehouseId, state, search: search.trim() });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const rows = serials.data ?? [];

  return (
    <ListReport
      title={t("nav.serials")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t("serial.searchHint")} /></FilterField>
          <FilterField label={t("nav.items")}>
            <SearchSelect value={itemId} onChange={(e) => setItemId(e.target.value)}>
              <option value="">{t("ui.all")}</option>
              {items.data?.filter((i) => i.tracksSerials).map((i) => <option key={i.id} value={i.id}>{i.code} · {i.name}</option>)}
            </SearchSelect>
          </FilterField>
          <FilterField label={t("nav.warehouses")}>
            <select value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.code}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("fields.status")}>
            <select value={state} onChange={(e) => setState(e.target.value as SerialState | "")}>
              <option value="">{t("ui.all")}</option>{STATES.map((s) => <option key={s} value={s}>{t(`serial.states.${s}`)}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      tableTitle={t("nav.serials")}
      count={rows.length}
      messages={rows.length === 200 && <p className="muted small">{t("serial.first200")}</p>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("serial.number")}</th><th>{t("nav.items")}</th><th>{t("fields.status")}</th><th>{t("serial.where")}</th><th>{t("serial.warranty")}</th></tr></thead>
          <tbody>{rows.map((s) => (
            <tr key={s.id} className="navigable" onClick={() => void navigate({ to: "/stock/serials/$id", params: { id: s.id } })}>
              <td data-label={t("serial.number")}><Link to="/stock/serials/$id" params={{ id: s.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{s.number}</span></Link></td>
              <td data-label={t("nav.items")}><span className="mono">{s.itemCode}</span> · {s.itemName}</td>
              <td data-label={t("fields.status")}><SerialStatus state={s.state} /></td>
              <td data-label={t("serial.where")}>{s.warehouse ? <span className="mono">{s.warehouse}</span> : s.partyName ?? "—"}</td>
              <td data-label={t("serial.warranty")}>{s.warrantyUntil
                ? <>{formatDate(s.warrantyUntil, me.calendar, am)}{!s.underWarranty && <span className="muted small"> · {t("serial.ended")}</span>}</> : "—"}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{serials.isPending ? t("common.loading") : t("serial.none")}</div>}
    </ListReport>
  );
}

/** One serial number: where it is, its warranty, and every movement it has made. */
export function SerialDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const { id } = useParams({ from: "/stock/serials/$id" });
  const detail = useQuery({ queryKey: ["serial", id], queryFn: () => api<SerialDetailDto>(`/api/stock/serials/${id}`) });
  if (detail.isPending) return <PageLoading />;
  if (!detail.data) return <p className="error">{detail.error?.message}</p>;
  const { serial: s, history } = detail.data;
  const am = i18n.language === "am";
  const day = (d?: string | null) => (d ? formatDate(d, me.calendar, am) : "—");

  return (
    <ObjectPage
      breadcrumb={<Link to="/stock/serials">{t("nav.serials")}</Link>}
      title={s.number}
      subtitle={<><span className="mono">{s.itemCode}</span> · {s.itemName}</>}
      status={<SerialStatus state={s.state} />}
      kpis={[
        { label: t("serial.where"), value: s.warehouse ?? s.partyName ?? "—" },
        { label: t("serial.warranty"), value: s.warrantyUntil ? day(s.warrantyUntil) : "—",
          tone: s.warrantyUntil ? (s.underWarranty ? "positive" : "critical") : undefined },
      ]}
      sections={[
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("nav.items"), value: <Link to="/items/$id" params={{ id: s.itemId }}>{s.itemCode} · {s.itemName}</Link> },
            { label: t("serial.receivedOn"), value: day(s.receivedOn) },
            { label: t("serial.source"), value: s.source },
            { label: t("serial.deliveredOn"), value: day(s.deliveredOn), hidden: !s.deliveredOn },
            { label: t("serial.customer"), value: s.partyName, hidden: s.state !== "Delivered" },
            { label: t("serial.warranty"), value: s.warrantyUntil
              ? <ObjectStatus tone={s.underWarranty ? "positive" : "critical"}>{s.underWarranty ? t("serial.warrantyUntil", { date: day(s.warrantyUntil) }) : t("serial.warrantyEnded", { date: day(s.warrantyUntil) })}</ObjectStatus>
              : t("serial.noWarranty"), hidden: s.state !== "Delivered" },
          ]} />
        ) },
        { id: "history", title: t("serial.history"), content: history.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("attendance.date")}</th><th>{t("serial.voucher")}</th><th>{t("stock.from")}</th><th>{t("stock.to")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{history.map((h, i) => (
              <tr key={i} className={h.cancelled ? "muted" : undefined}>
                <td data-label={t("attendance.date")}>{day(h.date)}</td>
                <td data-label={t("serial.voucher")}><Link to="/stock/entries/$id" params={{ id: h.voucherId }} className="mono">{h.voucher ?? "—"}</Link>
                  {h.cancelled && <span className="small"> · {t("status.Cancelled")}</span>}</td>
                <td data-label={t("stock.from")} className="mono">{h.from ?? "—"}</td>
                <td data-label={t("stock.to")} className="mono">{h.to ?? "—"}</td>
                <td data-label={t("fields.status")}><SerialStatus state={h.state} /></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <p className="muted">{t("serial.noHistory")}</p> },
      ]}
    />
  );
}
