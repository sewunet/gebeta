import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { api, post, put } from "../lib/api";
import { formatDate, todayIso } from "../lib/ethiopian";
import { can, type BatchQtyDto, type ItemBatchesDto, type ItemDto } from "../lib/types";
import { MessageStrip, ObjectStatus } from "../ui/fiori";
import { DateField } from "./DateField";
import { daysLeft, type BatchRow } from "../lib/batches";
import { useSession } from "./context";


const plainQty = (q: number) => q.toLocaleString("en-US", { maximumFractionDigits: 3 });


export function useItemBatches(itemId: string | undefined, enabled = true) {
  return useQuery({ queryKey: ["item-batches", itemId], queryFn: () => api<ItemBatchesDto>(`/api/stock/items/${itemId}/batches`), enabled: !!itemId && enabled });
}

/** When a batch expires, as a status: expired, soon (within 30 days) or a date. */
export function Expiry({ date }: { date?: string | null }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  if (!date) return <span className="muted">{t("batch.noExpiry")}</span>;
  const left = daysLeft(date);
  const shown = formatDate(date, me.calendar, i18n.language === "am");
  return left < 0 ? <ObjectStatus tone="negative">{t("batch.expiredOn", { date: shown })}</ObjectStatus>
    : left <= 30 ? <ObjectStatus tone="critical">{shown} · {t("batch.daysLeft", { count: left })}</ObjectStatus>
    : <>{shown}</>;
}

/** The batches of a submitted line, under its quantity. */
export function LineBatches({ batches, uom }: { batches?: BatchQtyDto[] | null; uom: string }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  if (!batches?.length) return null;
  return (
    <ul className="line-batches small">
      {batches.map((b) => (
        <li key={b.number}><span className="mono">{b.number}</span> · {plainQty(b.qty)} {uom}
          {b.expiry && <span className="muted"> · {t("batch.expires")} {formatDate(b.expiry, me.calendar, i18n.language === "am")}</span>}</li>
      ))}
    </ul>
  );
}

/**
 * The batches of a line being written. Receipts and counts name them (a number, how much, the expiry); issues and transfers may choose them, else Gebeta takes
 * stock without a batch first and then the batch that expires first, and never an expired one for a sale or use.
 */
