import { useState, type FormEvent } from "react";
import { useMutation } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import type { TFunction } from "i18next";
import { useTranslation } from "react-i18next";
import { useSession } from "./context";
import { post } from "../lib/api";
import { todayIso } from "../lib/ethiopian";
import type { RecurringDocumentDto, RecurringInvoiceLineDto, RecurringJournalLineDto } from "../lib/types";
import { Dialog, MessageStrip } from "../ui/fiori";
import { DateField } from "./DateField";

export type RecurringSchedule = {
  name: string; calendar: string; frequency: string; dayOfMonth: number; startDate: string; endDate: string | null; dueDays: number; remark: string | null;
};

/** "Monthly, day 1 of the Ethiopian month". */
export function scheduleLabel(t: TFunction, r: Pick<RecurringDocumentDto, "frequency" | "dayOfMonth" | "calendar">): string {
  return t("recurring.schedule", { frequency: t(`recurring.frequency.${r.frequency}`), day: r.dayOfMonth, calendar: t(`recurring.calendar.${r.calendar}`) });
}

/** The schedule fields, shared by "Repeat" and editing a template. Ethiopian months (all 30 days) are the default, as the fiscal year is. */
export function ScheduleFields({ value, kind }: { value?: Partial<RecurringSchedule>; kind: string }) {
  const { t } = useTranslation();
  const [calendar, setCalendar] = useState(value?.calendar ?? "Ethiopian");
  return (
    <>
      <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} defaultValue={value?.name ?? ""} /></label>
      <label>{t("recurring.frequencyLabel")}
        <select name="frequency" defaultValue={value?.frequency ?? "Monthly"}>
          {["Monthly", "Quarterly", "HalfYearly", "Yearly"].map((f) => <option key={f} value={f}>{t(`recurring.frequency.${f}`)}</option>)}
        </select>
      </label>
      <label>{t("recurring.calendarLabel")}
        <select name="calendar" value={calendar} onChange={(e) => setCalendar(e.target.value)}>
          {["Ethiopian", "Gregorian"].map((c) => <option key={c} value={c}>{t(`recurring.calendar.${c}`)}</option>)}
        </select>
      </label>
      <label>{t("recurring.day")}<input name="dayOfMonth" type="number" min={1} max={calendar === "Ethiopian" ? 30 : 31} required defaultValue={value?.dayOfMonth ?? 1} /></label>
      <label>{t("recurring.start")}<DateField name="startDate" required defaultValue={value?.startDate ?? todayIso()} /></label>
      <label>{t("recurring.end")}<DateField name="endDate" defaultValue={value?.endDate ?? ""} /></label>
      {kind === "Journal"
        ? <label>{t("acc.remark")}<span className="required" aria-hidden>*</span><input name="remark" required maxLength={500} defaultValue={value?.remark ?? ""} /></label>
        : <label>{t("recurring.dueDays")}<input name="dueDays" type="number" min={0} max={365} defaultValue={value?.dueDays ?? 30} /></label>}
      <p className="muted small" style={{ gridColumn: "1 / -1" }}>{t("recurring.monthHint")}</p>
    </>
  );
}

/** Reads the schedule fields of a form. */
export function readSchedule(form: HTMLFormElement): RecurringSchedule {
  const f = new FormData(form);
  return {
    name: String(f.get("name") ?? ""), calendar: String(f.get("calendar")), frequency: String(f.get("frequency")), dayOfMonth: Number(f.get("dayOfMonth")),
    startDate: String(f.get("startDate")), endDate: f.get("endDate") ? String(f.get("endDate")) : null, dueDays: Number(f.get("dueDays") ?? 30),
    remark: f.get("remark") ? String(f.get("remark")) : null,
  };
}

/**
 * "Repeat" on a journal or invoice: saves it as a recurring template (same lines, party and accounts) with a schedule, then opens the template.
 * <c>{month}</c> in a description or remark becomes the period, e.g. "Hidar 2019".
 */
export function RepeatDialog({ open, onClose, kind, partyId, customerWithholds, name, remark, journalLines, invoiceLines }: {
  open: boolean; onClose: () => void; kind: "Journal" | "SalesInvoice" | "PurchaseInvoice"; partyId?: string; customerWithholds?: boolean; name: string; remark?: string;
  journalLines?: RecurringJournalLineDto[]; invoiceLines?: RecurringInvoiceLineDto[];
}) {
  const { t } = useTranslation();
  const { company } = useSession();
  const navigate = useNavigate();
  const save = useMutation({
    mutationFn: ({ __lines, ...s }: RecurringSchedule & { __lines: { journal?: RecurringJournalLineDto[]; invoice?: RecurringInvoiceLineDto[] } }) =>
      post<RecurringDocumentDto>("/api/accounting/recurring", {
        companyId: company!.id, kind, partyId: partyId ?? null, customerWithholds: !!customerWithholds, journalLines: __lines.journal ?? null, invoiceLines: __lines.invoice ?? null, ...s,
      }),
    onSuccess: (r) => { onClose(); void navigate({ to: "/accounting/recurring/$id", params: { id: r.id } }); },
  });
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    // "Office rent" becomes "Office rent {month}", so each invoice says which month it is for ("Office rent Hidar 2019").
    const withMonth = new FormData(e.currentTarget).get("addMonth") === "on";
    const tag = (text: string) => (withMonth && !/\{month\}/i.test(text) ? `${text} {month}` : text);
    const schedule = readSchedule(e.currentTarget);
    save.mutate({ ...schedule, remark: schedule.remark ? tag(schedule.remark) : null, __lines: {
      journal: journalLines?.map((l) => ({ ...l, description: l.description ? tag(l.description) : l.description })),
      invoice: invoiceLines?.map((l) => ({ ...l, description: tag(l.description) })),
    } });
  };
  return (
    <Dialog open={open} title={t("recurring.repeat")} onClose={onClose}
      footer={<><button type="submit" form="repeat-form" disabled={save.isPending}>{t("common.save")}</button><button className="secondary" onClick={onClose}>{t("common.cancel")}</button></>}>
      <form id="repeat-form" className="dialog-form" onSubmit={onSubmit}>
        <ScheduleFields kind={kind} value={{ name, remark: remark ?? null }} />
        <label className="check"><input type="checkbox" name="addMonth" defaultChecked /> {t("recurring.addMonth")}</label>
        {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
      </form>
    </Dialog>
  );
}
