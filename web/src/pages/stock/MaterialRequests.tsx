import { useEffect, useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { formSource, keepsParticulars, submitOrKeepDraft, stateSteps } from "../../lib/lifecycle";
import { formatDate, todayIso } from "../../lib/ethiopian";
import { can, type MaterialRequestDto } from "../../lib/types";
import { Dialog, DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, type Tone, useStepFlow, PageLoading } from "../../ui/fiori";
import { currentMonth, monthRange } from "../payroll/month";
import { useItems, useMaterialRequest, useWarehouses } from "../../lib/queries";
import { historySection } from "../../app/history";
import { relatedSection } from "../../app/related";
import { DateField } from "../../app/DateField";


const TONE: Record<MaterialRequestDto["state"], Tone> = {
  Draft: "critical", AwaitingApproval: "critical", Rejected: "negative", ToFulfil: "information", PartlyFulfilled: "information", Fulfilled: "positive",
  Stopped: "neutral", Cancelled: "negative",
};

/** Material requests (store and purchase requisitions) with their approval and how much has been issued, moved or ordered. */
export function MaterialRequests() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const month = monthRange(currentMonth());
  const [from, setFrom] = useState(month.start);
  const [to, setTo] = useState(month.end);
  const [state, setState] = useState("");
  const [search, setSearch] = useState("");
  const requests = useQuery({
    queryKey: ["material-requests", company?.id, from, to],
    queryFn: () => api<MaterialRequestDto[]>(`/api/stock/material-requests?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && from <= to,
  });
  const rows = useMemo(() => (requests.data ?? []).filter((r) => (!state || r.state === state || (state === "open" && ["ToFulfil", "PartlyFulfilled"].includes(r.state)))
    && (!search.trim() || [r.number, r.department, ...r.lines.map((l) => l.itemCode)].some((v) => v?.toLowerCase().includes(search.trim().toLowerCase())))), [requests.data, state, search]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.materialRequests")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t("mr.searchHint")} /></FilterField>
          <FilterField label={t("fields.status")}>
            <select value={state} onChange={(e) => setState(e.target.value)}>
              <option value="">{t("ui.all")}</option><option value="open">{t("inv.open")}</option>
              {(Object.keys(TONE) as MaterialRequestDto["state"][]).map((s) => <option key={s} value={s}>{t(`mr.states.${s}`)}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("periods.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("periods.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
        </FilterBar>
      }
      tableTitle={t("nav.materialRequests")}
      count={rows.length}
      toolbar={can(me, "stock.requests.create") && (["Issue", "Purchase", "Transfer"] as const).map((type, i) => (
        <button key={type} className={i ? "secondary" : ""} onClick={() => void navigate({ to: "/stock/material-requests/new", search: { type } })}>{t(`mr.new.${type}`)}</button>
      ))}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th>{t("mr.type")}</th><th>{t("mr.department")}</th><th>{t("nav.items")}</th>
            <th>{t("buy.requiredBy")}</th><th className="num">{t("mr.fulfilled")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.id} className="navigable" onClick={() => void navigate({ to: "/stock/material-requests/$id", params: { id: r.id } })}>
              <td data-label={t("fields.number")}><Link to="/stock/material-requests/$id" params={{ id: r.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{r.number}</span></Link></td>
              <td data-label={t("attendance.date")}>{formatDate(r.date, me.calendar, am)}</td>
              <td data-label={t("mr.type")}>{t(`mr.types.${r.type}`)}</td>
              <td data-label={t("mr.department")}>{r.department}</td>
              <td data-label={t("nav.items")}>{r.lines.map((l) => `${l.itemCode} × ${l.qty}`).join(", ")}</td>
              <td data-label={t("buy.requiredBy")}>{formatDate(r.requiredBy, me.calendar, am)}</td>
              <td data-label={t("mr.fulfilled")} className="num">{r.status === "Submitted" && r.approval === "Approved" ? `${r.percentFulfilled}%` : ""}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={TONE[r.state]}>{t(`mr.states.${r.state}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{requests.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

type Line = { itemId: string; qty: string };

/** A new material request; from the reorder list it comes filled with the items below their level. */
export function MaterialRequestCreate() {
  const { t } = useTranslation();
  const flow = useStepFlow("mr-create");
  const { company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/stock/material-requests/new" });
  const { type, reorder } = search;
  // Editing a draft or amending a cancelled (or rejected, then cancelled) request: its department, dates, warehouses and lines.
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useMaterialRequest(sourceId);
  const s = source.data;
  const kept = keeps ? s : undefined;
  const items = useItems();
  const warehouses = useWarehouses();
  // From the reorder list: "itemId~qty~warehouseId" per line; one request per warehouse, so the first warehouse is taken and quantities of one item add up.
  const fromReorder = (reorder ?? "").split(",").map((p) => p.split("~")).filter((p) => p.length === 3 && p[0] && Number(p[1]) > 0);
  const [lines, setLines] = useState<Line[]>(() => {
    const byItem = new Map<string, number>();
    for (const [itemId, qty] of fromReorder) byItem.set(itemId!, (byItem.get(itemId!) ?? 0) + Number(qty));
    return byItem.size ? [...byItem].map(([itemId, qty]) => ({ itemId, qty: String(qty) })) : [{ itemId: "", qty: "" }];
  });
  useEffect(() => {
    if (s) setLines(s.lines.map((l) => ({ itemId: l.itemId, qty: String(l.qty) })));
  }, [s]);
  const create = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = mode === "edit" ? await put<MaterialRequestDto>(`/api/stock/material-requests/${sourceId}`, body)
        : await post<MaterialRequestDto>("/api/stock/material-requests", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
      return submit ? submitOrKeepDraft(mode, () => post<MaterialRequestDto>(`/api/stock/material-requests/${draft.id}/submit`),
        () => { void queryClient.invalidateQueries({ queryKey: ["material-requests"] }); void navigate({ to: "/stock/material-requests/new", search: { type, edit: draft.id }, replace: true }); }) : draft;
    },
    onSuccess: (r) => { void queryClient.invalidateQueries({ queryKey: ["material-requests"] }); void navigate({ to: "/stock/material-requests/$id", params: { id: r.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const setLine = (i: number, patch: Partial<Line>) => setLines((ls) => ls.map((l, j) => (j === i ? { ...l, ...patch } : l)));
  const choices = items.data?.filter((x) => x.isActive && (type === "Purchase" || x.isStockItem)) ?? [];
  const defaultWarehouse = kept?.warehouseId ?? fromReorder[0]?.[2] ?? warehouses.data?.[0]?.id ?? "";
  const save = (submit: boolean) => (e?: FormEvent<HTMLFormElement>) => {
    e?.preventDefault();
    const form = document.getElementById("mr-create") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = new FormData(form);
    create.mutate({
      submit,
      body: {
        companyId: company.id, type, date: f.get("date"), requiredBy: f.get("requiredBy") || null, department: f.get("department"),
        warehouseId: f.get("warehouseId"), sourceWarehouseId: type === "Transfer" ? f.get("sourceWarehouseId") : null, remark: f.get("remark") || null,
        lines: lines.filter((l) => l.itemId && Number(l.qty) > 0).map((l) => ({ itemId: l.itemId, qty: Number(l.qty) })),
      },
    });
  };
  const whSelect = (name: string, defaultValue: string) => (
    <select name={name} defaultValue={defaultValue} key={`${name}-${defaultValue}`} required>
      <option value="">—</option>{warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}
    </select>
  );

  return (
    <DynamicPage
      title={keeps ? t(`lifecycle.${mode}Title`, { number: s?.number ?? "" }) : t(`mr.new.${type}`)}
      breadcrumb={<Link to="/stock/material-requests">{t("nav.materialRequests")}</Link>}
      footer={flow.footer({ onCancel: () => void (keeps && sourceId ? navigate({ to: "/stock/material-requests/$id", params: { id: sourceId } }) : navigate({ to: "/stock/material-requests" })), before: <>{create.isError && <span className="error">{create.error.message}</span>}</>, finish: <><button onClick={() => save(true)()} disabled={create.isPending}>{t("mr.sendForApproval")}</button>
        <button className="secondary" onClick={() => save(false)()} disabled={create.isPending}>{t("inv.saveDraft")}</button></> })}
    >
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {reorder && <MessageStrip tone="information">{t("mr.fromReorder")}</MessageStrip>}
      {flow.stepper}
      <form id="mr-create" onSubmit={save(true)} key={kept?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("mr.department")}<span className="required" aria-hidden>*</span><input name="department" required placeholder={t("mr.departmentHint")} defaultValue={s?.department ?? ""} /></label>
            <label>{t("attendance.date")}<span className="required" aria-hidden>*</span><DateField name="date" defaultValue={kept?.date ?? todayIso()} required /></label>
            <label>{t("buy.requiredBy")}<DateField name="requiredBy" defaultValue={kept?.requiredBy} /></label>
            {type === "Transfer" && <label>{t("stock.from")}<span className="required" aria-hidden>*</span>{whSelect("sourceWarehouseId", kept?.sourceWarehouseId ?? warehouses.data?.[1]?.id ?? "")}</label>}
            <label>{t(type === "Issue" ? "mr.store" : "stock.to")}<span className="required" aria-hidden>*</span>{whSelect("warehouseId", defaultWarehouse)}</label>
            <label>{t("mr.purpose")}<input name="remark" defaultValue={kept?.remark ?? ""} /></label>
          </div>
        </section>
        <section className="object-section">
          <h2>{t("ui.lines")}</h2>
          <table className="table edit-table">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th /></tr></thead>
            <tbody>{lines.map((l, i) => (
              <tr key={i}>
                <td><select aria-label={t("nav.items")} value={l.itemId} onChange={(e) => setLine(i, { itemId: e.target.value })} required={i === 0}>
                  <option value="">—</option>{choices.map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name} ({x.uom})</option>)}
                </select></td>
                <td><input aria-label={t("stock.qty")} className="num" type="number" step="0.001" min="0" value={l.qty} required={!!l.itemId} onChange={(e) => setLine(i, { qty: e.target.value })} /></td>
                <td>{lines.length > 1 && <button type="button" className="link-button" aria-label={t("ui.remove")} onClick={() => setLines((ls) => ls.filter((_, j) => j !== i))}>×</button>}</td>
              </tr>
            ))}</tbody>
            <tfoot><tr><td colSpan={3}><button type="button" className="secondary" onClick={() => setLines((ls) => [...ls, { itemId: "", qty: "" }])}>{t("acc.addLine")}</button></td></tr></tfoot>
          </table>
        </section>
      </form>
    </DynamicPage>
  );
}

/** Object page of a material request: approval, what is left per line, and the documents that fulfilled it. */
export function MaterialRequestDetail() {
  const { t, i18n } = useTranslation();
  const { me, modules } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/stock/material-requests/$id" });
  const [notice, setNotice] = useState<string | null>(null);
  const [dialog, setDialog] = useState<"reject" | "stop" | null>(null);
  const request = useMaterialRequest(id);
  const act = useMutation({
    mutationFn: ({ action, reason }: { action: "submit" | "approve" | "reject" | "stop" | "cancel"; reason?: string }) =>
      post<MaterialRequestDto>(`/api/stock/material-requests/${id}/${action}`, { reason: reason ?? null }),
    onSuccess: (r) => {
      queryClient.setQueryData(["material-request", id], r);
      void queryClient.invalidateQueries({ queryKey: ["material-requests"] });
      setDialog(null);
      setNotice(t(`mr.states.${r.state}`));
    },
  });
  if (request.isPending) return <PageLoading />;
  if (request.isError) return <MessageStrip tone="negative">{request.error.message}</MessageStrip>;
  const r = request.data;
  const am = i18n.language === "am";
  const date = (iso: string) => formatDate(iso, me.calendar, am);
  const open = ["ToFulfil", "PartlyFulfilled"].includes(r.state);
  const has = (m: string) => modules.some((x) => x.id === m);
  const fulfil = () => {
    if (r.type === "Purchase") {
      void navigate({ to: "/buying/orders/new", search: { mr: r.id } });
    } else {
      void navigate({ to: "/stock/entries/new", search: { purpose: r.type as "Issue" | "Transfer", mr: r.id } });
    }
  };
  const canFulfil = r.type === "Purchase" ? has("buying") && can(me, "buying.orders.create") : can(me, "stock.entries.create");
  const reason = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); return String(new FormData(e.currentTarget).get("reason") ?? ""); };

  return (
    <>
      <ObjectPage
        steps={stateSteps(t, [t("status.Draft"), t("status.Submitted"), t("steps.approved"), t("steps.fulfilled")], r.state, { Draft: 0, AwaitingApproval: 1, ToFulfil: 2, PartlyFulfilled: 2, Fulfilled: 3, Rejected: 1, Stopped: 2, Cancelled: 1 }, { Rejected: "status.Rejected", Stopped: "mr.states.Stopped", Cancelled: "status.Cancelled" })}
        breadcrumb={<Link to="/stock/material-requests">{t("nav.materialRequests")}</Link>}
        title={r.number ?? t("status.Draft")}
        subtitle={`${t(`mr.types.${r.type}`)} · ${r.department}`}
        status={<ObjectStatus tone={TONE[r.state]}>{t(`mr.states.${r.state}`)}</ObjectStatus>}
        kpis={[
          { label: t("mr.fulfilled"), value: `${r.percentFulfilled}%`, tone: r.percentFulfilled >= 100 ? "positive" : undefined },
          { label: t("buy.requiredBy"), value: date(r.requiredBy), tone: open && r.requiredBy < todayIso() ? "negative" : undefined },
          { label: t("mr.requestedBy"), value: r.createdBy ?? "—" },
          { label: t("mr.approvedBy"), value: r.approval === "Approved" ? r.approvedBy ?? "—" : "—" },
        ]}
        actions={<>
          <LifecycleActions doc={r} canWrite={can(me, "stock.requests.create")}
            open={(mode) => void navigate({ to: "/stock/material-requests/new", search: { type: r.type as "Issue" | "Purchase" | "Transfer", [mode]: r.id } })}
            deletePath={`/api/stock/material-requests/${r.id}`} onDeleted={() => { void queryClient.invalidateQueries({ queryKey: ["material-requests"] }); void navigate({ to: "/stock/material-requests" }); }} />
          {r.status === "Draft" && can(me, "stock.requests.create") &&
            <button onClick={() => act.mutate({ action: "submit" })} disabled={act.isPending}>{t("mr.sendForApproval")}</button>}
          {r.state === "AwaitingApproval" && can(me, "stock.requests.approve") && <>
            <button onClick={() => act.mutate({ action: "approve" })} disabled={act.isPending}>{t("mr.approve")}</button>
            <button className="secondary" onClick={() => setDialog("reject")}>{t("mr.reject")}</button>
          </>}
          {open && canFulfil && <button onClick={fulfil}>{t(`mr.fulfil.${r.type}`)}</button>}
          {open && can(me, "stock.requests.approve") && <button className="secondary" onClick={() => setDialog("stop")}>{t("mr.stop")}</button>}
          <More>{r.status === "Submitted" && r.fulfilments.length === 0 && can(me, "stock.requests.cancel") &&
            <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate({ action: "cancel" })} disabled={act.isPending}>{t("cancelDoc.request")}</button>}</More>
          {r?.id && <Link to="/print/material-request/$id" params={{ id: r.id }} className="button secondary">{t("print.print")}</Link>}
        </>}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {act.isError && !dialog && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
          <AmendmentNotes doc={r} link={(to, number) => <Link to="/stock/material-requests/$id" params={{ id: to }}>{number}</Link>} />
          {r.state === "AwaitingApproval" && <MessageStrip tone="critical">{t("mr.awaitingHint")}</MessageStrip>}
          {r.state === "Rejected" && <MessageStrip tone="negative">{t("mr.rejectedBy", { by: r.approvedBy, reason: r.rejectReason })}</MessageStrip>}
          {r.isStopped && <MessageStrip tone="information">{t("mr.stoppedHint", { reason: r.stopReason ?? "—" })}</MessageStrip>}
          {open && r.type === "Purchase" && <MessageStrip tone="information">{t("mr.purchaseHint")}</MessageStrip>}
        </>}
        sections={[
          { id: "lines", title: t("ui.lines"), content: (
            <table className="table">
              <thead><tr><th>{t("nav.items")}</th><th className="num">{t("mr.requested")}</th><th className="num">{t(`mr.done.${r.type}`)}</th><th className="num">{t("mr.left")}</th></tr></thead>
              <tbody>{r.lines.map((l) => (
                <tr key={l.itemId}>
                  <td><span className="mono">{l.itemCode}</span> · {l.itemName}</td>
                  <td className="num">{l.qty} {l.uom}</td>
                  <td className="num"><ObjectStatus tone={l.fulfilledQty >= l.qty ? "positive" : "neutral"}>{l.fulfilledQty}</ObjectStatus></td>
                  <td className="num">{l.remainingQty}</td>
                </tr>
              ))}</tbody>
            </table>
          ) },
          { id: "fulfilments", title: t("mr.fulfilments"), hidden: r.fulfilments.length === 0, content: (
            <table className="table">
              <thead><tr><th>{t("fields.number")}</th><th>{t("fields.type")}</th><th>{t("attendance.date")}</th></tr></thead>
              <tbody>{r.fulfilments.map((f) => (
                <tr key={f.id ?? f.number}>
                  <td>{f.id && (f.kind === "PurchaseOrder"
                    ? <Link to="/buying/orders/$id" params={{ id: f.id }}>{f.number}</Link>
                    : <Link to="/stock/entries/$id" params={{ id: f.id }}>{f.number}</Link>)}</td>
                  <td>{t(`mr.kinds.${f.kind}`)}</td><td>{date(f.date)}</td>
                </tr>
              ))}</tbody>
            </table>
          ) },
          { id: "general", title: t("ui.general"), content: (
            <Fields items={[
              { label: t("mr.type"), value: t(`mr.types.${r.type}`) },
              { label: t("mr.department"), value: r.department },
              { label: t("attendance.date"), value: date(r.date) },
              { label: t("stock.from"), value: r.sourceWarehouseCode, hidden: r.type !== "Transfer" },
              { label: t(r.type === "Issue" ? "mr.store" : "stock.to"), value: r.warehouseCode },
              { label: t("mr.purpose"), value: r.remark },
              { label: t("mr.approvedBy"), value: r.approvedAt ? `${r.approvedBy} · ${date(r.approvedAt.slice(0, 10))}` : null, hidden: !r.approvedAt },
            ]} />
          ) },
          ...relatedSection(t, id, r.number),
          ...historySection(t, me, id, "MaterialRequest"),
        ]}
      />

      <Dialog open={dialog !== null} title={dialog === "reject" ? t("mr.reject") : t("mr.stop")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="mr-reason" disabled={act.isPending}>{dialog === "reject" ? t("mr.reject") : t("mr.stop")}</button>
          <button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="mr-reason" className="dialog-form" onSubmit={(e) => act.mutate({ action: dialog!, reason: reason(e) })}>
          <p className="muted small">{dialog === "reject" ? t("mr.rejectHint") : t("mr.stopHint")}</p>
          <label>{t("periods.reason")}<input name="reason" required={dialog === "reject"} /></label>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}
