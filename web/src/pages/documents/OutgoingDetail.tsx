import { Link, useParams } from "@tanstack/react-router";
import { useEffect, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Attachments } from "../../app/attachments";
import { useSession } from "../../app/context";
import { History } from "../../app/history";
import { FileViewer } from "../../app/FileViewer";
import { api, post } from "../../lib/api";
import { formatDate, todayIso } from "../../lib/ethiopian";
import { can } from "../../lib/types";
import { Dialog, Fields, MessageStrip, ObjectPage, ObjectStatus } from "../../ui/fiori";
import { addressee, CHANNELS, OUTGOING_TONE, paragraphs, recipientName, stepsOf, type Outgoing, type OutgoingStep, type Signature, type Stamp } from "./model";
import { Movements } from "./parts";
import { passwordFresh } from "./seal";
import { DateField } from "../../app/DateField";

/** Told by "Where it has been" already, so History is left with the changes of the text. */
const SHOWN_AS_MOVEMENTS = ["Status", "WaitingForId", "ApprovedAt", "movements", "shownTo", "sentToUsers", "sentToDepartments", "SentOn", "DeliveredOn", "ReceivedBy", "Channel", "Number", "LetterDate", "SignedAt", "SignatureFileId",
  "StampId", "StampName", "PdfFileId", "PdfSha256", "CheckCode"];

/** The steps done at once, without asking anything. */
const AT_ONCE: OutgoingStep[] = ["submit", "take-back"];

