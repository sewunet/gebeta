import { useEffect, useState, type FormEvent } from "react";
import { documentSteps } from "../../lib/lifecycle";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useWarehouses } from "../../lib/queries";
import { can, type RejectionReason, type StockEntryDto, type TransferReceiptDto } from "../../lib/types";
import { Dialog, ListReport, MessageStrip, ObjectStatus, statusTone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { Paged } from "../../ui/Paged";

const REASONS: RejectionReason[] = ["Damaged", "Missing", "WrongItem", "Other"];
type Count = { received: string; reason: RejectionReason | ""; remark: string };

/** Goods on the road between our stores, and the receiving store's transfer receipts that take them in. */
export function Transit() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const { receive } = useSearch({ from: "/stock/transit" });
  const warehouses = useWarehouses();
  const [notice, setNotice] = useState<string | null>(null);
  const [openReceipt, setOpenReceipt] = useState<string | null>(null);
  const [counts, setCounts] = useState<Count[]>([]);
  // Receiving again from a draft receipt (edited, same number) or a cancelled one (amended: a new number that shows what it replaces).
  const [basis, setBasis] = useState<{ mode: "edit" | "amend"; receipt: TransferReceiptDto } | null>(null);
  const from = new Date(Date.now() - 90 * 86_400_000).toISOString().slice(0, 10);
  const road = useQuery({ queryKey: ["in-transit", company?.id], queryFn: () => api<StockEntryDto[]>(`/api/stock/in-transit?companyId=${company!.id}`), enabled: !!company });
  const receipts = useQuery({
    queryKey: ["transfer-receipts", company?.id, from],
    queryFn: () => api<TransferReceiptDto[]>(`/api/stock/transfer-receipts?companyId=${company!.id}&from=${from}&to=${todayIso()}`), enabled: !!company,
  });
  const dispatch = road.data?.find((d) => d.id === receive);
  const receipt = receipts.data?.find((r) => r.id === openReceipt);
  const prior = basis?.receipt.dispatchId === dispatch?.id ? basis?.receipt : undefined;
  useEffect(() => {
    if (dispatch) setCounts(dispatch.lines.map((l, i) => {
      const was = prior?.lines.find((x) => x.lineIndex === i);
      return was ? { received: String(was.receivedQty), reason: was.reason as RejectionReason ?? "", remark: was.remark ?? "" } : { received: String(l.qty), reason: "", remark: "" };
    }));
  }, [dispatch, prior]);
  const refresh = () => { for (const k of ["in-transit", "transfer-receipts", "stock-entries", "stock-balance"]) void queryClient.invalidateQueries({ queryKey: [k] }); };
  const close = () => { setBasis(null); void navigate({ to: "/stock/transit", search: {} }); };
  const startFrom = (mode: "edit" | "amend", r: TransferReceiptDto) => {
    create.reset();
    setBasis({ mode, receipt: r });
    setOpenReceipt(null);
    void navigate({ to: "/stock/transit", search: { receive: r.dispatchId } });
  };
  const create = useMutation({
    mutationFn: async (body: object) => {
      const draft = prior && basis?.mode === "edit" ? await put<TransferReceiptDto>(`/api/stock/transfer-receipts/${prior.id}`, body)
        : await post<TransferReceiptDto>("/api/stock/transfer-receipts", prior && basis?.mode === "amend" ? { ...body, amendedFromId: prior.id } : body);
      return post<TransferReceiptDto>(`/api/stock/transfer-receipts/${draft.id}/submit`);
    },
    onSuccess: (r) => { close(); refresh(); setNotice(t(r.totalRejected ? "transit.receivedWithRejects" : "transit.received", { number: r.number, dispatch: r.dispatchNumber, rejected: r.totalRejected })); },
  });
  const cancel = useMutation({
    mutationFn: (id: string) => post<TransferReceiptDto>(`/api/stock/transfer-receipts/${id}/cancel`),
    onSuccess: (r) => { setOpenReceipt(null); refresh(); setNotice(t("transit.receiptCancelled", { number: r.number, dispatch: r.dispatchNumber })); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const days = (iso: string) => Math.max(0, Math.round((Date.parse(todayIso()) - Date.parse(iso)) / 86_400_000));
  const stores = warehouses.data?.filter((w) => !w.isTransit) ?? [];
  const destinations = (d: StockEntryDto) => [...new Set(d.lines.map((l) => l.finalWarehouse))].join(", ");

  const onReceive = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({
      dispatchId: dispatch!.id, date: f.get("date"), remark: f.get("remark") || null, rejectsWarehouseId: f.get("rejectsWarehouseId") || null,
      writeOffAccountCode: f.get("writeOffAccountCode") || null,
      lines: dispatch!.lines.map((l, i) => {
        const received = Number(counts[i]?.received ?? l.qty);
        return { lineIndex: i, receivedQty: received, rejectedQty: Math.round((l.qty - received) * 1000) / 1000, reason: counts[i]?.reason || null, remark: counts[i]?.remark || null };
      }),
    });
  };
  const rejected = (i: number) => { const l = dispatch?.lines[i]; return l ? Math.round((l.qty - Number(counts[i]?.received ?? 0)) * 1000) / 1000 : 0; };
  const anyRejected = dispatch?.lines.some((_, i) => rejected(i) > 0) ?? false;

  return (
    <>
      <ListReport
        title={t("nav.transit")}
        tableTitle={t("transit.onTheRoad")}
        count={road.data?.length}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {warehouses.data && !warehouses.data.some((w) => w.isTransit) && <MessageStrip tone="information">{t("transit.noTransitWarehouse")}</MessageStrip>}
        </>}
      >
        {road.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("transit.dispatch")}</th><th>{t("transit.dispatched")}</th><th>{t("stock.from")}</th><th>{t("transit.goingTo")}</th><th>{t("nav.items")}</th>
              <th className="num">{t("stock.value")}</th><th /></tr></thead>
            <tbody>{road.data.map((d) => (
              <tr key={d.id}>
                <td data-label={t("transit.dispatch")} className="mono"><Link to="/stock/entries/$id" params={{ id: d.id }}>{d.number}</Link>
                  {d.remark && <div className="muted small">{d.remark}</div>}</td>
                <td data-label={t("transit.dispatched")}><span className="nowrap">{date(d.postingDate)}</span>
                  <div className={`small ${days(d.postingDate) > 3 ? "neg" : "muted"}`}>{t("transit.daysOnRoad", { count: days(d.postingDate) })}</div></td>
                <td data-label={t("stock.from")} className="mono">{[...new Set(d.lines.map((l) => l.sourceWarehouse))].join(", ")}</td>
                <td data-label={t("transit.goingTo")} className="mono">{destinations(d)}</td>
                <td data-label={t("nav.items")}>{d.lines.map((l) => `${l.itemCode} × ${l.qty.toLocaleString("en-US")}`).join(", ")}</td>
                <td data-label={t("stock.value")} className="num nowrap">{formatMoney(d.totalValue)}</td>
                <td className="actions">{can(me, "stock.entries.create") &&
                  <button onClick={() => void navigate({ to: "/stock/transit", search: { receive: d.id } })}>{t("transit.receive")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{road.isPending ? t("common.loading") : t("transit.nothingOnTheRoad")}</div>}
      </ListReport>

      <section className="object-section">
        <h2>{t("transit.receipts")}</h2>
        {receipts.data?.length ? (
          <Paged rows={receipts.data} text={(r) => `${r.number} ${r.dispatchNumber} ${r.lines.map((l) => l.itemCode).join(" ")}`}>{(part) => (
            <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th>{t("transit.dispatch")}</th><th>{t("nav.items")}</th>
              <th className="num">{t("transit.rejected")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{part.map((r) => (
              <tr key={r.id} className="navigable" tabIndex={0} onClick={() => setOpenReceipt(r.id)} onKeyDown={(e) => { if (e.key === "Enter") setOpenReceipt(r.id); }}>
                <td data-label={t("fields.number")} className="mono">{r.number}</td>
                <td data-label={t("attendance.date")}>{date(r.date)}</td>
                <td data-label={t("transit.dispatch")} className="mono">{r.dispatchNumber}</td>
                <td data-label={t("nav.items")}>{r.lines.map((l) => `${l.itemCode} × ${l.receivedQty.toLocaleString("en-US")}`).join(", ")}</td>
                <td data-label={t("transit.rejected")} className={`num ${r.totalRejected ? "neg" : ""}`}>{r.totalRejected || "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={statusTone(r.status)}>{t(`status.${r.status}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>)}</Paged>
        ) : <div className="empty">{receipts.isPending ? t("common.loading") : t("transit.noReceipts")}</div>}
      </section>

      <Dialog open={!!dispatch} wide title={dispatch ? t("transit.receiveTitle", { number: dispatch.number }) : ""} onClose={close}
        footer={<><button type="submit" form="transfer-receipt" disabled={create.isPending}>{t("transit.receiveAndPost")}</button>
          <button className="secondary" onClick={close}>{t("common.cancel")}</button></>}>
        {dispatch && (
          <form id="transfer-receipt" className="dialog-form" onSubmit={onReceive} key={prior?.id ?? "new"}>
            {prior && basis ? <FormModeNote mode={basis.mode} number={prior.number} status={prior.status} /> : <p className="muted small">{t("transit.receiveHint")}</p>}
            <label>{t("transit.receivedOn")}<span className="required" aria-hidden>*</span>
              <DateField name="date" defaultValue={prior?.date ?? todayIso()} min={dispatch.postingDate} max={todayIso()} required /></label>
            <table className="table edit-table">
              <thead><tr><th>{t("nav.items")}</th><th>{t("transit.goingTo")}</th><th className="num">{t("transit.sent")}</th><th className="num">{t("transit.receivedQty")}</th>
                <th className="num">{t("transit.rejected")}</th><th>{t("transit.reason")}</th><th>{t("acc.remark")}</th></tr></thead>
              <tbody>{dispatch.lines.map((l, i) => (
                <tr key={i}>
                  <td><span className="mono">{l.itemCode}</span> · {l.itemName}</td>
                  <td className="mono">{l.finalWarehouse}</td>
                  <td className="num nowrap">{l.qty} {l.uom}</td>
                  <td><input aria-label={t("transit.receivedQty")} className="num" type="number" min={0} max={l.qty} step="0.001" required value={counts[i]?.received ?? ""}
                    onChange={(e) => setCounts((cs) => cs.map((c, j) => (j === i ? { ...c, received: e.target.value } : c)))} /></td>
                  <td className={`num ${rejected(i) > 0 ? "neg strong" : "muted"}`}>{rejected(i) || "—"}</td>
                  <td>{rejected(i) > 0 && <select aria-label={t("transit.reason")} required value={counts[i]?.reason ?? ""}
                    onChange={(e) => setCounts((cs) => cs.map((c, j) => (j === i ? { ...c, reason: e.target.value as RejectionReason } : c)))}>
                    <option value="">—</option>{REASONS.map((r) => <option key={r} value={r}>{t(`transit.reasons.${r}`)}</option>)}</select>}</td>
                  <td>{rejected(i) > 0 && <input aria-label={t("acc.remark")} maxLength={200} value={counts[i]?.remark ?? ""}
                    onChange={(e) => setCounts((cs) => cs.map((c, j) => (j === i ? { ...c, remark: e.target.value } : c)))} />}</td>
                </tr>
              ))}</tbody>
            </table>
            {anyRejected && <>
              <label>{t("transit.rejectsWarehouse")}<select name="rejectsWarehouseId" defaultValue={prior?.rejectsWarehouseId ?? ""}>
                <option value="">{t("transit.writeOffAll")}</option>
                {stores.filter((w) => !dispatch.lines.some((l) => l.finalWarehouseId === w.id || l.sourceWarehouseId === w.id))
                  .map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select></label>
              <label>{t("transit.writeOffAccount")}<select name="writeOffAccountCode" defaultValue={prior?.writeOffAccountCode || "5100"}>
                <option value="5100">5100 · {t("transit.stockAdjustment")}</option>
                <option value="1290">1290 · {t("transit.claims")}</option></select></label>
              <p className="muted small">{t("transit.rejectHint")}</p>
            </>}
            <label>{t("acc.remark")}<input name="remark" maxLength={300} placeholder={t("transit.remarkHint")} defaultValue={prior?.remark ?? ""} /></label>
            {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
          </form>
        )}
      </Dialog>

      <Dialog steps={receipt ? documentSteps(t, receipt.status) : undefined} open={!!receipt} wide title={receipt ? `${receipt.number} · ${receipt.dispatchNumber}` : ""} onClose={() => setOpenReceipt(null)}
        footer={receipt && <>
          <LifecycleActions doc={receipt} canWrite={can(me, "stock.entries.create")} open={(mode) => startFrom(mode, receipt)}
            deletePath={`/api/stock/transfer-receipts/${receipt.id}`} onDeleted={() => { setOpenReceipt(null); refresh(); }} />
          {receipt.status === "Submitted" && can(me, "stock.entries.cancel") &&
            <button data-confirm={t("transit.confirmCancel", { number: receipt.number })} className="danger" disabled={cancel.isPending}
              onClick={() => cancel.mutate(receipt.id)}>{t("transit.cancelReceipt")}</button>}
          <button className="secondary" onClick={() => setOpenReceipt(null)}>{t("common.close")}</button></>}>
        {receipt && <>
          <AmendmentNotes doc={receipt} link={(to, number) => <button type="button" className="link-button" onClick={() => setOpenReceipt(to)}>{number}</button>} />
          <table className="table responsive">
            <thead><tr><th>{t("nav.items")}</th><th>{t("transit.goingTo")}</th><th className="num">{t("transit.sent")}</th><th className="num">{t("transit.receivedQty")}</th>
              <th className="num">{t("transit.rejected")}</th><th>{t("transit.reason")}</th></tr></thead>
            <tbody>{receipt.lines.map((l) => (
              <tr key={l.lineIndex}>
                <td data-label={t("nav.items")}><span className="mono">{l.itemCode}</span> · {l.itemName}</td>
                <td data-label={t("transit.goingTo")} className="mono">{l.warehouse}</td>
                <td data-label={t("transit.sent")} className="num">{l.sentQty} {l.uom}</td>
                <td data-label={t("transit.receivedQty")} className="num">{l.receivedQty}</td>
                <td data-label={t("transit.rejected")} className={`num ${l.rejectedQty ? "neg" : ""}`}>{l.rejectedQty || "—"}</td>
                <td data-label={t("transit.reason")}>{l.reason ? <>{t(`transit.reasons.${l.reason}`)}
                  <div className="muted small">{l.kept ? t("transit.keptIn", { warehouse: receipt.rejectsWarehouse }) : t("transit.writtenOff", { account: receipt.writeOffAccountCode })}</div>
                  {l.remark && <div className="muted small">{l.remark}</div>}</> : "—"}</td>
              </tr>
            ))}</tbody>
          </table>
          <p className="muted small">
            {receipt.transferEntryId && <>{t("transit.movedBy")} <Link to="/stock/entries/$id" params={{ id: receipt.transferEntryId }}>{receipt.transferEntryNumber}</Link>. </>}
            {receipt.writeOffEntryId && <>{t("transit.writtenOffBy")} <Link to="/stock/entries/$id" params={{ id: receipt.writeOffEntryId }}>{receipt.writeOffEntryNumber}</Link>. </>}
            {receipt.remark}
          </p>
          {cancel.isError && <MessageStrip tone="negative">{cancel.error.message}</MessageStrip>}
        </>}
      </Dialog>
    </>
  );
}
