import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { MessageStrip, ObjectPage } from "../../ui/fiori";
import { choiceOf, toRecipient, URGENCIES, type Letter, type Outgoing, type OutgoingKind } from "./model";
import { Picker, RecipientOptions, useChoiceName, useChoices } from "./parts";

/** Writes a letter or memo, on its own or in answer to one that arrived, and corrects a draft. */
export function OutgoingForm() {
  const { t } = useTranslation();
  const { company } = useSession();
  const { id } = useParams({ strict: false }) as { id?: string };
  const { answers } = useSearch({ strict: false }) as { answers?: string };
  const draft = useQuery({ queryKey: ["outgoing-letter", id], queryFn: () => api<Outgoing>(`/api/letters/outgoing/${id}`), enabled: !!id });
  const answered = useQuery({ queryKey: ["letter", answers], queryFn: () => api<Letter>(`/api/letters/incoming/${answers}`), enabled: !id && !!answers });
  const error = draft.error ?? answered.error;
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (error) return <MessageStrip tone="negative">{error.message}</MessageStrip>;
  if ((id && !draft.data) || (!id && answers && !answered.data)) return <p className="muted">{t("common.loading")}</p>;
  if (draft.data && !draft.data.actions.correct) return <MessageStrip tone="critical">{t("letters.notADraft")}</MessageStrip>;
  return <Form key={id ?? answers ?? "new"} letter={draft.data} answered={answered.data} />;
}

