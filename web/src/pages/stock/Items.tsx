import { useMemo, useState, type FormEvent } from "react";
import { ItemBatches } from "../../app/Batches";
import { ItemSerials } from "../../app/Serials";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatMoney, todayIso } from "../../lib/ethiopian";
import { formData } from "../../lib/hooks";
import { can, rightsOn, type ItemDto, type ItemStockSettingDto, type ReorderLevelDto, type StockBalanceDto } from "../../lib/types";
import { Dialog, EditFooter, Fields, FilterBar, FilterField, ListReport, MessageStrip, ObjectPage, ObjectStatus, PageLoading } from "../../ui/fiori";
import { useItems, useWarehouses } from "../../lib/queries";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";

const UOMS = ["pcs", "kg", "quintal", "ton", "litre", "metre", "bag", "box", "set", "trip", "hour"];

/** List report of items; "Create" opens a dialog, a row opens the item. */
export function Items() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [creating, setCreating] = useState(false);
  const [search, setSearch] = useState("");
  const [kind, setKind] = useState("");
  const [group, setGroup] = useState("");
  const items = useItems();
  const create = useMutation({
    mutationFn: (b: Record<string, string>) => post<ItemDto>("/api/core/items", { companyId: company!.id, code: b.code, name: b.name, uom: b.uom, group: b.group || null, isStockItem: b.isStockItem === "on" }),
    onSuccess: (i) => { setCreating(false); void queryClient.invalidateQueries({ queryKey: ["items"] }); void navigate({ to: "/items/$id", params: { id: i.id } }); },
  });
  const groups = useMemo(() => [...new Set((items.data ?? []).map((i) => i.group).filter(Boolean) as string[])].sort(), [items.data]);
  const rows = (items.data ?? []).filter((i) => (!kind || (kind === "stock") === i.isStockItem) && (!group || i.group === group)
    && (!search.trim() || `${i.code} ${i.name}`.toLowerCase().includes(search.trim().toLowerCase())));
  if (!company) return <p>{t("common.noCompany")}</p>;
  const onCreate = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); create.mutate(formData(e.currentTarget)); };

  return (
    <ListReport
      title={t("nav.items")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t("acc.accountSearchHint")} /></FilterField>
          <FilterField label={t("fields.type")}>
            <select value={kind} onChange={(e) => setKind(e.target.value)}>
              <option value="">{t("ui.all")}</option><option value="stock">{t("stock.stockItem")}</option><option value="other">{t("stock.nonStock")}</option>
            </select>
          </FilterField>
          <FilterField label={t("stock.group")}>
            <select value={group} onChange={(e) => setGroup(e.target.value)}>
              <option value="">{t("ui.all")}</option>{groups.map((g) => <option key={g} value={g}>{g}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      tableTitle={t("nav.items")}
      count={rows.length}
      toolbar={can(me, "core.items.create") && <button onClick={() => setCreating(true)}>{t("stock.newItem")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("acc.code")}</th><th>{t("fields.name")}</th><th>{t("stock.uom")}</th><th>{t("stock.group")}</th><th>{t("fields.type")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>
            {rows.map((i) => (
              <tr key={i.id} className="navigable" onClick={() => void navigate({ to: "/items/$id", params: { id: i.id } })}>
                <td data-label={t("acc.code")}><Link to="/items/$id" params={{ id: i.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{i.code}</span></Link></td>
                <td data-label={t("fields.name")}>{i.name}</td>
                <td data-label={t("stock.uom")}>{i.uom}</td>
                <td data-label={t("stock.group")}>{i.group}</td>
                <td data-label={t("fields.type")}>{i.isStockItem ? t("stock.stockItem") : t("stock.nonStock")}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={i.isActive ? "positive" : "neutral"}>{i.isActive ? t("status.Active") : t("stock.inactive")}</ObjectStatus></td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : <div className="empty">{items.isPending ? t("common.loading") : t("common.empty")}</div>}

      <Dialog open={creating} title={t("stock.newItem")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="item-form" disabled={create.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="item-form" className="dialog-form" onSubmit={onCreate}>
          <label>{t("acc.code")}<span className="required" aria-hidden>*</span><input name="code" required maxLength={40} pattern="\S+" /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required /></label>
          <label>{t("stock.uom")}<input name="uom" list="uoms" defaultValue="pcs" required /></label>
          <label>{t("stock.group")}<input name="group" list="groups" /></label>
          <label className="check"><input type="checkbox" name="isStockItem" defaultChecked /> {t("stock.isStockItem")}</label>
          <datalist id="uoms">{UOMS.map((u) => <option key={u} value={u} />)}</datalist>
          <datalist id="groups">{groups.map((g) => <option key={g} value={g} />)}</datalist>
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </ListReport>
  );
}

/** Object page of one item: details with an edit mode, stock per warehouse and the valuation method. */
export function ItemDetail() {
  const { t } = useTranslation();
  const { me, company, modules } = useSession();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const { id } = useParams({ from: "/items/$id" });
  const [editing, setEditing] = useState(false);
  const [units, setUnits] = useState<UnitRow[]>([]);
  const [notice, setNotice] = useState<string | null>(null);
  const hasStock = modules.some((m) => m.id === "stock");
  const item = useQuery({ queryKey: ["item", id], queryFn: () => api<ItemDto>(`/api/core/items/${id}`) });
  const setting = useQuery({ queryKey: ["item-setting", id], queryFn: () => api<ItemStockSettingDto>(`/api/stock/items/${id}/settings`),
    enabled: hasStock && !!item.data?.isStockItem && can(me, "stock.warehouses.read") });
  const balance = useQuery({ queryKey: ["stock-balance", company?.id, todayIso()], queryFn: () => api<StockBalanceDto>(`/api/stock/reports/balance?companyId=${company!.id}&asOf=${todayIso()}`),
    enabled: hasStock && !!company && !!item.data?.isStockItem && can(me, "stock.reports.read") });
  const save = useMutation({
    mutationFn: (b: Record<string, string>) => put<ItemDto>(`/api/core/items/${id}`, { name: b.name, uom: b.uom, group: b.group || null, isStockItem: b.isStockItem === "on", isActive: b.isActive === "on",
      units: units.map((u) => ({ name: u.name.trim(), size: Number(u.size) })), buyingUnit: b.buyingUnit || null, sellingUnit: b.sellingUnit || null,
      tracksBatches: b.isStockItem === "on" && b.tracksBatches === "on", shelfLifeDays: b.shelfLifeDays ? Number(b.shelfLifeDays) : null,
      tracksSerials: b.isStockItem === "on" && b.tracksSerials === "on", warrantyDays: b.warrantyDays ? Number(b.warrantyDays) : null }),
    onSuccess: (i) => { queryClient.setQueryData(["item", id], i); void queryClient.invalidateQueries({ queryKey: ["items"] }); setEditing(false); setNotice(t("ui.saved")); },
  });
  const method = useMutation({
    mutationFn: (m: string) => put<ItemStockSettingDto>(`/api/stock/items/${id}/settings`, { method: m }),
    onSuccess: (s) => { queryClient.setQueryData(["item-setting", id], s); setNotice(t("ui.saved")); },
  });
  if (item.isPending) return <PageLoading />;
  if (item.isError) return <MessageStrip tone="negative">{item.error.message}</MessageStrip>;
  const i = item.data;
  const rows = balance.data?.rows.filter((r) => r.itemId === id) ?? [];
  const qty = rows.reduce((a, r) => a + r.qty, 0);
  const value = rows.reduce((a, r) => a + r.value, 0);
  const onSave = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); save.mutate(formData(e.currentTarget)); };

  return (
    <ObjectPage
      breadcrumb={<Link to="/items">{t("nav.items")}</Link>}
      title={i.name}
      subtitle={<><span className="mono">{i.code}</span>{i.group && <> · {i.group}</>}</>}
      status={<ObjectStatus tone={i.isActive ? "positive" : "neutral"}>{i.isActive ? t("status.Active") : t("stock.inactive")}</ObjectStatus>}
      kpis={[
        { label: t("stock.uom"), value: i.uom },
        { label: t("fields.type"), value: i.isStockItem ? t("stock.stockItem") : t("stock.nonStock") },
        ...(i.isStockItem && balance.data ? [{ label: t("stock.onHand"), value: `${qty} ${i.uom}` }, { label: t("stock.value"), value: formatMoney(value) }] : []),
      ]}
      actions={!editing && <>
        {can(me, "core.items.edit") && <button onClick={() => { setNotice(null); save.reset(); setUnits((i.units ?? []).map((u) => ({ name: u.name, size: String(u.size) }))); setEditing(true); }}>{t("ui.edit")}</button>}
        {i.isStockItem && hasStock && can(me, "stock.reports.read") &&
          <button className="secondary" onClick={() => void navigate({ to: "/stock/ledger", search: { item: i.id } })}>{t("nav.stockLedger")}</button>}
      </>}
      footer={editing && <EditFooter form="item-edit" saving={save.isPending} error={save.error?.message} onCancel={() => setEditing(false)} saveLabel={t("common.save")} cancelLabel={t("common.cancel")} />}
      messages={<>
        {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        {method.isError && <MessageStrip tone="negative">{method.error.message}</MessageStrip>}
      </>}
      sections={[
        { id: "general", title: t("ui.general"), content: editing ? (
          <form id="item-edit" className="form-columns" onSubmit={onSave}>
            <label>{t("acc.code")}<input value={i.code} disabled /></label>
            <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" defaultValue={i.name} required /></label>
            <label>{t("stock.uom")}<input name="uom" defaultValue={i.uom} list="uoms" required readOnly={units.length > 0} title={units.length > 0 ? t("units.uomFixed") : undefined} /></label>
            <label>{t("stock.group")}<input name="group" defaultValue={i.group ?? ""} /></label>
            <label className="check"><input type="checkbox" name="isStockItem" defaultChecked={i.isStockItem} disabled={setting.data?.hasMovements} /> {t("stock.isStockItem")}</label>
            {setting.data?.hasMovements && <input type="hidden" name="isStockItem" value="on" />}
            <label className="check"><input type="checkbox" name="isActive" defaultChecked={i.isActive} /> {t("status.Active")}</label>
            {hasStock && i.isStockItem && <>
              <label className="check"><input type="checkbox" name="tracksBatches" defaultChecked={i.tracksBatches} /> {t("batch.tracks")}</label>
              <label>{t("batch.shelfLife")}<input name="shelfLifeDays" type="number" min="1" max="36500" step="1" defaultValue={i.shelfLifeDays ?? ""} placeholder={t("batch.shelfLifeNone")} /></label>
              <p className="muted small item-units-hint">{t("batch.tracksHint")}</p>
              <label className="check"><input type="checkbox" name="tracksSerials" defaultChecked={i.tracksSerials} /> {t("serial.tracks")}</label>
              <label>{t("serial.warrantyDays")}<input name="warrantyDays" type="number" min="1" max="36500" step="1" defaultValue={i.warrantyDays ?? ""} placeholder={t("serial.noWarranty")} /></label>
              <p className="muted small item-units-hint">{t("serial.tracksHint")}</p>
            </>}
            <UnitsEditor uom={i.uom} rows={units} onChange={setUnits} buying={i.buyingUnit} selling={i.sellingUnit} />
            <datalist id="uoms">{UOMS.map((u) => <option key={u} value={u} />)}</datalist>
          </form>
        ) : (
          <Fields items={[
            { label: t("acc.code"), value: <span className="mono">{i.code}</span> },
            { label: t("fields.name"), value: i.name },
            { label: t("stock.uom"), value: i.uom },
            ...(i.units?.length ? [
              { label: t("units.title"), value: i.units.map((u) => `1 ${u.name} = ${u.size.toLocaleString("en-US", { maximumFractionDigits: 6 })} ${i.uom}`).join(" · ") },
              { label: t("units.buying"), value: i.buyingUnit ?? i.uom }, { label: t("units.selling"), value: i.sellingUnit ?? i.uom },
            ] : []),
            { label: t("stock.group"), value: i.group },
            { label: t("fields.type"), value: i.isStockItem ? t("stock.stockItem") : t("stock.nonStock") },
            { label: t("batch.tracks"), value: i.tracksBatches ? (i.shelfLifeDays ? t("batch.yesShelfLife", { days: i.shelfLifeDays }) : t("ui.yes")) : t("ui.no"), hidden: !i.isStockItem || !hasStock },
            { label: t("serial.tracks"), value: i.tracksSerials ? (i.warrantyDays ? t("serial.yesWarranty", { days: i.warrantyDays }) : t("ui.yes")) : t("ui.no"), hidden: !i.isStockItem || !hasStock },
          ]} />
        ) },
        { id: "stock", title: t("stock.stock"), hidden: !i.isStockItem || !hasStock, content: (
          <>
            {setting.data && (
              <div className="form-columns">
                <label>{t("stock.method")}
                  <select value={setting.data.method} disabled={setting.data.hasMovements || !can(me, "stock.warehouses.edit") || method.isPending}
                    onChange={(e) => method.mutate(e.target.value)}>
                    <option value="MovingAverage">{t("stock.methods.MovingAverage")}</option><option value="Fifo">{t("stock.methods.Fifo")}</option>
                  </select>
                </label>
                <p className="muted small">{t(setting.data.hasMovements ? "stock.methodFixed" : "stock.methodHint")}</p>
              </div>
            )}
            {rows.length ? (
              <table className="table">
                <thead><tr><th>{t("nav.warehouses")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("inv.rate")}</th><th className="num">{t("stock.value")}</th></tr></thead>
                <tbody>{rows.map((r) => (
                  <tr key={r.warehouseId}><td className="mono">{r.warehouse}</td><td className="num">{r.qty}</td><td className="num">{formatMoney(r.rate)}</td><td className="num">{formatMoney(r.value)}</td></tr>
                ))}</tbody>
                <tfoot><tr><td>{t("common.total")}</td><td className="num">{qty}</td><td /><td className="num">{formatMoney(value)}</td></tr></tfoot>
              </table>
            ) : <div className="empty">{t("stock.noStock")}</div>}
            {can(me, "stock.warehouses.read") && <ReorderLevels itemId={id} uom={i.uom} />}
          </>
        ) },
        { id: "serials", title: t("serial.title"), hidden: !hasStock || !i.isStockItem || !i.tracksSerials || !can(me, "stock.entries.read"), content: <ItemSerials item={i} /> },
        { id: "batches", title: t("batch.title"), hidden: !hasStock || !i.isStockItem || !i.tracksBatches || !can(me, "stock.entries.read"), content: <ItemBatches item={i} /> },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "Item")
      ]}
    />
  );
}

type UnitRow = { name: string; size: string };

/** Other units of an item: how much of the stock unit each holds, and which of them buying and selling start in. */
function UnitsEditor({ uom, rows, onChange, buying, selling }: { uom: string; rows: UnitRow[]; onChange: (rows: UnitRow[]) => void; buying?: string | null; selling?: string | null }) {
  const { t } = useTranslation();
  const set = (i: number, patch: Partial<UnitRow>) => onChange(rows.map((r, j) => (j === i ? { ...r, ...patch } : r)));
  const names = rows.map((r) => r.name.trim()).filter(Boolean);
  const start = (name: string, label: string, current?: string | null) => (
    <label>{label}<select name={name} key={names.join()} defaultValue={current && names.includes(current) ? current : ""}>
      <option value="">{uom}</option>{names.map((n) => <option key={n} value={n}>{n}</option>)}</select></label>
  );
  return (
    <fieldset className="item-units">
      <legend>{t("units.title")}</legend>
      <p className="muted small">{t("units.hint", { uom })}</p>
      {rows.map((r, i) => (
        <div key={i} className="unit-row">
          <span>1</span>
          <input value={r.name} required maxLength={20} list="uoms" aria-label={t("units.name")} placeholder={t("units.name")} onChange={(e) => set(i, { name: e.target.value })} />
          <span>=</span>
          <input type="number" className="num" value={r.size} required min="0.000001" step="any" aria-label={t("units.size", { uom })} onChange={(e) => set(i, { size: e.target.value })} />
          <span>{uom}</span>
          <button type="button" className="link-button" aria-label={t("ui.remove")} onClick={() => onChange(rows.filter((_, j) => j !== i))}>×</button>
        </div>
      ))}
      <button type="button" className="secondary" onClick={() => onChange([...rows, { name: "", size: "" }])}>{t("units.add")}</button>
      {names.length > 0 && <div className="form-columns">{start("buyingUnit", t("units.buying"), buying)}{start("sellingUnit", t("units.selling"), selling)}</div>}
    </fieldset>
  );
}

type LevelRow = { warehouseId: string; level: string; reorderQty: string };

/** An item's reorder levels, one per warehouse; edited as a whole and saved at once. */
function ReorderLevels({ itemId, uom }: { itemId: string; uom: string }) {
  const { t } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const warehouses = useWarehouses();
  const [draft, setDraft] = useState<LevelRow[] | null>(null);
  const levels = useQuery({ queryKey: ["reorder-levels", itemId], queryFn: () => api<ReorderLevelDto[]>(`/api/stock/items/${itemId}/reorder-levels`) });
  const save = useMutation({
    mutationFn: (rows: LevelRow[]) => put<ReorderLevelDto[]>(`/api/stock/items/${itemId}/reorder-levels`,
      { levels: rows.filter((r) => r.warehouseId).map((r) => ({ warehouseId: r.warehouseId, level: Number(r.level || 0), reorderQty: Number(r.reorderQty || 0) })) }),
    onSuccess: (l) => { queryClient.setQueryData(["reorder-levels", itemId], l); void queryClient.invalidateQueries({ queryKey: ["stock-reorder"] }); setDraft(null); },
  });
  const may = rightsOn(me, "stock.warehouses");
  const edit = () => setDraft((levels.data ?? []).map((l) => ({ warehouseId: l.warehouseId, level: String(l.level), reorderQty: String(l.reorderQty) })));
  const setRow = (i: number, patch: Partial<LevelRow>) => setDraft((d) => d!.map((r, j) => (j === i ? { ...r, ...patch } : r)));
  const onSave = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); save.mutate(draft!); };

  return (
    <div>
      <div className="table-toolbar">
        <h2>{t("stock.reorder.levels")}</h2>
        {may.edit && !draft && <button className="secondary" onClick={edit} disabled={levels.isPending}>{t("ui.edit")}</button>}
      </div>
      <p className="muted small">{t("stock.reorder.levelsHint")}</p>
      {draft ? (
        <form onSubmit={onSave}>
          <table className="table">
            <thead><tr><th>{t("nav.warehouses")}</th><th className="num">{t("stock.reorder.level")} ({uom})</th><th className="num">{t("stock.reorder.qty")} ({uom})</th><th /></tr></thead>
            <tbody>{draft.map((r, i) => (
              <tr key={i}>
                <td><select value={r.warehouseId} required onChange={(e) => setRow(i, { warehouseId: e.target.value })} aria-label={t("nav.warehouses")}>
                  <option value="" disabled>—</option>
                  {warehouses.data?.map((w) => <option key={w.id} value={w.id} disabled={draft.some((o, j) => j !== i && o.warehouseId === w.id)}>{w.code} · {w.name}</option>)}
                </select></td>
                <td className="num"><input type="number" min="0" step="0.001" required value={r.level} onChange={(e) => setRow(i, { level: e.target.value })} aria-label={t("stock.reorder.level")} /></td>
                <td className="num"><input type="number" min="0.001" step="0.001" required value={r.reorderQty} onChange={(e) => setRow(i, { reorderQty: e.target.value })} aria-label={t("stock.reorder.qty")} /></td>
                <td><button type="button" className="secondary" onClick={() => setDraft((d) => d!.filter((_, j) => j !== i))} aria-label={t("ui.remove")}>×</button></td>
              </tr>
            ))}</tbody>
          </table>
          <div className="actions">
            <button type="button" className="secondary" onClick={() => setDraft((d) => [...d!, { warehouseId: "", level: "", reorderQty: "" }])}
              disabled={draft.length >= (warehouses.data?.length ?? 0)}>{t("stock.reorder.add")}</button>
            <button type="submit" disabled={save.isPending}>{t("common.save")}</button>
            <button type="button" className="secondary" onClick={() => { save.reset(); setDraft(null); }}>{t("common.cancel")}</button>
          </div>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>
      ) : levels.data?.length ? (
        <table className="table">
          <thead><tr><th>{t("nav.warehouses")}</th><th className="num">{t("stock.reorder.level")}</th><th className="num">{t("stock.reorder.qty")}</th></tr></thead>
          <tbody>{levels.data.map((l) => (
            <tr key={l.warehouseId}><td className="mono">{l.warehouse}</td><td className="num">{l.level} {uom}</td><td className="num">{l.reorderQty} {uom}</td></tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{levels.isPending ? t("common.loading") : t("stock.reorder.none")}</div>}
    </div>
  );
}
