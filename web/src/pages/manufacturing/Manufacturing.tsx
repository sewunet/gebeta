import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatMoney } from "../../lib/ethiopian";
import { useCostCenters, useItems } from "../../lib/queries";
import { can, rightsOn, type AccountDto, type BomDto, type WorkstationDto } from "../../lib/types";
import { Dialog, DynamicPage, Fields, ListReport, MessageStrip, ObjectPage, ObjectStatus, PageLoading } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { SearchSelect } from "../../ui/SearchSelect";

const KINDS = ["Electricity", "Labour", "Depreciation", "Maintenance", "Fuel", "Other"] as const;
type ComponentRow = { name: string; kind: string; quantityPerHour: string; rate: string; unit: string; accountCode: string; costCenterId: string };

function useWorkstations() {
  const { company } = useSession();
  return useQuery({ queryKey: ["workstations", company?.id], queryFn: () => api<WorkstationDto[]>(`/api/manufacturing/workstations?companyId=${company!.id}`), enabled: !!company });
}

/** Workstations and their hourly rate, built from cost components (electricity at the EEU tariff, operators, depreciation…). */
export function Workstations() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const list = useWorkstations();
  const [editing, setEditing] = useState<WorkstationDto | "new" | null>(null);
  const [rows, setRows] = useState<ComponentRow[]>([]);
  const costCenters = useCostCenters();
  const accounts = useQuery({ queryKey: ["accounts", company?.id], queryFn: () => api<AccountDto[]>(`/api/accounting/accounts?companyId=${company!.id}`),
    enabled: !!company && !!editing && can(me, "accounting.accounts.read") });
  const save = useMutation({
    mutationFn: (body: object) => (editing && editing !== "new"
      ? put<WorkstationDto>(`/api/manufacturing/workstations/${editing.id}`, body)
      : post<WorkstationDto>("/api/manufacturing/workstations", body)),
    onSuccess: () => { setEditing(null); void queryClient.invalidateQueries({ queryKey: ["workstations"] }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const open = (w: WorkstationDto | "new") => {
    setEditing(w);
    setRows(w === "new"
      ? [{ name: t("mfg.electricity"), kind: "Electricity", quantityPerHour: "", rate: "", unit: "kWh", accountCode: "", costCenterId: "" }]
      : w.components.map((c) => ({ name: c.name, kind: c.kind, quantityPerHour: String(c.quantityPerHour), rate: String(c.rate), unit: c.unit ?? "",
        accountCode: c.accountCode ?? "", costCenterId: c.costCenterId ?? "" })));
  };
  const setRow = (i: number, patch: Partial<ComponentRow>) => setRows((rs) => rs.map((r, j) => (j === i ? { ...r, ...patch } : r)));
  const hourly = rows.reduce((a, r) => a + Math.round(Number(r.quantityPerHour || 0) * Number(r.rate || 0) * 100) / 100, 0);
  const onSave = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    save.mutate({
      companyId: company.id, code: f.get("code"), name: f.get("name"), machines: Number(f.get("machines")), isActive: f.get("isActive") === "on",
      components: rows.filter((r) => r.name).map((r) => ({ name: r.name, kind: r.kind, quantityPerHour: Number(r.quantityPerHour || 0), rate: Number(r.rate || 0), unit: r.unit || null,
        accountCode: r.accountCode.trim() || null, costCenterId: r.costCenterId || null })),
    });
  };
  const current = editing && editing !== "new" ? editing : null;
  const may = rightsOn(me, "manufacturing.workstations");

  return (
    <ListReport title={t("nav.workstations")} tableTitle={t("nav.workstations")} count={list.data?.length}
      toolbar={may.create && <button onClick={() => open("new")}>{t("mfg.newWorkstation")}</button>}>
      {list.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("acc.code")}</th><th>{t("fields.name")}</th><th className="num">{t("mfg.machines")}</th><th>{t("mfg.components")}</th><th className="num">{t("mfg.hourRate")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{list.data.map((w) => (
            <tr key={w.id} className={may.edit ? "navigable" : undefined} onClick={() => may.edit && open(w)}>
              <td data-label={t("acc.code")} className="mono strong-link">{w.code}</td>
              <td data-label={t("fields.name")}>{w.name}</td>
              <td data-label={t("mfg.machines")} className="num">{w.machines}</td>
              <td data-label={t("mfg.components")} className="small">{w.components.map((c) => `${c.name} ${formatMoney(c.costPerHour)}`).join(" · ")}</td>
              <td data-label={t("mfg.hourRate")} className="num strong">{formatMoney(w.hourRate)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={w.isActive ? "positive" : "neutral"}>{t(w.isActive ? "recurring.active" : "mfg.inactive")}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("mfg.noWorkstations")}</div>}

      <Dialog open={!!editing} title={current ? current.name : t("mfg.newWorkstation")} onClose={() => setEditing(null)}
        footer={<><button type="submit" form="ws-form" disabled={save.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></>}>
        <form id="ws-form" className="dialog-form" onSubmit={onSave} key={current?.id ?? "new"}>
          <label>{t("acc.code")}<span className="required" aria-hidden>*</span><input name="code" required maxLength={20} defaultValue={current?.code ?? ""} /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} defaultValue={current?.name ?? ""} /></label>
          <label>{t("mfg.machines")}<input name="machines" type="number" min={1} max={100} defaultValue={current?.machines ?? 1} /></label>
          <p className="muted small">{t("mfg.machinesHint")}</p>
          {current && <label className="check"><input type="checkbox" name="isActive" defaultChecked={current.isActive} /> {t("recurring.active")}</label>}
          {!current && <input type="hidden" name="isActive" value="on" />}
          <h3>{t("mfg.components")}</h3>
          <table className="table edit-table">
            <thead><tr><th>{t("fields.name")}</th><th>{t("fields.type")}</th><th className="num">{t("mfg.perHour")}</th><th>{t("mfg.unit")}</th><th className="num">{t("inv.rate")}</th><th>{t("mfg.creditedTo")}</th><th>{t("mfg.costCentre")}</th><th /></tr></thead>
            <tbody>{rows.map((r, i) => (
              <tr key={i}>
                <td><input value={r.name} onChange={(e) => setRow(i, { name: e.target.value })} aria-label={t("fields.name")} /></td>
                <td><select value={r.kind} onChange={(e) => setRow(i, { kind: e.target.value })} aria-label={t("fields.type")}>{KINDS.map((k) => <option key={k} value={k}>{t(`mfg.kind.${k}`)}</option>)}</select></td>
                <td><input className="num" type="number" min={0} step="any" value={r.quantityPerHour} onChange={(e) => setRow(i, { quantityPerHour: e.target.value })} aria-label={t("mfg.perHour")} /></td>
                <td><input value={r.unit} onChange={(e) => setRow(i, { unit: e.target.value })} aria-label={t("mfg.unit")} /></td>
                <td><input className="num" type="number" min={0} step="any" value={r.rate} onChange={(e) => setRow(i, { rate: e.target.value })} aria-label={t("inv.rate")} /></td>
                <td><input list="ws-accounts" className="mono" size={6} maxLength={20} value={r.accountCode} placeholder="5200" onChange={(e) => setRow(i, { accountCode: e.target.value })} aria-label={t("mfg.creditedTo")} /></td>
                <td><select value={r.costCenterId} onChange={(e) => setRow(i, { costCenterId: e.target.value })} aria-label={t("mfg.costCentre")}><option value="">—</option>
                  {costCenters.data?.filter((c) => c.isActive || c.id === r.costCenterId).map((c) => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}</select></td>
                <td><button type="button" className="secondary" onClick={() => setRows((rs) => rs.filter((_, j) => j !== i))}>{t("ui.remove")}</button></td>
              </tr>
            ))}</tbody>
            <tfoot><tr><td colSpan={4}><button type="button" className="secondary" onClick={() => setRows((rs) => [...rs, { name: "", kind: "Other", quantityPerHour: "1", rate: "", unit: "", accountCode: "", costCenterId: "" }])}>{t("ui.add")}</button></td>
              <td className="num strong">{formatMoney(hourly)}</td><td colSpan={3} /></tr></tfoot>
          </table>
          <datalist id="ws-accounts">{accounts.data?.filter((a) => !a.isGroup && a.rootType === "Expense").map((a) => <option key={a.id} value={a.code}>{a.name}</option>)}</datalist>
          <p className="muted small">{t("mfg.creditedToHint")}</p>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </ListReport>
  );
}

/** Bills of materials by item, newest version first. */
export function BomList() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const list = useQuery({ queryKey: ["boms", company?.id], queryFn: () => api<BomDto[]>(`/api/manufacturing/boms?companyId=${company!.id}`), enabled: !!company });
  if (!company) return <p>{t("common.noCompany")}</p>;
  return (
    <ListReport title={t("nav.boms")} tableTitle={t("nav.boms")} count={list.data?.length}
      toolbar={can(me, "manufacturing.boms.create") && <button onClick={() => void navigate({ to: "/manufacturing/boms/new" })}>{t("mfg.newBom")}</button>}>
      {list.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("mfg.unitCost")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{list.data.map((b) => (
            <tr key={b.id} className="navigable" onClick={() => void navigate({ to: "/manufacturing/boms/$id", params: { id: b.id } })}>
              <td data-label={t("fields.number")} className="mono strong-link"><Link to="/manufacturing/boms/$id" params={{ id: b.id }} className="row-link" onClick={(e) => e.stopPropagation()}>{b.name}</Link></td>
              <td data-label={t("nav.items")}>{b.itemName}</td>
              <td data-label={t("stock.qty")} className="num">{b.quantity} {b.uom}</td>
              <td data-label={t("mfg.unitCost")} className="num">{b.costProblem ? "—" : formatMoney(b.unitCost)}</td>
              <td data-label={t("fields.status")}><BomStatus b={b} /></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("mfg.noBoms")}</div>}
    </ListReport>
  );
}

function BomStatus({ b }: { b: BomDto }) {
  const { t } = useTranslation();
  return <>
    <ObjectStatus tone={b.status === "Submitted" ? "positive" : b.status === "Draft" ? "critical" : "neutral"}>{t(`mfg.status.${b.status}`)}</ObjectStatus>
    {b.isDefault && <> <ObjectStatus tone="information">{t("mfg.default")}</ObjectStatus></>}
  </>;
}

type MaterialRow = { itemId: string; qty: string; rate: string };
type OperationRow = { sequence: string; name: string; workstationId: string; minutes: string };
type OutputRow = { itemId: string; qty: string; kind: string; rate: string };

/** The BOM form, for a new BOM or a draft: materials, operations, and by-products and scrap. */
function BomEditor({ bom, onSaved, onCancel }: { bom?: BomDto; onSaved: (b: BomDto) => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const { company } = useSession();
  const items = useItems();
  const stations = useWorkstations();
  const [itemId, setItemId] = useState(bom?.itemId ?? "");
  const [quantity, setQuantity] = useState(String(bom?.quantity ?? 1));
  const [remark, setRemark] = useState(bom?.remark ?? "");
  const [materials, setMaterials] = useState<MaterialRow[]>(bom?.materials.map((m) => ({ itemId: m.itemId, qty: String(m.qty), rate: m.estimateRate == null ? "" : String(m.estimateRate) }))
    ?? [{ itemId: "", qty: "", rate: "" }]);
  const [operations, setOperations] = useState<OperationRow[]>(bom?.operations.map((o) => ({ sequence: String(o.sequence), name: o.name, workstationId: o.workstationId, minutes: String(o.minutes) })) ?? []);
  const [outputs, setOutputs] = useState<OutputRow[]>(bom?.outputs.map((o) => ({ itemId: o.itemId, qty: String(o.qty), kind: o.kind, rate: String(o.rate) })) ?? []);
  const save = useMutation({
    mutationFn: (body: object) => (bom ? put<BomDto>(`/api/manufacturing/boms/${bom.id}`, body) : post<BomDto>("/api/manufacturing/boms", body)),
    onSuccess: onSaved,
  });
  const active = (items.data ?? []).filter((i) => i.isActive);
  const set = <T,>(setter: (f: (rows: T[]) => T[]) => void, i: number, patch: Partial<T>) => setter((rows) => rows.map((r, j) => (j === i ? { ...r, ...patch } : r)));
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    save.mutate({
      companyId: company!.id, itemId, quantity: Number(quantity), remark: remark || null,
      materials: materials.filter((m) => m.itemId).map((m) => ({ itemId: m.itemId, qty: Number(m.qty), rate: m.rate === "" ? null : Number(m.rate) })),
      operations: operations.filter((o) => o.workstationId).map((o) => ({ sequence: Number(o.sequence), name: o.name, workstationId: o.workstationId, minutes: Number(o.minutes) })),
      outputs: outputs.filter((o) => o.itemId).map((o) => ({ itemId: o.itemId, qty: Number(o.qty), kind: o.kind, rate: Number(o.rate || 0) })),
    });
  };
  const itemSelect = (value: string, onChange: (v: string) => void, label: string, required = false) => (
    <SearchSelect required={required} value={value} onChange={(e) => onChange(e.target.value)} aria-label={label}>
      <option value="">—</option>{active.map((i) => <option key={i.id} value={i.id}>{i.code} · {i.name} ({i.uom})</option>)}
    </SearchSelect>
  );

  return (
    <form id="bom-form" onSubmit={onSubmit}>
      <section className="object-section">
        <h2>{t("ui.general")}</h2>
        <div className="form-columns">
          <label>{t("mfg.makes")}<span className="required" aria-hidden>*</span>
            {bom ? <input value={`${bom.itemCode} · ${bom.itemName}`} disabled /> : itemSelect(itemId, setItemId, t("mfg.makes"), true)}
          </label>
          <label>{t("mfg.quantity")}<input type="number" min={0.001} step="any" required value={quantity} onChange={(e) => setQuantity(e.target.value)} /></label>
          <label>{t("acc.remark")}<input value={remark} onChange={(e) => setRemark(e.target.value)} maxLength={500} /></label>
        </div>
        <p className="muted small">{t("mfg.quantityHint")}</p>
      </section>
      <section className="object-section">
        <h2>{t("mfg.materials")}</h2>
        <table className="table edit-table">
          <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("mfg.estimate")}</th><th /></tr></thead>
          <tbody>{materials.map((m, i) => (
            <tr key={i}>
              <td>{itemSelect(m.itemId, (v) => set(setMaterials, i, { itemId: v }), t("nav.items"))}</td>
              <td><input className="num" type="number" min={0} step="any" value={m.qty} onChange={(e) => set(setMaterials, i, { qty: e.target.value })} aria-label={t("stock.qty")} /></td>
              <td><input className="num" type="number" min={0} step="any" value={m.rate} onChange={(e) => set(setMaterials, i, { rate: e.target.value })} aria-label={t("mfg.estimate")} /></td>
              <td><button type="button" className="secondary" onClick={() => setMaterials((rs) => rs.filter((_, j) => j !== i))}>{t("ui.remove")}</button></td>
            </tr>
          ))}</tbody>
          <tfoot><tr><td colSpan={4}><button type="button" className="secondary" onClick={() => setMaterials((rs) => [...rs, { itemId: "", qty: "", rate: "" }])}>{t("ui.add")}</button></td></tr></tfoot>
        </table>
        <p className="muted small">{t("mfg.estimateHint")}</p>
      </section>
      <section className="object-section">
        <h2>{t("mfg.operations")}</h2>
        <table className="table edit-table">
          <thead><tr><th className="num">#</th><th>{t("fields.name")}</th><th>{t("mfg.workstation")}</th><th className="num">{t("mfg.minutes")}</th><th /></tr></thead>
          <tbody>{operations.map((o, i) => (
            <tr key={i}>
              <td><input className="num" type="number" min={1} value={o.sequence} onChange={(e) => set(setOperations, i, { sequence: e.target.value })} aria-label="#" /></td>
              <td><input value={o.name} onChange={(e) => set(setOperations, i, { name: e.target.value })} aria-label={t("fields.name")} /></td>
              <td><select value={o.workstationId} onChange={(e) => set(setOperations, i, { workstationId: e.target.value })} aria-label={t("mfg.workstation")}>
                <option value="">—</option>{stations.data?.filter((w) => w.isActive).map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}
              </select></td>
              <td><input className="num" type="number" min={0} step="any" value={o.minutes} onChange={(e) => set(setOperations, i, { minutes: e.target.value })} aria-label={t("mfg.minutes")} /></td>
              <td><button type="button" className="secondary" onClick={() => setOperations((rs) => rs.filter((_, j) => j !== i))}>{t("ui.remove")}</button></td>
            </tr>
          ))}</tbody>
          <tfoot><tr><td colSpan={5}><button type="button" className="secondary"
            onClick={() => setOperations((rs) => [...rs, { sequence: String((rs.length + 1) * 10), name: "", workstationId: "", minutes: "" }])}>{t("ui.add")}</button></td></tr></tfoot>
        </table>
      </section>
      <section className="object-section">
        <h2>{t("mfg.outputs")}</h2>
        <table className="table edit-table">
          <thead><tr><th>{t("nav.items")}</th><th>{t("fields.type")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("inv.rate")}</th><th /></tr></thead>
          <tbody>{outputs.map((o, i) => (
            <tr key={i}>
              <td>{itemSelect(o.itemId, (v) => set(setOutputs, i, { itemId: v }), t("nav.items"))}</td>
              <td><select value={o.kind} onChange={(e) => set(setOutputs, i, { kind: e.target.value })} aria-label={t("fields.type")}><option value="ByProduct">{t("mfg.byProduct")}</option><option value="Scrap">{t("mfg.scrap")}</option></select></td>
              <td><input className="num" type="number" min={0} step="any" value={o.qty} onChange={(e) => set(setOutputs, i, { qty: e.target.value })} aria-label={t("stock.qty")} /></td>
              <td><input className="num" type="number" min={0} step="any" value={o.rate} onChange={(e) => set(setOutputs, i, { rate: e.target.value })} aria-label={t("inv.rate")} /></td>
              <td><button type="button" className="secondary" onClick={() => setOutputs((rs) => rs.filter((_, j) => j !== i))}>{t("ui.remove")}</button></td>
            </tr>
          ))}</tbody>
          <tfoot><tr><td colSpan={5}><button type="button" className="secondary" onClick={() => setOutputs((rs) => [...rs, { itemId: "", qty: "", kind: "ByProduct", rate: "" }])}>{t("ui.add")}</button></td></tr></tfoot>
        </table>
        <p className="muted small">{t("mfg.outputsHint")}</p>
      </section>
      <div className="form-actions">
        {save.isError && <span className="error">{save.error.message}</span>}
        <button type="submit" disabled={save.isPending}>{t("inv.saveDraft")}</button>
        <button type="button" className="secondary" onClick={onCancel}>{t("common.cancel")}</button>
      </div>
    </form>
  );
}

export function BomCreate() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  return (
    <DynamicPage title={t("mfg.newBom")} breadcrumb={<Link to="/manufacturing/boms">{t("nav.boms")}</Link>}>
      <BomEditor onCancel={() => void navigate({ to: "/manufacturing/boms" })}
        onSaved={(b) => { void queryClient.invalidateQueries({ queryKey: ["boms"] }); void navigate({ to: "/manufacturing/boms/$id", params: { id: b.id } }); }} />
    </DynamicPage>
  );
}

/** One BOM: its cost (materials, operations, by-product credits), and submit, default, new version or inactive. */
export function BomDetail() {
  const { t } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/manufacturing/boms/$id" });
  const [editing, setEditing] = useState(false);
  const bom = useQuery({ queryKey: ["bom", id], queryFn: () => api<BomDto>(`/api/manufacturing/boms/${id}`) });
  const done = (b: BomDto) => { queryClient.setQueryData(["bom", id], b); void queryClient.invalidateQueries({ queryKey: ["boms"] }); };
  const act = useMutation({
    mutationFn: (action: "submit" | "make-default" | "deactivate" | "new-version") => post<BomDto>(`/api/manufacturing/boms/${id}/${action}`),
    onSuccess: (b) => (b.id === id ? done(b) : void navigate({ to: "/manufacturing/boms/$id", params: { id: b.id } })),
  });
  const remove = useMutation({
    mutationFn: () => api<BomDto>(`/api/manufacturing/boms/${id}`, { method: "DELETE" }),
    onSuccess: () => { void queryClient.invalidateQueries({ queryKey: ["boms"] }); void navigate({ to: "/manufacturing/boms" }); },
  });
  if (bom.isPending) return <PageLoading />;
  if (bom.isError) return <MessageStrip tone="negative">{bom.error.message}</MessageStrip>;
  const b = bom.data;
  const may = rightsOn(me, "manufacturing.boms");
  const submit = can(me, "manufacturing.boms.submit");
  if (editing) {
    return (
      <DynamicPage title={b.name} breadcrumb={<Link to="/manufacturing/boms">{t("nav.boms")}</Link>}>
        <BomEditor bom={b} onCancel={() => setEditing(false)} onSaved={(saved) => { done(saved); setEditing(false); }} />
      </DynamicPage>
    );
  }

  return (
    <ObjectPage
      breadcrumb={<Link to="/manufacturing/boms">{t("nav.boms")}</Link>}
      title={b.name}
      subtitle={<>{b.itemCode} · {b.itemName} · {b.quantity} {b.uom}</>}
      status={<BomStatus b={b} />}
      kpis={[
        { label: t("mfg.materialCost"), value: formatMoney(b.materialCost) },
        { label: t("mfg.operatingCost"), value: formatMoney(b.operatingCost) },
        { label: t("mfg.outputCredit"), value: formatMoney(b.outputCredit) },
        { label: t("mfg.unitCostPer", { uom: b.uom }), value: b.costProblem ? "—" : formatMoney(b.unitCost) },
      ]}
      actions={<>
        {b.status === "Draft" && may.edit && <button onClick={() => setEditing(true)}>{t("ui.edit")}</button>}
        {b.status === "Draft" && submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("slips.submit")}</button>}
        {b.status === "Submitted" && !b.isDefault && submit && <button className="secondary" onClick={() => act.mutate("make-default")} disabled={act.isPending}>{t("mfg.makeDefault")}</button>}
        {b.status !== "Draft" && may.create && <button className="secondary" onClick={() => act.mutate("new-version")} disabled={act.isPending}>{t("mfg.newVersion")}</button>}
        {b.status === "Submitted" && submit && <button className="secondary" onClick={() => act.mutate("deactivate")} disabled={act.isPending}>{t("mfg.deactivate")}</button>}
        {b.status === "Draft" && may.delete && <button className="secondary" onClick={() => remove.mutate()} disabled={remove.isPending}>{t("recurring.delete")}</button>}
      </>}
      messages={<>
        {(act.error ?? remove.error) && <MessageStrip tone="negative">{(act.error ?? remove.error)!.message}</MessageStrip>}
        {b.costProblem && <MessageStrip tone="negative">{b.costProblem}</MessageStrip>}
        {b.status === "Draft" && <MessageStrip tone="critical">{t("mfg.draftHint")}</MessageStrip>}
      </>}
      sections={[
        { id: "materials", title: t("mfg.materials"), content: (
          <table className="table responsive">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("inv.rate")}</th><th>{t("mfg.source")}</th><th className="num">{t("cash.amount")}</th></tr></thead>
            <tbody>{b.materials.map((m) => (
              <tr key={m.itemId}>
                <td data-label={t("nav.items")}><span className="mono">{m.itemCode}</span> {m.itemName}</td>
                <td data-label={t("stock.qty")} className="num">{m.qty} {m.uom}</td>
                <td data-label={t("inv.rate")} className="num">{formatMoney(m.rate)}</td>
                <td data-label={t("mfg.source")}>{m.subBomId && m.source === "SubAssembly"
                  ? <Link to="/manufacturing/boms/$id" params={{ id: m.subBomId }}>{t("mfg.sourceKind.SubAssembly")}</Link>
                  : <ObjectStatus tone={m.source === "None" ? "negative" : "neutral"}>{t(`mfg.sourceKind.${m.source}`)}</ObjectStatus>}</td>
                <td data-label={t("cash.amount")} className="num">{formatMoney(m.amount)}</td>
              </tr>
            ))}</tbody>
          </table>
        ) },
        { id: "operations", title: t("mfg.operations"), hidden: b.operations.length === 0, content: (
          <table className="table responsive">
            <thead><tr><th className="num">#</th><th>{t("fields.name")}</th><th>{t("mfg.workstation")}</th><th className="num">{t("mfg.minutes")}</th><th className="num">{t("mfg.hourRate")}</th><th className="num">{t("cash.amount")}</th></tr></thead>
            <tbody>{b.operations.map((o) => (
              <tr key={o.sequence}><td className="num">{o.sequence}</td><td>{o.name}</td><td className="mono">{o.workstationCode}</td><td className="num">{o.minutes}</td>
                <td className="num">{formatMoney(o.hourRate)}</td><td className="num">{formatMoney(o.amount)}</td></tr>
            ))}</tbody>
          </table>
        ) },
        { id: "outputs", title: t("mfg.outputs"), hidden: b.outputs.length === 0, content: (
          <table className="table responsive">
            <thead><tr><th>{t("nav.items")}</th><th>{t("fields.type")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("inv.rate")}</th><th className="num">{t("mfg.credit")}</th></tr></thead>
            <tbody>{b.outputs.map((o) => (
              <tr key={o.itemId}><td><span className="mono">{o.itemCode}</span> {o.itemName}</td><td>{t(o.kind === "ByProduct" ? "mfg.byProduct" : "mfg.scrap")}</td>
                <td className="num">{o.qty} {o.uom}</td><td className="num">{formatMoney(o.rate)}</td><td className="num">{formatMoney(o.amount)}</td></tr>
            ))}</tbody>
          </table>
        ) },
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("mfg.version"), value: String(b.version) },
            { label: t("mfg.totalCost"), value: formatMoney(b.totalCost) },
            { label: t("acc.remark"), value: b.remark },
          ]} />
        ) },
        ...historySection(t, me, id, "Bom"),
      ]}
    />
  );
}
