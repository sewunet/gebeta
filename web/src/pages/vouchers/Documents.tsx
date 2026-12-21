import { useQuery } from "@tanstack/react-query";
import { Link, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { written } from "../../lib/units";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { formatDate, formatMoney } from "../../lib/ethiopian";
import { useWarehouses } from "../../lib/queries";
import type {
  AssetLoanDto, DisciplinaryActionDto, JobChangeDto, VacancyDto, TrainingCommitmentDto, RfqDto, SalesQuotationDto, CustomerAdvanceDto, EmployeeAdvanceDto, EmployeeGuaranteeDto, MaterialRequestDto, PartyDto, PerDiemClaimDto, PurchaseOrderDto, SalesOrderDto,
  SeparationDto, StockEntryDto, TransportOrderDto,
} from "../../lib/types";
import { MessageStrip } from "../../ui/fiori";
import { Voucher } from "./Vouchers";

/**
 * Print designs for the documents people sign on paper in Ethiopian practice: store documents (goods receiving note, store issue voucher, delivery note,
 * transfer voucher), orders, requisitions, the transporter's waybill, HR forms and letters (per diem and advance, clearance, warning letter, guarantees)
 * and the asset handover. Each is laid out by the shared voucher: the company with its TIN and VAT number, the title in English and Amharic, the date in
 * both calendars, and signature boxes; drafts and cancelled documents print with a watermark.
 */

function Loading({ error }: { error?: Error | null }) {
  const { t } = useTranslation();
  return error ? <MessageStrip tone="negative">{error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
}

const usePartyTin = (id?: string) =>
  useQuery({ queryKey: ["party", id], queryFn: () => api<PartyDto>(`/api/core/parties/${id}`), enabled: !!id }).data?.tin;

const useDate = () => {
  const { i18n } = useTranslation();
  return (iso?: string | null) => (iso ? formatDate(iso, "Both", i18n.language === "am").replace("\n", " ") : "—");
};

const present = (fields: { label: string; value?: string | null }[]) => fields.filter((f): f is { label: string; value: string } => !!f.value);

/** A stock entry as the store document it is: GRN for a receipt, delivery note or store issue voucher for an issue, transfer voucher, count adjustment. */
export function StockEntryPrint() {
  const { t } = useTranslation();
  const { id } = useParams({ from: "/print/stock-entry/$id" });
  const entry = useQuery({ queryKey: ["stock-entry", id], queryFn: () => api<StockEntryDto>(`/api/stock/entries/${id}`) });
  const tin = usePartyTin(entry.data?.partyId);
  if (!entry.data) return <Loading error={entry.error} />;
  const e = entry.data;
  const kind = e.purpose === "Receipt" ? "grn" : e.purpose === "Issue" ? (e.partyId ? "delivery" : "siv") : e.purpose === "Transfer" ? "transfer" : "count";
  const signatures: Record<string, string[]> = {
    grn: [t("print.deliveredBy"), t("print.storeKeeper"), t("print.inspectedBy"), t("voucher.approved")],
    delivery: [t("print.issuedBy"), t("print.carrier"), t("print.receivedByCustomer"), t("voucher.approved")],
    siv: [t("print.requestedBy"), t("print.storeKeeper"), t("voucher.received"), t("voucher.approved")],
    transfer: [t("print.dispatchedBy"), t("print.carrier"), t("print.receivedAtStore"), t("voucher.approved")],
    count: [t("print.countedBy"), t("print.storeKeeper"), t("voucher.checked"), t("voucher.approved")],
  };
  const stores = [...new Set(e.lines.flatMap((l) => [l.sourceWarehouse, l.targetWarehouse, l.finalWarehouse]).filter(Boolean))].join(" → ");
  return (
    <Voucher back={<Link to="/stock/entries/$id" params={{ id }} className="back">← {e.number}</Link>} model={{
      title: t(`print.${kind}`), subtitle: t(`print.${kind}Am`), number: e.number, date: e.postingDate, status: e.status, total: e.totalValue,
      party: e.partyName ? { label: t(kind === "grn" ? "inv.supplier" : "inv.customer"), name: e.partyName, tin } : undefined,
      fields: present([
        { label: t("print.store"), value: stores },
        { label: t("inv.reference"), value: e.reference },
        { label: t("print.requisition"), value: e.materialRequestNumber },
      ]),
      lines: [], priced: kind !== "delivery", noWords: kind === "delivery" || kind === "count", remark: e.remark,
      items: e.lines.map((l) => ({ code: l.itemCode, description: l.itemName, ...written(l), amount: l.value })),
      signatures: signatures[kind],
    }} />
  );
}

/** A purchase order sent to the supplier: what is ordered, at what price, by when, with the supplier's acceptance. */
export function PurchaseOrderPrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { id } = useParams({ from: "/print/purchase-order/$id" });
  const order = useQuery({ queryKey: ["purchase-order", id], queryFn: () => api<PurchaseOrderDto>(`/api/buying/purchase-orders/${id}`) });
  const tin = usePartyTin(order.data?.supplierId);
  if (!order.data) return <Loading error={order.error} />;
  const o = order.data;
  return (
    <Voucher back={<Link to="/buying/orders/$id" params={{ id }} className="back">← {o.number}</Link>} model={{
      title: t("print.purchaseOrder"), subtitle: t("print.purchaseOrderAm"), number: o.number, date: o.orderDate, status: o.status, total: o.netTotal,
      party: { label: t("inv.supplier"), name: o.supplierName, tin },
      fields: present([
        { label: t("print.requiredBy"), value: date(o.requiredBy) },
        { label: t("print.agreement"), value: o.agreementNumber },
        { label: t("print.requisition"), value: o.materialRequestNumber },
      ]),
      lines: [], priced: true, remark: o.remark,
      items: o.lines.map((l) => ({ code: l.itemCode, description: l.itemName, ...written(l), amount: l.amount })),
      note: t("print.purchaseOrderNote"),
      signatures: [t("voucher.prepared"), t("voucher.approved"), t("print.supplierAcceptance")],
    }} />
  );
}

/** A sales order confirmed to the customer. */
export function SalesOrderPrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { id } = useParams({ from: "/print/sales-order/$id" });
  const order = useQuery({ queryKey: ["sales-order", id], queryFn: () => api<SalesOrderDto>(`/api/selling/sales-orders/${id}`) });
  const tin = usePartyTin(order.data?.customerId);
  if (!order.data) return <Loading error={order.error} />;
  const o = order.data;
  return (
    <Voucher back={<Link to="/selling/orders/$id" params={{ id }} className="back">← {o.number}</Link>} model={{
      title: t("print.salesOrder"), subtitle: t("print.salesOrderAm"), number: o.number, date: o.orderDate, status: o.status, total: o.netTotal,
      party: { label: t("inv.customer"), name: o.customerName, tin },
      fields: [{ label: t("print.deliveryDate"), value: date(o.deliveryDate) }],
      lines: [], priced: true, remark: o.remark,
      items: o.lines.map((l) => ({ code: l.itemCode, description: l.itemName, ...written(l, l.discountPercent), amount: l.amount })),
      note: t("print.salesOrderNote"),
      signatures: [t("voucher.prepared"), t("voucher.approved"), t("print.customerAcceptance")],
    }} />
  );
}

