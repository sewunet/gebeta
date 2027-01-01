/**
 * The life of a submittable document on its form: a new one, a copy of another, a draft being edited (it keeps its number), or the
 * correction of a cancelled one (a new number, which shows what it replaces).
 */
export type LifecycleSearch = { copy?: string; edit?: string; amend?: string };
export type FormMode = "new" | "copy" | "edit" | "amend";

const id = (value: unknown) => (typeof value === "string" && value ? value : undefined);

export const lifecycleSearch = (search: Record<string, unknown>): LifecycleSearch =>
  ({ copy: id(search.copy), edit: id(search.edit), amend: id(search.amend) });

/** Which document the form starts from and why; edit wins over amend, amend over copy. */
export function formSource(search: LifecycleSearch): { mode: FormMode; sourceId?: string } {
  if (search.edit) return { mode: "edit", sourceId: search.edit };
  if (search.amend) return { mode: "amend", sourceId: search.amend };
  if (search.copy) return { mode: "copy", sourceId: search.copy };
  return { mode: "new" };
}

/** Copy, edit and amend all take the source's lines; only edit and amend keep its date, references and other particulars. */
export const keepsParticulars = (mode: FormMode) => mode === "edit" || mode === "amend";

/** What the document's own page offers: edit and delete on a draft, amend on a cancelled one not yet replaced. */
export function lifecycleActions(doc: { status: string; amendedById?: string | null }, canWrite: boolean) {
  return {
    edit: canWrite && doc.status === "Draft",
    remove: canWrite && doc.status === "Draft",
    amend: canWrite && doc.status === "Cancelled" && !doc.amendedById,
  };
}

/**
 * Submits a draft the form has just saved. When the submit is refused (the payment does not match, the stock is short, the
 * period is closed), the draft is already saved: the form is opened on it in edit mode, so it keeps its number and saving again
 * corrects that draft instead of making a second one. The error is thrown on to the form to show. A draft opened for editing
 * stays as it is.
 */
export async function submitOrKeepDraft<T>(mode: FormMode, submit: () => Promise<T>, openDraft: () => void): Promise<T> {
  try {
    return await submit();
  } catch (e) {
    if (mode !== "edit") openDraft();
    throw e;
  }
}

type Step = { key: string; label: string; state: "done" | "current" | "todo" | "stopped"; hint?: string };

/**
 * The life of a submittable document as steps for its page (ui/fiori LifeSteps): Draft, Submitted (or what submitting means for it: approved,
 * posted), and the end it is working towards when it has one (paid, received, delivered). A document with a longer life names its statuses after
 * Draft in flow (Running, Completed). Every step reached is ticked and the one to take next is marked, so it matches the page's one filled button.
 * A cancelled or rejected one stops after the step it had reached.
 */
export function documentSteps(t: (key: string) => string, status: string,
  opts: { submitted?: string; end?: { label: string; reached: boolean }; flow?: { status: string; label: string }[] } = {}): Step[] {
  const draft: Step = { key: "draft", label: t("status.Draft"), state: "done" };
  if (status === "Cancelled" || status === "Rejected") {
    // Rejected is decided on the draft; a cancelled document had been submitted first.
    return status === "Rejected" ? [draft, { key: "rejected", label: t("status.Rejected"), state: "stopped" }]
      : [draft, { key: "submitted", label: opts.flow?.[0]?.label ?? opts.submitted ?? t("status.Submitted"), state: "done" },
        { key: "cancelled", label: t("status.Cancelled"), state: "stopped" }];
  }
  const keys: [string, string][] = opts.flow
    ? [["Draft", t("status.Draft")], ...opts.flow.map((f): [string, string] => [f.status, f.label])]
    : [["draft", t("status.Draft")], ["submitted", opts.submitted ?? t("status.Submitted")], ...(opts.end ? [["end", opts.end.label] as [string, string]] : [])];
  const reached = opts.flow ? Math.max(0, keys.findIndex(([k]) => k === status)) : status === "Draft" ? 0 : opts.end?.reached ? 2 : 1;
  return keys.map(([key, label], i): Step => ({ key, label, state: i <= reached ? "done" : i === reached + 1 ? "current" : "todo" }));
}

/**
 * Steps from milestones: the labels in order, how far the record has come (the index of the last one reached) and, when it stopped (cancelled,
 * rejected, lost, stopped), the word for that, shown crossed out after the last step reached.
 */
export function milestones(labels: string[], reached: number, stop?: string): Step[] {
  if (stop) {
    return [...labels.slice(0, Math.max(reached, 0) + 1).map((label, i): Step => ({ key: `m${i}`, label, state: "done" })),
      { key: "stop", label: stop, state: "stopped" }];
  }
  return labels.map((label, i): Step => ({ key: `m${i}`, label, state: i <= reached ? "done" : i === reached + 1 ? "current" : "todo" }));
}

/** How far a document with a state has come along its milestones: the index for each state, and the states it can stop in. */
export function stateSteps(t: (key: string) => string, labels: string[], state: string, at: Record<string, number>, stops: Record<string, string> = {}): Step[] {
  if (state in stops) return milestones(labels, at[state] ?? 0, t(stops[state]!));
  return milestones(labels, at[state] ?? 0);
}