/** A letter or memo the company writes: its text, its round of approvals, and the steps the reader may take. */
export function OutgoingDetail() {
  const { id } = useParams({ strict: false }) as { id: string };
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const [step, setStep] = useState<OutgoingStep | null>(null);
  // Back from typing the password: the letter as it was, with the note written before.
  const [returned] = useState(() => new URLSearchParams(window.location.search).has("sign"));
  const noteKey = `gebeta.letter.note.${id}`;
  const [viewing, setViewing] = useState(false);
  const [paper, setPaper] = useState(false);
  const letter = useQuery({ queryKey: ["outgoing-letter", id], queryFn: () => api<Outgoing>(`/api/letters/outgoing/${id}`) });
  const asked = letter.data?.actions;
  const signature = useQuery({ queryKey: ["my-signature"], queryFn: () => api<Signature>("/api/letters/signature"), enabled: !!asked?.sign });
  const stamps = useQuery({ queryKey: ["stamps", letter.data?.companyId], queryFn: () => api<Stamp[]>(`/api/letters/stamps?companyId=${letter.data!.companyId}`), enabled: !!asked?.finalise });
  useEffect(() => { if (returned && asked?.sign) setStep("approve"); }, [returned, asked?.sign]);
  const act = useMutation({
    mutationFn: ({ step: s, body }: { step: OutgoingStep; body: object }) => post<Outgoing>(`/api/letters/outgoing/${id}/${s}`, body),
    onSuccess: (l) => {
      setStep(null);
      sessionStorage.removeItem(noteKey);
      if (returned) window.history.replaceState(window.history.state, "", window.location.pathname);
      queryClient.setQueryData(["outgoing-letter", id], l);
      for (const key of [["outgoing"], ["my-outgoing"], ["letter-answers"], ["history", id], ["stamps"]]) void queryClient.invalidateQueries({ queryKey: key });
    },
  });
  if (letter.isPending) return <p className="muted">{t("common.loading")}</p>;
  if (letter.isError) return <MessageStrip tone="negative">{letter.error.message}</MessageStrip>;
  const l = letter.data;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const steps = stepsOf(l.actions);
  const start = (s: OutgoingStep) => { act.reset(); if (AT_ONCE.includes(s)) act.mutate({ step: s, body: {} }); else setStep(s); };
  const signing = step === "approve" && l.actions.sign && !!signature.data?.exists && !paper;
  const onSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    if (signing) {
      sessionStorage.setItem(noteKey, String(f.get("note") ?? ""));
      if (!(await passwordFresh(`/letters/outgoing/${id}?sign=1`))) return;
    }
    act.mutate({ step: signing ? "sign" : step!, body: { note: f.get("note") || null, channel: f.get("channel") || null, on: f.get("on") || null, stampId: f.get("stampId") || null, onPaper: f.get("onPaper") === "on" } });
  };
  const register = can(me, "documents.outgoing.read");
  const star = <span className="required" aria-hidden>*</span>;
  const mine = l.actions.correct;
  const filed = l.status === "Approved" || l.status === "Numbered" || l.status === "Dispatched" || (l.status === "Cancelled" && !!l.number);

  return (
    <>
      <ObjectPage title={l.subject} tab={l.number ?? t("letters.noNumber")} subtitle={`${t(`letters.outKinds.${l.kind}`)} · ${l.number ?? t("letters.noNumber")} · ${addressee(l)}`}
        breadcrumb={register ? <Link to="/letters/outgoing">{t("nav.outgoingLetters")}</Link> : <Link to="/me/writing">{t("nav.myWriting")}</Link>}
        status={<>
          <ObjectStatus tone={OUTGOING_TONE[l.status]}>{t(`letters.outStatuses.${l.status}`)}</ObjectStatus>{" "}
          {l.urgency !== "Normal" && <ObjectStatus tone="critical">{t(`letters.urgencies.${l.urgency}`)}</ObjectStatus>}{" "}
          {l.confidential && <ObjectStatus tone="negative">{t("letters.confidential")}</ObjectStatus>}
        </>}
        kpis={[
          ...(l.waitingFor ? [{ label: t("letters.waitingFor"), value: l.waitingFor }] : []),
          { label: t("letters.date"), value: l.letterDate ? date(l.letterDate) : "—" },
          ...(l.status === "Dispatched" && l.kind === "Letter" ? [{ label: t("letters.receivedBy"), value: l.receivedBy ? `${l.receivedBy}, ${date(l.deliveredOn!)}` : t("letters.notDelivered") }] : []),
        ]}
        actions={<>
          {steps.map((s, i) => <button key={s} className={i === 0 && s !== "cancel" ? "" : "secondary"} disabled={act.isPending} onClick={() => start(s)}>{t(`letters.outDo.${s}`)}</button>)}
          {mine && <Link className="button secondary" to="/letters/outgoing/$id/edit" params={{ id }}>{t("letters.do.correct")}</Link>}
          {l.hasPdf ? <button className="secondary" onClick={() => setViewing(true)}>{t("letters.downloadPdf")}</button>
            : <Link className="button secondary" to="/print/letter/$id" params={{ id }}>{t("me.print")}</Link>}
        </>}
        messages={<>
          {act.isError && !step && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
          {l.actions.finalise ? <MessageStrip tone="information">{t("letters.finaliseFirst")}</MessageStrip>
            : l.actions.dispatch && l.kind === "Letter" && !l.stampName && <MessageStrip tone="information">{t(l.hasPdf ? "letters.stampFirst" : "letters.signFirst")}</MessageStrip>}
        </>}
        sections={[
          { id: "letter", title: t("letters.letter"), content: <>
            <Fields items={[
              { label: t("letters.to"), value: addressee(l) }, { label: t("letters.address"), value: l.toAddress, hidden: !l.toAddress },
              { label: t("letters.fromDepartment"), value: l.fromDepartmentName, hidden: !l.fromDepartmentName }, { label: t("letters.writtenBy"), value: l.writtenByName },
              { label: t("letters.reviewers"), value: l.reviewers.map((r) => r.name).join(", "), hidden: !l.reviewers.length },
              { label: t("letters.signer"), value: [l.signer.name, l.signerTitle].filter(Boolean).join(", ") },
              { label: t("letters.signed"), value: l.signedAt && date(l.signedAt.slice(0, 10)), hidden: !l.signedAt }, { label: t("letters.stamp"), value: l.stampName, hidden: !l.stampName }, { label: t("letters.enclosures"), value: l.enclosures },
              { label: t("letters.insideCopies"), value: l.copies.map(recipientName).join(", "), hidden: !l.copies.length },
              { label: t("letters.outsideCopies"), value: l.outsideCopies?.split("\n").filter(Boolean).join("; "), hidden: !l.outsideCopies },
              { label: t("letters.sentBy"), value: l.channel && t(`letters.channels.${l.channel}`), hidden: !l.channel },
              { label: t("letters.inReplyTo"), value: l.inReplyToId && <Link to="/letters/incoming/$id" params={{ id: l.inReplyToId }}>{l.inReplyToNumber}</Link>, hidden: !l.inReplyToId }]} />
            <div className="letter-view" lang={l.language === "Amharic" ? "am" : "en"}>{paragraphs(l.body).map((p, i) => <p key={i}>{p}</p>)}</div>
          </> },
          { id: "files", title: t("letters.files"), content: <Attachments key={l.status} id={l.id} readOnly={!(mine || (filed && can(me, "documents.outgoing.edit")))} />, hidden: !can(me, "core.attachments.read") },
          { id: "movements", title: t("letters.movements"), content: <Movements movements={l.movements} /> },
          { id: "history", title: t("history.title"), content: <History id={l.id} entityType="OutgoingLetter" skip={SHOWN_AS_MOVEMENTS} />, hidden: !can(me, "core.history.read") },
        ]} />
      {viewing && l.number && <FileViewer path={`/api/letters/outgoing/${id}/pdf`} name={`${l.number.replaceAll("/", "-")}.pdf`} type="application/pdf" onClose={() => setViewing(false)} />}
      <Dialog open={!!step} title={step ? `${t(`letters.outDo.${step}`)} · ${l.number ?? l.subject}` : ""} onClose={() => setStep(null)}
        footer={<><button type="submit" form="outgoing-step" disabled={act.isPending || (step === "finalise" && !stamps.data)}>{step && t(signing ? "letters.outDo.sign" : `letters.outDo.${step}`)}</button>
          <button className="secondary" onClick={() => setStep(null)}>{t("common.close")}</button></>}>
        {step && <form id="outgoing-step" key={step} className="dialog-form" onSubmit={(e) => void onSubmit(e)}>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
          {step === "approve" && l.actions.sign && signature.data && (signature.data.exists ? <fieldset className="choices"><legend>{t("letters.howSign")}</legend>
            <label className="check"><input type="radio" name="how" checked={!paper} onChange={() => setPaper(false)} /> {t("letters.signHere")}</label>
            <label className="check"><input type="radio" name="how" checked={paper} onChange={() => setPaper(true)} /> {t("letters.signPaper")}</label>
            {!paper && <p className="muted small">{t("letters.signPassword")}</p>}</fieldset>
            : <MessageStrip tone="information">{t("letters.signNone")} <Link to="/me/signature">{t("nav.mySignature")}</Link></MessageStrip>)}
          {step === "finalise" && <><p>{t("letters.finaliseHint")}</p>
            {stamps.isError && <MessageStrip tone="negative">{stamps.error.message}</MessageStrip>}
            {stamps.data && <label>{t("letters.stamp")}<select name="stampId" defaultValue={stamps.data.find((s) => s.isActive)?.id ?? ""}>
              {stamps.data.filter((s) => s.isActive).map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}<option value="">{t("letters.stampPaper")}</option></select></label>}</>}
          {step === "number" && <p>{t("letters.numberHint")}</p>}
          {step === "dispatch" && l.kind === "Letter" && <label>{t("letters.sentBy")}{star}<select name="channel" required defaultValue="Hand">
            {CHANNELS.map((c) => <option key={c} value={c}>{t(`letters.channels.${c}`)}</option>)}</select></label>}
          {step === "dispatch" && l.kind === "Letter" && !l.stampName && <label className="check"><input type="checkbox" name="onPaper" required /> {t(l.hasPdf ? "letters.paperStamped" : "letters.paperDone")}</label>}
          {step === "deliver" && <>
            <label>{t("letters.receivedBy")}{star}<input name="note" required maxLength={140} autoFocus /></label>
            <label>{t("letters.deliveryDay")}{star}<DateField name="on" required min={l.sentOn ?? undefined} max={todayIso()} defaultValue={todayIso()} /></label>
          </>}
          {(step === "send-back" || step === "cancel") && <label>{t(step === "cancel" ? "letters.ask.cancel" : "letters.askChange")}{star}<textarea name="note" rows={3} maxLength={1000} required autoFocus /></label>}
          {(step === "approve" || step === "dispatch") && <label>{t("letters.note")}<textarea name="note" rows={3} maxLength={1000} defaultValue={step === "approve" && returned ? sessionStorage.getItem(noteKey) ?? "" : ""} /></label>}
        </form>}
      </Dialog>
    </>
  );
}
