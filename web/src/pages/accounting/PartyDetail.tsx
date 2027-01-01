import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { formData } from "../../lib/hooks";
import { can, TRANSACTION_TYPES, withholdingApplies, type CreditCheckDto, type InvoiceDto, type PartyDto } from "../../lib/types";
import { EditFooter, Fields, MessageStrip, ObjectPage, ObjectStatus, PageLoading } from "../../ui/fiori";
import { FilePlus2, Phone, ReceiptText, ShoppingCart } from "lucide-react";
import { paymentState } from "./invoices/shared";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";

/** Object page of a customer or supplier: details with an edit mode, open amounts and their invoices. */
export function PartyDetail() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const { id } = useParams({ from: "/accounting/parties/$id" });
  const [editing, setEditing] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const today = todayIso();
  const since = `${Number(today.slice(0, 4)) - 2}${today.slice(4)}`;
  const party = useQuery({ queryKey: ["party", id], queryFn: () => api<PartyDto>(`/api/core/parties/${id}`) });
  const invoices = useQuery({
    queryKey: ["invoices", "party", id],
    enabled: !!company && !!party.data && can(me, "accounting.invoices.read"),
    queryFn: async () => {
      const kinds = party.data!.type === "Both" ? ["Sales", "Purchase"] : [party.data!.type === "Supplier" ? "Purchase" : "Sales"];
      const all = await Promise.all(kinds.map((k) => api<InvoiceDto[]>(`/api/accounting/invoices?companyId=${company!.id}&kind=${k}&from=${since}&to=${today}`)));
      return all.flat().filter((i) => i.partyId === id).sort((a, b) => b.postingDate.localeCompare(a.postingDate));
    },
  });
  const credit = useQuery({
    queryKey: ["credit", id, 0, ""],
    enabled: !!company && party.data?.type !== "Supplier" && party.data?.creditLimit != null,
    queryFn: () => api<CreditCheckDto>(`/api/core/parties/${id}/credit?companyId=${company!.id}`),
  });
  const creditControl = can(me, "core.parties.credit-control");
  const save = useMutation({
    // The whole party is sent; without the credit-control permission the limit goes back as it was (the server refuses a change).
    mutationFn: (b: Record<string, string>) => put<PartyDto>(`/api/core/parties/${id}`, {
      name: b.name, type: b.type, tin: b.tin || null, vatRegistrationNumber: b.vatRegistrationNumber || null, phone: b.phone || null, transactionType: b.transactionType,
      creditLimit: creditControl ? (b.creditLimit ? Number(b.creditLimit) : null) : (party.data?.creditLimit ?? null),
    }),
    onSuccess: (p) => { void queryClient.invalidateQueries({ queryKey: ["credit", id] }); queryClient.setQueryData(["party", id], p); void queryClient.invalidateQueries({ queryKey: ["parties"] }); setEditing(false); setNotice(t("ui.saved")); },
  });
  if (party.isPending) return <PageLoading />;
  if (party.isError) return <MessageStrip tone="negative">{party.error.message}</MessageStrip>;
  const p = party.data;
  const am = i18n.language === "am";
  const list = invoices.data ?? [];
  const open = (kind: string) => list.filter((i) => i.kind === kind && i.status === "Submitted" && !i.isReturn).reduce((a, i) => a + i.outstanding, 0);
  const overdue = list.filter((i) => paymentState(i, today).key === "inv.overdue").reduce((a, i) => a + i.outstanding, 0);
  const onSave = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); save.mutate(formData(e.currentTarget)); };

  return (
    <ObjectPage
      breadcrumb={<Link to="/accounting/parties">{t("nav.parties")}</Link>}
      title={p.name}
      subtitle={<>{t(`inv.partyType.${p.type}`)}{p.tin && <> · <span className="mono">{p.tin}</span></>}</>}
      status={<ObjectStatus tone={p.vatRegistrationNumber ? "positive" : "information"}>{p.vatRegistrationNumber ? t("companies.vatRegistered") : t("companies.notVatRegistered")}</ObjectStatus>}
      kpis={[
        ...(p.type !== "Supplier" ? [{ label: t("tiles.owedToUs"), value: formatMoney(open("Sales")) }] : []),
        ...(p.type !== "Customer" ? [{ label: t("tiles.weOwe"), value: formatMoney(open("Purchase")) }] : []),
        ...(p.creditLimit != null && credit.data ? [{ label: t("credit.used"), value: `${formatMoney(credit.data.exposure)} / ${formatMoney(p.creditLimit)}`,
          tone: credit.data.exposure > p.creditLimit ? "negative" as const : undefined }] : []),
        { label: t("inv.overdue"), value: formatMoney(overdue), tone: overdue > 0 ? "negative" : undefined },
        { label: t("nav.invoices"), value: String(list.length) },
      ]}
      quickActions={editing ? [] : [
        { key: "sale", label: t("inv.newSales"), icon: FilePlus2, tone: "green", hidden: p.type === "Supplier" || !can(me, "accounting.invoices.create"),
          link: (className, content) => <Link to="/accounting/invoices/new" search={{ kind: "Sales", party: id }} className={className}>{content}</Link> },
        { key: "purchase", label: t("inv.newPurchase"), icon: ShoppingCart, tone: "amber", hidden: p.type === "Customer" || !can(me, "accounting.invoices.create"),
          link: (className, content) => <Link to="/accounting/invoices/new" search={{ kind: "Purchase", party: id }} className={className}>{content}</Link> },
        { key: "call", label: t("ui.call"), icon: Phone, tone: "green", hidden: !p.phone,
          link: (className, content) => <a href={`tel:${p.phone!.replace(/\s+/g, "")}`} className={className}>{content}</a> },
        { key: "invoices", label: t("nav.invoices"), icon: ReceiptText, tone: "purple", section: "invoices" },
      ]}
      actions={!editing && <>
        {can(me, "accounting.invoices.read") && <Link to="/accounting/parties/$id/statement" params={{ id }} className="button secondary">{t("statement.open")}</Link>}
        {can(me, "core.parties.edit") && <button onClick={() => { setNotice(null); setEditing(true); }}>{t("ui.edit")}</button>}
      </>}
      footer={editing && <EditFooter form="party-edit" saving={save.isPending} error={save.error?.message} onCancel={() => setEditing(false)}
        saveLabel={t("common.save")} cancelLabel={t("common.cancel")} />}
      messages={notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
      sections={[
        { id: "general", title: t("ui.general"), content: editing ? (
          <form id="party-edit" className="form-columns" onSubmit={onSave}>
            <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" defaultValue={p.name} required /></label>
            <label>{t("fields.type")}
              <select name="type" defaultValue={p.type}>{(["Customer", "Supplier", "Both"] as const).map((k) => <option key={k} value={k}>{t(`inv.partyType.${k}`)}</option>)}</select>
            </label>
            <label>{t("fields.tin")}<input name="tin" inputMode="numeric" pattern="\d{10}" title={t("inv.tinHint")} defaultValue={p.tin ?? ""} /></label>
            <label>{t("inv.vatNumber")}<input name="vatRegistrationNumber" defaultValue={p.vatRegistrationNumber ?? ""} /></label>
            <label>{t("party.transactionType")}
              <select name="transactionType" defaultValue={p.transactionType}>{TRANSACTION_TYPES.map((k) => <option key={k} value={k}>{t(`party.tt.${k}`)}</option>)}</select>
            </label>
            <label>{t("inv.phone")}<input name="phone" type="tel" defaultValue={p.phone ?? ""} /></label>
            {creditControl && (
              <label>{t("credit.limit")}<input name="creditLimit" type="number" min="0" step="0.01" placeholder={t("credit.noLimit")} defaultValue={p.creditLimit ?? ""} /></label>
            )}
            <p className="muted small" style={{ gridColumn: "1 / -1" }}>{t("inv.partyEditHint")}</p>
          </form>
        ) : (
          <Fields items={[
            { label: t("fields.name"), value: p.name },
            { label: t("fields.type"), value: t(`inv.partyType.${p.type}`) },
            { label: t("fields.tin"), value: p.tin && <span className="mono">{p.tin}</span> },
            { label: t("inv.vatNumber"), value: p.vatRegistrationNumber },
            { label: t("party.transactionType"), value: <>{t(`party.tt.${p.transactionType}`)}{" "}
              <span className="muted small">· {t(withholdingApplies(p.transactionType) ? "party.withheld" : "party.notWithheld")}</span></> },
            { label: t("inv.phone"), value: p.phone },
            ...(p.type !== "Supplier" ? [{ label: t("credit.limit"), value: p.creditLimit != null ? formatMoney(p.creditLimit) : t("credit.noLimit") }] : []),
          ]} />
        ) },
        { id: "credit", title: t("credit.title"), hidden: p.creditLimit == null || !credit.data, content: credit.data && (
          <Fields items={[
            ...credit.data.parts.map((part) => ({ label: t(`credit.part.${part.source}`, { defaultValue: part.label }), value: formatMoney(part.amount) })),
            { label: t("credit.total"), value: formatMoney(credit.data.exposure) },
            { label: t("credit.available"), value: formatMoney(Math.max(0, p.creditLimit! - credit.data.exposure)) },
          ]} />
        ) },
        { id: "invoices", title: t("nav.invoices"), hidden: !can(me, "accounting.invoices.read"), content: list.length ? (
          <table className="table">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.type")}</th><th>{t("attendance.date")}</th><th className="num">{t("inv.payable")}</th><th className="num">{t("inv.outstanding")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{list.map((i) => {
              const state = paymentState(i, today);
              return (
                <tr key={i.id} className="navigable" onClick={() => void navigate({ to: "/accounting/invoices/$id", params: { id: i.id } })}>
                  <td className="mono strong-link"><Link to="/accounting/invoices/$id" params={{ id: i.id }} className="row-link" onClick={(e) => e.stopPropagation()}>{i.number ?? t("status.Draft")}</Link></td>
                  <td>{i.isReturn ? t(i.kind === "Sales" ? "inv.creditNote" : "inv.debitNote") : t(`inv.kind.${i.kind}`)}</td>
                  <td>{formatDate(i.postingDate, me.calendar, am)}</td>
                  <td className="num">{formatMoney(i.payableAmount)}</td>
                  <td className="num">{i.status === "Submitted" && !i.isReturn ? formatMoney(i.outstanding) : ""}</td>
                  <td><ObjectStatus tone={state.tone}>{t(state.key)}</ObjectStatus></td>
                </tr>
              );
            })}</tbody>
          </table>
        ) : <div className="empty">{invoices.isPending ? t("common.loading") : t("inv.noneFound")}</div> },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "Party")
      ]}
    />
  );
}