/** A store or purchase requisition, signed by the department and the approver before the store or buyer acts on it. */
export function MaterialRequestPrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { id } = useParams({ from: "/print/material-request/$id" });
  const request = useQuery({ queryKey: ["material-request", id], queryFn: () => api<MaterialRequestDto>(`/api/stock/material-requests/${id}`) });
  if (!request.data) return <Loading error={request.error} />;
  const r = request.data;
  const purchase = r.type === "Purchase";
  return (
    <Voucher back={<Link to="/stock/material-requests/$id" params={{ id }} className="back">← {r.number}</Link>} model={{
      title: t(purchase ? "print.purchaseRequisition" : "print.storeRequisition"), subtitle: t(purchase ? "print.purchaseRequisitionAm" : "print.storeRequisitionAm"),
      number: r.number, date: r.date, status: r.status, total: 0, noWords: true,
      fields: present([
        { label: t("print.department"), value: r.department },
        { label: t("print.store"), value: [r.sourceWarehouseCode, r.warehouseCode].filter(Boolean).join(" → ") },
        { label: t("print.requiredBy"), value: date(r.requiredBy) },
        { label: t("print.approvedBy"), value: r.approvedBy },
      ]),
      lines: [], remark: r.remark,
      items: r.lines.map((l) => ({ code: l.itemCode, description: l.itemName, uom: l.uom, qty: l.qty })),
      signatures: [t("print.requestedBy"), t("print.departmentHead"), t("voucher.approved"), purchase ? t("print.buyer") : t("print.storeKeeper")],
    }} />
  );
}

