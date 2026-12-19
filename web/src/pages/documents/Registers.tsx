import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { ethiopianMonthOf, formatDate, todayIso } from "../../lib/ethiopian";
import { can } from "../../lib/types";
import { ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { useChoices } from "./parts";
import { recipientName, REGISTERS, type OverdueLetter, type RegisterKind, type RegisterRow } from "./model";
import { DateField } from "../../app/DateField";

/** Open letters past their reply-by date, the longest overdue first, with a way to remind whoever has them. */
export function OverdueLetters() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const letters = useQuery({ queryKey: ["letters", "overdue", company?.id], enabled: !!company, queryFn: () => api<OverdueLetter[]>(`/api/letters/overdue?companyId=${company!.id}`) });
  const remind = useMutation({
    mutationFn: (id: string) => post(`/api/letters/incoming/${id}/remind`, {}),
    onSuccess: (_, id) => { void queryClient.invalidateQueries({ queryKey: ["letters"] }); void queryClient.invalidateQueries({ queryKey: ["letter", id] }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const rows = letters.data ?? [];
  return (
    <ListReport title={t("nav.overdueLetters")} tableTitle={t("nav.overdueLetters")} count={rows.length}
      messages={<>
        {letters.isError && <MessageStrip tone="negative">{letters.error.message}</MessageStrip>}
        {remind.isError && <MessageStrip tone="negative">{remind.error.message}</MessageStrip>}
      </>}>
      {rows.length ? <table className="table responsive">
        <thead><tr><th>{t("fields.number")}</th><th>{t("letters.sender")}</th><th>{t("letters.subject")}</th><th>{t("letters.with")}</th><th>{t("letters.replyBy")}</th><th>{t("letters.late")}</th><th /></tr></thead>
        <tbody>{rows.map((l) => (
          <tr key={l.id}>
            <td data-label={t("fields.number")} className="mono">{l.hidden ? l.number : <Link to="/letters/incoming/$id" params={{ id: l.id }}>{l.number}</Link>}</td>
            <td data-label={t("letters.sender")}>{l.senderName ?? "—"}</td>
            <td data-label={t("letters.subject")}>{l.hidden ? <span className="muted">{t("letters.hidden")}</span> : l.subject}
              {l.urgency !== "Normal" && <div className="small"><ObjectStatus tone="critical">{t(`letters.urgencies.${l.urgency}`)}</ObjectStatus></div>}</td>
            <td data-label={t("letters.with")}>{l.hidden ? "—" : recipientName(l.holder) ?? t("letters.office")}</td>
            <td data-label={t("letters.replyBy")}>{date(l.replyBy)}</td>
            <td data-label={t("letters.late")}><ObjectStatus tone="negative">{t("letters.daysLate", { count: l.daysLate })}</ObjectStatus></td>
            <td>{l.canRemind && <button type="button" className="secondary" disabled={remind.isPending} onClick={() => remind.mutate(l.id)}>{t("letters.do.remind")}</button>}
              {l.lastRemindedAt && <div className="muted small">{t("letters.reminded", { date: date(todayIso(new Date(l.lastRemindedAt))) })}</div>}</td>
          </tr>))}</tbody>
      </table> : <div className="empty">{letters.isPending ? t("common.loading") : t("letters.nothingOverdue")}</div>}
    </ListReport>
  );
}

/** A register for a period on paper, landscape, in the order of its numbers: the office prints it, the head signs it, and it is bound. */
export function RegisterPrint() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const search = useSearch({ strict: false }) as { kind?: RegisterKind; from?: string; to?: string };
  const month = ethiopianMonthOf(todayIso());
  const mayRead = (k: RegisterKind) => can(me, k === "Incoming" ? "documents.incoming.read" : "documents.outgoing.read");
  const kind = search.kind ?? REGISTERS.find(mayRead) ?? "Incoming";
  const [from, to] = [search.from || month.from, search.to || month.to];
  const set = (change: object) => void navigate({ to: "/print/letter-register", search: { kind, from, to, ...change }, replace: true });
  const register = useQuery({ queryKey: ["letters", "register", company?.id, kind, from, to], enabled: !!company,
    queryFn: () => api<RegisterRow[]>(`/api/letters/register?companyId=${company!.id}&kind=${kind}&from=${from}&to=${to}`) });
  const departments = useChoices(i18n.language === "am" && can(me, "documents.letters.work")).data?.departments;
  if (!company) return <p>{t("common.noCompany")}</p>;
  const amharic = i18n.language === "am";
  const date = (iso?: string | null) => (iso ? formatDate(iso, me.calendar, amharic) : "");
  // In Amharic a department goes by its Amharic name, when it has one.
  const named = (text?: string | null) => (amharic ? departments?.find((d) => d.name === text)?.nameAmharic : null) || text;
  const incoming = kind === "Incoming";
  const rows = register.data ?? [];
  const status = (r: RegisterRow) => t(`letters.${incoming ? "statuses" : "outStatuses"}.${r.status}`);
  return (
    <>
      <div className="no-print inline-fields register-choices">
        <Link className="back" to={incoming ? "/letters/incoming" : "/letters/outgoing"}>← {t(incoming ? "nav.incomingLetters" : "nav.outgoingLetters")}</Link>
        <label>{t("letters.registerBook")}<select value={kind} onChange={(e) => set({ kind: e.target.value })}>
          {REGISTERS.filter(mayRead).map((k) => <option key={k} value={k}>{t(`letters.registers.${k}`)}</option>)}</select></label>
        <label>{t("periods.from")}<DateField value={from} max={to} onChange={(e) => e.target.value && set({ from: e.target.value })} /></label>
        <label>{t("periods.to")}<DateField value={to} min={from} onChange={(e) => e.target.value && set({ to: e.target.value })} /></label>
        <button onClick={() => window.print()} disabled={!rows.length}>{t("me.print")}</button>
      </div>
      {register.isError && <MessageStrip tone="negative">{register.error.message}</MessageStrip>}
      <article className="receipt voucher register-sheet">
        <header>
          <div><strong>{company.name}</strong> · {t("letters.officeName")}</div>
          <h2>{t(`letters.registers.${kind}`)}</h2>
          <div className="muted small">{formatDate(from, "Both", amharic)} – {formatDate(to, "Both", amharic)} · {t("letters.entries", { count: rows.length })}</div>
        </header>
        {rows.length ? <div className="table-scroll"><table className="table">
          <thead><tr><th>{t("fields.number")}</th><th>{t(incoming ? "letters.receivedOn" : "letters.date")}</th>
            {incoming ? <><th>{t("letters.sender")}</th><th>{t("letters.theirLetter")}</th></> : <th>{t("letters.to")}</th>}
            <th>{t("letters.subject")}</th><th>{t("letters.enclosures")}</th><th>{t(incoming ? "letters.dispatchedTo" : "letters.signer")}</th>
            <th>{t(incoming ? "letters.closedOn" : "letters.sent")}</th>{kind === "Letters" && <th>{t("letters.receivedBy")}</th>}<th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.id}>
              <td className="mono">{r.number}</td><td>{date(r.date)}</td>
              <td>{r.hidden ? t("letters.hidden") : kind === "Memos" ? r.party?.split(", ").map(named).join(", ") : r.party}</td>
              {incoming && <td>{r.reference}{r.letterDate && <div className="small">{date(r.letterDate)}</div>}</td>}
              <td>{r.subject}</td><td>{r.enclosures || ""}</td>
              <td>{incoming ? named(r.person) : r.person}{incoming && r.sentOn && <div className="small">{date(r.sentOn)}</div>}</td>
              <td>{date(incoming ? r.doneOn : r.sentOn)}{!incoming && r.sentOn && r.channel && <div className="small">{t(`letters.channels.${r.channel}`)}</div>}</td>
              {kind === "Letters" && <td>{r.receivedBy}{r.doneOn && <div className="small">{date(r.doneOn)}</div>}</td>}
              <td>{status(r)}</td>
            </tr>))}</tbody>
        </table></div> : <p className="muted">{register.isPending ? t("common.loading") : t("letters.none")}</p>}
        <div className="register-sign"><div className="line" />{t("letters.officeHead")}</div>
      </article>
    </>
  );
}
