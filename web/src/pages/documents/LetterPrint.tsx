import { Link, useParams } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { formatDate } from "../../lib/ethiopian";
import { MessageStrip, PageLoading } from "../../ui/fiori";
import { paragraphs, recipientName, type Outgoing, type Recipient } from "./model";
import { useChoices } from "./parts";
import { Qr } from "../../ui/Qr";
import { publicAddress } from "../../lib/publicAddress";

/** The letter on paper, in its own language whatever the reader's: printed once it has its number, then signed and stamped. Before that it carries a watermark. */
export function LetterPrint() {
  const { id } = useParams({ strict: false }) as { id: string };
  const { t, i18n } = useTranslation();
  const { company } = useSession();
  const letter = useQuery({ queryKey: ["outgoing-letter", id], queryFn: () => api<Outgoing>(`/api/letters/outgoing/${id}`) });
  const departments = useChoices(true).data?.departments;
  const site = useQuery({ queryKey: ["letter-check-address"], queryFn: () => api<{ site?: string | null; institutionPart?: string }>("/api/letters/check-address"), staleTime: Infinity });
  if (letter.isPending) return <PageLoading />;
  if (letter.isError) return <MessageStrip tone="negative">{letter.error.message}</MessageStrip>;
  const l = letter.data;
  const check = l.checkCode && site.isSuccess ? publicAddress(site.data.site ?? window.location.origin, "v", l.checkCode, site.data.institutionPart?.replace(/\/$/, "")) : null;
  const amharic = l.language === "Amharic";
  const p = i18n.getFixedT(amharic ? "am" : "en");
  // A department goes by its Amharic name in an Amharic letter, when it has one.
  const named = (r: Recipient) => (amharic && departments?.find((d) => d.id === r.departmentId)?.nameAmharic) || recipientName(r);
  const watermark = l.status === "Cancelled" ? p("voucher.cancelled") : l.number ? null : p("voucher.draft");
  const copies = [...(l.outsideCopies?.split("\n").map((c) => c.trim()).filter(Boolean) ?? []), ...l.copies.map(named)];
  return (
    <>
      <div className="no-print inline-fields">
        <Link className="back" to="/letters/outgoing/$id" params={{ id }}>← {l.number ?? l.subject}</Link>
        <button onClick={() => window.print()}>{t("me.print")}</button>
      </div>
      <article className="receipt voucher letter-sheet" lang={amharic ? "am" : "en"}>
        {watermark && <div className="watermark" aria-hidden>{watermark}</div>}
        <header>
          <div><strong>{company?.name}</strong></div>
          <div className="muted small">{p("fields.tin")} <span className="mono">{company?.tin}</span></div>
          {l.kind === "Memo" && <h2>{p("letters.outKinds.Memo")}</h2>}
        </header>
        <div className="letter-ref">
          <div>{p("letters.ref")} <strong className="mono">{l.number ?? "________"}</strong></div>
          <div>{p("letters.date")}: {l.letterDate ? formatDate(l.letterDate, "Both", amharic) : "________"}</div>
        </div>
        <div className="letter-to">{p("letters.to")}: <strong>{l.kind === "Letter" ? l.toName : l.to.map(named).join(", ")}</strong>{l.toAddress && `\n${l.toAddress}`}</div>
        {l.kind === "Memo" && l.fromDepartmentName && <div>{p("letters.from")}: <strong>{named({ departmentId: l.fromDepartmentId, departmentName: l.fromDepartmentName })}</strong></div>}
        <p className="letter-subject">{p("letters.subject")}: {l.subject}</p>
        <div className="letter-body">{paragraphs(l.body).map((text, i) => <p key={i}>{text}</p>)}</div>
        <div className="letter-sign"><div className="line" /><strong>{l.signer.name}</strong>{l.signerTitle && <div>{l.signerTitle}</div>}</div>
        {l.enclosures > 0 && <p className="small">{p("letters.enclosures")}: {l.enclosures}</p>}
        {copies.length > 0 && <div className="letter-copies"><strong>{p("letters.cc")}</strong><ul>{copies.map((c, i) => <li key={i}>{c}</li>)}</ul></div>}
        {check && <div className="letter-check"><Qr text={check} /><div className="small">{p("check.scan")}<br />{check}</div></div>}
      </article>
    </>
  );
}
