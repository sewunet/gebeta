import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { Trash2 } from "lucide-react";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { ethiopianMonthOf, formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { formSource, keepsParticulars, submitOrKeepDraft, documentSteps } from "../../lib/lifecycle";
import { useItems, useWarehouses } from "../../lib/queries";
import { can, rightsOn } from "../../lib/types";
import { DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, useStepFlow, PageLoading } from "../../ui/fiori";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { DOC_TONE, cropName, fieldsOf, num, plain, useCaneFields, useSugarSetup, type FieldJobCardDto } from "./shared";
import { machineRateFor, useEstateSetup } from "./Estate";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["sugar-job-cards", "sugar-job-card", "sugar-fields", "sugar-field", "sugar-costs", "sugar-yield"]) void queryClient.invalidateQueries({ queryKey: [key] });
};

/** Field job cards: the work done on each field, and what it cost. */
export function JobCardList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const month = ethiopianMonthOf(todayIso());
  const [from, setFrom] = useState(month.from);
  const [to, setTo] = useState(month.to);
  const [fieldId, setFieldId] = useState("");
  const fields = useCaneFields();
  const cards = useQuery({
    queryKey: ["sugar-job-cards", company?.id, from, to, fieldId],
    queryFn: () => api<FieldJobCardDto[]>(`/api/sugar/job-cards?companyId=${company!.id}&from=${from}&to=${to}${fieldId ? `&fieldId=${fieldId}` : ""}`),
    enabled: !!company,
  });
  const rows = cards.data ?? [];
  const total = useMemo(() => rows.filter((c) => c.status === "Submitted").reduce((a, c) => ({ cost: a.cost + c.totalCost, hours: a.hours + c.hours }), { cost: 0, hours: 0 }), [rows]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.fieldJobCards")}
      filters={
        <FilterBar>
          <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
          <FilterField label={t("sugar.field")}>
            <select value={fieldId} onChange={(e) => setFieldId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{fields.data?.map((f) => <option key={f.id} value={f.id}>{f.number}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={total.cost > 0 && <MessageStrip tone="information">{t("sugar.cardTotals", { cost: formatMoney(total.cost), hours: plain(total.hours, 1) })}</MessageStrip>}
      tableTitle={t("nav.fieldJobCards")}
      count={rows.length}
      toolbar={can(me, "sugar.job-cards.create") && <button onClick={() => void navigate({ to: "/sugar/job-cards/new" })}>{t("sugar.newJobCard")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("sugar.field")}</th><th>{t("sugar.operation")}</th><th className="num">{t("sugar.workDone")}</th>
            <th>{t("sugar.machine")}</th><th className="num">{t("sugar.hours")}</th><th className="num">{t("sugar.cost")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((c) => (
            <tr key={c.id} className="navigable" onClick={() => void navigate({ to: "/sugar/job-cards/$id", params: { id: c.id } })}>
              <td data-label={t("fields.number")}><Link to="/sugar/job-cards/$id" params={{ id: c.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{c.number ?? t("status.Draft")}</span></Link></td>
              <td data-label={t("fleet.date")}>{formatDate(c.date, me.calendar, am)}</td>
              <td data-label={t("sugar.field")} className="mono">{c.fieldNumber}{c.cropLabel && <div className="muted small">{cropName(t, c.cropLabel)}</div>}</td>
              <td data-label={t("sugar.operation")}>{c.operationName}<div className="muted small">{t(`sugar.stages.${c.stage}`)}</div></td>
              <td data-label={t("sugar.workDone")} className="num">{plain(c.quantity, 3)} {t(`sugar.unitShort.${c.unit}`)}</td>
              <td data-label={t("sugar.machine")} className="mono">{c.machineCode ?? "—"}</td>
              <td data-label={t("sugar.hours")} className="num">{c.hours ? plain(c.hours, 1) : "—"}</td>
              <td data-label={t("sugar.cost")} className="num">{formatMoney(c.totalCost)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[c.status]}>{t(`status.${c.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{cards.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

type Labour = { key: number; description: string; workers: string; quantity: string; basis: "Day" | "Hour"; rate: string };
type Material = { key: number; itemId: string; qty: string; rate: string; warehouseId: string };
let nextKey = 1;

/** A job card: new, a draft edited, a copy, or a cancelled card corrected under a new number. */
export function JobCardForm() {
  const { t } = useTranslation();
  const flow = useStepFlow("job-card-form");
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/sugar/job-cards/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["sugar-job-card", sourceId], queryFn: () => api<FieldJobCardDto>(`/api/sugar/job-cards/${sourceId}`), enabled: !!sourceId });
  const setup = useSugarSetup();
  const fields = useCaneFields();
  const items = useItems();
  const warehouses = useWarehouses();
  const s = source.data;
  const [operationId, setOperationId] = useState<string | null>(null);
  const [machineId, setMachineId] = useState<string | null>(null);
  const [implementId, setImplementId] = useState<string | null>(null);
  const estate = useEstateSetup();
  const [labour, setLabour] = useState<Labour[] | null>(null);
  const [materials, setMaterials] = useState<Material[] | null>(null);
  const [cardField, setCardField] = useState<string | null>(null);
  const mayPost = can(me, "sugar.job-cards.submit");
  const save = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = mode === "edit" ? await put<FieldJobCardDto>(`/api/sugar/job-cards/${sourceId}`, body)
        : await post<FieldJobCardDto>("/api/sugar/job-cards", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
      return submit ? submitOrKeepDraft(mode, () => post<FieldJobCardDto>(`/api/sugar/job-cards/${draft.id}/submit`),
        () => { invalidate(queryClient); void navigate({ to: "/sugar/job-cards/new", search: { edit: draft.id }, replace: true }); }) : draft;
    },
    onSuccess: (c) => { invalidate(queryClient); void navigate({ to: "/sugar/job-cards/$id", params: { id: c.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  // The field and machine lists open on the record given (from the field page, or the card copied): wait for them, or the choice is lost.
  if (fields.isPending || setup.isPending) return <PageLoading />;
  const stock = setup.data?.stockInstalled ?? false;
  const operations = setup.data?.operations.filter((o) => o.isActive || o.id === s?.operationId) ?? [];
  const opId = operationId ?? s?.operationId ?? "";
  const op = operations.find((o) => o.id === opId);
  const mId = machineId ?? s?.machineId ?? "";
  const machine = setup.data?.machines.find((m) => m.id === mId);
  const iId = implementId ?? s?.implementId ?? "";
  const rate = mId && opId ? machineRateFor(estate.data?.machineRates ?? [], mId, opId, iId || null) : undefined;
  const labourRows = labour ?? (s?.labour ?? []).map((l) => ({ key: nextKey++, description: l.description, workers: String(l.workers), quantity: String(l.quantity), basis: l.basis, rate: String(l.rate) }));
  const materialRows = materials ?? (s?.materials ?? []).map((m) => ({ key: nextKey++, itemId: m.itemId, qty: String(m.qty), rate: m.warehouseId ? "" : String(m.rate), warehouseId: m.warehouseId ?? "" }));
  const setL = (key: number, change: Partial<Labour>) => setLabour(labourRows.map((l) => (l.key === key ? { ...l, ...change } : l)));
  const setM = (key: number, change: Partial<Material>) => setMaterials(materialRows.map((m) => (m.key === key ? { ...m, ...change } : m)));
  const startField = s?.fieldId ?? search.field ?? "";
  const plot = fields.data?.find((f) => f.id === (cardField ?? startField));
  const grower = plot?.growerName ?? null; // the factory's work on an outgrower's plot is charged to the grower's cane payment

  const submit = (postIt: boolean) => {
    const form = document.getElementById("job-card-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({
      submit: postIt,
      body: {
        companyId: company.id, fieldId: f.fieldId, operationId: opId, date: f.date, quantity: Number(f.quantity ?? 0), machineId: mId || null, implementId: mId && iId ? iId : null,
        meterStart: mId ? num(f.meterStart) : null, meterEnd: mId ? num(f.meterEnd) : null, fuelLitres: mId ? Number(f.fuelLitres ?? 0) : 0,
        labour: labourRows.filter((l) => l.description.trim()).map((l) => ({ description: l.description, workers: Number(l.workers), quantity: Number(l.quantity), basis: l.basis, rate: Number(l.rate) })),
        materials: materialRows.filter((m) => m.itemId).map((m) => ({ itemId: m.itemId, qty: Number(m.qty), rate: m.rate === "" ? null : Number(m.rate), warehouseId: m.warehouseId || null })),
        supervisor: f.supervisor ?? null, remark: f.remark ?? null, chargeToGrower: !grower || f.chargeToGrower === "on",
      },
    });
  };
  const back = () => void (keeps && sourceId ? navigate({ to: "/sugar/job-cards/$id", params: { id: sourceId } }) : navigate({ to: "/sugar/job-cards" }));
  const disabled = save.isPending || (mode === "edit" && s?.status !== "Draft");

  return (
    <DynamicPage
      title={keeps ? t(`lifecycle.${mode}Title`, { number: s?.number ?? "" }) : t("sugar.newJobCard")}
      breadcrumb={<Link to="/sugar/job-cards">{t("nav.fieldJobCards")}</Link>}
      footer={flow.footer({ onCancel: back, before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <>{mayPost && <button onClick={() => submit(true)} disabled={disabled}>{t("fleet.saveAndSubmit")}</button>}
        <button className={mayPost ? "secondary" : undefined} onClick={() => submit(false)} disabled={disabled}>{t("inv.saveDraft")}</button></> })}
    >
      {s && mode === "copy" && <MessageStrip tone="information">{t("copy.from", { number: s.number ?? "" })}</MessageStrip>}
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {flow.stepper}
      <form id="job-card-form" onSubmit={(e) => { e.preventDefault(); submit(mayPost); }} key={s?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("sugar.field")}<span className="required" aria-hidden>*</span>
              <select name="fieldId" required defaultValue={startField} onChange={(e) => setCardField(e.target.value)}>
                <option value="">—</option>
                {fields.data?.filter((f) => f.isActive || f.id === startField).map((f) => (
                  <option key={f.id} value={f.id}>{f.number} · {f.sectionCode}{f.currentCrop ? ` · ${f.currentCrop.varietyCode} ${t(f.currentCrop.cycle === 0 ? "sugar.plantCane" : "sugar.ratoonN", { n: f.currentCrop.cycle })}` : ` · ${t("sugar.fieldState.Fallow")}`}</option>
                ))}
              </select>
            </label>
            <label>{t("sugar.operation")}<span className="required" aria-hidden>*</span>
              <select required value={opId} onChange={(e) => setOperationId(e.target.value)}>
                <option value="">—</option>{operations.map((o) => <option key={o.id} value={o.id}>{o.code} · {o.name} · {t(`sugar.stages.${o.stage}`)}</option>)}
              </select>
            </label>
            <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={keeps && s ? s.date : todayIso()} /></label>
            <label>{t("sugar.workDone")}{op && ` (${t(`sugar.units.${op.unit}`)})`}<input type="number" name="quantity" step="0.001" min="0" defaultValue={s?.quantity ?? ""} /></label>
            <label>{t("sugar.supervisor")}<input name="supervisor" maxLength={140} defaultValue={s?.supervisor ?? ""} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={s?.remark ?? ""} /></label>
          </div>
          {grower && <label className="check" key={plot?.id}><input type="checkbox" name="chargeToGrower" defaultChecked={s?.chargeToGrower ?? true} /> {t("sugar.chargeToGrower", { name: grower })}</label>}
          {op?.stage === "LandPreparation" && <p className="muted small">{t("sugar.landPrepHint")}</p>}
        </section>
        <section className="object-section">
          <h2>{t("sugar.machine")}</h2>
          <div className="form-columns">
            <label>{t("sugar.machine")}{op?.isMachineWork && <span className="required" aria-hidden>*</span>}
              <select required={op?.isMachineWork} value={mId} onChange={(e) => setMachineId(e.target.value)}>
                <option value="">—</option>{setup.data?.machines.filter((m) => (m.isActive && m.kind !== "Implement") || m.id === mId).map((m) => <option key={m.id} value={m.id}>{m.code} · {m.name}</option>)}
              </select>
            </label>
            {mId && <>
              <label>{t("sugar.implement")}
                <select value={iId} onChange={(e) => setImplementId(e.target.value)}>
                  <option value="">—</option>{setup.data?.machines.filter((m) => (m.isActive && m.kind === "Implement") || m.id === iId).map((m) => <option key={m.id} value={m.id}>{m.code} · {m.name}</option>)}
                </select>
              </label>
              <label>{t("sugar.meterStart")}<span className="required" aria-hidden>*</span><input type="number" name="meterStart" step="0.1" min="0" required defaultValue={keeps ? s?.meterStart ?? "" : ""} /></label>
              <label>{t("sugar.meterEnd")}<span className="required" aria-hidden>*</span><input type="number" name="meterEnd" step="0.1" min="0" required defaultValue={keeps ? s?.meterEnd ?? "" : ""} /></label>
              <label>{t("sugar.fuelLitres")}<input type="number" name="fuelLitres" step="0.01" min="0" defaultValue={s?.fuelLitres ?? ""} /></label>
            </>}
          </div>
          {rate && <p className="muted small">{t("sugar.rateHint", { rate: formatMoney(rate.ratePerHour), ha: plain(rate.haPerHour, 3), litres: plain(rate.fuelLitresPerHour ?? machine?.fuelLitresPerHour) })}</p>}
          {machine && !rate && <p className="muted small">{t("sugar.machineHint", { rate: formatMoney(machine.ratePerHour), litres: plain(machine.fuelLitresPerHour), price: formatMoney(setup.data?.settings.fuelPricePerLitre ?? 0) })}</p>}
        </section>
        <section className="object-section">
          <h2>{t("sugar.labour")}</h2>
          <table className="table lines">
            <thead><tr><th>{t("sugar.gang")}</th><th className="num">{t("sugar.workers")}</th><th className="num">{t("sugar.daysOrHours")}</th><th>{t("sugar.basis")}</th>
              <th className="num">{t("sugar.ratePerWorker")}</th><th className="num">{t("fields.amount")}</th><th /></tr></thead>
            <tbody>{labourRows.map((l) => (
              <tr key={l.key}>
                <td><input value={l.description} onChange={(e) => setL(l.key, { description: e.target.value })} maxLength={140} aria-label={t("sugar.gang")} /></td>
                <td className="num"><input type="number" min="1" step="1" value={l.workers} onChange={(e) => setL(l.key, { workers: e.target.value })} aria-label={t("sugar.workers")} /></td>
                <td className="num"><input type="number" min="0.01" step="0.01" value={l.quantity} onChange={(e) => setL(l.key, { quantity: e.target.value })} aria-label={t("sugar.daysOrHours")} /></td>
                <td><select value={l.basis} onChange={(e) => setL(l.key, { basis: e.target.value as "Day" | "Hour" })} aria-label={t("sugar.basis")}>
                  <option value="Day">{t("sugar.perDay")}</option><option value="Hour">{t("sugar.perHour")}</option></select></td>
                <td className="num"><input type="number" min="0" step="0.01" value={l.rate} onChange={(e) => setL(l.key, { rate: e.target.value })} aria-label={t("sugar.ratePerWorker")} /></td>
                <td className="num">{formatMoney(Number(l.workers || 0) * Number(l.quantity || 0) * Number(l.rate || 0))}</td>
                <td><button type="button" className="icon-button" onClick={() => setLabour(labourRows.filter((x) => x.key !== l.key))} aria-label={t("ui.remove")}><Trash2 size={16} /></button></td>
              </tr>
            ))}</tbody>
          </table>
          <button type="button" className="secondary" onClick={() => setLabour([...labourRows, { key: nextKey++, description: "", workers: "1", quantity: "1", basis: "Day", rate: "" }])}>{t("sugar.addLabour")}</button>
        </section>
        <section className="object-section">
          <h2>{t("sugar.materials")}</h2>
          <table className="table lines">
            <thead><tr><th>{t("sugar.item")}</th><th className="num">{t("sugar.qty")}</th>{stock && <th>{t("sugar.fromWarehouse")}</th>}<th className="num">{t("sugar.rate")}</th><th /></tr></thead>
            <tbody>{materialRows.map((m) => (
              <tr key={m.key}>
                <td><select value={m.itemId} onChange={(e) => setM(m.key, { itemId: e.target.value })} aria-label={t("sugar.item")}>
                  <option value="">—</option>{items.data?.filter((i) => i.isActive || i.id === m.itemId).map((i) => <option key={i.id} value={i.id}>{i.code} · {i.name} ({i.uom})</option>)}
                </select></td>
                <td className="num"><input type="number" min="0.001" step="0.001" value={m.qty} onChange={(e) => setM(m.key, { qty: e.target.value })} aria-label={t("sugar.qty")} /></td>
                {stock && <td><select value={m.warehouseId} onChange={(e) => setM(m.key, { warehouseId: e.target.value })} aria-label={t("sugar.fromWarehouse")}>
                  <option value="">{t("sugar.notFromStock")}</option>{warehouses.data?.filter((w) => !w.isTransit).map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}
                </select></td>}
                <td className="num"><input type="number" min="0" step="0.0001" value={m.rate} disabled={!!m.warehouseId} placeholder={m.warehouseId ? t("sugar.stockRate") : ""}
                  onChange={(e) => setM(m.key, { rate: e.target.value })} aria-label={t("sugar.rate")} /></td>
                <td><button type="button" className="icon-button" onClick={() => setMaterials(materialRows.filter((x) => x.key !== m.key))} aria-label={t("ui.remove")}><Trash2 size={16} /></button></td>
              </tr>
            ))}</tbody>
          </table>
          <button type="button" className="secondary" onClick={() => setMaterials([...materialRows, { key: nextKey++, itemId: "", qty: "", rate: "", warehouseId: "" }])}>{t("sugar.addMaterial")}</button>
          <p className="muted small">{t(stock ? "sugar.materialsStockHint" : "sugar.materialsNoStockHint", { account: setup.data?.settings.materialsAccountCode ?? "1350" })}</p>
        </section>
      </form>
    </DynamicPage>
  );
}

/** A job card: the work, its costs, and where the materials came from. */
export function JobCardDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/sugar/job-cards/$id" });
  const card = useQuery({ queryKey: ["sugar-job-card", id], queryFn: () => api<FieldJobCardDto>(`/api/sugar/job-cards/${id}`) });
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<FieldJobCardDto>(`/api/sugar/job-cards/${id}/${action}`),
    onSuccess: (c) => { queryClient.setQueryData(["sugar-job-card", id], c); invalidate(queryClient); } });
  if (card.isPending) return <PageLoading />;
  if (card.isError) return <MessageStrip tone="negative">{card.error.message}</MessageStrip>;
  const c = card.data;
  const may = rightsOn(me, "sugar.job-cards");

  return (
    <ObjectPage
      steps={documentSteps(t, c.status)}
      breadcrumb={<Link to="/sugar/job-cards">{t("nav.fieldJobCards")}</Link>}
      title={c.number ?? t("status.Draft")}
      subtitle={`${c.fieldNumber} · ${c.operationName} · ${formatDate(c.date, me.calendar, i18n.language === "am")}`}
      status={<ObjectStatus tone={DOC_TONE[c.status]}>{t(`status.${c.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("sugar.cost"), value: formatMoney(c.totalCost) },
        { label: t("sugar.workDone"), value: `${plain(c.quantity, 3)} ${t(`sugar.unitShort.${c.unit}`)}` },
        { label: t("sugar.hours"), value: c.hours ? plain(c.hours, 1) : "—" },
        { label: t("sugar.costPerUnit"), value: c.quantity > 0 ? formatMoney(c.totalCost / c.quantity) : "—" },
      ]}
      actions={<>
        {c.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("fleet.submit")}</button>}
        <LifecycleActions doc={c} canWrite={may.create} open={(mode) => void navigate({ to: "/sugar/job-cards/new", search: { [mode]: id } })}
          deletePath={`/api/sugar/job-cards/${id}`} onDeleted={() => { invalidate(queryClient); void navigate({ to: "/sugar/job-cards" }); }} />
        <More>
          {may.create && <button className="secondary" onClick={() => void navigate({ to: "/sugar/job-cards/new", search: { copy: id } })}>{t("copy.action")}</button>}
          {c.status === "Submitted" && may.cancel && !c.paymentRunId && <button className="secondary" data-confirm={t("ui.confirmCancel")} onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("sugar.cancelCard")}</button>}
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={c} link={(to, number) => <Link to="/sugar/job-cards/$id" params={{ id: to }}>{number}</Link>} />
        {c.growerId && c.chargeToGrower && <MessageStrip tone={c.paymentRunId ? "positive" : "information"}>{t(c.paymentRunId ? "sugar.cardCharged" : "sugar.cardToCharge")}
          {c.paymentRunId && <> <Link to="/sugar/payment-runs/$id" params={{ id: c.paymentRunId }}>{t("sugar.openRun")}</Link></>}</MessageStrip>}
        {c.status === "Submitted" && <MessageStrip tone="information">{c.cropLabel ? t("sugar.costOnCrop", { crop: cropName(t, c.cropLabel), field: c.fieldNumber }) : t("sugar.costOnField", { field: c.fieldNumber })}</MessageStrip>}
      </>}
      sections={[
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("sugar.field"), value: <Link to="/sugar/fields/$id" params={{ id: c.fieldId }}>{c.fieldNumber}</Link> },
            { label: t("sugar.crop"), value: c.cropLabel ? cropName(t, c.cropLabel) : t("sugar.bareField") },
            { label: t("sugar.operation"), value: `${c.operationCode} · ${c.operationName}` },
            { label: t("sugar.grower"), value: c.growerId ? <Link to="/sugar/growers/$id" params={{ id: c.growerId }}>{c.chargeToGrower ? t("sugar.charged") : t("sugar.notCharged")}</Link> : null, hidden: !c.growerId },
            { label: t("sugar.stage"), value: t(`sugar.stages.${c.stage}`) },
            { label: t("sugar.supervisor"), value: c.supervisor, hidden: !c.supervisor },
            { label: t("fleet.remark"), value: c.remark, hidden: !c.remark },
          ]} />
        ) },
        { id: "costs", title: t("sugar.costs"), content: (
          <Fields items={[
            { label: t("sugar.machine"), value: c.machineCode ? `${c.machineCode}${c.implementCode ? ` + ${c.implementCode}` : ""} · ${plain(c.meterStart, 1)} → ${plain(c.meterEnd, 1)} · ${plain(c.hours, 1)} h × ${formatMoney(c.machineRate)}` : "—" },
            { label: t("sugar.expectedHours"), value: c.expectedHours != null ? `${plain(c.expectedHours, 1)} h${c.hours > c.expectedHours * 1.1 ? ` · ${t("sugar.overExpected")}` : ""}` : null, hidden: c.expectedHours == null },
            { label: t("sugar.machineCost"), value: formatMoney(c.machineCost) },
            { label: t("sugar.fuelCost"), value: c.fuelLitres ? `${formatMoney(c.fuelCost)} (${plain(c.fuelLitres)} L × ${formatMoney(c.fuelPricePerLitre)})` : formatMoney(0) },
            { label: t("sugar.labourCost"), value: formatMoney(c.labourCost) },
            { label: t("sugar.materialCost"), value: formatMoney(c.materialCost) },
            { label: t("sugar.stockEntry"), value: c.stockEntryId ? <Link to="/stock/entries/$id" params={{ id: c.stockEntryId }}>{c.stockEntryNumber}</Link> : null, hidden: !c.stockEntryId },
          ]} />
        ) },
        { id: "labour", title: t("sugar.labour"), hidden: !c.labour.length, content: (
          <table className="table responsive">
            <thead><tr><th>{t("sugar.gang")}</th><th className="num">{t("sugar.workers")}</th><th className="num">{t("sugar.daysOrHours")}</th><th className="num">{t("sugar.ratePerWorker")}</th><th className="num">{t("fields.amount")}</th></tr></thead>
            <tbody>{c.labour.map((l, i) => (
              <tr key={i}><td>{l.description}</td><td className="num">{l.workers}</td><td className="num">{plain(l.quantity)} {t(l.basis === "Day" ? "sugar.days" : "sugar.hoursShort")}</td>
                <td className="num">{formatMoney(l.rate)}</td><td className="num">{formatMoney(l.amount)}</td></tr>
            ))}</tbody>
          </table>
        ) },
        { id: "materials", title: t("sugar.materials"), hidden: !c.materials.length, content: (
          <table className="table responsive">
            <thead><tr><th>{t("sugar.item")}</th><th className="num">{t("sugar.qty")}</th><th className="num">{t("sugar.rate")}</th><th className="num">{t("fields.amount")}</th></tr></thead>
            <tbody>{c.materials.map((m, i) => (
              <tr key={i}><td>{m.itemCode} · {m.itemName}</td><td className="num">{plain(m.qty, 3)} {m.uom}</td>
                <td className="num">{c.status === "Draft" && m.warehouseId ? t("sugar.stockRate") : formatMoney(m.rate)}</td><td className="num">{formatMoney(m.amount)}</td></tr>
            ))}</tbody>
          </table>
        ) },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "FieldJobCard"),
      ]}
    />
  );
}
