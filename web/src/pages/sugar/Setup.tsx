import { useState, type ReactNode } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { post, put } from "../../lib/api";
import { formatDate, formatMoney } from "../../lib/ethiopian";
import { can } from "../../lib/types";
import { DynamicPage, MessageStrip, ObjectStatus, PageLoading } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { MACHINE_KINDS, PRODUCT_KINDS, STAGES, UNITS, fieldsOf, ha, num, plain, useSugarSetup } from "./shared";
import { useItems, useWarehouses } from "../../lib/queries";

type Row = { id: string; isActive?: boolean };
type Column<T> = { label: string; render: (row: T) => ReactNode; num?: boolean };

/** One list of the setup with its own add and edit form. */
export function Editor<T extends Row>({ id, title, hint, rows, columns, form, body, path, editable, queryKey = "sugar-setup" }: {
  id: string; title: string; hint?: string; rows: T[]; columns: Column<T>[]; form: (row: T | undefined) => ReactNode;
  body: (f: Record<string, string | undefined>, row: T | undefined) => object; path: string; editable: boolean; queryKey?: string;
}) {
  const { t } = useTranslation();
  const { company } = useSession();
  const queryClient = useQueryClient();
  const [open, setOpen] = useState<T | "new" | null>(null);
  const save = useMutation({
    mutationFn: ({ row, b }: { row: T | undefined; b: object }) =>
      row ? put(`/api/sugar/${path}/${row.id}`, { ...b, companyId: company!.id }) : post(`/api/sugar/${path}`, { ...b, companyId: company!.id }),
    onSuccess: () => { void queryClient.invalidateQueries({ queryKey: [queryKey] }); setOpen(null); },
  });
  const row = open === "new" || open === null ? undefined : open;

  return (
    <section className="card" id={`setup-${id}`}>
      <div className="card-head">
        <h2>{title} <span className="muted small">({rows.length})</span></h2>
        {editable && open === null && <button className="secondary" onClick={() => { save.reset(); setOpen("new"); }}>{t("ui.add")}</button>}
      </div>
      {hint && <p className="muted small">{hint}</p>}
      {open !== null && (
        <form className="inline-step" key={row?.id ?? "new"} onSubmit={(e) => { e.preventDefault(); save.mutate({ row, b: body(fieldsOf(e.currentTarget), row) }); }}>
          <div className="form-columns">{form(row)}</div>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
          <div className="button-row">
            <button type="submit" disabled={save.isPending}>{t("common.save")}</button>
            <button type="button" className="secondary" onClick={() => setOpen(null)}>{t("common.cancel")}</button>
          </div>
        </form>
      )}
      {rows.length ? (
        <table className="table responsive">
          <thead><tr>{columns.map((c) => <th key={c.label} className={c.num ? "num" : undefined}>{c.label}</th>)}{editable && <th />}</tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.id} className={r.isActive === false ? "muted" : undefined}>
              {columns.map((c) => <td key={c.label} data-label={c.label} className={c.num ? "num" : undefined}>{c.render(r)}</td>)}
              {editable && <td><button className="link-button" onClick={() => { save.reset(); setOpen(r); }}>{t("ui.edit")}</button></td>}
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{t("common.empty")}</div>}
    </section>
  );
}

export const active = (t: (k: string) => string, row: Row | undefined) => row && (
  <label className="checkbox"><input type="checkbox" name="isActive" defaultChecked={row.isActive !== false} /> {t("sugar.inUse")}</label>
);