/** The transporter's waybill: truck, driver, route, load and freight; signed at dispatch and on arrival. */
export function TransportOrderPrint() {
  const { t } = useTranslation();
  const { id } = useParams({ from: "/print/transport-order/$id" });
  const order = useQuery({ queryKey: ["transport-order", id], queryFn: () => api<TransportOrderDto>(`/api/buying/transport/orders/${id}`) });
  const warehouses = useWarehouses();
  const tin = usePartyTin(order.data?.transporterId);
  if (!order.data) return <Loading error={order.error} />;
  const o = order.data;
  const store = (wid?: string) => warehouses.data?.find((w) => w.id === wid)?.name;
  return (
    <Voucher back={<Link to="/buying/transport" className="back">← {t("nav.transport")}</Link>} model={{
      title: t("print.waybill"), subtitle: t("print.waybillAm"), number: o.number, date: o.date, status: o.stage === "Cancelled" ? "Cancelled" : o.stage === "Draft" ? "Draft" : "Submitted",
      total: o.amount, party: { label: t("print.transporter"), name: o.transporterName, tin },
      fields: present([
        { label: t("print.plate"), value: o.plateNumber },
        { label: t("print.driver"), value: [o.driverName, o.driverPhone].filter(Boolean).join(" · ") },
        { label: t("print.from"), value: store(o.fromWarehouseId) ?? o.fromPlace },
        { label: t("print.to"), value: store(o.toWarehouseId) },
        { label: t("print.distance"), value: `${o.distanceKm} km` },
        { label: t("print.load"), value: o.quintals != null ? `${o.quintals} qt × ${o.distanceKm} km × ${formatMoney(o.ratePerQuintalKm)}` : undefined },
        { label: t("inv.reference"), value: o.dispatchReference ?? o.purchaseOrderNumber },
      ]),
      lines: [{ label: t("print.freight"), amount: o.amount }], remark: o.remark,
      items: o.lines.length ? o.lines.map((l) => ({ code: l.itemCode, description: l.itemName, uom: l.uom, qty: l.qty })) : undefined,
      signatures: [t("print.dispatchedBy"), t("print.driver"), t("print.receivedAtStore"), t("voucher.approved")],
    }} />
  );
}

/** A per diem or expense claim as the employee signs it and finance pays it. */
export function ClaimPrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { id } = useParams({ from: "/print/claim/$id" });
  const claim = useQuery({ queryKey: ["claim", id], queryFn: () => api<PerDiemClaimDto>(`/api/hr/claims/${id}`) });
  if (!claim.data) return <Loading error={claim.error} />;
  const c = claim.data;
  const perDiem = c.kind === "PerDiem";
  const lines = perDiem
    ? [
      { label: t("print.perDiemLine", { days: c.days, rate: formatMoney(c.dailyRate) }), amount: c.perDiemAmount },
      ...(c.hotelRefund > 0 ? [{ label: t("print.hotelLine", { nights: c.nights }), amount: c.hotelRefund }] : []),
    ]
    : [{ label: c.purpose, amount: c.expenseAmount }];
  return (
    <Voucher back={<Link to="/hr/claims" className="back">← {t("nav.claims")}</Link>} model={{
      title: t(perDiem ? "print.perDiemClaim" : "print.expenseClaim"), subtitle: t(perDiem ? "print.perDiemClaimAm" : "print.expenseClaimAm"),
      number: c.number, date: c.date, status: c.state === "Cancelled" ? "Cancelled" : c.state === "Draft" ? "Draft" : "Submitted", total: c.total,
      party: { label: t("fields.employee"), name: c.employeeName },
      fields: present([
        { label: t("print.purpose"), value: c.purpose },
        { label: t("print.destination"), value: c.destination },
        { label: t("print.period"), value: c.fromDate ? `${date(c.fromDate)} – ${date(c.toDate)}` : undefined },
        { label: t("print.grade"), value: c.gradeCode },
        { label: t("print.approvedBy"), value: c.approvedBy },
        { label: t("print.paidFromAdvance"), value: c.advanceNumber },
      ]),
      lines, remark: c.paymentReference,
      signatures: [t("print.claimant"), t("print.departmentHead"), t("voucher.approved"), t("print.cashier")],
    }} />
  );
}

/** An advance request: what it is for, how much, by when it is accounted for. */
export function AdvancePrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { id } = useParams({ from: "/print/advance/$id" });
  const advance = useQuery({ queryKey: ["advance", id], queryFn: () => api<EmployeeAdvanceDto>(`/api/hr/advances/${id}`) });
  if (!advance.data) return <Loading error={advance.error} />;
  const a = advance.data;
  return (
    <Voucher back={<Link to="/hr/advances" className="back">← {t("nav.advances")}</Link>} model={{
      title: t("print.advance"), subtitle: t("print.advanceAm"), number: a.number, date: a.date,
      status: a.state === "Cancelled" ? "Cancelled" : a.state === "Draft" ? "Draft" : "Submitted", total: a.amount,
      party: { label: t("fields.employee"), name: a.employeeName },
      fields: present([{ label: t("print.settleBy"), value: date(a.settleBy) }, { label: t("print.approvedBy"), value: a.approvedBy }]),
      lines: [{ label: a.purpose, amount: a.amount }], note: t("print.advanceNote"),
      signatures: [t("print.requestedBy"), t("print.departmentHead"), t("voucher.approved"), t("print.cashier")],
    }} />
  );
}

