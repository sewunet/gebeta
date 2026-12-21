import type { Tone } from "../../ui/fiori";

export type Recipient = { departmentId?: string | null; departmentName?: string | null; userId?: string | null; userName?: string | null };
export type LetterStatus = "Registered" | "Dispatched" | "Accepted" | "Closed" | "Cancelled";
export type Urgency = "Normal" | "Urgent" | "VeryUrgent";
export type LetterRow = {
  id: string; number: string; receivedOn: string; status: LetterStatus; confidential: boolean; hidden: boolean; senderName?: string | null; senderReference?: string | null;
  subject?: string | null; urgency: Urgency; replyBy?: string | null; isOverdue: boolean; holder?: Recipient | null;
};
export type LetterPage = { items: LetterRow[]; total: number };
export type Movement = { at: string; kind: string; by: string; to?: Recipient | null; note?: string | null };
export type LetterActions = { correct: boolean; dispatch: boolean; accept: boolean; forward: boolean; return: boolean; close: boolean; reopen: boolean; cancel: boolean; remind: boolean };
export type Letter = LetterRow & {
  companyId: string; senderName: string; subject: string; letterDate?: string | null; channel: string; enclosures: number; notes?: string | null; movements: Movement[]; actions: LetterActions;
};
export type Choices = {
  departments: { id: string; code: string; name: string; nameAmharic?: string | null; managerName?: string | null; canReceive: boolean }[];
  people: { id: string; name: string }[];
  signers: { id: string; name: string }[];
};

export type FoundLetter = { id: string; kind: "Incoming" | OutgoingKind; number?: string | null; date: string; party: string; subject: string; status: string; confidential: boolean };
export type OverdueLetter = {
  id: string; number: string; hidden: boolean; senderName?: string | null; subject?: string | null; urgency: Urgency; replyBy: string; daysLate: number; holder?: Recipient | null;
  lastRemindedAt?: string | null; canRemind: boolean;
};
export const REGISTERS = ["Incoming", "Letters", "Memos"] as const;
export type RegisterKind = (typeof REGISTERS)[number];
/** Incoming: party is the sender, person who it was dispatched to, doneOn when it was closed. Outgoing: the addressee, the signer, and when it was delivered. */
export type RegisterRow = {
  id: string; number: string; date: string; status: string; hidden: boolean; party?: string | null; reference?: string | null; letterDate?: string | null; subject?: string | null; enclosures?: number | null;
  person?: string | null; sentOn?: string | null; channel?: string | null; receivedBy?: string | null; doneOn?: string | null;
};

export const PAGE = 50;
export const CHANNELS = ["Hand", "Post", "Courier", "Email", "Fax"] as const;
export const URGENCIES = ["Normal", "Urgent", "VeryUrgent"] as const;
export const SHOWN = ["open", "overdue", "Registered", "Dispatched", "Accepted", "Closed", "Cancelled", "all"] as const;
export const STATUS_TONE: Record<LetterStatus, Tone> = { Registered: "critical", Dispatched: "information", Accepted: "information", Closed: "positive", Cancelled: "neutral" };

/** The value of a choice in the "send to" list: "d:" and a department's id, or "u:" and a person's. */
export function toRecipient(choice: string): Recipient | null {
  const [kind, id] = [choice.slice(0, 2), choice.slice(2)];
  if (!id) return null;
  return kind === "d:" ? { departmentId: id } : kind === "u:" ? { userId: id } : null;
}

export const recipientName = (r: Recipient | null | undefined) => r?.userName ?? r?.departmentName ?? null;

/** The letter as the API takes it, from the register form; empty fields are left out. */
export function letterOf(f: FormData) {
  const text = (name: string) => String(f.get(name) ?? "").trim() || null;
  return {
    senderName: text("senderName") ?? "", senderReference: text("senderReference"), letterDate: text("letterDate"), subject: text("subject") ?? "", receivedOn: text("receivedOn"),
    channel: text("channel"), urgency: text("urgency"), confidential: f.get("confidential") === "on", replyBy: text("replyBy"), enclosures: Number(text("enclosures") ?? 0), notes: text("notes"),
  };
}

export type OutgoingKind = "Letter" | "Memo";
export type OutgoingStatus = "Draft" | "InApproval" | "Approved" | "Numbered" | "Dispatched" | "Cancelled";
export type OutgoingRow = {
  id: string; kind: OutgoingKind; number?: string | null; letterDate?: string | null; status: OutgoingStatus; confidential: boolean; hidden: boolean; toName?: string | null; to: Recipient[];
  subject?: string | null; urgency: Urgency; fromDepartmentName?: string | null; writtenByName?: string | null; waitingFor?: string | null; sentOn?: string | null; deliveredOn?: string | null;
};
export type OutgoingPage = { items: OutgoingRow[]; total: number };
export type Person = { id: string; name: string };
export type OutgoingStep = "submit" | "take-back" | "approve" | "sign" | "send-back" | "number" | "finalise" | "dispatch" | "deliver" | "cancel";
export type Outgoing = OutgoingRow & {
  companyId: string; language: "Amharic" | "English"; fromDepartmentId?: string | null; toAddress?: string | null; copies: Recipient[]; outsideCopies?: string | null; subject: string; body: string;
  enclosures: number; inReplyToId?: string | null; inReplyToNumber?: string | null; writtenBy: string; writtenByName: string; reviewers: Person[]; signer: Person; signerTitle?: string | null;
  approvedAt?: string | null; channel?: string | null; receivedBy?: string | null; signedAt?: string | null; stampName?: string | null; hasPdf: boolean; checkCode?: string | null; movements: Movement[];
  actions: { correct: boolean; submit: boolean; takeBack: boolean; approve: boolean; sign: boolean; sendBack: boolean; number: boolean; finalise: boolean; dispatch: boolean; deliver: boolean; cancel: boolean };
};

export const OUTGOING_SHOWN = ["open", "undelivered", "Approved", "Numbered", "Dispatched", "Cancelled", "all"] as const;
export const BOXES = ["Waiting", "Written", "Received"] as const;
export const OUTGOING_TONE: Record<OutgoingStatus, Tone> = { Draft: "neutral", InApproval: "critical", Approved: "critical", Numbered: "information", Dispatched: "positive", Cancelled: "neutral" };

/** The choice in a "send to" list that stands for a recipient; the opposite of toRecipient. */
export const choiceOf = (r: Recipient) => (r.departmentId ? `d:${r.departmentId}` : `u:${r.userId}`);

/** Who a letter or memo goes to, in one line. */
export const addressee = (l: Pick<OutgoingRow, "kind" | "toName" | "to">) => (l.kind === "Letter" ? l.toName ?? "" : l.to.map(recipientName).join(", "));

/** The text of a letter in paragraphs: an empty line starts a new one. */
export const paragraphs = (body: string) => body.split(/\n\s*\n/).map((p) => p.trim()).filter(Boolean);

/** The steps a letter offers now, in the order their buttons stand; the first is the main one. Signing is a choice within "approve". */
export function stepsOf(a: Outgoing["actions"]): OutgoingStep[] {
  const all: [boolean, OutgoingStep][] = [[a.approve, "approve"], [a.submit, "submit"], [a.number, "number"], [a.finalise, "finalise"], [a.dispatch, "dispatch"], [a.deliver, "deliver"], [a.sendBack, "send-back"],
    [a.takeBack, "take-back"], [a.cancel, "cancel"]];
  return all.filter(([may]) => may).map(([, step]) => step);
}

export type Signature = { exists: boolean; since?: string | null };
export type Stamp = { id: string; name: string; isActive: boolean; uses: number; lastLetter?: string | null };