export function BatchEntry({ item, purpose, warehouseId, stockQty, rows, onChange }: {
  item: ItemDto; purpose: string; warehouseId: string; stockQty: number; rows: BatchRow[] | undefined; onChange: (rows: BatchRow[] | undefined) => void;
}) {
  const { t } = useTranslation();
  const naming = purpose === "Receipt" || purpose === "Reconciliation";
  const available = useItemBatches(item.id, !naming && rows !== undefined);
  const list = rows ?? [];
  const set = (i: number, patch: Partial<BatchRow>) => onChange(list.map((r, j) => (j === i ? { ...r, ...patch } : r)));
  const sum = list.reduce((a, r) => a + Number(r.qty || 0), 0);
  const left = Math.round((stockQty - sum) * 1000) / 1000;

  if (!naming) {
    if (rows === undefined) {
      return (
        <div className="batch-entry">
          <span className="muted small">{t("batch.automatic")}</span>{" "}
          <button type="button" className="link-button" onClick={() => onChange([])}>{t("batch.choose")}</button>
        </div>
      );
    }
    const here = (available.data?.batches ?? []).map((b) => ({ ...b, here: b.warehouses.find((w) => w.warehouseId === warehouseId)?.qty ?? 0 })).filter((b) => b.here > 0);
    const noBatch = available.data?.noBatch.find((w) => w.warehouseId === warehouseId)?.qty ?? 0;
    const chosen = (n: string) => list.find((r) => r.number === n)?.qty ?? "";
    const choose = (n: string, qty: string) => onChange([...list.filter((r) => r.number !== n), ...(qty ? [{ number: n, qty, expiry: "", madeOn: "" }] : [])]);
    return (
      <div className="batch-entry">
        <div className="batch-head"><b>{t("batch.chooseTitle")}</b>
          <button type="button" className="link-button" onClick={() => onChange(undefined)}>{t("batch.backToAutomatic")}</button></div>
        {available.isPending ? <p className="muted small">{t("common.loading")}</p> : (
          <table className="table compact">
            <thead><tr><th>{t("batch.number")}</th><th>{t("batch.expiry")}</th><th className="num">{t("batch.here", { uom: item.uom })}</th><th className="num">{t("batch.take", { uom: item.uom })}</th></tr></thead>
            <tbody>
              {here.map((b) => (
                <tr key={b.id}>
                  <td className="mono">{b.number}</td><td><Expiry date={b.expiry} /></td><td className="num">{plainQty(b.here)}</td>
                  <td className="num"><input type="number" min="0" max={b.here} step="0.001" value={chosen(b.number)} aria-label={`${t("batch.take", { uom: item.uom })} ${b.number}`}
                    disabled={b.isExpired && purpose === "Issue"} onChange={(e) => choose(b.number, e.target.value)} /></td>
                </tr>
              ))}
              {noBatch > 0 && <tr><td className="muted">{t("batch.none")}</td><td /><td className="num">{plainQty(noBatch)}</td><td /></tr>}
              {!here.length && !noBatch && <tr><td colSpan={4} className="muted">{t("batch.nothingHere")}</td></tr>}
            </tbody>
          </table>
        )}
        <p className="muted small">{left >= 0 ? t("batch.restAutomatic", { qty: plainQty(left), uom: item.uom }) : t("batch.tooMuch", { qty: plainQty(-left), uom: item.uom })}</p>
      </div>
    );
  }

  return (
    <div className="batch-entry">
      <div className="batch-head"><b>{t(purpose === "Receipt" ? "batch.receivedTitle" : "batch.countedTitle")}</b>
        <span className={`small ${left === 0 ? "muted" : "warn-text"}`}>{t("batch.assigned", { done: plainQty(sum), of: plainQty(stockQty), uom: item.uom })}</span></div>
      {list.map((r, i) => (
        <div key={i} className="batch-row">
          <label>{t("batch.number")}<input value={r.number} required maxLength={40} onChange={(e) => set(i, { number: e.target.value })} /></label>
          <label>{t("batch.qty", { uom: item.uom })}<input type="number" className="num" min="0" step="0.001" required value={r.qty} onChange={(e) => set(i, { qty: e.target.value })} /></label>
          <label>{t("batch.expiry")}<DateField value={r.expiry} onChange={(e) => set(i, { expiry: e.target.value })} /></label>
          <label>{t("batch.madeOn")}<DateField value={r.madeOn} max={todayIso()} onChange={(e) => set(i, { madeOn: e.target.value })} /></label>
          <button type="button" className="link-button" aria-label={t("ui.remove")} onClick={() => onChange(list.filter((_, j) => j !== i))}>×</button>
        </div>
      ))}
      <button type="button" className="secondary" onClick={() => onChange([...list, { number: "", qty: left > 0 ? String(left) : "", expiry: "", madeOn: "" }])}>{t("batch.add")}</button>
      {item.shelfLifeDays ? <p className="muted small">{t("batch.shelfLifeHint", { days: item.shelfLifeDays })}</p> : null}
    </div>
  );
}

