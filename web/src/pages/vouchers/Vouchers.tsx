import type { ReactNode } from "react";
import { written } from "../../lib/units";
import { useQuery } from "@tanstack/react-query";
import { Link, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { formatMoney } from "../../lib/ethiopian";
import type { CashierDto, CashLedgerEntryDto, InvoiceDto, JournalEntryDto, PartyDto, PaymentDto } from "../../lib/types";
import { MessageStrip } from "../../ui/fiori";
import { datePrinted, PrintBar, PrintSheet, useCompanyValues, usePrintDesign } from "../../app/print";
import { fill } from "../../lib/printDesign";
import type { PrintDesignSettings, PrintPart, PrintValues } from "../../lib/printDesign";

type Words = { english: string; amharic: string };

export type VoucherLine = { label: string; account?: string; debit?: number; credit?: number; amount?: number };

/** An item line of a store or purchase document: quantities always, rates and values when the document carries them. */
export type VoucherItem = { code?: string; description: string; uom?: string; qty: number; rate?: number | null; amount?: number; /** The same in the stock unit, when another was used. */ stock?: string };

export type VoucherModel = {
  title: string;
  /** The title in Amharic, printed under the title (store and purchase documents are bilingual on paper). */
  subtitle?: string;
  number?: string;
  date: string;
  status: string;
  party?: { label: string; name: string; tin?: string };
  via?: { label: string; value: string };
  lines: VoucherLine[];
  total: number;
  remark?: string;
  journal?: boolean;
  /** Item lines instead of account lines (GRN, SIV, purchase voucher). */
  items?: VoucherItem[];
  /** Show rates and values on item lines (a GRN and a purchase voucher do; a store issue shows its cost). */
  priced?: boolean;
  /** Further header fields: store, order, requisition, reference. */
  fields?: { label: string; value: string }[];
  /** Signature boxes (labels); four by default. */
  signatures?: string[];
  /** Leave out the amount in words (a document without a money total). */
  noWords?: boolean;
  /** A statement printed above the signatures (the seller's confirmation on a purchase voucher). */
  note?: string;
  /** A letter or certificate: this body instead of the lines and the amount in words. */
  body?: ReactNode;
};

/**
 * A payment, receipt or journal voucher, an order or any document laid out to print and sign, in the company's print design (app/print.tsx): the
 * letterhead, the title with the date in the calendars the design asks for, the party, the details, the lines, the total in figures and in words
 * in Amharic and English (both, whatever the screen language), notes, the designer's own text, and signature boxes, in the design's order.
 * Drafts and cancelled documents print with a watermark. The menu and top bar are hidden when printing.
 */
export function Voucher({ model, back, kind }: { model: VoucherModel; back: ReactNode; kind?: string }) {
  const design = usePrintDesign(kind);
  return (
    <>
      <PrintBar back={back} design={design} />
      <VoucherSheet model={model} settings={design.settings} />
      <PrintedFor />
    </>
  );
}

export function PrintedFor() {
  const { t } = useTranslation();
  const { me } = useSession();
  return <p className="no-print muted small">{t("receipt.printedFor", { user: me.fullName ?? me.username })}</p>;
}

/** One document on paper in a design; the designer's preview draws the same. */
export function VoucherSheet({ model, settings: s }: { model: VoucherModel; settings: PrintDesignSettings }) {
  const { t, i18n } = useTranslation();
  const amharic = i18n.language === "am";
  const total = Math.abs(model.total ?? 0); // a reversal says so in its title; the words never say "minus"
  const words = useQuery({ queryKey: ["amount-in-words", total], queryFn: () => api<Words>(`/api/core/amount-in-words?amount=${total}`), enabled: !model.noWords && !model.body });
  const own = model.signatures ?? (["prepared", "checked", "approved", "received"] as const).map((x) => t(`voucher.${x}`));
  const chosen = s.signatures.split("\n").map((x) => x.trim()).filter(Boolean);
  const signatures = chosen.length ? chosen : own;
  const watermark = model.status === "Draft" ? t("voucher.draft") : model.status === "Cancelled" ? t("voucher.cancelled") : null;
  const company = useCompanyValues();
  const values: PrintValues = {
    ...company, "doc.title": model.title, "doc.number": model.number, "doc.date": datePrinted(model.date, s, amharic), "doc.status": t(`status.${model.status}`, model.status),
    "doc.total": formatMoney(total), "party.name": model.party?.name, "party.tin": model.party?.tin,
    ...Object.fromEntries((model.fields ?? []).map((f) => [f.label, f.value])),
  };

  const part = (p: PrintPart): ReactNode => {
    switch (p.kind) {
      case "letterhead": return null;
      case "title": return (
        <div className={`print-title align-${s.titleAlign}`} key={p.id}>
          <h2>{model.title}{model.number && <span className="print-number"> {model.number}</span>}</h2>
          {s.amharicTitle && model.subtitle && <div className="print-subtitle">{model.subtitle}</div>}
          {!model.number && <div className="mono">—</div>}
        </div>
      );
      case "party": return (model.party || model.via) ? (
        <section className="parties" key={p.id}>
          {model.party && <div className="print-address"><div className="card-label">{p.heading || model.party.label}</div><strong>{model.party.name}</strong>
            {model.party.tin && <div>{t("fields.tin")} <span className="mono">{model.party.tin}</span></div>}</div>}
          {model.via && <div><div className="card-label">{model.via.label}</div><strong className="mono">{model.via.value}</strong></div>}
        </section>
      ) : null;
      case "fields": return (
        <dl className="voucher-fields print-info" key={p.id}>
          <div><dt>{t("print.date")}</dt><dd>{datePrinted(model.date, s, amharic)}</dd></div>
          {(model.fields ?? []).map((f) => <div key={f.label}><dt>{f.label}</dt><dd>{f.value}</dd></div>)}
        </dl>
      );
      case "lines": return <div key={p.id}>{p.heading && <h3 className="print-heading">{p.heading}</h3>}{lines()}</div>;
      case "words": return !model.noWords && !model.body ? (
        <div className="in-words" key={p.id}>
          <div><span className="card-label">{p.heading || t("voucher.inWords")}</span> {words.data?.amharic ?? "…"}</div>
          <div>{words.data?.english ?? "…"}</div>
        </div>
      ) : null;
      case "notes": return model.remark || model.note ? (
        <div key={p.id} className="print-notes">
          {model.remark && <p className="small">{t("acc.remark")}: {model.remark}</p>}
          {model.note && <p className="small">{model.note}</p>}
        </div>
      ) : null;
      case "text": {
        const body = fill(p.text ?? "", values);
        return body || p.heading ? <div key={p.id} className="print-text">{p.heading && <h3 className="print-heading">{fill(p.heading, values)}</h3>}{body}</div> : null;
      }
      case "signatures": return (
        <footer key={p.id} className={`signatures ${signatures.length === 4 ? "four" : signatures.length === 3 ? "three" : ""}`}>
          {signatures.map((x) => <div key={x}>{x}<span /></div>)}
        </footer>
      );
    }
  };

  const lines = () => model.body ? <div className="letter-body">{model.body}</div> : model.items ? (
    <table className="table">
      <thead><tr><th>#</th><th>{t("acc.code")}</th><th>{t("nav.items")}</th><th>{t("voucher.unit")}</th><th className="num">{t("stock.qty")}</th>
        {model.priced && <><th className="num">{t("inv.rate")}</th><th className="num">{t("cash.amount")}</th></>}</tr></thead>
      <tbody>{model.items.map((l, i) => (
        <tr key={i}><td>{i + 1}</td><td className="mono">{l.code}</td><td>{l.description}</td><td>{l.uom}</td><td className="num">{l.qty}{l.stock && <div className="small">{l.stock}</div>}</td>
          {model.priced && <><td className="num">{l.rate != null ? formatMoney(l.rate) : ""}</td><td className="num">{l.amount != null ? formatMoney(l.amount) : ""}</td></>}</tr>
      ))}</tbody>
      {model.priced && <tfoot><tr className="report-total"><td colSpan={6}>{t("voucher.total")}</td><td className="num">{formatMoney(total)}</td></tr></tfoot>}
      {!model.priced && !model.noWords && total > 0 && <tfoot><tr className="report-total"><td colSpan={4}>{t("voucher.total")}</td><td className="num">{formatMoney(total)}</td></tr></tfoot>}
    </table>
  ) : (
    <table className="table">
      <thead>
        {model.journal
          ? <tr><th>{t("acc.code")}</th><th>{t("cash.description")}</th><th className="num">{t("acc.debit")}</th><th className="num">{t("acc.credit")}</th></tr>
          : <tr><th>{t("cash.description")}</th><th className="num">{t("cash.amount")}</th></tr>}
      </thead>
      <tbody>
        {model.lines.map((l, i) => model.journal
          ? <tr key={i}><td className="mono">{l.account}</td><td>{l.label}</td><td className="num">{l.debit ? formatMoney(l.debit) : ""}</td><td className="num">{l.credit ? formatMoney(l.credit) : ""}</td></tr>
          : <tr key={i}><td>{l.label}</td><td className="num">{formatMoney(l.amount ?? 0)}</td></tr>)}
      </tbody>
      <tfoot>
        {model.journal
          ? <tr className="report-total"><td colSpan={2}>{t("voucher.total")}</td><td className="num">{formatMoney(total)}</td><td className="num">{formatMoney(total)}</td></tr>
          : <tr className="report-total"><td>{t("voucher.total")}</td><td className="num">{formatMoney(total)}</td></tr>}
      </tfoot>
    </table>
  );

  return (
    <PrintSheet settings={s} values={values} watermark={watermark}>
      {s.parts.filter((p) => p.show).map(part)}
    </PrintSheet>
  );
}

function Loading({ error }: { error?: Error | null }) {
  const { t } = useTranslation();
  return error ? <MessageStrip tone="negative">{error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
}

/** A journal voucher (JV-): every line with its account, debit and credit. */
export function JournalVoucher() {
  const { t } = useTranslation();
  const { id } = useParams({ from: "/accounting/journals/$id/voucher" });
  const journal = useQuery({ queryKey: ["journal", id], queryFn: () => api<JournalEntryDto>(`/api/accounting/journals/${id}`) });
  if (!journal.data) return <Loading error={journal.error} />;
  const j = journal.data;
  return (
    <Voucher back={<Link to="/accounting/journals/$id" params={{ id }} className="back">← {j.number}</Link>} model={{
      title: t("voucher.journal"), number: j.number, date: j.postingDate, status: j.status, journal: true, remark: j.remark, total: j.totalDebit,
      lines: j.lines.map((l) => ({ account: l.accountCode, label: [l.accountName, l.description].filter(Boolean).join(" · "), debit: l.debit, credit: l.credit })),
    }} />
  );
}

/** A payment (PAY-) as a payment or receipt voucher: the party, the bank account, and the invoices it settles. */
export function PaymentVoucher() {
  const { t } = useTranslation();
  const { id } = useParams({ from: "/accounting/payments/$id/voucher" });
  const payment = useQuery({ queryKey: ["payment", id], queryFn: () => api<PaymentDto>(`/api/accounting/payments/${id}`) });
  const party = useQuery({ queryKey: ["party", payment.data?.partyId], queryFn: () => api<PartyDto>(`/api/core/parties/${payment.data!.partyId}`), enabled: !!payment.data });
  if (!payment.data) return <Loading error={payment.error} />;
  const p = payment.data;
  const receive = p.kind === "Receive";
  const settled = p.allocations?.length ? p.allocations : [{ invoiceId: p.invoiceId, invoiceNumber: p.invoiceNumber, amount: p.amount }];
  return (
    <Voucher back={<Link to="/accounting/invoices/$id" params={{ id: p.invoiceId }} className="back">← {p.invoiceNumber}</Link>} model={{
      title: t(receive ? "voucher.receipt" : "voucher.payment"), number: p.number, date: p.postingDate, status: p.status, total: p.amount, remark: p.reference,
      party: { label: t(receive ? "voucher.receivedFrom" : "voucher.paidTo"), name: p.partyName, tin: party.data?.tin },
      via: { label: t("voucher.bankAccount"), value: p.bankAccountCode },
      lines: settled.map((a) => ({ label: `${t("voucher.invoice")} ${a.invoiceNumber ?? ""}`, amount: a.amount })),
    }} />
  );
}

/** A cashier receipt or payment (CR-, CP-, transfers, petty cash top-ups) from the cashier's ledger, with the movement's own number and date. */
export function CashVoucher() {
  const { t } = useTranslation();
  const { company } = useSession();
  const { id, number } = useParams({ from: "/cash/cashiers/$id/voucher/$number" });
  const ledger = useQuery({ queryKey: ["cash-ledger", id], queryFn: () => api<CashLedgerEntryDto[]>(`/api/cash/cashiers/${id}/ledger`) });
  const cashiers = useQuery({ queryKey: ["cashiers", company?.id], queryFn: () => api<CashierDto[]>(`/api/cash/cashiers?companyId=${company!.id}`), enabled: !!company });
  if (!ledger.data) return <Loading error={ledger.error} />;
  const entry = ledger.data.find((e) => e.sourceNumber === number);
  if (!entry) return <MessageStrip tone="negative">{t("voucher.notFound")}</MessageStrip>;
  const incoming = entry.amount > 0;
  return (
    <Voucher back={<Link to="/cash/cashiers/$id" params={{ id }} className="back">← {t("nav.cashiers")}</Link>} model={{
      title: t(incoming ? "voucher.cashReceipt" : "voucher.cashPayment"), number: entry.sourceNumber, date: entry.date, status: "Submitted", total: entry.amount,
      via: { label: t("voucher.cashier"), value: cashiers.data?.find((c) => c.id === id)?.name ?? "" },
      lines: [{ label: `${entry.kind} · ${entry.description}`, amount: Math.abs(entry.amount) }],
    }} />
  );
}

/**
 * A purchase voucher (PV-): the company's own evidence of a purchase from a seller without a TIN who gives no invoice (a farmer, a casual labourer,
 * a small trader). It names the seller with their ID card number or address, lists what was bought, and is signed by the seller.
 */
export function PurchaseVoucher() {
  const { t } = useTranslation();
  const { id } = useParams({ from: "/accounting/invoices/$id/voucher" });
  const invoice = useQuery({ queryKey: ["invoice", id], queryFn: () => api<InvoiceDto>(`/api/accounting/invoices/${id}`) });
  if (!invoice.data) return <Loading error={invoice.error} />;
  const inv = invoice.data;
  if (!inv.purchaseVoucherNumber) return <MessageStrip tone="negative">{t("voucher.notFound")}</MessageStrip>;
  const fields = [
    { label: t("voucher.idNumber"), value: inv.sellerIdNumber },
    { label: t("voucher.address"), value: inv.sellerAddress },
    { label: t("voucher.phone"), value: inv.sellerPhone },
    { label: t("voucher.invoice"), value: inv.number },
  ].filter((f): f is { label: string; value: string } => !!f.value);
  return (
    <Voucher back={<Link to="/accounting/invoices/$id" params={{ id }} className="back">← {inv.number}</Link>} model={{
      title: t("voucher.purchase"), subtitle: t("voucher.purchaseAm"), number: inv.purchaseVoucherNumber, date: inv.postingDate, status: inv.status,
      total: inv.payableAmount, party: { label: t("voucher.seller"), name: inv.sellerName ?? inv.partyName }, fields,
      lines: [], priced: true,
      items: inv.lines.map((l) => ({ code: l.itemCode, description: l.description, ...written({ ...l, qty: l.quantity }), amount: l.amount })),
      note: t("voucher.purchaseNote"),
      signatures: [t("voucher.prepared"), t("voucher.approved"), t("voucher.sellerSignature")],
    }} />
  );
}
