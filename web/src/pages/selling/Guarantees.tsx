import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { rightsOn, type SalesGuaranteeDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { AmendmentNotes, FormModeNote } from "../../app/Lifecycle";

const TONE: Record<string, Tone> = { Active: "positive", Expired: "negative", Returned: "neutral", Forfeited: "negative", Cancelled: "neutral" };

/** Bid bonds and performance guarantees given to buyers: what is out, with whom, until when; extended, returned or forfeited. */
export function SalesGuarantees() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const may = rightsOn(me, "selling.guarantees");
  const [state, setState] = useState("open");
  const [current, setCurrent] = useState<SalesGuaranteeDto | null>(null);
  const [action, setAction] = useState<"extend" | "return" | "forfeit" | "cancel" | null>(null);
  // A guarantee recorded in error is cancelled, then amended: recorded again under a new number that shows the one it replaces.
  const [amending, setAmending] = useState<SalesGuaranteeDto | null>(null);
  const list = useQuery({ queryKey: ["sales-guarantees", company?.id], queryFn: () => api<SalesGuaranteeDto[]>(`/api/selling/guarantees?companyId=${company!.id}`), enabled: !!company });
  const act = useMutation({ mutationFn: (body: object) => post<SalesGuaranteeDto>(`/api/selling/guarantees/${current!.id}/${action}`, body),
    onSuccess: () => { setAction(null); setCurrent(null); void queryClient.invalidateQueries({ queryKey: ["sales-guarantees"] }); void queryClient.invalidateQueries({ queryKey: ["quotation"] }); } });
  const amend = useMutation({ mutationFn: (body: object) => post<SalesGuaranteeDto>("/api/selling/guarantees", body),
    onSuccess: () => { setAmending(null); void queryClient.invalidateQueries({ queryKey: ["sales-guarantees"] }); void queryClient.invalidateQueries({ queryKey: ["quotation"] }); } });
  const rows = useMemo(() => (list.data ?? []).filter((g) => state === "" || (state === "open" ? g.state === "Active" || g.state === "Expired" : g.state === state)), [list.data, state]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const out = (list.data ?? []).filter((g) => g.state === "Active" || g.state === "Expired");

  return (
    <>
      <ListReport title={t("nav.salesGuarantees")}
        filters={<FilterBar><FilterField label={t("fields.status")}><select value={state} onChange={(e) => setState(e.target.value)}>
          <option value="open">{t("bg.withBuyer")}</option><option value="">{t("ui.all")}</option>
          {["Returned", "Forfeited", "Cancelled"].map((s) => <option key={s} value={s}>{t(`bg.states.${s}`)}</option>)}</select></FilterField></FilterBar>}
        messages={out.length > 0 && <div className="kpis kpis-gap">
          <div className="kpi"><div className="kpi-label">{t("bg.outstanding")}</div><div className="kpi-value">{formatMoney(out.reduce((a, g) => a + g.amount, 0))}</div></div>
          <div className="kpi"><div className="kpi-label">{t("bg.expiringSoon")}</div><div className={`kpi-value${out.some((g) => g.daysToExpiry < 0) ? " negative" : ""}`}>{out.filter((g) => g.daysToExpiry <= 14).length}</div></div>
        </div>}
        tableTitle={t("nav.salesGuarantees")} count={rows.length}>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("bg.kind")}</th><th>{t("bg.beneficiary")}</th><th>{t("bg.issuer")}</th><th className="num">{t("cash.amount")}</th>
              <th>{t("bg.expiryDate")}</th><th>{t("bg.bid")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{rows.map((g) => (
              <tr key={g.id}>
                <td data-label={t("fields.number")} className="mono">{g.number}
                  <AmendmentNotes doc={g} link={(_, number) => <span className="mono">{number}</span>} /></td>
                <td data-label={t("bg.kind")}>{t(`bg.kinds.${g.kind}`)}<div className="muted small">{t(`bg.forms.${g.form}`)}</div></td>
                <td data-label={t("bg.beneficiary")}>{g.beneficiary}</td>
                <td data-label={t("bg.issuer")}>{g.issuer}{g.reference && <div className="muted small">{g.reference}</div>}</td>
                <td data-label={t("cash.amount")} className="num">{formatMoney(g.amount)}</td>
                <td data-label={t("bg.expiryDate")}>{date(g.expiryDate)}{(g.state === "Active" || g.state === "Expired") &&
                  <div className={`small ${g.daysToExpiry <= 14 ? "negative-text" : "muted"}`}>{g.daysToExpiry < 0 ? t("bg.daysAgo", { count: -g.daysToExpiry }) : t("bg.daysLeft", { count: g.daysToExpiry })}</div>}</td>
                <td data-label={t("bg.bid")} className="mono small">{g.quotationNumber ?? "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[g.state] ?? "neutral"}>{t(`bg.states.${g.state}`)}</ObjectStatus>{g.settledOn && <div className="muted small">{date(g.settledOn)}</div>}</td>
                <td>{may.edit && (g.state === "Active" || g.state === "Expired") && <span className="toolbar">
                  {(["extend", "return", "forfeit", "cancel"] as const).map((a) => <button key={a} type="button" className="link-button" onClick={() => { act.reset(); setCurrent(g); setAction(a); }}>{t(`bg.actions.${a}`)}</button>)}
                </span>}
                {may.create && g.state === "Cancelled" && !g.amendedById &&
                  <button type="button" className="link-button" title={t("lifecycle.amendHint")} onClick={() => { amend.reset(); setAmending(g); }}>{t("lifecycle.amend")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("bg.none")}</div>}
      </ListReport>

      <Dialog open={!!action && !!current} title={action ? `${t(`bg.actions.${action}`)} · ${current?.number}` : ""} onClose={() => setAction(null)}
        footer={<><button type="submit" form="bg-act" disabled={act.isPending}>{action && t(`bg.actions.${action}`)}</button><button className="secondary" onClick={() => setAction(null)}>{t("common.cancel")}</button></>}>
        <form id="bg-act" className="dialog-form" onSubmit={(e) => { e.preventDefault(); const f = new FormData(e.currentTarget); act.mutate({ date: f.get("date") || null, remark: f.get("remark") || null }); }}>
          {action === "cancel" ? <p>{t("bg.cancelHint")}</p>
            : <label>{action === "extend" ? t("bg.newExpiry") : t("attendance.date")}<DateField name="date" required={action === "extend"} defaultValue={action === "extend" ? "" : todayIso()} /></label>}
          {action !== "extend" && action !== "cancel" && <label>{action === "forfeit" ? t("bg.forfeitReason") : t("acc.remark")}{action === "forfeit" && <span className="required" aria-hidden>*</span>}
            <textarea name="remark" rows={2} maxLength={500} required={action === "forfeit"} /></label>}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={!!amending} title={amending ? t("lifecycle.amendTitle", { number: amending.number ?? "" }) : ""} onClose={() => setAmending(null)}
        footer={<><button type="submit" form="bg-amend" disabled={amend.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setAmending(null)}>{t("common.cancel")}</button></>}>
        {amending && <form id="bg-amend" className="dialog-form" key={amending.id} onSubmit={(e) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          amend.mutate({ companyId: company.id, kind: f.get("kind"), form: f.get("form"), quotationId: amending.quotationId ?? null, beneficiary: f.get("beneficiary"),
            amount: Number(f.get("amount")), issuer: f.get("issuer"), reference: f.get("reference") || null, issueDate: f.get("issueDate"), expiryDate: f.get("expiryDate"),
            remark: f.get("remark") || null, amendedFromId: amending.id });
        }}>
          <FormModeNote mode="amend" number={amending.number} />
          <label>{t("bg.kind")}<select name="kind" defaultValue={amending.kind}>{["BidBond", "Performance", "AdvancePayment"].map((k) => <option key={k} value={k}>{t(`bg.kinds.${k}`)}</option>)}</select></label>
          <label>{t("bg.form")}<select name="form" defaultValue={amending.form}>{["Cpo", "BankGuarantee", "InsuranceBond", "Cash"].map((k) => <option key={k} value={k}>{t(`bg.forms.${k}`)}</option>)}</select></label>
          <label>{t("bg.beneficiary")}<span className="required" aria-hidden>*</span><input name="beneficiary" maxLength={200} required defaultValue={amending.beneficiary} /></label>
          <label>{t("cash.amount")}<span className="required" aria-hidden>*</span><input type="number" name="amount" min={0.01} step="0.01" required defaultValue={amending.amount} /></label>
          <label>{t("bg.issuer")}<span className="required" aria-hidden>*</span><input name="issuer" maxLength={140} required defaultValue={amending.issuer} /></label>
          <label>{t("bg.reference")}<input name="reference" maxLength={60} defaultValue={amending.reference ?? ""} /></label>
          <label>{t("bg.issueDate")}<DateField name="issueDate" required defaultValue={amending.issueDate} /></label>
          <label>{t("bg.expiryDate")}<span className="required" aria-hidden>*</span><DateField name="expiryDate" required defaultValue={amending.expiryDate} /></label>
          <label>{t("acc.remark")}<input name="remark" maxLength={500} defaultValue={amending.remark ?? ""} /></label>
          {amend.isError && <MessageStrip tone="negative">{amend.error.message}</MessageStrip>}
        </form>}
      </Dialog>
    </>
  );
}
