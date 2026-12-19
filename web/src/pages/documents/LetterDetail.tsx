import { Link, useParams } from "@tanstack/react-router";
import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Attachments } from "../../app/attachments";
import { useSession } from "../../app/context";
import { History } from "../../app/history";
import { api, post, put } from "../../lib/api";
import { formatDate } from "../../lib/ethiopian";
import { can } from "../../lib/types";
import { Dialog, Fields, MessageStrip, ObjectPage, ObjectStatus } from "../../ui/fiori";
import { letterOf, recipientName, STATUS_TONE, toRecipient, type Letter, type OutgoingRow } from "./model";
import { LetterFields, Movements, OutgoingTable, Picker, RecipientOptions, useChoiceName, useChoices } from "./parts";
import { DateField } from "../../app/DateField";

type Step = "correct" | "dispatch" | "forward" | "return" | "close" | "reopen" | "cancel";

/** What "Where it has been" already tells, so History is left with the corrections. */
const SHOWN_AS_MOVEMENTS = ["Status", "HolderUserId", "HolderUserName", "HolderDepartmentId", "HolderDepartmentName", "movements", "sentToUsers", "sentToDepartments"];

/** One letter: what the office wrote down, its scans, where it has been, and the steps the reader may take. */
export function LetterDetail() {
  const { id } = useParams({ strict: false }) as { id: string };
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const [step, setStep] = useState<Step | null>(null);
  const letter = useQuery({ queryKey: ["letter", id], queryFn: () => api<Letter>(`/api/letters/incoming/${id}`) });
  const choices = useChoices(step === "dispatch" || step === "forward");
  const choiceName = useChoiceName(choices.data);
  const [copies, setCopies] = useState<string[]>([]);
  const answers = useQuery({ queryKey: ["letter-answers", id], queryFn: () => api<OutgoingRow[]>(`/api/letters/incoming/${id}/answers`) });
  const act = useMutation({
    mutationFn: ({ step: s, body }: { step: Step | "accept" | "remind"; body: object }) =>
      s === "correct" ? put<Letter>(`/api/letters/incoming/${id}`, body) : post<Letter>(`/api/letters/incoming/${id}/${s}`, body),
    onSuccess: (l) => {
      setStep(null);
      queryClient.setQueryData(["letter", id], l);
      for (const key of [["letters"], ["my-letters"], ["history", id]]) void queryClient.invalidateQueries({ queryKey: key });
    },
  });
  if (letter.isPending) return <p className="muted">{t("common.loading")}</p>;
  if (letter.isError) return <MessageStrip tone="negative">{letter.error.message}</MessageStrip>;
  const l = letter.data;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const open = (s: Step) => { act.reset(); setCopies([]); setStep(s); };
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    if (step === "correct") act.mutate({ step, body: letterOf(f) });
    else if (step) act.mutate({ step, body: { note: f.get("note") || null, to: toRecipient(String(f.get("to") ?? "")), replyBy: f.get("replyBy") || null,
      copies: f.getAll("copies").map((c) => toRecipient(String(c))).filter(Boolean) } });
  };
  const sending = step === "dispatch" || step === "forward";
  const register = can(me, "documents.incoming.read");

  return (
    <>
      <ObjectPage title={l.subject} tab={l.number} subtitle={`${l.number} · ${l.senderName}`}
        breadcrumb={register ? <Link to="/letters/incoming">{t("nav.incomingLetters")}</Link> : <Link to="/me/letters">{t("nav.myLetters")}</Link>}
        status={<>
          <ObjectStatus tone={STATUS_TONE[l.status]}>{t(`letters.statuses.${l.status}`)}</ObjectStatus>{" "}
          {l.isOverdue && <ObjectStatus tone="negative">{t("letters.overdue")}</ObjectStatus>}{" "}
          {l.confidential && <ObjectStatus tone="negative">{t("letters.confidential")}</ObjectStatus>}
        </>}
        kpis={[{ label: t("letters.with"), value: recipientName(l.holder) ?? t("letters.office") }, { label: t("letters.receivedOn"), value: date(l.receivedOn) },
          { label: t("letters.replyBy"), value: l.replyBy ? date(l.replyBy) : "—", tone: l.isOverdue ? "negative" : undefined }]}
        actions={<>
          {l.actions.accept && <button disabled={act.isPending} onClick={() => act.mutate({ step: "accept", body: {} })}>{t("letters.do.accept")}</button>}
          {l.actions.close && <button className={l.status === "Registered" ? "secondary" : ""} onClick={() => open("close")}>{t("letters.do.close")}</button>}
          {l.actions.dispatch && <button className={l.status === "Registered" ? "" : "secondary"} onClick={() => open("dispatch")}>{t(l.status === "Registered" ? "letters.do.dispatch" : "letters.redirect")}</button>}
          {l.actions.remind && <button className="secondary" disabled={act.isPending} onClick={() => act.mutate({ step: "remind", body: {} })}>{t("letters.do.remind")}</button>}
          {(l.status === "Accepted" || l.status === "Registered") && <Link className="button secondary" to="/letters/outgoing/new" search={{ answers: l.id }}>{t("letters.answer")}</Link>}
          {(["forward", "return", "reopen", "correct", "cancel"] as const).filter((s) => l.actions[s]).map((s) =>
            <button key={s} className="secondary" onClick={() => open(s)}>{t(`letters.do.${s}`)}</button>)}
        </>}
        messages={act.isError && !step && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        sections={[
          { id: "letter", title: t("letters.letter"), content: <Fields items={[
            { label: t("letters.sender"), value: l.senderName }, { label: t("letters.senderReference"), value: l.senderReference },
            { label: t("letters.letterDate"), value: l.letterDate && date(l.letterDate) }, { label: t("letters.channel"), value: t(`letters.channels.${l.channel}`) },
            { label: t("letters.urgency"), value: t(`letters.urgencies.${l.urgency}`) }, { label: t("letters.enclosures"), value: l.enclosures },
            { label: t("letters.notes"), value: l.notes, hidden: !l.notes }]} /> },
          { id: "scans", title: t("letters.scans"), content: <Attachments id={l.id} readOnly={!can(me, "documents.incoming.edit") && !can(me, "documents.incoming.create")} />, hidden: !can(me, "core.attachments.read") },
          { id: "answers", title: t("letters.answers"), content: <OutgoingTable rows={answers.data ?? []} />, hidden: !answers.data?.length },
          { id: "movements", title: t("letters.movements"), content: <Movements movements={l.movements} /> },
          { id: "history", title: t("history.title"), content: <History id={l.id} entityType="IncomingLetter" skip={SHOWN_AS_MOVEMENTS} />, hidden: !can(me, "core.history.read") },
        ]} />
      <Dialog open={!!step} title={step ? `${t(step === "dispatch" && l.status === "Dispatched" ? "letters.redirect" : `letters.do.${step}`)} · ${l.number}` : ""} onClose={() => setStep(null)}
        footer={<><button type="submit" form="letter-step" disabled={act.isPending || (sending && choices.isPending)}>{step && t(step === "correct" ? "common.save" : `letters.do.${step}`)}</button>
          <button className="secondary" onClick={() => setStep(null)}>{t("common.close")}</button></>}>
        {step && <form id="letter-step" key={step} className="dialog-form" onSubmit={onSubmit}>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
          {step === "correct" ? <LetterFields letter={l} /> : <>
            {sending && <label>{t("letters.to")}<span className="required" aria-hidden>*</span>
              <select name="to" required defaultValue="" key={String(choices.isSuccess)}><option value="" disabled>—</option><RecipientOptions choices={choices.data} /></select></label>}
            {step === "dispatch" && <>
              <label>{t("letters.copies")}<Picker name="copies" value={copies} onChange={setCopies} label={choiceName}><RecipientOptions choices={choices.data} /></Picker></label>
              <label>{t("letters.replyBy")}<DateField name="replyBy" min={l.receivedOn} defaultValue={l.replyBy ?? ""} /></label>
            </>}
            <label>{t(sending ? "letters.note" : `letters.ask.${step}`)}{!sending && <span className="required" aria-hidden>*</span>}
              <textarea name="note" rows={3} maxLength={1000} required={!sending} /></label>
          </>}
        </form>}
      </Dialog>
    </>
  );
}
