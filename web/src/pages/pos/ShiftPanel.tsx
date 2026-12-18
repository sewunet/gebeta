import { useState, type FormEvent } from "react";
import { useMutation, useQueryClient, type UseQueryResult } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { post } from "../../lib/api";
import type { OutletDto, ShiftDto } from "../../lib/types";
import { MessageStrip } from "../../ui/fiori";
import { birr, clock } from "../restaurant/outlet";
import { ShiftFigures } from "../restaurant/Shifts";
import { NOTES, amountText, counted } from "./pos";

/** The cashier's drawer: opened with the change in it, and counted note by note at the end. */
export function ShiftPanel({ outlet, shifts, shift }: { outlet: OutletDto; shifts: UseQueryResult<ShiftDto[]>; shift?: ShiftDto }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [pieces, setPieces] = useState<Record<number, string>>({});
  const [coins, setCoins] = useState("");
  const [remark, setRemark] = useState("");
  const [closing, setClosing] = useState(false);
  const [closed, setClosed] = useState<ShiftDto | null>(null);
  const cash = counted(pieces, coins);
  const clear = () => { setPieces({}); setCoins(""); setRemark(""); setClosing(false); };
  const save = useMutation({
    mutationFn: () => shift ? post<ShiftDto>(`/api/restaurant/shifts/${shift.id}/close`, { countedCash: cash, remark: remark || null }) : post<ShiftDto>("/api/restaurant/shifts", { outletId: outlet.id, openingFloat: cash }),
    onSuccess: (s) => { setClosed(s.isOpen ? null : s); clear(); return queryClient.invalidateQueries({ queryKey: ["shifts"] }); },
  });
  const onSubmit = (e: FormEvent) => { e.preventDefault(); if (!save.isPending) save.mutate(); };
  if (shifts.isError) return <MessageStrip tone="negative">{shifts.error.message}</MessageStrip>;
  if (!shifts.data) return <p className="screen-empty">{t("common.loading")}</p>;
  if (closed) return <section className="pos-card"><h2>{t("rest.shiftClosed")} · {closed.number}</h2><ShiftFigures shift={closed} /><button type="button" onClick={() => setClosed(null)}>{t("rest.done")}</button></section>;
  const others = shifts.data.filter((s) => s.isOpen && s.id !== shift?.id);
  return (
    <section className="pos-card">
      <h2>{shift ? `${t("pos.myShift")} · ${shift.number}` : t("rest.openShift")}</h2>
      {shift && <p className="muted">{t("pos.openSince", { time: clock(shift.openedAt) })} · {t("rest.float")} {birr(shift.openingFloat)}</p>}
      {others.length > 0 && <p className="muted">{t("pos.alsoOpen", { names: others.map((s) => s.cashier).join(", ") })}</p>}
      {shift && !closing ? <button type="button" onClick={() => { save.reset(); setClosing(true); }}>{t("pos.countAndClose")}</button> : (
        <form className="pos-count" onSubmit={onSubmit}>
          <p>{t(shift ? "rest.countedHint" : "rest.floatHint")}</p>
          <fieldset disabled={save.isPending}><legend className="sr-only">{t("rest.counted")}</legend>
            {NOTES.map((n) => <label key={n}><span>{n} {t("rest.birr")}</span><span aria-hidden="true">×</span><input inputMode="numeric" autoComplete="off" value={pieces[n] ?? ""} placeholder="0"
              onChange={(e) => { if (/^\d{0,5}$/.test(e.target.value)) setPieces({ ...pieces, [n]: e.target.value }); }} /><output>{birr(n * (Number(pieces[n]) || 0))}</output></label>)}
            <label><span>{t("pos.coins")}</span><span /><input inputMode="decimal" autoComplete="off" value={coins} placeholder="0.00" onChange={(e) => { const v = amountText(e.target.value); if (v !== undefined) setCoins(v); }} /><output>{birr(Number(coins) || 0)}</output></label>
          </fieldset>
          <p className="pos-sum"><span>{t(shift ? "rest.counted" : "rest.float")}</span><strong>{birr(cash)}</strong></p>
          {shift && <label className="pos-remark">{t("rest.note")}<input maxLength={300} value={remark} onChange={(e) => setRemark(e.target.value)} /></label>}
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
          <div className="pos-actions">{shift && <button type="button" className="secondary" disabled={save.isPending} onClick={clear}>{t("common.back")}</button>}
            <button type="submit" disabled={save.isPending || (!!shift && cash === 0 && !Object.values(pieces).some((x) => x !== "") && coins === "")}>{t(shift ? "rest.closeShift" : "rest.openShift")}</button></div>
        </form>)}
    </section>
  );
}