function Form({ letter, answered }: { letter?: Outgoing; answered?: Letter }) {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const choices = useChoices(true);
  const name = useChoiceName(choices.data);
  const [kind, setKind] = useState<OutgoingKind>(letter?.kind ?? "Letter");
  const [to, setTo] = useState(letter?.to.map(choiceOf) ?? []);
  const [copies, setCopies] = useState(letter?.copies.map(choiceOf) ?? []);
  const [reviewers, setReviewers] = useState(letter?.reviewers.map((r) => `u:${r.id}`) ?? []);
  const [signer, setSigner] = useState(letter?.signer.id ?? "");
  const save = useMutation({
    mutationFn: (body: object) => letter ? put<Outgoing>(`/api/letters/outgoing/${letter.id}`, body)
      : post<Outgoing>("/api/letters/outgoing", { companyId: company!.id, inReplyToId: answered?.id ?? null, letter: body }),
    onSuccess: (l) => {
      queryClient.setQueryData(["outgoing-letter", l.id], l);
      for (const key of ["my-outgoing", "letter-answers", "history"]) void queryClient.invalidateQueries({ queryKey: [key] });
      void navigate({ to: "/letters/outgoing/$id", params: { id: l.id } });
    },
  });
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const text = (n: string) => String(f.get(n) ?? "").trim() || null;
    save.mutate({
      kind, language: text("language"), fromDepartmentId: text("fromDepartmentId"), toName: text("toName"), toAddress: text("toAddress"), to: to.map(toRecipient), copies: copies.map(toRecipient),
      outsideCopies: text("outsideCopies"), subject: text("subject"), body: text("body"), urgency: text("urgency"), confidential: secret || f.get("confidential") === "on",
      enclosures: Number(text("enclosures") ?? 0), reviewerIds: reviewers.map((r) => r.slice(2)), signerId: signer, signerTitle: text("signerTitle"),
    });
  };
  const star = <span className="required" aria-hidden>*</span>;
  const secret = !!answered?.confidential; // an answer to a confidential letter is one too
  const memo = kind === "Memo";
  const back = letter ? <Link to="/letters/outgoing/$id" params={{ id: letter.id }}>{letter.subject}</Link> : <Link to="/me/writing">{t("nav.myWriting")}</Link>;
  return (
    <form onSubmit={onSubmit} className="letter-text">
      <ObjectPage title={t(letter ? "letters.correctDraft" : answered ? "letters.writeAnswer" : "letters.write")}
        subtitle={answered ? `${answered.number} · ${answered.senderName}: ${answered.subject}` : letter?.inReplyToNumber ? `${t("letters.inReplyTo")} ${letter.inReplyToNumber}` : undefined}
        breadcrumb={back}
        messages={<>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
          {choices.isError && <MessageStrip tone="negative">{choices.error.message}</MessageStrip>}
          {choices.data?.signers.length === 0 && <MessageStrip tone="critical">{t("letters.noSigner")}</MessageStrip>}
        </>}
        footer={<><button type="submit" disabled={save.isPending || !choices.isSuccess}>{t("letters.saveDraft")}</button>
          {letter ? <Link className="button secondary" to="/letters/outgoing/$id" params={{ id: letter.id }}>{t("common.cancel")}</Link> : <Link className="button secondary" to="/me/writing">{t("common.cancel")}</Link>}</>}
        sections={[
          { id: "who", title: t("letters.addressee"), content: <div className="form-columns">
            <label>{t("letters.kind")}<select value={kind} onChange={(e) => setKind(e.target.value as OutgoingKind)}>
              <option value="Letter">{t("letters.outKinds.Letter")}</option><option value="Memo">{t("letters.outKinds.Memo")}</option></select></label>
            <label>{t("letters.language")}<select name="language" defaultValue={letter?.language ?? (i18n.language === "am" ? "Amharic" : "English")}>
              <option value="Amharic">አማርኛ</option><option value="English">English</option></select></label>
            <label>{t("letters.fromDepartment")}<select name="fromDepartmentId" key={String(choices.isSuccess)} defaultValue={letter?.fromDepartmentId ?? ""}><option value="">—</option>
              {choices.data?.departments.map((d) => <option key={d.id} value={d.id}>{name(`d:${d.id}`)}</option>)}</select></label>
            {memo ? <label className="wide">{t("letters.to")}{star}<Picker value={to} onChange={setTo} label={name}><RecipientOptions choices={choices.data} /></Picker></label> : <>
              <label>{t("letters.to")}{star}<input name="toName" required maxLength={200} defaultValue={letter?.toName ?? answered?.senderName} placeholder={t("letters.senderHint")} /></label>
              <label>{t("letters.address")}<textarea name="toAddress" rows={2} maxLength={500} defaultValue={letter?.toAddress ?? ""} /></label>
              <label>{t("letters.outsideCopies")}<textarea name="outsideCopies" rows={2} maxLength={1000} defaultValue={letter?.outsideCopies ?? ""} placeholder={t("letters.outsideCopiesHint")} /></label>
            </>}
            <label className="wide">{t("letters.insideCopies")}<Picker value={copies} onChange={setCopies} label={name}><RecipientOptions choices={choices.data} /></Picker></label>
          </div> },
          { id: "text", title: t("letters.letter"), content: <div className="form-columns">
            <label className="wide">{t("letters.subject")}{star}<input name="subject" required maxLength={300} defaultValue={letter?.subject ?? answered?.subject} /></label>
            <label className="wide">{t("letters.body")}{star}<textarea name="body" required rows={14} maxLength={20000} defaultValue={letter?.body} placeholder={t("letters.bodyHint")} /></label>
            <label>{t("letters.urgency")}<select name="urgency" defaultValue={letter?.urgency ?? "Normal"}>{URGENCIES.map((u) => <option key={u} value={u}>{t(`letters.urgencies.${u}`)}</option>)}</select></label>
            <label>{t("letters.enclosures")}<input name="enclosures" type="number" min={0} max={999} defaultValue={letter?.enclosures ?? 0} /></label>
            <label className="check"><input name="confidential" type="checkbox" defaultChecked={letter?.confidential || secret} disabled={secret} /> {t("letters.confidentialHint")}</label>
          </div> },
          { id: "round", title: t("letters.round"), content: <div className="form-columns">
            <label className="wide">{t("letters.reviewers")}<Picker value={reviewers} onChange={setReviewers} label={name}>
              {choices.data?.people.filter((p) => p.id !== signer && p.id !== me.id).map((p) => <option key={p.id} value={`u:${p.id}`}>{p.name}</option>)}</Picker>
              <span className="muted small">{t("letters.reviewersHint")}</span></label>
            <label>{t("letters.signer")}{star}<select required value={signer} onChange={(e) => { setSigner(e.target.value); setReviewers(reviewers.filter((r) => r !== `u:${e.target.value}`)); }}>
              <option value="" disabled>—</option>{choices.data?.signers.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>
            <label>{t("letters.signerTitle")}<input name="signerTitle" maxLength={140} defaultValue={letter?.signerTitle ?? ""} placeholder={t("print.generalManager")} /></label>
          </div> },
        ]} />
    </form>
  );
}