/** The clearance certificate: each department's clearance, then the final settlement. */
export function ClearancePrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { id } = useParams({ from: "/print/separation/$id" });
  const separation = useQuery({ queryKey: ["separation", id], queryFn: () => api<SeparationDto>(`/api/hr/separations/${id}`) });
  if (!separation.data) return <Loading error={separation.error} />;
  const s = separation.data;
  return (
    <Voucher back={<Link to="/hr/separations" className="back">← {t("nav.separations")}</Link>} model={{
      title: t("print.clearance"), subtitle: t("print.clearanceAm"), number: s.number, date: s.lastWorkingDay,
      status: s.state === "Cancelled" ? "Cancelled" : s.state === "Draft" ? "Draft" : "Submitted", total: s.netSettlement, lines: [],
      party: { label: t("fields.employee"), name: s.employeeName },
      fields: [
        { label: t("print.employedFrom"), value: date(s.dateOfJoining) },
        { label: t("print.lastDay"), value: date(s.lastWorkingDay) },
        { label: t("print.reason"), value: t(`separations.reasons.${s.reason}`, { defaultValue: s.reason }) },
        { label: t("print.service"), value: t("print.years", { years: s.serviceYears }) },
      ],
      body: <>
        <p>{t("print.clearanceText", { employee: s.employeeName })}</p>
        <table className="table">
          <thead><tr><th>{t("print.department")}</th><th>{t("print.cleared")}</th><th>{t("print.by")}</th><th>{t("print.remark")}</th><th>{t("print.signature")}</th></tr></thead>
          <tbody>{s.clearance.map((c) => (
            <tr key={c.department}><td>{c.department}</td><td>{c.cleared ? `✓ ${date(c.clearedAt?.slice(0, 10))}` : "—"}</td><td>{c.clearedBy ?? ""}</td><td>{c.remark ?? ""}</td><td className="sign-cell" /></tr>
          ))}</tbody>
        </table>
        <h3>{t("print.settlement")}</h3>
        <table className="table">
          <tbody>
            <tr><td>{t("print.severance", { days: s.severanceDays + s.additionalDays })}</td><td className="num">{formatMoney(s.severanceAmount)}</td></tr>
            <tr><td>{t("print.leavePay", { days: s.leaveDays })}</td><td className="num">{formatMoney(s.leavePay)}</td></tr>
            <tr><td>{t("print.advancesOwed")}</td><td className="num">−{formatMoney(s.advancesOutstanding)}</td></tr>
          </tbody>
          <tfoot><tr className="report-total"><td>{t("print.net")}</td><td className="num">{formatMoney(s.netSettlement)}</td></tr></tfoot>
        </table>
      </>,
      signatures: [t("print.hr"), t("print.finance"), t("print.employeeSignature")],
    }} />
  );
}

/** A disciplinary measure as the letter handed to the employee, who signs that they received it. */
export function DisciplinePrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { company } = useSession();
  const { id } = useParams({ from: "/print/discipline/$id" });
  const list = useQuery({ queryKey: ["disciplinary-actions", company?.id], queryFn: () => api<DisciplinaryActionDto[]>(`/api/hr/disciplinary-actions?companyId=${company!.id}`), enabled: !!company });
  if (!list.data) return <Loading error={list.error} />;
  const a = list.data.find((x) => x.id === id);
  if (!a) return <MessageStrip tone="negative">{t("voucher.notFound")}</MessageStrip>;
  return (
    <Voucher back={<Link to="/hr/discipline" className="back">← {t("nav.discipline")}</Link>} model={{
      title: t("print.disciplineLetter"), subtitle: t("print.disciplineLetterAm"), number: a.number, date: a.date, status: a.status, total: 0, lines: [],
      party: { label: t("print.to"), name: a.employeeName },
      fields: [{ label: t("print.subject"), value: a.typeName }],
      body: <>
        <p>{t("print.disciplineText1", { incident: date(a.incidentDate), what: a.description })}</p>
        <p>{t("print.disciplineText2", { measure: a.typeName.toLocaleLowerCase() })}
          {a.suspensionFrom && <> {t("print.suspensionText", { from: date(a.suspensionFrom), to: date(a.suspensionTo) })}</>}
          {" "}{a.expiresOn ? t("print.onRecordUntil", { until: date(a.expiresOn) }) : ""}</p>
        <p>{t("print.disciplineText3")}</p>
      </>,
      signatures: [t("print.hrManager"), t("print.employeeReceived")],
    }} />
  );
}

