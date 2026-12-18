import i18n from "i18next";
import { useSession } from "../../app/context";
import { formatDate } from "../../lib/ethiopian";
import type { BillDto, OrderDto, OutletDto } from "../../lib/types";
import { birr, clock } from "./outlet";

/**
 * The paper for the guest, always in Amharic and English: the bill to look at before paying (no number yet), or what was paid.
 * It says that it is not a tax invoice: that is the receipt of the sales register machine.
 */
export function Receipt({ outlet, bill, order }: { outlet: OutletDto; bill: BillDto; order?: OrderDto }) {
  const { company } = useSession();
  const [am, en] = [i18n.getFixedT("am"), i18n.getFixedT("en")];
  const both = (key: string, options?: Record<string, unknown>) => { const [a, e] = [am(key, options), en(key, options)]; return a === e ? a : `${a} / ${e}`; };
  const Row = ({ label, amount }: { label: string; amount: number }) => <div><dt>{label}</dt><dd>{birr(amount)}</dd></div>;
  const at = bill.number ? bill.at : new Date().toISOString();
  const day = bill.number ? bill.businessDay : order?.businessDay ?? bill.businessDay;
  const back = bill.payments.filter((p) => p.amount < 0);
  return (
    <section className="till-receipt">
      <header>
        <h2>{outlet.name}</h2>
        {company && <p>{company.name}<br />{both("rest.tin")}: {company.tin}{company.vatRegistrationNumber && <><br />{both("rest.vatNumber")}: {company.vatRegistrationNumber}</>}</p>}
        {(outlet.address || outlet.phone) && <p>{[outlet.address, outlet.phone].filter(Boolean).join(" · ")}</p>}
        <h1>{both(bill.number ? "rest.receipt" : "rest.guestBill")}</h1>
        <strong>{both("rest.notTaxInvoice")}</strong>
      </header>
      <p>{[bill.number, order?.number].filter(Boolean).join(" · ")}{(bill.number || order) && <br />}
        {formatDate(day, "Both", false)} {clock(at)}
        {order?.tables.length ? <><br />{both("rest.table")}: {order.tables.map((x) => x.name).join(", ")}</> : order ? <><br />{both(`rest.service.${order.service}`)}{order.guestName && ` · ${order.guestName}`}</> : null}
        {bill.cashier && bill.number && <><br />{both("rest.cashier")}: {bill.cashier}</>}
        {bill.buyerName && <><br />{both("rest.buyer")}: {bill.buyerName}{bill.buyerTin && ` · ${both("rest.tin")} ${bill.buyerTin}`}</>}</p>
      <ul>{bill.lines.map((l) => (
        <li key={l.orderLineId}><span><b>{l.quantity} ×</b> {l.amharicName && l.amharicName !== l.name ? `${l.amharicName} / ${l.name}` : l.name}{l.addOns.map((a) => <small key={a.name}>+ {a.amharicName ?? a.name}</small>)}</span><span>{birr(l.amount)}</span></li>))}</ul>
      <dl>
        {bill.discount > 0 && <Row label={both("rest.discount")} amount={-bill.discount} />}
        <div className="sum"><dt>{both("common.total")}</dt><dd>{birr(bill.total)}</dd></div>
        <div><dt>{both("rest.ofWhich")}:</dt><dd /></div>
        <Row label={both("rest.net")} amount={bill.net - bill.packaging} />
        {bill.packaging > 0 && <Row label={both("rest.packaging")} amount={bill.packaging} />}
        {bill.serviceCharge > 0 && <Row label={both("rest.charge")} amount={bill.serviceCharge} />}
        {bill.tax > 0 && <Row label={both(`rest.taxName.${bill.taxName}`, { percent: bill.taxPercent })} amount={bill.tax} />}
      </dl>
      {bill.payments.length > 0 && <dl>{bill.payments.filter((p) => p.amount > 0).map((p) => <div key={p.id}><dt>{both(`rest.method.${p.method}`)}{p.transactionNumber && <small>{p.transactionNumber}</small>}
        {p.change ? <small>{both("rest.received")} {birr(p.tendered!)} · {both("rest.change")} {birr(p.change)}</small> : null}</dt><dd>{birr(p.amount)}</dd></div>)}
        {back.map((p) => <div key={p.id}><dt>{both("rest.refunded")} · {both(`rest.method.${p.method}`)}</dt><dd>{birr(p.amount)}</dd></div>)}</dl>}
      {bill.fiscalReceiptNumber && <p>{both("rest.fiscalReceipt")}: {bill.fiscalReceiptNumber}</p>}
      <footer>{both("rest.thanks")}</footer>
    </section>
  );
}
