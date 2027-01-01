import { useMemo, useState, type FormEvent } from "react";
import { stateSteps } from "../../lib/lifecycle";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useBankAccounts, useItems, useParties, useWarehouses } from "../../lib/queries";
import { can, rightsOn, type TenderBidType, type TenderDto } from "../../lib/types";
import { Dialog, Fields, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { SpecificationTemplates } from "./SpecificationTemplates";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";

const TONE: Record<string, Tone> = { Draft: "critical", Open: "information", Evaluation: "information", Awarded: "positive", Cancelled: "neutral" };
const BID_TYPES: TenderBidType[] = ["TechnicalAndCommercial", "Technical", "Commercial"];

/** Tenders: items and technical criteria, bids from suppliers, the committee's scores, the weighing of technical and price, and the award as a purchase order. */
export function Tenders() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const items = useItems();
  const parties = useParties();
  const warehouses = useWarehouses();
  const bankAccounts = useBankAccounts();
  const [stage, setStage] = useState("");
  const [creating, setCreating] = useState(false);
  // A new tender, a draft edited (it keeps its number), or a cancelled one amended under a new number.
  const [form, setForm] = useState<{ mode: "new" | "edit" | "amend"; source?: TenderDto }>({ mode: "new" });
  const [lines, setLines] = useState([{ itemId: "", qty: "1" }]);
  const [criteria, setCriteria] = useState([{ name: "", recommendedSpec: "", meritPoints: "" }]);
  const [openId, setOpenId] = useState<string | null>(null);
  const [step, setStep] = useState<"document" | "bid" | "award" | { score: string } | null>(null);
  const [bidType, setBidType] = useState<TenderBidType>("TechnicalAndCommercial");
  const [notice, setNotice] = useState<string | null>(null);
  const [specsOpen, setSpecsOpen] = useState(false);
  const [fillNote, setFillNote] = useState<string | null>(null);
  const may = rightsOn(me, "buying.tenders");
  const list = useQuery({ queryKey: ["tenders", company?.id], queryFn: () => api<TenderDto[]>(`/api/buying/tenders?companyId=${company!.id}`), enabled: !!company });
  const tender = list.data?.find((x) => x.id === openId);
  const done = (x: TenderDto, path?: string) => {
    const scored = path?.startsWith("bids/") && path.endsWith("/score") ? x.bids.find((b) => path.includes(b.id)) : undefined;
    setStep(null);
    setNotice(scored ? t("tenders.scored", { supplier: scored.supplierName, percent: scored.technicalPercent })
      : path === "award" ? (x.orderNumber ? t("tenders.awarded", { number: x.number, order: x.orderNumber })
        : t("tenders.awardedTechnical", { number: x.number, supplier: x.bids.find((b) => b.id === x.awardedBidId)?.supplierName }))
      : path === "documents" ? t("tenders.documentSold", { supplier: x.documentSales.at(-1)?.supplierName, count: x.documentSales.length })
      : path === "bids" ? t("tenders.bidRecorded", { count: x.bids.length })
      : `${x.number}: ${t(`tenders.stages.${x.stage}`)}`);
    void queryClient.invalidateQueries({ queryKey: ["tenders"] });
  };
  const fill = useMutation({
    mutationFn: (itemIds: string[]) => api<{ name: string; recommendedSpec?: string; meritPoints: number }[]>(
      `/api/buying/specifications/criteria?companyId=${company!.id}${itemIds.map((x) => `&itemIds=${x}`).join("")}`),
    onSuccess: (found) => {
      // Keep what was typed; add the templates' criteria not already there.
      setCriteria((cs) => {
        const kept = cs.filter((c) => c.name.trim());
        const added = found.filter((f) => !kept.some((c) => c.name.trim().toLowerCase() === f.name.toLowerCase()))
          .map((f) => ({ name: f.name, recommendedSpec: f.recommendedSpec ?? "", meritPoints: String(f.meritPoints) }));
        setFillNote(found.length ? t("specs.filled", { count: added.length }) : t("specs.noneForItems"));
        const next = [...kept, ...added];
        return next.length ? next : [{ name: "", recommendedSpec: "", meritPoints: "" }];
      });
    },
  });
  const create = useMutation({ mutationFn: (body: object) => (form.mode === "edit" ? put<TenderDto>(`/api/buying/tenders/${form.source!.id}`, body)
    : post<TenderDto>("/api/buying/tenders", form.mode === "amend" ? { ...body, amendedFromId: form.source!.id } : body)),
    onSuccess: (x) => { setCreating(false); done(x); setOpenId(x.id); } });
  const startForm = (mode: "new" | "edit" | "amend", source?: TenderDto) => {
    create.reset(); fill.reset(); setFillNote(null);
    setForm({ mode, source });
    setLines(source?.lines.length ? source.lines.map((l) => ({ itemId: l.itemId, qty: String(l.qty) })) : [{ itemId: "", qty: "1" }]);
    setCriteria(source?.criteria.length ? source.criteria.map((c) => ({ name: c.name, recommendedSpec: c.recommendedSpec ?? "", meritPoints: String(c.meritPoints) }))
      : [{ name: "", recommendedSpec: "", meritPoints: "" }]);
    setBidType(source?.bidType ?? "TechnicalAndCommercial");
    setOpenId(null);
    setCreating(true);
  };
  const act = useMutation({ mutationFn: ({ path, body, method }: { path: string; body?: object; method?: "PUT" }) =>
    method === "PUT" ? put<TenderDto>(`/api/buying/tenders/${openId}/${path}`, body) : post<TenderDto>(`/api/buying/tenders/${openId}/${path}`, body),
    onSuccess: (x, v) => done(x, v.path) });
  const rows = useMemo(() => (list.data ?? []).filter((x) => !stage || x.stage === stage), [list.data, stage]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const suppliers = parties.data?.filter((p) => p.type !== "Customer") ?? [];
  const scoring = tender?.stage === "Evaluation" && tender.bidType !== "Commercial"; // a commercial tender has nothing to score

  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({
      companyId: company.id, date: form.source ? form.source.date : null, title: f.get("title"), closingDate: f.get("closingDate"), bidType, bidDocumentPrice: Number(f.get("bidDocumentPrice") || 0),
      technicalWeight: Number(f.get("technicalWeight") ?? 0), priceWeight: 100 - Number(f.get("technicalWeight") ?? 0),
      minimumTechnicalScore: Number(f.get("minimum") ?? 0), twoEnvelope: f.get("twoEnvelope") === "on",
      committee: String(f.get("committee") ?? "").split(",").map((x) => x.trim()).filter(Boolean),
      lines: lines.filter((l) => l.itemId).map((l) => ({ itemId: l.itemId, qty: Number(l.qty) })),
      criteria: bidType === "Commercial" ? []
        : criteria.filter((c) => c.name.trim()).map((c) => ({ name: c.name, recommendedSpec: c.recommendedSpec || null, meritPoints: Number(c.meritPoints) })),
    });
  };

  return (
    <>
      <ListReport
        title={t("nav.tenders")}
        filters={<FilterBar><FilterField label={t("fields.status")}>
          <select value={stage} onChange={(e) => setStage(e.target.value)}><option value="">{t("ui.all")}</option>
            {Object.keys(TONE).map((s) => <option key={s} value={s}>{t(`tenders.stages.${s}`)}</option>)}</select>
        </FilterField></FilterBar>}
        messages={notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        tableTitle={t("nav.tenders")}
        count={rows.length}
        toolbar={<>
          <button className="secondary" onClick={() => setSpecsOpen(true)}>{t("specs.title")}</button>
          {may.create && <button onClick={() => startForm("new")}>{t("tenders.new")}</button>}
        </>}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("tenders.title")}</th><th>{t("tenders.closing")}</th><th className="num">{t("tenders.bids")}</th>
              <th>{t("tenders.winner")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((x) => (
              <tr key={x.id} className="navigable" tabIndex={0} onClick={() => { setStep(null); setOpenId(x.id); }} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(x.id); }}>
                <td data-label={t("fields.number")} className="mono">{x.number}</td>
                <td data-label={t("tenders.title")}>{x.title}</td>
                <td data-label={t("tenders.closing")}>{date(x.closingDate)}</td>
                <td data-label={t("tenders.bids")} className="num">{x.bids.length}</td>
                <td data-label={t("tenders.winner")}>{x.bids.find((b) => b.id === x.awardedBidId)?.supplierName ?? "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[x.stage] ?? "neutral"}>{t(`tenders.stages.${x.stage}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={creating} wide title={form.source ? t(`lifecycle.${form.mode}Title`, { number: form.source.number ?? "" }) : t("tenders.new")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="tender-new" disabled={create.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="tender-new" className="dialog-form" onSubmit={onCreate} key={`${form.mode}-${form.source?.id ?? "new"}`}>
          {form.source && <FormModeNote mode={form.mode} number={form.source.number} status={form.source.status} />}
          <label>{t("tenders.title")}<span className="required" aria-hidden>*</span><input name="title" maxLength={200} required defaultValue={form.source?.title ?? ""} /></label>
          <label>{t("tenders.closing")}<span className="required" aria-hidden>*</span><DateField name="closingDate" defaultValue={form.source?.closingDate ?? todayIso()} required /></label>
          <label>{t("tenders.bidType")}
            <select value={bidType} onChange={(e) => setBidType(e.target.value as TenderBidType)}>
              {BID_TYPES.map((b) => <option key={b} value={b}>{t(`tenders.bidTypes.${b}`)}</option>)}</select>
          </label>
          <p className="muted small">{t(`tenders.bidTypeHints.${bidType}`)}</p>
          <label>{t("tenders.documentPrice")}<input type="number" name="bidDocumentPrice" min={0} step="0.01" defaultValue={form.source?.bidDocumentPrice ?? 0} required /></label>
          {bidType === "TechnicalAndCommercial" && <>
            <label>{t("tenders.technicalWeight")}<input type="number" name="technicalWeight" min={1} max={99} defaultValue={form.source?.technicalWeight ?? 70} required /></label>
            <label className="check"><input type="checkbox" name="twoEnvelope" defaultChecked={form.source?.twoEnvelope ?? true} /> {t("tenders.twoEnvelope")}</label>
          </>}
          {bidType !== "Commercial" && <>
            <label>{t("tenders.minimum")}<input type="number" name="minimum" min={0} max={100} defaultValue={form.source?.minimumTechnicalScore ?? 60} required /></label>
            <label>{t("tenders.committee")}<input name="committee" placeholder={t("tenders.committeeHint")} defaultValue={form.source?.committee.join(", ") ?? ""} /></label>
          </>}
          <h3 className="step-title">{t("ui.lines")}</h3>
          <table className="table edit-table">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th /></tr></thead>
            <tbody>{lines.map((l, i) => (
              <tr key={i}>
                <td><SearchSelect aria-label={t("nav.items")} value={l.itemId} onChange={(e) => setLines((ls) => ls.map((x, j) => (j === i ? { ...x, itemId: e.target.value } : x)))}>
                  <option value="">—</option>{items.data?.filter((x) => x.isActive).map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name}</option>)}</SearchSelect></td>
                <td><input aria-label={t("stock.qty")} className="num" type="number" min="0.001" step="0.001" value={l.qty}
                  onChange={(e) => setLines((ls) => ls.map((x, j) => (j === i ? { ...x, qty: e.target.value } : x)))} /></td>
                <td>{lines.length > 1 && <button type="button" className="link-button" aria-label={t("ui.remove")} onClick={() => setLines((ls) => ls.filter((_, j) => j !== i))}>×</button>}</td>
              </tr>
            ))}</tbody>
          </table>
          <div><button type="button" className="secondary" onClick={() => setLines((ls) => [...ls, { itemId: "", qty: "1" }])}>{t("acc.addLine")}</button></div>
          {bidType !== "Commercial" && <>
          <h3 className="step-title">{t("tenders.criteria")}</h3>
          <table className="table edit-table">
            <thead><tr><th>{t("tenders.criterion")}</th><th>{t("tenders.recommended")}</th><th className="num">{t("tenders.points")}</th><th /></tr></thead>
            <tbody>{criteria.map((c, i) => (
              <tr key={i}>
                <td><input aria-label={t("tenders.criterion")} value={c.name} maxLength={200}
                  onChange={(e) => setCriteria((cs) => cs.map((x, j) => (j === i ? { ...x, name: e.target.value } : x)))} /></td>
                <td><input aria-label={t("tenders.recommended")} value={c.recommendedSpec} maxLength={500}
                  onChange={(e) => setCriteria((cs) => cs.map((x, j) => (j === i ? { ...x, recommendedSpec: e.target.value } : x)))} /></td>
                <td><input aria-label={t("tenders.points")} className="num" type="number" min="0.01" step="0.01" value={c.meritPoints}
                  onChange={(e) => setCriteria((cs) => cs.map((x, j) => (j === i ? { ...x, meritPoints: e.target.value } : x)))} /></td>
                <td>{criteria.length > 1 && <button type="button" className="link-button" aria-label={t("ui.remove")} onClick={() => setCriteria((cs) => cs.filter((_, j) => j !== i))}>×</button>}</td>
              </tr>
            ))}</tbody>
            <tfoot><tr><td colSpan={2}>{t("tenders.pointsTotal")}</td><td className="num">{criteria.reduce((a, c) => a + Number(c.meritPoints || 0), 0)}</td><td /></tr></tfoot>
          </table>
          <div className="toolbar-actions">
            <button type="button" className="secondary" onClick={() => setCriteria((cs) => [...cs, { name: "", recommendedSpec: "", meritPoints: "" }])}>{t("tenders.addCriterion")}</button>
            <button type="button" className="secondary" disabled={fill.isPending || !lines.some((l) => l.itemId)}
              onClick={() => fill.mutate([...new Set(lines.filter((l) => l.itemId).map((l) => l.itemId))])}>{t("specs.fill")}</button>
          </div>
          {fillNote && <MessageStrip tone="information" onClose={() => setFillNote(null)}>{fillNote}</MessageStrip>}
          {fill.isError && <MessageStrip tone="negative">{fill.error.message}</MessageStrip>}
          </>}
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog steps={tender ? stateSteps(t, [t("status.Draft"), t("steps.open"), t("steps.evaluated"), t("steps.awarded")], tender.stage, { Draft: 0, Open: 1, Evaluation: 2, Awarded: 3, Cancelled: 1 }, { Cancelled: "status.Cancelled" }) : undefined} open={!!tender} wide title={tender ? `${tender.number} · ${tender.title}` : ""} onClose={() => { setOpenId(null); setStep(null); }}
        footer={tender && <>
          {!step && <LifecycleActions doc={tender} canWrite={may.create} open={(mode) => startForm(mode, tender)}
            deletePath={`/api/buying/tenders/${tender.id}`} onDeleted={() => { setOpenId(null); void queryClient.invalidateQueries({ queryKey: ["tenders"] }); }} />}
          {tender.stage === "Draft" && may.edit && <button onClick={() => act.mutate({ path: "publish" })} disabled={act.isPending}>{t("tenders.publish")}</button>}
          {tender.stage === "Open" && may.edit && !step && <>
            <button className="secondary" onClick={() => setStep("document")}>{t("tenders.sellDocument")}</button>
            <button onClick={() => setStep("bid")} disabled={!tender.documentSales.some((d) => !tender.bids.some((b) => b.supplierId === d.supplierId))}
              title={t("tenders.bidNeedsDocument")}>{t("tenders.recordBid")}</button>
            <button className="secondary" onClick={() => act.mutate({ path: "close-bidding" })} disabled={act.isPending || !tender.bids.length}>{t("tenders.closeBidding")}</button></>}
          {tender.stage === "Evaluation" && may.edit && !step &&
            <button onClick={() => setStep("award")} disabled={tender.bids.some((b) => !b.scoredBy)}>{t("tenders.award")}</button>}
          {["Draft", "Open", "Evaluation"].includes(tender.stage) && may.cancel && !step && tender.stage !== "Draft" &&
            <button className="danger" data-confirm={t("tenders.confirmCancel", { number: tender.number })} onClick={() => act.mutate({ path: "cancel" })}
              disabled={act.isPending}>{t("tenders.cancelTender")}</button>}
          {step && <button type="submit" form="tender-step" disabled={act.isPending}>{t(step === "award" ? "tenders.award" : "common.save")}</button>}
          {step && <button className="secondary" onClick={() => setStep(null)}>{t("common.back")}</button>}
          {!step && <button className="secondary" onClick={() => setOpenId(null)}>{t("common.close")}</button>}
        </>}>
        {tender && <>
          {!step && <AmendmentNotes doc={tender} link={(to, number) => <button type="button" className="link-button" onClick={() => setOpenId(to)}>{number}</button>} />}
          {!step && <Fields items={[
            { label: t("fields.status"), value: <ObjectStatus tone={TONE[tender.stage] ?? "neutral"}>{t(`tenders.stages.${tender.stage}`)}</ObjectStatus> },
            { label: t("tenders.closing"), value: date(tender.closingDate) },
            { label: t("tenders.bidType"), value: t(`tenders.bidTypes.${tender.bidType}`) },
            { label: t("tenders.documentPrice"), value: tender.bidDocumentPrice ? formatMoney(tender.bidDocumentPrice) : t("tenders.free") },
            { label: t("tenders.weighing"), value: t("tenders.weighingValue", { technical: tender.technicalWeight, price: tender.priceWeight, minimum: tender.minimumTechnicalScore }),
              hidden: tender.bidType !== "TechnicalAndCommercial" },
            { label: t("tenders.minimum"), value: `${tender.minimumTechnicalScore}%`, hidden: tender.bidType !== "Technical" },
            { label: t("tenders.envelopes"), value: t(tender.twoEnvelope ? "tenders.two" : "tenders.one"), hidden: tender.bidType !== "TechnicalAndCommercial" },
            { label: t("tenders.committee"), value: tender.committee.join(", ") || t("tenders.anyEvaluator"), hidden: tender.bidType === "Commercial" },
            { label: t("ui.lines"), value: tender.lines.map((l) => `${l.itemCode} × ${l.qty.toLocaleString("en-US")} ${l.uom}`).join(", ") },
            { label: t("buy.order"), value: tender.orderId && <Link to="/buying/orders/$id" params={{ id: tender.orderId }}>{tender.orderNumber}</Link>, hidden: !tender.orderId },
          ]} />}
          {!step && tender.stage === "Evaluation" && tender.bids.some((b) => !b.scoredBy) && (
            <MessageStrip tone="information">{t("tenders.scoreFirst", { count: tender.bids.filter((b) => !b.scoredBy).length })}</MessageStrip>
          )}
          {!step && tender.stage === "Open" && !tender.documentSales.length && <MessageStrip tone="information">{t("tenders.sellFirst")}</MessageStrip>}
          {!step && tender.documentSales.length > 0 && <>
            <h3 className="step-title">{t("tenders.documents", { count: tender.documentSales.length })}</h3>
            <table className="table responsive">
              <thead><tr><th>{t("inv.supplier")}</th><th>{t("attendance.date")}</th><th>{t("tenders.receipt")}</th><th className="num">{t("cash.amount")}</th><th>{t("tenders.bid")}</th></tr></thead>
              <tbody>{tender.documentSales.map((d) => (
                <tr key={d.id}>
                  <td data-label={t("inv.supplier")}>{d.supplierName}</td><td data-label={t("attendance.date")}>{date(d.date)}</td>
                  <td data-label={t("tenders.receipt")} className="mono">{d.receiptNumber ?? "—"}</td>
                  <td data-label={t("cash.amount")} className="num">{d.amount ? formatMoney(d.amount) : t("tenders.free")}</td>
                  <td data-label={t("tenders.bid")}>{tender.bids.some((b) => b.supplierId === d.supplierId)
                    ? <ObjectStatus tone="positive">{t("tenders.bidIn")}</ObjectStatus> : <span className="muted">{t("tenders.noBidYet")}</span>}</td>
                </tr>
              ))}</tbody>
            </table>
          </>}
          {step === "document" && <h3 className="step-title">{t("tenders.sellDocument")}</h3>}
          {step === "bid" && <h3 className="step-title">{t("tenders.recordBid")}</h3>}
          {step === "award" && <h3 className="step-title">{t("tenders.award")}</h3>}
          {step === "document" && (
            <form id="tender-step" className="dialog-form" onSubmit={(e: FormEvent<HTMLFormElement>) => {
              e.preventDefault();
              const f = new FormData(e.currentTarget);
              act.mutate({ path: "documents", body: { supplierId: f.get("supplierId"), date: f.get("date"), receiptNumber: f.get("receiptNumber") || null,
                accountCode: tender.bidDocumentPrice ? f.get("accountCode") : null } });
            }}>
              <p className="muted small">{tender.bidDocumentPrice ? t("tenders.documentHint", { price: formatMoney(tender.bidDocumentPrice) }) : t("tenders.documentFreeHint")}</p>
              <label>{t("inv.supplier")}<span className="required" aria-hidden>*</span><SearchSelect name="supplierId" required defaultValue=""><option value="" disabled>—</option>
                {suppliers.filter((s) => !tender.documentSales.some((d) => d.supplierId === s.id)).map((s) => <option data-search={s.tin ?? undefined} key={s.id} value={s.id}>{s.name}</option>)}</SearchSelect></label>
              <label>{t("attendance.date")}<DateField name="date" defaultValue={todayIso()} min={tender.date} max={tender.closingDate} required /></label>
              <label>{t("tenders.receipt")}<input name="receiptNumber" maxLength={60} /></label>
              {tender.bidDocumentPrice > 0 && <label>{t("tenders.paidInto")}<select name="accountCode" defaultValue="1110" required>
                <option value="1110">1110 · {t("claims.cash")}</option>
                {bankAccounts.data?.length
                  ? bankAccounts.data.map((b) => <option key={b.id} value={b.ledgerAccountCode}>{b.ledgerAccountCode} · {b.bankName} · {b.name}</option>)
                  : <option value="1120">1120 · {t("claims.bank")}</option>}
              </select></label>}
            </form>
          )}
          {step === "bid" && (
            <form id="tender-step" className="dialog-form" onSubmit={(e: FormEvent<HTMLFormElement>) => {
              e.preventDefault();
              const f = new FormData(e.currentTarget);
              act.mutate({ path: "bids", body: { supplierId: f.get("supplierId"), submittedOn: f.get("submittedOn"),
                unitPrices: tender.bidType === "Technical" ? [] : tender.lines.map((_, i) => Number(f.get(`price${i}`))),
                offeredSpecs: Object.fromEntries(tender.criteria.map((c, i) => [c.name, String(f.get(`spec${i}`) ?? "") || null])) } });
            }}>
              <p className="muted small">{t(`tenders.submits.${tender.bidType}`)}</p>
              <label>{t("inv.supplier")}<select name="supplierId" required defaultValue=""><option value="" disabled>—</option>
                {tender.documentSales.filter((d) => !tender.bids.some((b) => b.supplierId === d.supplierId))
                  .map((d) => <option key={d.supplierId} value={d.supplierId}>{d.supplierName}</option>)}</select></label>
              <label>{t("tenders.submittedOn")}<DateField name="submittedOn" defaultValue={todayIso()} max={tender.closingDate} required /></label>
              {tender.bidType !== "Technical" && tender.lines.map((l, i) => <label key={l.itemId}>{t("tenders.unitPrice", { item: `${l.itemCode} × ${l.qty.toLocaleString("en-US")}` })}<input type="number" name={`price${i}`} min="0.01" step="0.01" required /></label>)}
              {tender.criteria.map((c, i) => <label key={c.name}>{c.name}{c.recommendedSpec && <span className="muted small"> ({c.recommendedSpec})</span>}<input name={`spec${i}`} maxLength={500} /></label>)}
            </form>
          )}
          {typeof step === "object" && step && "score" in step && (() => {
            const bid = tender.bids.find((b) => b.id === step.score);
            return bid && (
              <form id="tender-step" className="dialog-form" onSubmit={(e: FormEvent<HTMLFormElement>) => {
                e.preventDefault();
                const f = new FormData(e.currentTarget);
                act.mutate({ path: `bids/${bid.id}/score`, method: "PUT", body: { points: Object.fromEntries(tender.criteria.map((c, i) => [c.name, Number(f.get(`pts${i}`))])) } });
              }}>
                <h3 className="step-title">{t("tenders.scoreTitle", { supplier: bid.supplierName })}</h3>
                <table className="table">
                  <thead><tr><th>{t("tenders.criterion")}</th><th>{t("tenders.recommended")}</th><th>{t("tenders.offered")}</th><th className="num">{t("tenders.points")}</th></tr></thead>
                  <tbody>{tender.criteria.map((c, i) => (
                    <tr key={c.name}>
                      <td className="strong">{c.name}</td><td className="muted">{c.recommendedSpec ?? "—"}</td><td>{bid.criteria[i]?.offeredSpec ?? "—"}</td>
                      <td className="num nowrap"><input aria-label={c.name} type="number" name={`pts${i}`} min={0} max={c.meritPoints} step="0.5" defaultValue={bid.criteria[i]?.points ?? ""}
                        required /> / {c.meritPoints}</td>
                    </tr>
                  ))}</tbody>
                </table>
              </form>
            );
          })()}
          {step === "award" && (
            <form id="tender-step" className="dialog-form" onSubmit={(e: FormEvent<HTMLFormElement>) => {
              e.preventDefault();
              const f = new FormData(e.currentTarget);
              act.mutate({ path: "award", body: { bidId: f.get("bidId") || null, requiredBy: f.get("requiredBy") || null, warehouseId: f.get("warehouseId") || null } });
            }}>
              <label>{t("tenders.winner")}<select name="bidId" defaultValue={tender.bids.find((b) => b.rank === 1)?.id ?? ""}>
                {tender.bids.filter((b) => b.qualified).map((b) => <option key={b.id} value={b.id}>{b.rank}. {b.supplierName} · {b.combined}</option>)}</select></label>
              {tender.bidType !== "Technical" && <>
                <label>{t("buy.requiredBy")}<DateField name="requiredBy" /></label>
                <label>{t("wo.intoWarehouse")}<select name="warehouseId" defaultValue=""><option value="">—</option>
                  {warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select></label>
              </>}
              <p className="muted small">{t(tender.bidType === "Technical" ? "tenders.awardTechnicalHint" : "tenders.awardHint")}</p>
            </form>
          )}
          {!step && tender.bids.length > 0 && (
            <table className="table responsive">
              <thead><tr><th>#</th><th>{t("inv.supplier")}</th>{tender.bidType !== "Technical" && <th className="num">{t("common.total")}</th>}
                {tender.bidType !== "Commercial" && <th className="num">{t("tenders.technical")}</th>}
                {tender.bidType !== "Technical" && <th className="num">{t("tenders.price")}</th>}
                {tender.bidType === "TechnicalAndCommercial" && <th className="num">{t("tenders.combined")}</th>}{scoring && <th />}</tr></thead>
              <tbody>{tender.bids.map((b) => (
                <tr key={b.id} className={b.id === tender.awardedBidId ? "strong" : ""}>
                  <td data-label="#">{b.rank ?? "—"}</td>
                  <td data-label={t("inv.supplier")}><span className="nowrap">{b.supplierName}</span>{b.id === tender.awardedBidId && <> <ObjectStatus tone="positive">{t("tenders.winner")}</ObjectStatus></>}
                    <div className="muted small nowrap">{t("tenders.receivedOn", { date: date(b.submittedOn) })}</div></td>
                  {tender.bidType !== "Technical" && <td data-label={t("common.total")} className="num nowrap">{formatMoney(b.total)}</td>}
                  {tender.bidType !== "Commercial" && <td data-label={t("tenders.technical")} className="num">{b.technicalPercent != null ? `${b.technicalPercent}%` : t("tenders.notScored")}
                    {b.scoredBy && !b.qualified && <div className="neg small nowrap">{t("tenders.notQualified")}</div>}</td>}
                  {tender.bidType !== "Technical" && <td data-label={t("tenders.price")} className="num">{b.pricePercent != null ? `${b.pricePercent}%` : "—"}</td>}
                  {tender.bidType === "TechnicalAndCommercial" && <td data-label={t("tenders.combined")} className="num strong">{b.combined ?? "—"}</td>}
                  {scoring && <td className="actions">{can(me, "buying.tenders.evaluate") &&
                    <button className={b.scoredBy ? "link-button" : "secondary"} onClick={() => setStep({ score: b.id })}>{t(b.scoredBy ? "tenders.rescore" : "tenders.score")}</button>}</td>}
                </tr>
              ))}</tbody>
            </table>
          )}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>

      <SpecificationTemplates companyId={company.id} open={specsOpen} manage={may.edit} onClose={() => setSpecsOpen(false)} />
    </>
  );
}