/** A guarantee: the guarantor's undertaking for an employee, or the company's letter confirming an employee stands as guarantor. */
export function GuaranteePrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { company } = useSession();
  const { id } = useParams({ from: "/print/guarantee/$id" });
  const list = useQuery({ queryKey: ["guarantees", company?.id], queryFn: () => api<EmployeeGuaranteeDto[]>(`/api/hr/guarantees?companyId=${company!.id}`), enabled: !!company });
  if (!list.data) return <Loading error={list.error} />;
  const g = list.data.find((x) => x.id === id);
  if (!g) return <MessageStrip tone="negative">{t("voucher.notFound")}</MessageStrip>;
  const status = g.state === "Cancelled" ? "Cancelled" : g.state === "Draft" ? "Draft" : "Submitted";
  const back = <Link to="/hr/guarantees" className="back">← {t("nav.guarantees")}</Link>;
  if (g.kind === "ForOthers") {
    return (
      <Voucher back={back} model={{
        title: t("print.guaranteeLetter"), subtitle: t("print.guaranteeLetterAm"), number: g.number, date: g.date, status, total: 0, lines: [],
        party: { label: t("print.to"), name: g.beneficiary ?? "" },
        fields: present([{ label: t("print.address"), value: g.beneficiaryAddress }]),
        body: <>
          <p>{t("print.guaranteeLetterText", { employee: g.employeeName, company: company?.name, person: g.guaranteedPerson })}
            {g.amount != null && <> {t("print.guaranteeAmount", { amount: formatMoney(g.amount) })}</>}</p>
          <p>{t("print.guaranteeLetterText2")}</p>
        </>,
        signatures: [t("print.hrManager"), t("print.generalManager")],
      }} />
    );
  }
  const p = g.guarantor;
  return (
    <Voucher back={back} model={{
      title: t("print.guarantorForm"), subtitle: t("print.guarantorFormAm"), number: g.number, date: g.date, status, total: 0, lines: [],
      party: { label: t("print.guarantor"), name: p?.fullName ?? "" },
      fields: present([
        { label: t("print.born"), value: date(p?.dateOfBirth) },
        { label: t("print.address"), value: [p?.subCity, p?.woreda && `${t("guarantees.woreda")} ${p.woreda}`, p?.kebele && `${t("guarantees.kebele")} ${p.kebele}`, p?.houseNumber && `${t("guarantees.houseNumber")} ${p.houseNumber}`].filter(Boolean).join(", ") },
        { label: t("guarantees.phone"), value: p?.phone },
        { label: t("guarantees.placeOfWork"), value: p?.placeOfWork },
        { label: t("guarantees.monthlyIncome"), value: p?.monthlyIncome != null ? formatMoney(p.monthlyIncome) : undefined },
        { label: t("guarantees.collateral"), value: g.collateralTypeName ? `${g.collateralTypeName}${g.collateralValue != null ? ` · ${formatMoney(g.collateralValue)}` : ""}${g.collateralDescription ? ` · ${g.collateralDescription}` : ""}` : undefined },
      ]),
      body: <>
        <p>{t("print.guarantorText", { guarantor: p?.fullName, employee: g.employeeName, company: company?.name })}</p>
        {g.witnesses.length > 0 && <p>{t("print.witnessedBy", { names: g.witnesses.map((w) => w.employeeName).join(", ") })}</p>}
      </>,
      signatures: [t("print.guarantorSignature"), ...g.witnesses.slice(0, 2).map((w) => `${t("print.witness")} · ${w.employeeName}`), t("print.hr")],
    }} />
  );
}

/** The handover form of an asset lent out: what, to whom, until when; signed out and back in. */
export function AssetLoanPrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { company } = useSession();
  const { id } = useParams({ from: "/print/asset-loan/$id" });
  const list = useQuery({ queryKey: ["asset-loans", company?.id], queryFn: () => api<AssetLoanDto[]>(`/api/assets/loans?companyId=${company!.id}`), enabled: !!company });
  if (!list.data) return <Loading error={list.error} />;
  const l = list.data.find((x) => x.id === id);
  if (!l) return <MessageStrip tone="negative">{t("voucher.notFound")}</MessageStrip>;
  return (
    <Voucher back={<Link to="/assets/loans" className="back">← {t("nav.assetLoans")}</Link>} model={{
      title: t("print.assetLoan"), subtitle: t("print.assetLoanAm"), number: l.number, date: l.startDate, status: l.status === "Cancelled" ? "Cancelled" : "Submitted",
      total: 0, noWords: true, lines: [], party: { label: t("print.borrower"), name: l.borrowerName },
      fields: present([
        { label: t("print.owner"), value: l.ownerName },
        { label: t("print.expectedBack"), value: l.expectedReturnDate ? date(l.expectedReturnDate) : undefined },
        { label: t("print.returnedOn"), value: l.returnedOn ? date(l.returnedOn) : undefined },
      ]),
      items: [{ code: l.assetNumber, description: l.assetDescription, uom: t("print.each"), qty: 1 }], remark: l.remark,
      note: t("print.assetLoanNote"),
      signatures: [t("print.handedOverBy"), t("print.receivedByBorrower"), t("voucher.approved"), t("print.returnedChecked")],
    }} />
  );
}

