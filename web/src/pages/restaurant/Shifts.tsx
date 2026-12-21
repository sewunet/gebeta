import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { formatDate } from "../../lib/ethiopian";
import { can, type ShiftDto } from "../../lib/types";
import { Dialog, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { OutletPicker, birr, clock, useOutlet } from "./outlet";

/** Cashier shifts: opened with the change in the drawer, closed with the cash counted. */
export function Shifts() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const { outlet, outlets, choose } = useOutlet();
  const [dialog, setDialog] = useState<"open" | ShiftDto | null>(null);
  const [result, setResult] = useState<ShiftDto | null>(null);
  const shifts = useQuery({ queryKey: ["shifts", outlet?.id], queryFn: () => api<ShiftDto[]>(`/api/restaurant/outlets/${outlet!.id}/shifts`), enabled: !!outlet });
  const save = useMutation({
    mutationFn: (f: FormData) => dialog === "open" ? post<ShiftDto>("/api/restaurant/shifts", { outletId: outlet!.id, openingFloat: Number(f.get("cash")) })
      : post<ShiftDto>(`/api/restaurant/shifts/${(dialog as ShiftDto).id}/close`, { countedCash: Number(f.get("cash")), remark: f.get("remark") || null }),
    onSuccess: (s) => { if (!s.isOpen) setResult(s); setDialog(null); void queryClient.invalidateQueries({ queryKey: ["shifts"] }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (!outlet) return <p>{outlets.isPending ? t("common.loading") : t("rest.noOutlets")}</p>;
  const mine = shifts.data?.some((s) => s.isOpen && s.cashier === me.username);
  const start = (d: "open" | ShiftDto) => { save.reset(); setDialog(d); };
  const onSubmit = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); save.mutate(new FormData(e.currentTarget)); };
  return (
    <>
      <ListReport title={t("nav.restaurantShifts")} tableTitle={outlet.name} count={shifts.data?.length ?? 0}
        filters={<div className="rest-bar"><OutletPicker outlets={outlets.data} outlet={outlet} onChoose={choose} /></div>}
        messages={<>{shifts.isError && <MessageStrip tone="negative">{shifts.error.message}</MessageStrip>}<MessageStrip tone="information">{t("rest.shiftsHint")}</MessageStrip></>}
        toolbar={shifts.data && !mine && <button onClick={() => start("open")}>{t("rest.openShift")}</button>}>
        {shifts.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("rest.cashier")}</th><th>{t("rest.businessDay")}</th><th>{t("rest.hours")}</th><th className="num">{t("rest.float")}</th>
              <th className="num">{t("rest.counted")}</th><th className="num">{t("rest.difference")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{shifts.data.map((s) => (
              <tr key={s.id}>
                <td data-label={t("fields.number")}><button type="button" className="link-button" style={{ whiteSpace: "nowrap" }} onClick={() => setResult(s)}>{s.number}</button></td><td data-label={t("rest.cashier")}>{s.cashier}</td>
                <td data-label={t("rest.businessDay")}>{formatDate(s.businessDay, me.calendar, i18n.language === "am")}</td>
                <td data-label={t("rest.hours")}>{clock(s.openedAt)}–{s.closedAt ? clock(s.closedAt) : ""}</td>
                <td data-label={t("rest.float")} className="num">{birr(s.openingFloat)}</td>
                <td data-label={t("rest.counted")} className="num">{s.countedCash == null ? "—" : birr(s.countedCash)}{s.remark && <div className="muted small cell-note">{s.remark}</div>}</td>
                <td data-label={t("rest.difference")} className="num"><Difference shift={s} /></td>
                <td data-label={t("fields.status")}><ObjectStatus tone={s.isOpen ? "positive" : "neutral"}>{t(s.isOpen ? "rest.shiftOpen" : "rest.shiftClosed")}</ObjectStatus>
                  {s.isOpen && (s.cashier === me.username || can(me, "restaurant.shifts.manage")) && <div className="cell-button"><button type="button" className="secondary" onClick={() => start(s)}>{t("rest.closeShift")}</button></div>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{shifts.isPending ? t("common.loading") : t("rest.noShifts")}</div>}
      </ListReport>
      <Dialog open={!!dialog} title={t(dialog === "open" ? "rest.openShift" : "rest.closeShift")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="shift" disabled={save.isPending}>{t("ui.confirm")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        {dialog && <form id="shift" className="dialog-form" onSubmit={onSubmit}>
          <label>{t(dialog === "open" ? "rest.float" : "rest.counted")}<input name="cash" type="number" inputMode="decimal" min="0" step="0.01" required /></label>
          <p className="muted small">{t(dialog === "open" ? "rest.floatHint" : "rest.countedHint")}</p>
          {dialog !== "open" && <label>{t("rest.note")}<input name="remark" maxLength={300} /></label>}
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>}
      </Dialog>
      <Dialog open={!!result} title={result?.number ?? ""} onClose={() => setResult(null)} footer={<button onClick={() => setResult(null)}>{t("common.close")}</button>}>
        {result && <ShiftFigures shift={result} />}
      </Dialog>
    </>
  );
}

function Difference({ shift: s }: { shift: ShiftDto }) {
  const { t } = useTranslation();
  if (s.difference == null) return <>—</>;
  if (s.difference === 0) return <ObjectStatus tone="positive">{t("rest.agrees")}</ObjectStatus>;
  return <ObjectStatus tone={s.difference < 0 ? "negative" : "critical"}>{t(s.difference < 0 ? "rest.cashShort" : "rest.cashOver", { amount: birr(Math.abs(s.difference)) })}</ObjectStatus>;
}

/** What a shift took per way of paying, and whether the drawer agreed. */
export function ShiftFigures({ shift: s }: { shift: ShiftDto }) {
  const { t } = useTranslation();
  const counting = s.isOpen && s.expectedCash == null;
  return (
    <>
      {counting ? <MessageStrip tone="information">{t("rest.countFirst")}</MessageStrip> : (
        <table className="table">
          <tbody>
            {s.money.map((m) => <tr key={m.method}><td>{t(`rest.method.${m.method}`)}</td><td className="num">{birr(m.amount)}</td></tr>)}
            <tr><td><strong>{t("rest.taken")}</strong></td><td className="num"><strong>{birr(s.money.reduce((n, m) => n + m.amount, 0))}</strong></td></tr>
            <tr><td>{t("rest.float")}</td><td className="num">{birr(s.openingFloat)}</td></tr>
            {s.expectedCash != null && <tr><td>{t("rest.expectedCash")}</td><td className="num">{birr(s.expectedCash)}</td></tr>}
            {s.countedCash != null && <tr><td>{t("rest.counted")}</td><td className="num">{birr(s.countedCash)}</td></tr>}
            {s.difference != null && <tr><td>{t("rest.difference")}</td><td className="num"><Difference shift={s} /></td></tr>}
          </tbody>
        </table>
      )}
      {s.invoices.length > 0 && <p>{t("rest.inBooks")} <span className="mono">{s.invoices.join(", ")}</span></p>}
    </>
  );
}
