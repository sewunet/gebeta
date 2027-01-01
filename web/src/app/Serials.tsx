import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { api } from "../lib/api";
import { formatDate } from "../lib/ethiopian";
import { parseSerials, shortSerials } from "../lib/serials";
import type { ItemDto, SerialDto, SerialState } from "../lib/types";
import { ObjectStatus, type Tone } from "../ui/fiori";
import { useSession } from "./context";

const TONE: Record<SerialState, Tone> = { InStock: "positive", Delivered: "information", Consumed: "neutral", Removed: "negative" };

/** Where a serial number is now, as a status. */
export function SerialStatus({ state }: { state: SerialState }) {
  const { t } = useTranslation();
  return <ObjectStatus tone={TONE[state]}>{t(`serial.states.${state}`)}</ObjectStatus>;
}

/** Serial numbers found by the server: by item, warehouse, state and part of the number. */
export function useSerials(filter: { itemId?: string; warehouseId?: string; state?: SerialState | ""; search?: string }, enabled = true) {
  const { company } = useSession();
  const query = new URLSearchParams({ companyId: company?.id ?? "" });
  for (const [k, v] of Object.entries(filter)) if (v) query.set(k, v);
  return useQuery({ queryKey: ["serials", company?.id, filter], queryFn: () => api<SerialDto[]>(`/api/stock/serials?${query}`), enabled: !!company && enabled });
}

/** The serial numbers of a submitted line, under its quantity. */
export function LineSerials({ serials }: { serials?: string[] | null }) {
  const { t } = useTranslation();
  const [all, setAll] = useState(false);
  if (!serials?.length) return null;
  return (
    <div className="line-serials small">
      <span className="muted">{t("serial.numbers")}: </span><span className="mono">{all ? serials.join(", ") : shortSerials(serials, 6)}</span>
      {serials.length > 6 && <> <button type="button" className="link-button" onClick={() => setAll(!all)}>{all ? t("serial.fewer") : t("serial.all")}</button></>}
    </div>
  );
}

/**
 * The serial numbers of a line being written. A receipt names every unit (a run "AP-001..AP-050" counts up); a count lists those found; a delivery or a
 * return to the supplier names those that go, picked from what is in the warehouse. Our own issues and transfers may leave them out: Gebeta then takes stock
 * without a serial number first, and then those received first.
 */
export function SerialEntry({ item, purpose, warehouseId, qty, value, onChange, toParty }: {
  item: ItemDto; purpose: string; warehouseId: string; qty: number; value: string[]; onChange: (numbers: string[]) => void; toParty: boolean;
}) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const naming = purpose === "Receipt" || purpose === "Reconciliation";
  const returning = purpose === "CustomerReturn";
  const [text, setText] = useState(value.join("\n"));
  const [picking, setPicking] = useState(false);
  const parsed = useMemo(() => parseSerials(text), [text]);
  const inStock = useSerials({ itemId: item.id, warehouseId, state: "InStock" }, !naming && !returning && !!warehouseId && picking);
  const whole = Number.isInteger(qty);
  const count = value.length;
  const type = (next: string) => { setText(next); onChange(parseSerials(next).numbers); };
  const toggle = (n: string) => type((value.includes(n) ? value.filter((v) => v !== n) : [...value, n]).join("\n"));
  const hint = !whole ? t("serial.whole") : returning ? t("serial.returnHint") : naming ? t(purpose === "Receipt" ? "serial.receiptHint" : "serial.countHint")
    : toParty ? t("serial.partyHint") : t("serial.ownHint");

  return (
    <div className="serial-entry">
      <label>
        <span>{t("serial.numbers")} <span className={`small ${naming && whole && qty > 0 && count !== qty ? "neg" : "muted"}`}>{t("serial.counted", { count, qty: whole ? qty : "—" })}</span></span>
        <textarea rows={Math.min(6, Math.max(2, count + 1))} value={text} onChange={(e) => type(e.target.value)} className="mono" spellCheck={false}
          aria-describedby={`serial-hint-${item.id}`} placeholder="AP-001..AP-010" />
      </label>
      <p className="muted small" id={`serial-hint-${item.id}`}>{hint}</p>
      {parsed.wrong.length > 0 && <p className="neg small" role="alert">{t("serial.cannotRead", { what: parsed.wrong.join(", ") })}</p>}
      {!naming && !returning && warehouseId && (
        picking ? (
          <div className="serial-pick">
            <div className="batch-head"><b>{t("serial.inWarehouse")}</b><button type="button" className="link-button" onClick={() => setPicking(false)}>{t("serial.donePicking")}</button></div>
            {inStock.isPending ? <p className="muted small">{t("common.loading")}</p> : inStock.data?.length ? (
              <ul className="serial-choices">{inStock.data.map((s) => (
                <li key={s.id}><label className="check"><input type="checkbox" checked={value.some((v) => v.toUpperCase() === s.number.toUpperCase())} onChange={() => toggle(s.number)} />
                  <span className="mono">{s.number}</span> <span className="muted small">{formatDate(s.receivedOn, me.calendar, i18n.language === "am")}</span></label></li>
              ))}</ul>
            ) : <p className="muted small">{t("serial.noneHere")}</p>}
          </div>
        ) : <button type="button" className="link-button" onClick={() => setPicking(true)}>{t("serial.pick")}</button>
      )}
    </div>
  );
}

/** An item's serial numbers, on its page: where each is, and the warranty of those delivered. */
export function ItemSerials({ item }: { item: ItemDto }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const [state, setState] = useState<SerialState | "">("InStock");
  const [search, setSearch] = useState("");
  const serials = useSerials({ itemId: item.id, state, search: search.trim() });
  const am = i18n.language === "am";
  return (
    <>
      <div className="toolbar-actions serial-filters">
        <label>{t("fields.status")}<select value={state} onChange={(e) => setState(e.target.value as SerialState | "")}>
          <option value="">{t("ui.all")}</option>{(["InStock", "Delivered", "Consumed", "Removed"] as const).map((s) => <option key={s} value={s}>{t(`serial.states.${s}`)}</option>)}
        </select></label>
        <label>{t("ui.search")}<input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="AP-0" /></label>
      </div>
      {serials.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("serial.number")}</th><th>{t("fields.status")}</th><th>{t("serial.where")}</th><th>{t("serial.warranty")}</th></tr></thead>
          <tbody>{serials.data.map((s) => (
            <tr key={s.id}>
              <td data-label={t("serial.number")}><Link to="/stock/serials/$id" params={{ id: s.id }} className="mono strong-link">{s.number}</Link></td>
              <td data-label={t("fields.status")}><SerialStatus state={s.state} /></td>
              <td data-label={t("serial.where")}>{s.warehouse ?? s.partyName ?? "—"}</td>
              <td data-label={t("serial.warranty")}>{s.warrantyUntil ? <>{formatDate(s.warrantyUntil, me.calendar, am)}{!s.underWarranty && <span className="muted small"> · {t("serial.ended")}</span>}</> : "—"}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <p className="muted">{serials.isPending ? t("common.loading") : t("serial.none")}</p>}
      {serials.data?.length === 200 && <p className="muted small">{t("serial.first200")}</p>}
    </>
  );
}