/** The letter of a promotion or transfer, one page for each employee on it. */
export function JobChangePrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { id } = useParams({ from: "/print/job-change/$id" });
  const change = useQuery({ queryKey: ["job-change", id], queryFn: () => api<JobChangeDto>(`/api/hr/job-changes/${id}`) });
  if (!change.data) return <Loading error={change.error} />;
  const c = change.data;
  const promotion = c.kind === "Promotion";
  return (
    <>
      {c.lines.map((l, i) => (
        <Voucher key={l.employeeId} back={i === 0 ? <Link to="/hr/job-changes" className="back">← {t("nav.jobChanges")}</Link> : <span />} model={{
          title: t(promotion ? "print.promotionLetter" : "print.transferLetter"), subtitle: t(promotion ? "print.promotionLetterAm" : "print.transferLetterAm"),
          number: c.number, date: c.date, status: c.status, total: 0, lines: [], party: { label: t("print.to"), name: l.employeeName },
          fields: [{ label: t("print.subject"), value: t(promotion ? "print.promotionSubject" : "print.transferSubject") }],
          body: <>
            <p>{t(promotion ? "print.promotionText" : "print.transferText", {
              from: [l.fromDesignation, l.fromDepartment, l.fromLocation].filter(Boolean).join(", ") || "—",
              to: [l.toDesignation, l.toDepartment, l.toLocation].filter(Boolean).join(", "), date: date(c.date),
            })}</p>
            {promotion && l.toGradeCode && <p>{t("print.promotionPay", { grade: l.toGradeCode, step: l.toStep, pay: l.toBase != null ? formatMoney(l.toBase) : "—" })}</p>}
            <p>{t("print.jobChangeReason", { reason: c.reason })}</p>
            <p>{t("print.jobChangeClose")}</p>
          </>,
          signatures: [t("print.hrManager"), t("print.generalManager"), t("print.employeeReceived")],
        }} />
      ))}
    </>
  );
}

/** An internal vacancy as it goes on the notice board while open; once scored, the ranking sheet the committee signs. */
export function VacancyPrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { id } = useParams({ from: "/print/vacancy/$id" });
  const vacancy = useQuery({ queryKey: ["vacancy", id], queryFn: () => api<VacancyDto>(`/api/hr/vacancies/${id}`) });
  if (!vacancy.data) return <Loading error={vacancy.error} />;
  const v = vacancy.data;
  const notice = v.state === "Draft" || v.state === "Open";
  return (
    <Voucher back={<Link to="/hr/vacancies" className="back">← {t("nav.vacancies")}</Link>} model={{
      title: t(notice ? "print.vacancyNotice" : "print.vacancyRanking"), subtitle: t(notice ? "print.vacancyNoticeAm" : "print.vacancyRankingAm"), number: v.number, date: v.date,
      status: v.state === "Cancelled" ? "Cancelled" : v.state === "Draft" ? "Draft" : "Submitted", total: 0, lines: [],
      fields: [
        { label: t("jobs.designation"), value: v.designation },
        { label: t("jobs.department"), value: [v.department, v.location].filter(Boolean).join(" · ") },
        ...(v.gradeCode ? [{ label: t("scale.grade"), value: v.gradeCode }] : []),
        { label: t("vacancies.positions"), value: String(v.positions) },
        { label: t("vacancies.closes"), value: date(v.closingDate) },
        { label: t("vacancies.passMark"), value: String(v.passMark) },
      ],
      body: notice ? <>
        <p>{t("print.vacancyText", { designation: v.designation, department: v.department, date: date(v.closingDate) })}</p>
        {v.requirements && <><h3>{t("vacancies.requirements")}</h3><p>{v.requirements}</p></>}
        <h3>{t("vacancies.criteria")}</h3>
        <table className="table"><tbody>{v.criteria.map((c) => <tr key={c.name}><td>{c.name}</td><td className="num">{c.weight}</td></tr>)}</tbody></table>
        <p>{t("print.vacancyApply")}</p>
      </> : <>
        <table className="table">
          <thead><tr><th className="num">{t("vacancies.rank")}</th><th>{t("fields.employee")}</th>{v.criteria.map((c) => <th key={c.name} className="num">{c.name} /{c.weight}</th>)}<th className="num">{t("vacancies.total")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{v.applicants.map((a) => (
            <tr key={a.employeeId}><td className="num">{a.rank ?? "—"}</td><td>{a.employeeName}</td>{v.criteria.map((c) => <td key={c.name} className="num">{a.scores[c.name] ?? "—"}</td>)}
              <td className="num">{a.total ?? "—"}</td><td>{t(`vacancies.applicantStates.${a.status}`)}{a.rejectReason ? ` · ${a.rejectReason}` : ""}</td></tr>
          ))}</tbody>
        </table>
      </>,
      signatures: notice ? [t("print.hrManager")] : [t("print.committeeChair"), t("print.committeeMember"), t("print.committeeMember"), t("print.hrManager")],
    }} />
  );
}

