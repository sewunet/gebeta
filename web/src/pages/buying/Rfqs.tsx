import { useMemo, useState, type FormEvent } from "react";
import { stateSteps } from "../../lib/lifecycle";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useItems, useParties, useWarehouses } from "../../lib/queries";
import { rightsOn, type RfqDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectStatus, type Tone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";

const TONE: Record<string, Tone> = { Draft: "critical", Open: "information", Closed: "critical", Awarded: "positive", Cancelled: "neutral" };
const addDays = (iso: string, n: number) => new Date(Date.parse(iso) + n * 86_400_000).toISOString().slice(0, 10);

/** Requests for quotation: three quotations from suppliers, compared line by line, each line awarded, draft purchase orders made. */
export function Rfqs() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const parties = useParties();
  const items = useItems();
  const warehouses = useWarehouses();
  const [state, setState] = useState("");
  const [creating, setCreating] = useState(false);
  // What the form is for: a new request, a draft edited (it keeps its number), or a cancelled one amended under a new number.
  const [form, setForm] = useState<{ mode: "new" | "edit" | "amend"; source?: RfqDto }>({ mode: "new" });
  const [lines, setLines] = useState([{ itemId: "", qty: "", warehouseId: "" }]);
  const [openId, setOpenId] = useState<string | null>(null);
  const [quoting, setQuoting] = useState<string | null>(null);
  const [awarding, setAwarding] = useState(false);
  const [choices, setChoices] = useState<Record<string, { supplierId: string; reason: string }>>({});
  const [invite, setInvite] = useState("");
  const may = rightsOn(me, "buying.rfq");
  const suppliers = (parties.data ?? []).filter((p) => p.type !== "Customer");
  const list = useQuery({ queryKey: ["rfqs", company?.id], queryFn: () => api<RfqDto[]>(`/api/buying/rfqs?companyId=${company!.id}`), enabled: !!company });
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ["rfqs"] });
  const create = useMutation({ mutationFn: (body: object) => (form.mode === "edit" ? put<RfqDto>(`/api/buying/rfqs/${form.source!.id}`, body)
    : post<RfqDto>("/api/buying/rfqs", form.mode === "amend" ? { ...body, amendedFromId: form.source!.id } : body)),
    onSuccess: (r) => { setCreating(false); setOpenId(r.id); refresh(); } });
  const startForm = (mode: "new" | "edit" | "amend", source?: RfqDto) => {
    create.reset();
    setForm({ mode, source });
    setLines(source?.lines.length ? source.lines.map((l) => ({ itemId: l.itemId, qty: String(l.qty), warehouseId: l.warehouseId ?? "" })) : [{ itemId: "", qty: "", warehouseId: "" }]);
    setOpenId(null);
    setCreating(true);
  };
  const act = useMutation({ mutationFn: ({ path, body, method }: { path: string; body?: object; method?: "PUT" }) =>
    method === "PUT" ? put<RfqDto>(`/api/buying/rfqs/${openId}/${path}`, body) : post<RfqDto>(`/api/buying/rfqs/${openId}/${path}`, body),
    onSuccess: () => { setQuoting(null); setAwarding(false); setInvite(""); refresh(); } });
  const rows = useMemo(() => (list.data ?? []).filter((r) => !state || r.state === state), [list.data, state]);
  const r = list.data?.find((x) => x.id === openId) ?? null;
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const quote = r?.quotations.find((q) => q.supplierId === quoting);

  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({ companyId: company.id, date: form.source ? form.source.date : null, closingDate: f.get("closingDate"), requiredBy: f.get("requiredBy"), supplierIds: f.getAll("supplierIds"),
      materialRequestNumber: f.get("mr") || null, terms: f.get("terms") || null,
      lines: lines.filter((l) => l.itemId && Number(l.qty) > 0).map((l) => ({ itemId: l.itemId, qty: Number(l.qty), warehouseId: l.warehouseId || null })) });
  };
  const onQuote = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const supplierId = (f.get("supplierId") as string) || quoting!;
    act.mutate({ path: `quotations/${supplierId}`, method: "PUT", body: {
      reference: f.get("reference") || null, quotedOn: f.get("quotedOn"), validUntil: f.get("validUntil"), deliveryDays: f.get("deliveryDays") ? Number(f.get("deliveryDays")) : null,
      paymentTerms: f.get("paymentTerms") || null, prices: r!.lines.map((l) => ({ itemId: l.itemId, rate: f.get(`p-${l.itemId}`) ? Number(f.get(`p-${l.itemId}`)) : null })) } });
  };
  const openAward = () => {
    act.reset();
    setChoices(Object.fromEntries(r!.lines.map((l) => [l.itemId, { supplierId: r!.lowest[l.itemId] ?? "", reason: "" }])));
    setAwarding(true);
  };
  const validOffers = (itemId: string) => (r?.quotations ?? []).filter((q) => !q.expired && q.prices.find((p) => p.itemId === itemId)?.rate != null);

  return (
    <>
      <ListReport title={t("nav.rfqs")}
        filters={<FilterBar><FilterField label={t("fields.status")}><select value={state} onChange={(e) => setState(e.target.value)}><option value="">{t("ui.all")}</option>
          {Object.keys(TONE).map((s) => <option key={s} value={s}>{t(`rfq.states.${s}`)}</option>)}</select></FilterField></FilterBar>}
        tableTitle={t("nav.rfqs")} count={rows.length}
        toolbar={may.create && <button onClick={() => startForm("new")}>{t("rfq.new")}</button>}>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th>{t("rfq.items")}</th><th>{t("rfq.closes")}</th><th className="num">{t("rfq.quotations")}</th>
              <th>{t("rfq.orders")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((x) => (
              <tr key={x.id} className="navigable" tabIndex={0} onClick={() => setOpenId(x.id)} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(x.id); }}>
                <td data-label={t("fields.number")} className="mono">{x.number}</td>
                <td data-label={t("attendance.date")}>{date(x.date)}</td>
                <td data-label={t("rfq.items")}>{x.lines.map((l) => l.itemCode).join(", ")}{x.materialRequestNumber && <span className="muted small"> · {x.materialRequestNumber}</span>}</td>
                <td data-label={t("rfq.closes")}>{date(x.closingDate)}</td>
                <td data-label={t("rfq.quotations")} className={`num ${x.quotations.length < 3 && x.state !== "Draft" ? "neg" : ""}`}>{x.quotations.length} / {x.invited.length}</td>
                <td data-label={t("rfq.orders")} className="mono small">{x.orders.length ? x.orders.map((o) => <div key={o}>{o}</div>) : "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[x.state] ?? "neutral"}>{t(`rfq.states.${x.state}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={creating} wide title={form.source ? t(`lifecycle.${form.mode}Title`, { number: form.source.number ?? "" }) : t("rfq.new")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="rfq-form" disabled={create.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="rfq-form" className="dialog-form" onSubmit={onCreate} key={`${form.mode}-${form.source?.id ?? "new"}`}>
          {form.source && <FormModeNote mode={form.mode} number={form.source.number} status={form.source.status} />}
          <div className="form-columns">
            <label>{t("rfq.closes")}<span className="required" aria-hidden>*</span><DateField name="closingDate" required defaultValue={form.source?.closingDate ?? addDays(todayIso(), 7)} /></label>
            <label>{t("buy.requiredBy")}<span className="required" aria-hidden>*</span><DateField name="requiredBy" required defaultValue={form.source?.requiredBy ?? addDays(todayIso(), 30)} /></label>
            <label>{t("mr.request")}<input name="mr" maxLength={60} placeholder="MRQ-…" defaultValue={form.source?.materialRequestNumber ?? ""} /></label>
          </div>
          <h3>{t("rfq.items")}</h3>
          {lines.map((l, i) => (
            <div className="inline-fields" key={i}>
              <SearchSelect value={l.itemId} onChange={(e) => setLines(lines.map((x, j) => (j === i ? { ...x, itemId: e.target.value } : x)))} aria-label={t("nav.items")} required={i === 0}>
                <option value="">—</option>{items.data?.filter((it) => it.isActive).map((it) => <option key={it.id} value={it.id}>{it.code} · {it.name}</option>)}</SearchSelect>
              <input type="number" min={0} step="any" value={l.qty} onChange={(e) => setLines(lines.map((x, j) => (j === i ? { ...x, qty: e.target.value } : x)))} placeholder={t("stock.qty")} aria-label={t("stock.qty")} style={{ width: 100 }} />
              <select value={l.warehouseId} onChange={(e) => setLines(lines.map((x, j) => (j === i ? { ...x, warehouseId: e.target.value } : x)))} aria-label={t("nav.warehouses")}>
                <option value="">{t("nav.warehouses")}…</option>{warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}</select>
              <button type="button" className="link-button" onClick={() => setLines(lines.filter((_, j) => j !== i))}>{t("ui.remove")}</button>
            </div>
          ))}
          <div><button type="button" className="secondary" onClick={() => setLines([...lines, { itemId: "", qty: "", warehouseId: "" }])}>{t("ui.add")}</button></div>
          <label>{t("rfq.invite")} <span className="muted small">({t("rfq.atLeastThree")})</span><SearchSelect name="supplierIds" multiple size={6} defaultValue={form.source?.invited.map((s) => s.supplierId) ?? []}>
            {suppliers.map((s) => <option data-search={s.tin ?? undefined} key={s.id} value={s.id}>{s.name}</option>)}</SearchSelect></label>
          <label>{t("rfq.terms")}<textarea name="terms" rows={2} maxLength={2000} defaultValue={form.source ? form.source.terms ?? "" : t("rfq.defaultTerms")} /></label>
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog steps={r ? stateSteps(t, [t("status.Draft"), t("steps.open"), t("steps.evaluated"), t("steps.awarded")], r.state, { Draft: 0, Open: 1, Closed: 2, Awarded: 3, Cancelled: 1 }, { Cancelled: "status.Cancelled" }) : undefined} open={!!r} wide title={r ? `${r.number} · ${t(`rfq.states.${r.state}`)}` : ""} onClose={() => { setOpenId(null); act.reset(); }}
        footer={r && <>
          <LifecycleActions doc={r} canWrite={may.create} open={(mode) => startForm(mode, r)}
            deletePath={`/api/buying/rfqs/${r.id}`} onDeleted={() => { setOpenId(null); refresh(); }} />
          {may.edit && r.state === "Draft" && <button onClick={() => act.mutate({ path: "open" })}>{t("rfq.send")}</button>}
          {may.edit && r.state === "Open" && <button onClick={() => { act.reset(); setQuoting(""); }}>{t("rfq.record")}</button>}
          {may.edit && r.state === "Open" && <button className="secondary" onClick={() => act.mutate({ path: "close" })}>{t("rfq.close")}</button>}
          {may.edit && r.state === "Closed" && <button onClick={openAward}>{t("rfq.award")}</button>}
          <Link to="/print/rfq/$id" params={{ id: r.id }} className="button secondary">{t(r.state === "Draft" || r.state === "Open" ? "rfq.printRequest" : "rfq.printComparison")}</Link>
          <More>{may.cancel && (r.state === "Open" || r.state === "Closed") &&
            <button className="secondary" data-confirm={t("rfq.confirmCancel")} onClick={() => act.mutate({ path: "cancel" })}>{t("cancelDoc.rfq")}</button>}</More>
        </>}>
        {r && <>
          <AmendmentNotes doc={r} link={(to, number) => <button type="button" className="link-button" onClick={() => setOpenId(to)}>{number}</button>} />
          <p className="small">{t("rfq.summary", { date: date(r.date), closes: date(r.closingDate), required: date(r.requiredBy) })}{r.materialRequestNumber && ` · ${r.materialRequestNumber}`}</p>
          <p className="small">{t("rfq.invited")}: {r.invited.map((s) => `${s.supplierName}${s.quoted ? " ✓" : ""}`).join(", ") || "—"}</p>
          {may.edit && (r.state === "Draft" || r.state === "Open") && (
            <div className="inline-fields">
              <SearchSelect value={invite} onChange={(e) => setInvite(e.target.value)} aria-label={t("rfq.invite")}><option value="">{t("rfq.invite")}…</option>
                {suppliers.filter((s) => !r.invited.some((x) => x.supplierId === s.id)).map((s) => <option data-search={s.tin ?? undefined} key={s.id} value={s.id}>{s.name}</option>)}</SearchSelect>
              <button className="secondary" disabled={!invite} onClick={() => act.mutate({ path: "suppliers", body: { supplierId: invite } })}>{t("ui.add")}</button>
            </div>
          )}
          {r.quotations.length > 0 && r.quotations.length < 3 && r.state !== "Awarded" && <MessageStrip tone="critical">{t("rfq.fewer", { count: r.quotations.length })}</MessageStrip>}
          <h3>{t("rfq.comparison")}</h3>
          <div className="table-scroll">
            <table className="table">
              <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th>
                {r.quotations.map((q) => <th key={q.supplierId} className="num">{q.supplierName}{q.expired && <div className="neg small">{t("rfq.expired")}</div>}
                  {may.edit && r.state === "Open" && <div><button className="link-button" onClick={() => { act.reset(); setQuoting(q.supplierId); }}>{t("ui.edit")}</button></div>}</th>)}</tr></thead>
              <tbody>{r.lines.map((l) => (
                <tr key={l.itemId}>
                  <td><span className="mono">{l.itemCode}</span> · {l.itemName}</td>
                  <td className="num">{l.qty} {l.uom}</td>
                  {r.quotations.map((q) => {
                    const rate = q.prices.find((p) => p.itemId === l.itemId)?.rate;
                    const award = r.awards.find((a) => a.itemId === l.itemId);
                    const best = r.lowest[l.itemId] === q.supplierId;
                    return <td key={q.supplierId} className={`num ${best ? "positive strong" : ""}`}>{rate == null ? "—" : <>{formatMoney(rate)}<div className="muted small">{formatMoney(rate * l.qty)}</div></>}
                      {award?.supplierId === q.supplierId && <div><ObjectStatus tone="positive">{t("rfq.awarded")}</ObjectStatus></div>}</td>;
                  })}
                </tr>
              ))}</tbody>
              {r.quotations.length > 0 && <tfoot>
                <tr><th colSpan={2}>{t("rfq.total")}</th>{r.quotations.map((q) => <th key={q.supplierId} className="num">{formatMoney(q.total)}{!q.complete && <div className="muted small">{t("rfq.partial")}</div>}</th>)}</tr>
                <tr><td colSpan={2} className="muted small">{t("rfq.terms")}</td>{r.quotations.map((q) => <td key={q.supplierId} className="small">
                  {q.reference && <div className="mono">{q.reference}</div>}{t("rfq.validUntil")} {date(q.validUntil)}{q.deliveryDays != null && <div>{t("rfq.deliveryDays", { count: q.deliveryDays })}</div>}{q.paymentTerms && <div>{q.paymentTerms}</div>}</td>)}</tr>
              </tfoot>}
            </table>
          </div>
          {r.awards.length > 0 && <>
            <h3>{t("rfq.award")}</h3>
            <ul className="small">{r.awards.map((a) => <li key={a.itemId}>{r.lines.find((l) => l.itemId === a.itemId)?.itemCode} → {a.supplierName} · {formatMoney(a.amount)}{a.reason && <span className="muted"> · {a.reason}</span>}</li>)}</ul>
            {r.orders.length > 0 && <MessageStrip tone="positive">{t("rfq.ordersMade", { orders: r.orders.join(", ") })} <Link to="/buying/orders">{t("nav.purchaseOrders")}</Link></MessageStrip>}
          </>}
          {act.isError && quoting === null && !awarding && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>

      <Dialog open={quoting !== null} wide title={quote ? `${t("rfq.record")} · ${quote.supplierName}` : t("rfq.record")} onClose={() => setQuoting(null)}
        footer={<><button type="submit" form="quote-form" disabled={act.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setQuoting(null)}>{t("common.cancel")}</button></>}>
        {r && <form id="quote-form" className="dialog-form" onSubmit={onQuote} key={quoting ?? ""}>
          <p className="muted small">{t("rfq.quoteHint")}</p>
          <div className="form-columns">
            {!quote && <label>{t("inv.supplier")}<span className="required" aria-hidden>*</span><SearchSelect name="supplierId" required defaultValue="">
              <option value="" disabled>—</option>{suppliers.map((s) => <option data-search={s.tin ?? undefined} key={s.id} value={s.id}>{s.name}{r.invited.some((x) => x.supplierId === s.id) ? " ★" : ""}</option>)}</SearchSelect></label>}
            <label>{t("rfq.reference")}<input name="reference" maxLength={60} defaultValue={quote?.reference ?? ""} /></label>
            <label>{t("rfq.quotedOn")}<DateField name="quotedOn" required defaultValue={quote?.quotedOn ?? todayIso()} /></label>
            <label>{t("rfq.validUntil")}<DateField name="validUntil" required defaultValue={quote?.validUntil ?? addDays(todayIso(), 30)} /></label>
            <label>{t("rfq.delivery")}<input type="number" name="deliveryDays" min={0} defaultValue={quote?.deliveryDays ?? ""} /></label>
            <label>{t("rfq.payment")}<input name="paymentTerms" maxLength={200} defaultValue={quote?.paymentTerms ?? ""} /></label>
          </div>
          <table className="table">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("rfq.unitPrice")}</th></tr></thead>
            <tbody>{r.lines.map((l) => (
              <tr key={l.itemId}><td><span className="mono">{l.itemCode}</span> · {l.itemName}</td><td className="num">{l.qty} {l.uom}</td>
                <td className="num"><input type="number" name={`p-${l.itemId}`} min={0} step="0.01" defaultValue={quote?.prices.find((p) => p.itemId === l.itemId)?.rate ?? ""} aria-label={t("rfq.unitPrice")} style={{ width: 130 }} /></td></tr>
            ))}</tbody>
          </table>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>}
      </Dialog>

      <Dialog open={awarding} wide title={t("rfq.award")} onClose={() => setAwarding(false)}
        footer={<><button onClick={() => act.mutate({ path: "award", body: { choices: Object.entries(choices).map(([itemId, c]) => ({ itemId, supplierId: c.supplierId || null, reason: c.reason || null })) } })}
          disabled={act.isPending}>{t("rfq.awardButton")}</button><button className="secondary" onClick={() => setAwarding(false)}>{t("common.cancel")}</button></>}>
        {r && <>
          <p className="muted small">{t("rfq.awardHint")}</p>
          <table className="table">
            <thead><tr><th>{t("nav.items")}</th><th>{t("inv.supplier")}</th><th>{t("rfq.reason")}</th></tr></thead>
            <tbody>{r.lines.map((l) => {
              const offers = validOffers(l.itemId);
              const c = choices[l.itemId] ?? { supplierId: "", reason: "" };
              const needsReason = offers.length > 0 && (offers.length < 3 || (c.supplierId && c.supplierId !== r.lowest[l.itemId]));
              return (
                <tr key={l.itemId}>
                  <td><span className="mono">{l.itemCode}</span></td>
                  <td>{offers.length ? <select value={c.supplierId} onChange={(e) => setChoices({ ...choices, [l.itemId]: { ...c, supplierId: e.target.value } })} aria-label={t("inv.supplier")}>
                    {offers.map((q) => <option key={q.supplierId} value={q.supplierId}>{q.supplierName} · {formatMoney(q.prices.find((p) => p.itemId === l.itemId)!.rate!)}{r.lowest[l.itemId] === q.supplierId ? ` (${t("rfq.lowest")})` : ""}</option>)}</select>
                    : <span className="muted">{t("rfq.noOffer")}</span>}</td>
                  <td>{needsReason ? <input value={c.reason} onChange={(e) => setChoices({ ...choices, [l.itemId]: { ...c, reason: e.target.value } })} placeholder={t("rfq.reasonNeeded")} aria-label={t("rfq.reason")} maxLength={500} style={{ width: "100%" }} /> : <span className="muted small">—</span>}</td>
                </tr>
              );
            })}</tbody>
          </table>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>
    </>
  );
}
