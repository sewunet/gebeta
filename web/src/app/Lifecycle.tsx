import type { ReactNode } from "react";
import { useMutation } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { del } from "../lib/api";
import { lifecycleActions } from "../lib/lifecycle";
import { MessageStrip } from "../ui/fiori";

type Doc = { id: string; status: string; amendedFromId?: string | null; amendedFromNumber?: string | null; amendedById?: string | null; amendedByNumber?: string | null };

/**
 * Edit and Delete on a draft, Amend on a cancelled document. <paramref name="open"/> goes to the document's form with edit or amend set;
 * <paramref name="deletePath"/> is the draft's address on the server.
 */
export function LifecycleActions({ doc, canWrite, canEdit = true, open, deletePath, onDeleted }: {
  doc: Doc; canWrite: boolean; /** False where a draft is remade rather than edited (a credit note). */ canEdit?: boolean;
  open: (mode: "edit" | "amend") => void; deletePath: string; onDeleted: () => void;
}) {
  const { t } = useTranslation();
  const can = lifecycleActions(doc, canWrite);
  const remove = useMutation({ mutationFn: () => del(deletePath), onSuccess: onDeleted });
  return (
    <>
      {can.edit && canEdit && <button className="secondary" onClick={() => open("edit")}>{t("lifecycle.edit")}</button>}
      {can.amend && canEdit && <button onClick={() => open("amend")} title={t("lifecycle.amendHint")}>{t("lifecycle.amend")}</button>}
      {can.remove && <button className="danger" data-confirm={t("lifecycle.confirmDelete")} data-confirm-label={t("lifecycle.delete")}
        onClick={() => remove.mutate()} disabled={remove.isPending}>{t("lifecycle.delete")}</button>}
      {remove.isError && <span className="error" role="alert">{remove.error.message}</span>}
    </>
  );
}

/** Which cancelled document this one replaces, and which one replaced it. <paramref name="link"/> draws a link to another of the same kind. */
export function AmendmentNotes({ doc, link }: { doc: Doc; link: (id: string, number: string) => ReactNode }) {
  const { t } = useTranslation();
  return (
    <>
      {doc.amendedFromId && <MessageStrip tone="information">{t("lifecycle.replaces")} {link(doc.amendedFromId, doc.amendedFromNumber ?? "")}</MessageStrip>}
      {doc.amendedById && <MessageStrip tone="information">{t("lifecycle.replacedBy")} {link(doc.amendedById, doc.amendedByNumber ?? "")}</MessageStrip>}
    </>
  );
}

/** On the form: what is being done to which document. */
export function FormModeNote({ mode, number, status }: { mode: "new" | "copy" | "edit" | "amend"; number?: string | null; status?: string }) {
  const { t } = useTranslation();
  if (mode === "edit" && status && status !== "Draft") return <MessageStrip tone="negative">{t("lifecycle.notDraft", { number })}</MessageStrip>;
  if (mode === "edit") return <MessageStrip tone="information">{t("lifecycle.editing", { number })}</MessageStrip>;
  if (mode === "amend") return <MessageStrip tone="information">{t("lifecycle.amending", { number })}</MessageStrip>;
  return null;
}

/** In a list row: a short line under the number saying which document this one replaces, or which replaced it. */
export function AmendmentTag({ doc }: { doc: Doc }) {
  const { t } = useTranslation();
  if (!doc.amendedFromId && !doc.amendedById) return null;
  return (
    <div className="muted small">
      {doc.amendedFromId && <>{t("lifecycle.replacesShort", { number: doc.amendedFromNumber ?? "" })}</>}
      {doc.amendedById && <>{t("lifecycle.replacedByShort", { number: doc.amendedByNumber ?? "" })}</>}
    </div>
  );
}