/** The education commitment agreement the employee, the guarantor, the witnesses and the company sign. */
export function TrainingCommitmentPrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { company } = useSession();
  const { id } = useParams({ from: "/print/training-commitment/$id" });
  const q = useQuery({ queryKey: ["training-commitment", id], queryFn: () => api<TrainingCommitmentDto>(`/api/hr/training-commitments/${id}`) });
  if (!q.data) return <Loading error={q.error} />;
  const c = q.data;
  const g = c.guarantor;
  return (
    <Voucher back={<Link to="/hr/training" className="back">← {t("nav.training")}</Link>} model={{
      title: t("print.commitment"), subtitle: t("print.commitmentAm"), date: c.startDate, status: c.status === "Rejected" ? "Cancelled" : c.status === "Pending" ? "Draft" : "Submitted",
      total: 0, lines: [], party: { label: t("fields.employee"), name: c.employeeName },
      fields: [
        { label: t("training.program"), value: `${c.program} (${c.level})` },
        { label: t("training.institution"), value: c.institution },
        { label: t("training.study"), value: `${date(c.startDate)} – ${date(c.endDate)}` },
        { label: t("training.cost"), value: formatMoney(c.cost) },
        { label: t("training.serviceMonths"), value: `${c.serviceMonths} · ${t("training.until", { date: date(c.serviceEnds) })}` },
      ],
      body: <>
        <p>{t("print.commitmentText", { employee: c.employeeName, company: company?.name, program: c.program, institution: c.institution, cost: formatMoney(c.cost), months: c.serviceMonths, end: date(c.endDate) })}</p>
        <p>{t("print.commitmentRepay")}</p>
        {c.employeeObligation && <><h3>{t("training.employeeObligation")}</h3><p>{c.employeeObligation}</p></>}
        {c.companyObligation && <><h3>{t("training.companyObligation")}</h3><p>{c.companyObligation}</p></>}
        <h3>{t("print.guarantor")}</h3>
        <p>{t("print.commitmentGuarantor", { guarantor: g.fullName, employee: c.employeeName })}</p>
        <p className="small">{[g.subCity, g.woreda && `${t("guarantees.woreda")} ${g.woreda}`, g.kebele && `${t("guarantees.kebele")} ${g.kebele}`, g.houseNumber && `${t("guarantees.houseNumber")} ${g.houseNumber}`, g.phone, g.workplace,
          g.monthlySalary != null ? formatMoney(g.monthlySalary) : null].filter(Boolean).join(" · ")}</p>
      </>,
      signatures: [c.employeeName, g.fullName, ...c.witnesses.map((w) => `${t("print.witness")}: ${w}`), t("print.hrManager"), t("print.generalManager")],
    }} />
  );
}

/** A request for quotation as sent to suppliers; once closed, the comparison sheet the purchase committee signs. */
export function RfqPrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { id } = useParams({ from: "/print/rfq/$id" });
  const q = useQuery({ queryKey: ["rfq", id], queryFn: () => api<RfqDto>(`/api/buying/rfqs/${id}`) });
  if (!q.data) return <Loading error={q.error} />;
  const r = q.data;
  const request = r.state === "Draft" || r.state === "Open";
  return (
    <Voucher back={<Link to="/buying/rfqs" className="back">← {t("nav.rfqs")}</Link>} model={{
      title: t(request ? "print.rfq" : "print.rfqComparison"), subtitle: t(request ? "print.rfqAm" : "print.rfqComparisonAm"), number: r.number, date: r.date,
      status: r.state === "Cancelled" ? "Cancelled" : r.state === "Draft" ? "Draft" : "Submitted", total: 0, lines: [],
      fields: [
        { label: t("rfq.closes"), value: date(r.closingDate) },
        { label: t("buy.requiredBy"), value: date(r.requiredBy) },
        ...(r.materialRequestNumber ? [{ label: t("mr.request"), value: r.materialRequestNumber }] : []),
      ],
      body: request ? <>
        <p>{t("print.rfqText", { date: date(r.closingDate) })}</p>
        <table className="table"><thead><tr><th>#</th><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("rfq.unitPrice")}</th><th className="num">{t("cash.amount")}</th></tr></thead>
          <tbody>{r.lines.map((l, i) => <tr key={l.itemId}><td>{i + 1}</td><td>{l.itemCode} · {l.itemName}</td><td className="num">{l.qty} {l.uom}</td><td /><td /></tr>)}</tbody></table>
        {r.terms && <><h3>{t("rfq.terms")}</h3><p>{r.terms}</p></>}
        <p className="small">{t("print.rfqSupplier")}</p>
      </> : <>
        <table className="table">
          <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th>{r.quotations.map((x) => <th key={x.supplierId} className="num">{x.supplierName}</th>)}</tr></thead>
          <tbody>{r.lines.map((l) => <tr key={l.itemId}><td>{l.itemCode}</td><td className="num">{l.qty}</td>
            {r.quotations.map((x) => { const rate = x.prices.find((p) => p.itemId === l.itemId)?.rate; return <td key={x.supplierId} className="num">{rate == null ? "—" : formatMoney(rate)}{r.lowest[l.itemId] === x.supplierId ? " *" : ""}</td>; })}</tr>)}</tbody>
          <tfoot><tr><th colSpan={2}>{t("rfq.total")}</th>{r.quotations.map((x) => <th key={x.supplierId} className="num">{formatMoney(x.total)}</th>)}</tr></tfoot>
        </table>
        <p className="small">{t("print.rfqLowest")}</p>
        {r.awards.length > 0 && <><h3>{t("rfq.award")}</h3>
          <ul>{r.awards.map((a) => <li key={a.itemId}>{r.lines.find((l) => l.itemId === a.itemId)?.itemCode} → {a.supplierName} · {formatMoney(a.amount)}{a.reason ? ` · ${a.reason}` : ""}</li>)}</ul></>}
      </>,
      signatures: request ? [t("print.purchaser")] : [t("print.committeeChair"), t("print.committeeMember"), t("print.committeeMember"), t("print.purchaser")],
    }} />
  );
}

