import { useQueries, type UseQueryOptions } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { encodeList } from "../../lib/listAddress";
import { can, type AgeingReportDto, type EmployeeAdvanceDto, type InvoiceDto, type JournalEntryDto, type LeaveApplicationDto, type MaterialRequestDto, type PerDiemClaimDto, type PurchaseOrderDto, type SalesQuotationDto } from "../../lib/types";
import type { LetterPage, OutgoingPage, OverdueLetter } from "../documents/model";
import { SHOWN, overdueParties, yearAround, type WaitingGroup, type WaitingRow } from "./waiting";

type Source = { /** To act on it, and to read the list it comes from. */ permissions: string[]; module: string; url: string; read: (data: never) => WaitingGroup[] };

/**
 * What waits for the signed-in person, from the same lists the screens use, so it is never something they may not see: what they have to approve, letters,
 * money past its due date, and drafts nobody finished. Only what their permissions let them act on.
 */
export function useWaiting() {
  const { t, i18n } = useTranslation();
  const { me, modules, company } = useSession();
  const am = i18n.language === "am";
  const today = todayIso();
  const { from, to } = yearAround(today);
  const id = company?.id;
  const day = (iso: string) => formatDate(iso.slice(0, 10), me.calendar === "Both" ? "Ethiopian" : me.calendar, am);
  // The name first: on a phone the end of a long line is cut, and the number is what can go.
  const named = (name: string, number?: string | null) => [name, number].filter(Boolean).join(" · ");
  const group = <T,>(name: string, all: T[], row: (x: T) => WaitingRow, screen: Pick<WaitingGroup, "to" | "search" | "urgent">, count = all.length): WaitingGroup =>
    ({ id: name, count, rows: all.slice(0, SHOWN).map(row), ...screen });
  /** A list's address with its filters set, by their place in its filter bar. */
  const filters = (values: Record<number, string>) => ({ list: encodeList({ filters: values }) ?? "" });

  const source = <T,>(permissions: string[], module: string, url: string, read: (data: T) => WaitingGroup[]): Source => ({ permissions, module, url, read: read as Source["read"] });
  const sources: Source[] = [
    source<PurchaseOrderDto[]>(["buying.orders.approve", "buying.orders.read"], "buying", `/api/buying/purchase-orders?companyId=${id}&from=${from}&to=${to}`, (all) => [
      group("orders", all.filter((o) => o.approval === "Pending"), (o) => ({ key: o.id, label: named(o.supplierName, o.number), hint: formatMoney(o.netTotal), to: `/buying/orders/${o.id}` }),
        { to: "/buying/orders", search: filters({ 1: "pending", 2: from, 3: to }) })]),
    source<MaterialRequestDto[]>(["stock.requests.approve", "stock.requests.read"], "stock", `/api/stock/material-requests?companyId=${id}&from=${from}&to=${to}`, (all) => [
      group("requests", all.filter((r) => r.state === "AwaitingApproval"), (r) => ({ key: r.id, label: named(r.department, r.number), hint: t("home.neededBy", { date: day(r.requiredBy) }), to: `/stock/material-requests/${r.id}` }),
        { to: "/stock/material-requests", search: filters({ 1: "AwaitingApproval", 2: from, 3: to }) })]),
    source<SalesQuotationDto[]>(["selling.margins.approve", "selling.quotations.read"], "selling", `/api/selling/quotations?companyId=${id}&from=${from}&to=${to}`, (all) => [
      group("margins", all.filter((q) => q.approval === "Pending"), (q) => ({ key: q.id, label: named(q.customerName ?? q.prospectName ?? "", q.number), hint: formatMoney(q.grandTotal), to: `/selling/quotations/${q.id}` }),
        { to: "/selling/quotations", search: filters({ 1: from, 2: to }) })]),
    source<LeaveApplicationDto[]>(["hr.leave.approve", "hr.leave.read"], "hr", `/api/hr/leave-applications?companyId=${id}&from=${from}&to=${to}`, (all) => {
      const waiting = all.filter((l) => l.status === "Draft").sort((a, b) => a.fromDate.localeCompare(b.fromDate));
      const screen = { to: "/hr/leave", search: filters({ 1: "waiting" }) };
      return [group("leave", waiting, (l) => ({ key: l.id, label: l.employeeName, hint: `${day(l.fromDate)} · ${t("home.days", { count: l.days })}`, ...screen }), screen)];
    }),
    source<PerDiemClaimDto[]>(["hr.claims.approve", "hr.claims.read"], "hr", `/api/hr/claims?companyId=${id}`, (all) => [
      group("claims", all.filter((c) => c.state === "Pending"), (c) => ({ key: c.id, label: named(c.employeeName, c.number), hint: formatMoney(c.total), to: "/hr/claims" }), { to: "/hr/claims" })]),
    source<EmployeeAdvanceDto[]>(["hr.claims.approve", "hr.claims.read"], "hr", `/api/hr/advances?companyId=${id}`, (all) => [
      group("advances", all.filter((a) => a.state === "Pending"), (a) => ({ key: a.id, label: named(a.employeeName, a.number), hint: formatMoney(a.amount), to: "/hr/advances" }), { to: "/hr/advances" })]),
    source<OutgoingPage>(["documents.letters.work"], "documents", `/api/letters/outgoing/mine?companyId=${id}&box=Waiting&page=1`, (p) => [
      group("approveLetters", p.items, (l) => ({ key: l.id, label: l.subject ?? l.number ?? t("letters.noNumber"), hint: l.writtenByName ?? undefined, to: `/letters/outgoing/${l.id}` }), { to: "/me/writing" }, p.total)]),
    source<LetterPage>(["documents.letters.work"], "documents", `/api/letters/mine?companyId=${id}&all=false&page=1`, (p) => [
      group("letters", p.items, (l) => ({ key: l.id, label: l.subject ?? l.number, hint: l.senderName ?? undefined, to: `/letters/incoming/${l.id}` }), { to: "/me/letters" }, p.total)]),
    source<OverdueLetter[]>(["documents.incoming.read"], "documents", `/api/letters/overdue?companyId=${id}`, (all) => [
      group("lateLetters", all, (l) => ({ key: l.id, label: l.subject ?? l.number, hint: t("home.daysLate", { count: l.daysLate }), to: `/letters/incoming/${l.id}` }), { to: "/letters/overdue", urgent: true })]),
    source<AgeingReportDto>(["accounting.reports.read"], "accounting", `/api/accounting/reports/ageing?companyId=${id}&kind=Sales&asOf=${today}`, (r) => [
      group("lateCustomers", overdueParties(r), (p) => ({ key: p.partyId, label: p.partyName, hint: formatMoney(p.amount), to: `/accounting/parties/${p.partyId}` }), { to: "/accounting/ageing", urgent: true })]),
    source<AgeingReportDto>(["accounting.reports.read"], "accounting", `/api/accounting/reports/ageing?companyId=${id}&kind=Purchase&asOf=${today}`, (r) => [
      group("lateSuppliers", overdueParties(r), (p) => ({ key: p.partyId, label: p.partyName, hint: formatMoney(p.amount), to: `/accounting/parties/${p.partyId}` }), { to: "/accounting/ageing", search: { list: "tab=1" }, urgent: true })]),
    source<InvoiceDto[]>(["accounting.invoices.create", "accounting.invoices.read"], "accounting", `/api/accounting/invoices?companyId=${id}&from=${from}&to=${to}`, (all) => {
      const drafts = all.filter((i) => i.status === "Draft");
      return (["Sales", "Purchase"] as const).map((kind) => group(`draft${kind}`, drafts.filter((i) => i.kind === kind),
        (i) => ({ key: i.id, label: i.partyName, hint: formatMoney(i.grandTotal), to: `/accounting/invoices/${i.id}` }), { to: "/accounting/invoices", search: { kind, ...filters({ 2: "Draft", 3: from, 4: to }) } }));
    }),
    source<JournalEntryDto[]>(["accounting.journals.create", "accounting.journals.read"], "accounting", `/api/accounting/journals?companyId=${id}&from=${from}&to=${to}`, (all) => [
      group("draftJournals", all.filter((j) => j.status === "Draft"), (j) => ({ key: j.id, label: j.remark || day(j.postingDate), hint: formatMoney(j.totalDebit), to: `/accounting/journals/${j.id}` }),
        { to: "/accounting/journals", search: filters({ 2: "Draft", 3: from, 4: to }) })]),
  ];

  const mine = sources.filter((s) => !!id && s.permissions.every((p) => can(me, p)) && modules.some((m) => m.id === s.module));
  const answers = useQueries({ queries: mine.map((s): UseQueryOptions<unknown> => ({ queryKey: ["waiting", s.url], queryFn: () => api<unknown>(s.url), staleTime: 60_000 })) });
  return {
    groups: mine.flatMap((s, i) => (answers[i]?.data === undefined ? [] : s.read(answers[i]!.data as never))).filter((g) => g.count > 0),
    loading: answers.some((a) => a.isPending),
    /** Some of the lists did not answer: what is shown may not be all. */
    incomplete: answers.some((a) => a.isError),
  };
}