/** The batches section of an item: what each batch holds where, stock in no batch yet (to assign), and correcting a batch's dates. */
export function ItemBatches({ item }: { item: ItemDto }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const batches = useItemBatches(item.id);
  const [all, setAll] = useState(false);
  const [assigning, setAssigning] = useState<string | null>(null);
  const [dating, setDating] = useState<string | null>(null);
  const done = (d: ItemBatchesDto) => { queryClient.setQueryData(["item-batches", item.id], d); setAssigning(null); setDating(null); };
  const assign = useMutation({
    mutationFn: (b: { warehouseId: string; number: string; qty: number; expiry: string | null }) => post<ItemBatchesDto>(`/api/stock/items/${item.id}/batches/assign`, b),
    onSuccess: done,
  });
  const dates = useMutation({ mutationFn: ({ id, expiry, madeOn }: { id: string; expiry: string | null; madeOn: string | null }) => put<ItemBatchesDto>(`/api/stock/batches/${id}`, { expiry, madeOn }), onSuccess: done });
  const editable = can(me, "stock.entries.submit");
  if (batches.isPending) return <p className="muted">{t("common.loading")}</p>;
  if (batches.isError) return <MessageStrip tone="negative">{batches.error.message}</MessageStrip>;
  const d = batches.data;
  const shown = all ? d.batches : d.batches.filter((b) => b.qty !== 0);
  const am = i18n.language === "am";
  const onAssign = (warehouseId: string) => (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    assign.mutate({ warehouseId, number: String(f.get("number")), qty: Number(f.get("qty")), expiry: (f.get("expiry") as string) || null });
  };

  return (
    <>
      {!d.tracksBatches && <MessageStrip tone="information">{t("batch.turnedOff")}</MessageStrip>}
      {(assign.isError || dates.isError) && <MessageStrip tone="negative">{(assign.error ?? dates.error)?.message}</MessageStrip>}
      {d.noBatch.length > 0 && <>
        <p className="muted small">{t("batch.noBatchHint")}</p>
        <table className="table">
          <thead><tr><th>{t("nav.warehouses")}</th><th className="num">{t("batch.noneQty", { uom: item.uom })}</th><th /></tr></thead>
          <tbody>{d.noBatch.map((w) => (
            <tr key={w.warehouseId}>
              <td className="mono">{w.warehouse}</td><td className="num">{plainQty(w.qty)}</td>
              <td>{assigning === w.warehouseId ? (
                <form className="batch-row" onSubmit={onAssign(w.warehouseId)}>
                  <label>{t("batch.number")}<input name="number" required maxLength={40} /></label>
                  <label>{t("batch.qty", { uom: item.uom })}<input name="qty" type="number" min="0.001" max={w.qty} step="0.001" defaultValue={w.qty} required /></label>
                  <label>{t("batch.expiry")}<DateField name="expiry" /></label>
                  <button disabled={assign.isPending}>{t("batch.assign")}</button>
                  <button type="button" className="secondary" onClick={() => setAssigning(null)}>{t("common.cancel")}</button>
                </form>
              ) : editable && d.tracksBatches && w.qty > 0 && <button type="button" className="secondary" onClick={() => { assign.reset(); setAssigning(w.warehouseId); }}>{t("batch.assignTo")}</button>}</td>
            </tr>
          ))}</tbody>
        </table>
      </>}
      {d.batches.length ? (
        <table className="table">
          <thead><tr><th>{t("batch.number")}</th><th>{t("batch.expiry")}</th><th>{t("batch.madeOn")}</th><th>{t("nav.warehouses")}</th><th className="num">{t("stock.qty")}</th><th>{t("batch.from")}</th><th /></tr></thead>
          <tbody>{shown.map((b) => (
            <tr key={b.id}>
              <td className="mono">{b.number}</td>
              <td>{dating === b.id ? (
                <form className="batch-row" onSubmit={(e) => { e.preventDefault(); const f = new FormData(e.currentTarget); dates.mutate({ id: b.id, expiry: (f.get("expiry") as string) || null, madeOn: (f.get("madeOn") as string) || null }); }}>
                  <label>{t("batch.expiry")}<DateField name="expiry" defaultValue={b.expiry ?? ""} /></label>
                  <label>{t("batch.madeOn")}<DateField name="madeOn" defaultValue={b.madeOn ?? ""} max={todayIso()} /></label>
                  <button disabled={dates.isPending}>{t("common.save")}</button>
                  <button type="button" className="secondary" onClick={() => setDating(null)}>{t("common.cancel")}</button>
                </form>
              ) : <Expiry date={b.expiry} />}</td>
              <td>{b.madeOn ? formatDate(b.madeOn, me.calendar, am) : "—"}</td>
              <td className="mono">{b.warehouses.map((w) => `${w.warehouse} ${plainQty(w.qty)}`).join(" · ") || "—"}</td>
              <td className="num">{plainQty(b.qty)}</td>
              <td>{b.partyName ?? b.source ?? "—"}</td>
              <td>{editable && dating !== b.id && <button type="button" className="link-button" onClick={() => { dates.reset(); setDating(b.id); }}>{t("batch.correctDates")}</button>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{t("batch.noBatches")}</div>}
      {d.batches.some((b) => b.qty === 0) && <button type="button" className="link-button" onClick={() => setAll(!all)}>{t(all ? "batch.hideUsedUp" : "batch.showUsedUp")}</button>}
    </>
  );
}