/** The estate's setup: campaigns, farm sections, varieties, the field operations catalogue, machines and the settings. */
export function EstateSetup() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const setup = useSugarSetup();
  const items = useItems();
  const warehouses = useWarehouses();
  const saveSettings = useMutation({
    mutationFn: (b: object) => put("/api/sugar/settings", { ...b, companyId: company!.id }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ["sugar-setup"] }),
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (setup.isPending) return <PageLoading />;
  if (setup.isError) return <MessageStrip tone="negative">{setup.error.message}</MessageStrip>;
  const s = setup.data;
  const editable = can(me, "sugar.setup.edit");
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const on = (f: Record<string, string | undefined>, row: Row | undefined) => (row ? f.isActive === "on" : true);

  return (
    <DynamicPage title={t("nav.estateSetup")} subtitle={company.name}>
      {!s.campaigns.length && <MessageStrip tone="information">{t("sugar.setupFirst")}</MessageStrip>}
      <Editor id="campaigns" title={t("sugar.campaigns")} hint={t("sugar.campaignHint")} rows={s.campaigns} path="campaigns" editable={editable}
        columns={[
          { label: t("fields.name"), render: (c) => <span className="strong">{c.name}</span> },
          { label: t("sugar.starts"), render: (c) => date(c.startsOn) },
          { label: t("sugar.ends"), render: (c) => date(c.endsOn) },
          { label: t("fields.status"), render: (c) => (c.isCurrent ? <ObjectStatus tone="positive">{t("sugar.current")}</ObjectStatus> : null) },
        ]}
        form={(c) => <>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={40} defaultValue={c?.name ?? ""} placeholder="2018/19" /></label>
          <label>{t("sugar.starts")}<span className="required" aria-hidden>*</span><DateField name="startsOn" required defaultValue={c?.startsOn ?? ""} /></label>
          <label>{t("sugar.ends")}<span className="required" aria-hidden>*</span><DateField name="endsOn" required defaultValue={c?.endsOn ?? ""} /></label>
          <label className="checkbox"><input type="checkbox" name="isCurrent" defaultChecked={c?.isCurrent ?? !s.campaigns.length} /> {t("sugar.current")}</label>
        </>}
        body={(f) => ({ name: f.name, startsOn: f.startsOn, endsOn: f.endsOn, isCurrent: f.isCurrent === "on" })} />

      <Editor id="sections" title={t("sugar.sections")} rows={s.sections} path="sections" editable={editable}
        columns={[
          { label: t("sugar.code"), render: (x) => <span className="mono">{x.code}</span> },
          { label: t("fields.name"), render: (x) => x.name },
          { label: t("sugar.supervisor"), render: (x) => x.supervisor ?? "—" },
          { label: t("sugar.fields"), render: (x) => x.fields, num: true },
          { label: t("sugar.netArea"), render: (x) => ha(x.netHa), num: true },
        ]}
        form={(x) => <>
          <label>{t("sugar.code")}<span className="required" aria-hidden>*</span><input name="code" required maxLength={30} defaultValue={x?.code ?? ""} /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} defaultValue={x?.name ?? ""} /></label>
          <label>{t("sugar.supervisor")}<input name="supervisor" maxLength={140} defaultValue={x?.supervisor ?? ""} /></label>
          {active(t, x)}
        </>}
        body={(f, x) => ({ code: f.code, name: f.name, supervisor: f.supervisor ?? null, isActive: on(f, x) })} />

      <Editor id="varieties" title={t("sugar.varieties")} rows={s.varieties} path="varieties" editable={editable}
        columns={[
          { label: t("sugar.code"), render: (x) => <span className="mono">{x.code}</span> },
          { label: t("fields.name"), render: (x) => x.name },
          { label: t("fleet.remark"), render: (x) => x.remark ?? "—" },
        ]}
        form={(x) => <>
          <label>{t("sugar.code")}<span className="required" aria-hidden>*</span><input name="code" required maxLength={30} defaultValue={x?.code ?? ""} placeholder="N14" /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} defaultValue={x?.name ?? ""} /></label>
          <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={x?.remark ?? ""} /></label>
          {active(t, x)}
        </>}
        body={(f, x) => ({ code: f.code, name: f.name, remark: f.remark ?? null, isActive: on(f, x) })} />

      <Editor id="operations" title={t("sugar.operations")} hint={t("sugar.operationsHint")} rows={s.operations} path="operations" editable={editable}
        columns={[
          { label: t("sugar.code"), render: (x) => <span className="mono">{x.code}</span> },
          { label: t("fields.name"), render: (x) => x.name },
          { label: t("sugar.stage"), render: (x) => t(`sugar.stages.${x.stage}`) },
          { label: t("sugar.unit"), render: (x) => t(`sugar.units.${x.unit}`) },
          { label: t("sugar.machineWork"), render: (x) => (x.isMachineWork ? t("ui.yes") : t("ui.no")) },
          { label: t("sugar.standardRate"), render: (x) => formatMoney(x.standardRate), num: true },
        ]}
        form={(x) => <>
          <label>{t("sugar.code")}<span className="required" aria-hidden>*</span><input name="code" required maxLength={30} defaultValue={x?.code ?? ""} /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} defaultValue={x?.name ?? ""} /></label>
          <label>{t("sugar.stage")}<select name="stage" defaultValue={x?.stage ?? "Cultivation"}>{STAGES.map((v) => <option key={v} value={v}>{t(`sugar.stages.${v}`)}</option>)}</select></label>
          <label>{t("sugar.unit")}<select name="unit" defaultValue={x?.unit ?? "Hectare"}>{UNITS.map((v) => <option key={v} value={v}>{t(`sugar.units.${v}`)}</option>)}</select></label>
          <label>{t("sugar.standardRate")}<input type="number" name="standardRate" step="0.01" min="0" defaultValue={x?.standardRate ?? ""} /></label>
          <label className="checkbox"><input type="checkbox" name="isMachineWork" defaultChecked={x?.isMachineWork ?? false} /> {t("sugar.machineWork")}</label>
          {active(t, x)}
        </>}
        body={(f, x) => ({ code: f.code, name: f.name, stage: f.stage, unit: f.unit, standardRate: Number(f.standardRate ?? 0), isMachineWork: f.isMachineWork === "on", isActive: on(f, x) })} />

      <Editor id="machines" title={t("sugar.machines")} hint={t("sugar.machinesHint")} rows={s.machines} path="machines" editable={editable}
        columns={[
          { label: t("sugar.code"), render: (x) => <span className="mono">{x.code}</span> },
          { label: t("fields.name"), render: (x) => x.name },
          { label: t("fleet.kind"), render: (x) => t(`sugar.machineKinds.${x.kind}`) },
          { label: t("fleet.plate"), render: (x) => x.plateNumber ?? "—" },
          { label: t("sugar.ratePerHour"), render: (x) => formatMoney(x.ratePerHour), num: true },
          { label: t("sugar.litresPerHour"), render: (x) => plain(x.fuelLitresPerHour), num: true },
        ]}
        form={(x) => <>
          <label>{t("sugar.code")}<span className="required" aria-hidden>*</span><input name="code" required maxLength={30} defaultValue={x?.code ?? ""} /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} defaultValue={x?.name ?? ""} /></label>
          <label>{t("fleet.kind")}<select name="kind" defaultValue={x?.kind ?? "Tractor"}>{MACHINE_KINDS.map((v) => <option key={v} value={v}>{t(`sugar.machineKinds.${v}`)}</option>)}</select></label>
          <label>{t("fleet.plate")}<input name="plateNumber" maxLength={20} defaultValue={x?.plateNumber ?? ""} /></label>
          <label>{t("fleet.assetNumber")}<input name="assetNumber" maxLength={60} defaultValue={x?.assetNumber ?? ""} /></label>
          <label>{t("sugar.ratePerHour")}<span className="required" aria-hidden>*</span><input type="number" name="ratePerHour" step="0.01" min="0" required defaultValue={x?.ratePerHour ?? ""} /></label>
          <label>{t("sugar.litresPerHour")}<input type="number" name="fuelLitresPerHour" step="0.01" min="0" defaultValue={x?.fuelLitresPerHour ?? ""} /></label>
          {active(t, x)}
        </>}
        body={(f, x) => ({ code: f.code, name: f.name, kind: f.kind, plateNumber: f.plateNumber ?? null, assetNumber: f.assetNumber ?? null, ratePerHour: Number(f.ratePerHour),
          fuelLitresPerHour: num(f.fuelLitresPerHour), isActive: on(f, x) })} />

      <Editor id="prices" title={t("sugar.canePrices")} hint={t("sugar.canePricesHint")} rows={s.prices} path="prices" editable={editable && s.campaigns.length > 0}
        columns={[
          { label: t("sugar.campaign"), render: (x) => x.campaignName },
          { label: t("sugar.effectiveFrom"), render: (x) => date(x.effectiveFrom) },
          { label: t("sugar.pricePerTonne"), render: (x) => formatMoney(x.pricePerTonne), num: true },
          { label: t("sugar.basePol"), render: (x) => plain(x.basePol), num: true },
          { label: t("sugar.premiumDeduction"), render: (x) => (x.basePol == null ? "—" : `+${formatMoney(x.premiumPerPoint)} / −${formatMoney(x.deductionPerPoint)}`), num: true },
          { label: t("sugar.cuttingHaulage"), render: (x) => `${formatMoney(x.cuttingPerTonne)} / ${formatMoney(x.haulagePerTonne)}`, num: true },
        ]}
        form={(x) => <>
          <label>{t("sugar.campaign")}<span className="required" aria-hidden>*</span>
            <select name="campaignId" required defaultValue={x?.campaignId ?? s.campaigns.find((c) => c.isCurrent)?.id ?? ""}>
              <option value="">—</option>{s.campaigns.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
          </label>
          <label>{t("sugar.effectiveFrom")}<span className="required" aria-hidden>*</span><DateField name="effectiveFrom" required defaultValue={x?.effectiveFrom ?? ""} /></label>
          <label>{t("sugar.pricePerTonne")}<span className="required" aria-hidden>*</span><input type="number" name="pricePerTonne" step="0.01" min="0.01" required defaultValue={x?.pricePerTonne ?? ""} /></label>
          <label>{t("sugar.basePol")}<input type="number" name="basePol" step="0.01" min="1" max="30" defaultValue={x?.basePol ?? ""} placeholder="12" /></label>
          <label>{t("sugar.premiumPerPoint")}<input type="number" name="premiumPerPoint" step="0.01" min="0" defaultValue={x?.premiumPerPoint ?? ""} /></label>
          <label>{t("sugar.deductionPerPoint")}<input type="number" name="deductionPerPoint" step="0.01" min="0" defaultValue={x?.deductionPerPoint ?? ""} /></label>
          <label>{t("sugar.cuttingPerTonne")}<input type="number" name="cuttingPerTonne" step="0.01" min="0" defaultValue={x?.cuttingPerTonne ?? ""} /></label>
          <label>{t("sugar.haulagePerTonne")}<input type="number" name="haulagePerTonne" step="0.01" min="0" defaultValue={x?.haulagePerTonne ?? ""} /></label>
          <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={x?.remark ?? ""} /></label>
        </>}
        body={(f) => ({ campaignId: f.campaignId, effectiveFrom: f.effectiveFrom, pricePerTonne: Number(f.pricePerTonne), basePol: num(f.basePol),
          premiumPerPoint: Number(f.premiumPerPoint ?? 0), deductionPerPoint: Number(f.deductionPerPoint ?? 0), cuttingPerTonne: Number(f.cuttingPerTonne ?? 0),
          haulagePerTonne: Number(f.haulagePerTonne ?? 0), remark: f.remark ?? null })} />

      <Editor id="seasons" title={t("sugar.seasons")} hint={t("sugar.seasonsHint")} rows={s.seasons} path="seasons" editable={editable && s.campaigns.length > 0}
        columns={[
          { label: t("sugar.campaign"), render: (x) => <span className="strong">{x.campaignName}</span> },
          { label: t("sugar.crushing"), render: (x) => (x.startedOn ? `${date(x.startedOn)} – ${x.endedOn ? date(x.endedOn) : "…"}` : t("sugar.notStarted")) },
          { label: t("sugar.planCane"), render: (x) => plain(x.planCaneTonnes, 0), num: true },
          { label: t("sugar.planSugar"), render: (x) => plain(x.planSugarTonnes, 0), num: true },
          { label: t("sugar.planRecovery"), render: (x) => (x.planRecovery == null ? "—" : `${plain(x.planRecovery)} %`), num: true },
          { label: t("sugar.planTcd"), render: (x) => plain(x.planTcd, 0), num: true },
          { label: t("sugar.crushedSoFar"), render: (x) => `${plain(x.caneCrushed, 0)} t · ${x.reports}`, num: true },
        ]}
        form={(x) => <>
          <label>{t("sugar.campaign")}<span className="required" aria-hidden>*</span>
            <select name="campaignId" required disabled={!!x} defaultValue={x?.campaignId ?? s.campaigns.find((c) => c.isCurrent && !s.seasons.some((z) => z.campaignId === c.id))?.id ?? ""}>
              <option value="">—</option>{s.campaigns.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
            {x && <input type="hidden" name="campaignId" value={x.campaignId} />}
          </label>
          <label>{t("sugar.startedOn")}<DateField name="startedOn" defaultValue={x?.startedOn ?? ""} /></label>
          <label>{t("sugar.endedOn")}<DateField name="endedOn" defaultValue={x?.endedOn ?? ""} /></label>
          <label>{t("sugar.planCane")}<input type="number" name="planCaneTonnes" step="0.001" min="0" defaultValue={x?.planCaneTonnes ?? ""} /></label>
          <label>{t("sugar.planSugar")}<input type="number" name="planSugarTonnes" step="0.001" min="0" defaultValue={x?.planSugarTonnes ?? ""} /></label>
          <label>{t("sugar.planDays")}<input type="number" name="planDays" step="1" min="0" max="366" defaultValue={x?.planDays ?? ""} /></label>
          <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={x?.remark ?? ""} /></label>
        </>}
        body={(f) => ({ campaignId: f.campaignId, startedOn: f.startedOn ?? null, endedOn: f.endedOn ?? null, planCaneTonnes: Number(f.planCaneTonnes ?? 0),
          planSugarTonnes: Number(f.planSugarTonnes ?? 0), planDays: Number(f.planDays ?? 0), remark: f.remark ?? null })} />

      <Editor id="products" title={t("sugar.products")} hint={t(s.stockInstalled ? "sugar.productsHint" : "sugar.productsNoStockHint")} rows={s.products} path="products" editable={editable}
        columns={[
          { label: t("sugar.code"), render: (x) => <span className="mono">{x.code}</span> },
          { label: t("fields.name"), render: (x) => x.name },
          { label: t("fleet.kind"), render: (x) => t(`sugar.productKinds.${x.kind}`) },
          { label: t("sugar.unitKg"), render: (x) => plain(x.unitKg), num: true },
          { label: t("sugar.standardCost"), render: (x) => formatMoney(x.standardCost), num: true },
          { label: t("sugar.receivedInto"), render: (x) => (x.itemCode ? `${x.itemCode}${x.warehouseId ? ` → ${warehouses.data?.find((w) => w.id === x.warehouseId)?.code ?? ""}` : ""}` : "—") },
        ]}
        form={(x) => <>
          <label>{t("sugar.code")}<span className="required" aria-hidden>*</span><input name="code" required maxLength={30} defaultValue={x?.code ?? ""} placeholder="PW50" /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} defaultValue={x?.name ?? ""} placeholder="Plantation white, 50 kg" /></label>
          <label>{t("fleet.kind")}<select name="kind" defaultValue={x?.kind ?? "Sugar"}>{PRODUCT_KINDS.map((v) => <option key={v} value={v}>{t(`sugar.productKinds.${v}`)}</option>)}</select></label>
          <label>{t("sugar.unitKg")}<span className="required" aria-hidden>*</span><input type="number" name="unitKg" step="0.001" min="0.001" required defaultValue={x?.unitKg ?? 50} /></label>
          <label>{t("sugar.standardCost")}<input type="number" name="standardCost" step="0.0001" min="0" defaultValue={x?.standardCost ?? ""} /></label>
          <label>{t("sugar.item")}
            <select name="itemId" defaultValue={x?.itemId ?? ""}>
              <option value="">{t("sugar.noItem")}</option>{items.data?.filter((i) => i.isActive || i.id === x?.itemId).map((i) => <option key={i.id} value={i.id}>{i.code} · {i.name}</option>)}
            </select>
          </label>
          {s.stockInstalled && <label>{t("sugar.warehouse")}
            <select name="warehouseId" defaultValue={x?.warehouseId ?? ""}>
              <option value="">—</option>{warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}
            </select>
          </label>}
          {active(t, x)}
        </>}
        body={(f, x) => ({ code: f.code, name: f.name, kind: f.kind, unitKg: Number(f.unitKg), standardCost: Number(f.standardCost ?? 0), itemId: f.itemId ?? null,
          warehouseId: f.warehouseId ?? null, isActive: on(f, x) })} />

      <section className="card" id="setup-settings">
        <h2>{t("sugar.settings")}</h2>
        <form onSubmit={(e) => {
          e.preventDefault();
          const f = fieldsOf(e.currentTarget);
          saveSettings.mutate({ fuelPricePerLitre: Number(f.fuelPricePerLitre ?? 0), staleAfterHours: Number(f.staleAfterHours ?? 48), materialsAccountCode: f.materialsAccountCode ?? null,
            accounts: s.ledgerInstalled ? { cane: f.cane ?? null, growerPayable: f.growerPayable ?? null, growerAdvances: f.growerAdvances ?? null,
              servicesIncome: f.servicesIncome ?? null, levyPayable: f.levyPayable ?? null, withholding: f.withholding ?? null, sales: f.sales ?? null,
              costOfSales: f.costOfSales ?? null } : null,
            estate: { machineHoursPerDay: Number(f.machineHoursPerDay ?? 16), dryOffDays: Number(f.dryOffDays ?? 42), plantCaneMonths: Number(f.plantCaneMonths ?? 18),
              ratoonMonths: Number(f.ratoonMonths ?? 12) } });
        }}>
          <fieldset disabled={!editable} className="plain">
            <div className="form-columns">
              <label>{t("sugar.fuelPrice")}<input type="number" name="fuelPricePerLitre" step="0.0001" min="0" defaultValue={s.settings.fuelPricePerLitre} /></label>
              <label>{t("sugar.staleAfter")}<input type="number" name="staleAfterHours" step="1" min="1" max="720" defaultValue={s.settings.staleAfterHours} /></label>
              {s.stockInstalled && <label>{t("sugar.materialsAccount")}<input name="materialsAccountCode" maxLength={20} defaultValue={s.settings.materialsAccountCode} placeholder="1350" /></label>}
            </div>
            <h3>{t("sugar.estateSettings")}</h3>
            <div className="form-columns">
              <label>{t("sugar.machineHoursPerDay")}<input type="number" name="machineHoursPerDay" step="1" min="1" max="24" defaultValue={s.settings.machineHoursPerDay} /></label>
              <label>{t("sugar.dryOffDays")}<input type="number" name="dryOffDays" step="1" min="0" max="120" defaultValue={s.settings.dryOffDays} /></label>
              <label>{t("sugar.plantCaneMonths")}<input type="number" name="plantCaneMonths" step="1" min="6" max="36" defaultValue={s.settings.plantCaneMonths} /></label>
              <label>{t("sugar.ratoonMonths")}<input type="number" name="ratoonMonths" step="1" min="6" max="36" defaultValue={s.settings.ratoonMonths} /></label>
            </div>
            <p className="muted small">{t("sugar.estateSettingsHint")}</p>
            {s.ledgerInstalled && <>
              <h3>{t("sugar.paymentAccounts")}</h3>
              <p className="muted small">{t("sugar.paymentAccountsHint")}</p>
              <div className="form-columns">
                {(["cane", "growerPayable", "growerAdvances", "servicesIncome", "levyPayable", "withholding", "sales", "costOfSales"] as const).map((k) => (
                  <label key={k}>{t(`sugar.accounts.${k}`)}<input name={k} maxLength={20} defaultValue={s.settings.accounts[k]} /></label>
                ))}
              </div>
            </>}
            {saveSettings.isError && <MessageStrip tone="negative">{saveSettings.error.message}</MessageStrip>}
            {saveSettings.isSuccess && <MessageStrip tone="positive">{t("sugar.saved")}</MessageStrip>}
            {editable && <button type="submit" disabled={saveSettings.isPending}>{t("common.save")}</button>}
          </fieldset>
        </form>
        <p className="muted small">{t("sugar.settingsHint")}</p>
      </section>
    </DynamicPage>
  );
}