/** The pro-forma invoice: what the customer would pay, with VAT, how long the prices hold, delivery and payment terms. Not a tax invoice. */
export function QuotationPrint() {
  const { t } = useTranslation();
  const date = useDate();
  const { id } = useParams({ from: "/print/quotation/$id" });
  const q = useQuery({ queryKey: ["quotation", id], queryFn: () => api<SalesQuotationDto>(`/api/selling/quotations/${id}`) });
  if (!q.data) return <Loading error={q.error} />;
  const x = q.data;
  return (
    <Voucher back={<Link to="/selling/quotations" className="back">← {t("nav.quotations")}</Link>} model={{
      title: t("print.proforma"), subtitle: t("print.proformaAm"), number: x.number, date: x.date, status: x.state === "Cancelled" ? "Cancelled" : x.state === "Draft" ? "Draft" : "Submitted",
      total: x.grandTotal, party: { label: t("inv.customer"), name: x.customerName ?? x.prospectName ?? "", tin: x.tin ?? undefined },
      fields: [
        { label: t("qtn.validUntil"), value: date(x.validUntil) },
        ...(x.deliveryTerms ? [{ label: t("qtn.delivery"), value: x.deliveryTerms }] : []),
        ...(x.paymentTerms ? [{ label: t("rfq.payment"), value: x.paymentTerms }] : []),
        ...(x.discountTotal > 0 ? [{ label: t("qtn.discountTotal"), value: formatMoney(x.discountTotal) }] : []),
        { label: t("inv.net"), value: formatMoney(x.netTotal) },
        { label: t("qtn.vat", { rate: x.vatPercent }), value: formatMoney(x.vatAmount) },
        { label: t("common.total"), value: formatMoney(x.grandTotal) },
      ],
      lines: [], priced: true, remark: x.remark ?? undefined,
      items: x.lines.map((l) => ({ code: l.itemCode, description: l.discountPercent ? `${l.itemName} (−${l.discountPercent}%)` : l.itemName, ...written({ ...l, rate: l.netRate }, l.discountPercent), amount: l.amount })),
      note: t("print.proformaNote", { date: date(x.validUntil) }),
      signatures: [t("voucher.prepared"), t("voucher.approved")],
    }} />
  );
}

/** The receipt for a customer's advance, with the VAT it contains (VAT is due when an advance is received). */
export function CustomerAdvancePrint() {
  const { t } = useTranslation();
  const { company } = useSession();
  const { id } = useParams({ from: "/print/customer-advance/$id" });
  const list = useQuery({ queryKey: ["advances", company?.id, ""], queryFn: () => api<CustomerAdvanceDto[]>(`/api/accounting/advances?companyId=${company!.id}`), enabled: !!company });
  const tin = usePartyTin(list.data?.find((x) => x.id === id)?.customerId);
  if (!list.data) return <Loading error={list.error} />;
  const a = list.data.find((x) => x.id === id);
  if (!a) return <MessageStrip tone="negative">{t("voucher.notFound")}</MessageStrip>;
  return (
    <Voucher back={<Link to="/accounting/advances" className="back">← {t("nav.customerAdvances")}</Link>} model={{
      title: t("print.advance"), subtitle: t("print.advanceAm"), number: a.number, date: a.postingDate, status: a.status, total: a.amount,
      party: { label: t("inv.customer"), name: a.customerName, tin },
      fields: [
        ...(a.orderReference ? [{ label: t("adv.order"), value: a.orderReference }] : []),
        ...(a.reference ? [{ label: t("adv.reference"), value: a.reference }] : []),
        { label: t("adv.net"), value: formatMoney(a.amount - a.vatAmount) },
        { label: t("adv.vatOf", { rate: a.vatPercent }), value: formatMoney(a.vatAmount) },
      ],
      lines: [{ account: a.bankAccountCode, label: t("print.advanceLine", { customer: a.customerName }), debit: a.amount, credit: 0 }],
      note: t("print.advanceNote"),
      signatures: [t("voucher.prepared"), t("voucher.received")],
    }} />
  );
}

