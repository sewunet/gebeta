import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { ethiopianMonthOf, formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { formSource, keepsParticulars, submitOrKeepDraft, documentSteps } from "../../lib/lifecycle";
import { can, rightsOn, type FleetPayment, type FuelEntryDto } from "../../lib/types";
import { DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, useStepFlow, PageLoading } from "../../ui/fiori";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { AccountPicker, DOC_TONE, fieldsOf, km, useDrivers, useVehicles } from "./shared";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["fleet-fuel", "fleet-vehicles", "fleet-vehicle", "fleet-costs"]) void queryClient.invalidateQueries({ queryKey: [key] });
};

/** Fuel fills: what each vehicle took, at what price and reading, and the kilometres per litre between full tanks. */
export function FuelList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const month = ethiopianMonthOf(todayIso());
  const [from, setFrom] = useState(month.from);
  const [to, setTo] = useState(month.to);
  const [vehicleId, setVehicleId] = useState("");
  const vehicles = useVehicles();
  const fuel = useQuery({
    queryKey: ["fleet-fuel", company?.id, from, to, vehicleId],
    queryFn: () => api<FuelEntryDto[]>(`/api/fleet/fuel?companyId=${company!.id}&from=${from}&to=${to}${vehicleId ? `&vehicleId=${vehicleId}` : ""}`),
    enabled: !!company,
  });
  const totals = useMemo(() => (fuel.data ?? []).filter((f) => f.status === "Submitted")
    .reduce((a, f) => ({ litres: a.litres + f.litres, amount: a.amount + f.amount }), { litres: 0, amount: 0 }), [fuel.data]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const rows = fuel.data ?? [];

  return (
    <ListReport
      title={t("nav.fuel")}
      filters={
        <FilterBar>
          <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.vehicle")}>
            <select value={vehicleId} onChange={(e) => setVehicleId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{vehicles.data?.map((v) => <option key={v.id} value={v.id}>{v.plateNumber}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={totals.litres > 0 && <MessageStrip tone="information">{t("fleet.fuelTotals", { litres: totals.litres.toLocaleString("en-US"), amount: formatMoney(totals.amount),
        price: formatMoney(totals.amount / totals.litres) })}</MessageStrip>}
      tableTitle={t("nav.fuel")}
      count={rows.length}
      toolbar={can(me, "fleet.fuel.create") && <button onClick={() => void navigate({ to: "/fleet/fuel/new" })}>{t("fleet.newFuel")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("fleet.vehicle")}</th><th>{t("fleet.station")}</th><th className="num">{t("fleet.litres")}</th>
            <th className="num">{t("fields.amount")}</th><th className="num">{t("fleet.odometer")}</th><th className="num">{t("fleet.kmPerLitre")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((f) => (
            <tr key={f.id} className="navigable" onClick={() => void navigate({ to: "/fleet/fuel/$id", params: { id: f.id } })}>
              <td data-label={t("fields.number")}><Link to="/fleet/fuel/$id" params={{ id: f.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{f.number ?? t("status.Draft")}</span></Link></td>
              <td data-label={t("fleet.date")}>{formatDate(f.date, me.calendar, am)}</td>
              <td data-label={t("fleet.vehicle")} className="mono">{f.vehiclePlate}{f.driverName && <div className="muted small">{f.driverName}</div>}</td>
              <td data-label={t("fleet.station")}>{f.station ?? "—"}<div className="muted small">{t(`fleet.payments.${f.payment}`)}</div></td>
              <td data-label={t("fleet.litres")} className="num">{f.litres.toLocaleString("en-US")}</td>
              <td data-label={t("fields.amount")} className="num">{formatMoney(f.amount)}</td>
              <td data-label={t("fleet.odometer")} className="num">{km(f.odometerKm)}</td>
              <td data-label={t("fleet.kmPerLitre")} className="num">{f.kmPerLitre ?? "—"}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[f.status]}>{t(`status.${f.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{fuel.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** A fuel fill: new, a draft edited, or a cancelled fill corrected under a new number. */
export function FuelForm() {
  const { t } = useTranslation();
  const flow = useStepFlow("fuel-form");
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/fleet/fuel/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["fleet-fuel-entry", sourceId], queryFn: () => api<FuelEntryDto>(`/api/fleet/fuel/${sourceId}`), enabled: !!sourceId });
  const vehicles = useVehicles();
  const drivers = useDrivers(can(me, "fleet.drivers.read") || can(me, "fleet.trips.create"));
  const s = source.data;
  const [payment, setPayment] = useState<FleetPayment | null>(null);
  const [litres, setLitres] = useState("");
  const [amount, setAmount] = useState("");
  const mayPost = can(me, "fleet.fuel.submit");
  const save = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = mode === "edit" ? await put<FuelEntryDto>(`/api/fleet/fuel/${sourceId}`, body)
        : await post<FuelEntryDto>("/api/fleet/fuel", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
      return submit ? submitOrKeepDraft(mode, () => post<FuelEntryDto>(`/api/fleet/fuel/${draft.id}/submit`),
        () => { invalidate(queryClient); void navigate({ to: "/fleet/fuel/new", search: { edit: draft.id }, replace: true }); }) : draft;
    },
    onSuccess: (f) => { invalidate(queryClient); void navigate({ to: "/fleet/fuel/$id", params: { id: f.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const pay = payment ?? s?.payment ?? "Cash";
  const l = Number(litres || s?.litres || 0);
  const a = Number(amount || s?.amount || 0);
  const submit = (post: boolean) => {
    const form = document.getElementById("fuel-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({
      submit: post,
      body: {
        companyId: company.id, vehicleId: f.vehicleId, driverId: f.driverId ?? null, date: f.date, time: f.time ?? null, litres: Number(f.litres), amount: Number(f.amount),
        odometerKm: Number(f.odometerKm), fullTank: f.fullTank === "on", station: f.station ?? null, receiptNumber: f.receiptNumber ?? null, payment: pay,
        paidFromAccountCode: pay === "Cash" ? f.paidFromAccountCode ?? null : null, expenseAccountCode: f.expenseAccountCode ?? null, remark: f.remark ?? null,
      },
    });
  };
  const back = () => void (keeps && sourceId ? navigate({ to: "/fleet/fuel/$id", params: { id: sourceId } }) : navigate({ to: "/fleet/fuel" }));
  const startVehicle = s?.vehicleId ?? search.vehicle ?? "";

  return (
    <DynamicPage
      title={keeps ? t(`lifecycle.${mode}Title`, { number: s?.number ?? "" }) : t("fleet.newFuel")}
      breadcrumb={<Link to="/fleet/fuel">{t("nav.fuel")}</Link>}
      footer={flow.footer({ onCancel: back, before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <>{mayPost && <button onClick={() => submit(true)} disabled={save.isPending || (mode === "edit" && s?.status !== "Draft")}>{t("fleet.saveAndSubmit")}</button>}
        <button className={mayPost ? "secondary" : undefined} onClick={() => submit(false)} disabled={save.isPending || (mode === "edit" && s?.status !== "Draft")}>{t("inv.saveDraft")}</button></> })}
    >
      {s && mode === "copy" && <MessageStrip tone="information">{t("copy.from", { number: s.number ?? "" })}</MessageStrip>}
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {flow.stepper}
      <form id="fuel-form" onSubmit={(e) => { e.preventDefault(); submit(mayPost); }} key={s?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("fleet.vehicle")}<span className="required" aria-hidden>*</span>
              <select name="vehicleId" required defaultValue={startVehicle}>
                <option value="">—</option>
                {vehicles.data?.filter((v) => v.status !== "Retired" || v.id === startVehicle).map((v) => <option key={v.id} value={v.id}>{v.plateNumber} · {v.make} {v.model} · {km(v.odometerKm)}</option>)}
              </select>
            </label>
            <label>{t("fleet.driver")}
              <select name="driverId" defaultValue={s?.driverId ?? ""}>
                <option value="">—</option>{drivers.data?.filter((d) => d.isActive || d.id === s?.driverId).map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
              </select>
            </label>
            <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={keeps && s ? s.date : todayIso()} /></label>
            <label>{t("fleet.time")}<input type="time" name="time" defaultValue={keeps ? s?.time?.slice(0, 5) ?? "" : ""} title={t("fleet.timeHint")} /></label>
            <label>{t("fleet.odometer")}<span className="required" aria-hidden>*</span><input type="number" name="odometerKm" min="0" required defaultValue={keeps ? s?.odometerKm : ""} /></label>
            <label>{t("fleet.litres")}<span className="required" aria-hidden>*</span>
              <input type="number" name="litres" step="0.001" min="0.001" required defaultValue={s?.litres ?? ""} onChange={(e) => setLitres(e.target.value)} /></label>
            <label>{t("fields.amount")}<span className="required" aria-hidden>*</span>
              <input type="number" name="amount" step="0.01" min="0.01" required defaultValue={s?.amount ?? ""} onChange={(e) => setAmount(e.target.value)} /></label>
            <label className="checkbox"><input type="checkbox" name="fullTank" defaultChecked={s?.fullTank ?? true} /> {t("fleet.fullTank")}</label>
            <label>{t("fleet.station")}<input name="station" defaultValue={s?.station ?? ""} /></label>
          </div>
          {l > 0 && a > 0 && <p className="muted small">{t("fleet.pricePerLitre", { price: formatMoney(a / l) })}</p>}
          <p className="muted small">{t("fleet.fullTankHint")}</p>
        </section>
        <section className="object-section">
          <h2>{t("fleet.payment")}</h2>
          <div className="form-columns">
            <label>{t("fleet.payment")}
              <select value={pay} onChange={(e) => setPayment(e.target.value as FleetPayment)}>
                <option value="Cash">{t("fleet.payments.Cash")}</option><option value="OnAccount">{t("fleet.payments.OnAccount")}</option>
              </select>
            </label>
            {pay === "Cash" && <label>{t("fleet.paidFrom")}<AccountPicker name="paidFromAccountCode" kind="paidFrom" defaultValue={s?.paidFromAccountCode} placeholder="1110" /></label>}
            <label>{t("fleet.expenseAccount")}<AccountPicker name="expenseAccountCode" kind="expense" defaultValue={s?.expenseAccountCode} placeholder="6460" /></label>
            <label>{t("fleet.receipt")}<input name="receiptNumber" defaultValue={keeps ? s?.receiptNumber ?? "" : ""} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" defaultValue={s?.remark ?? ""} /></label>
          </div>
          <p className="muted small">{t(pay === "Cash" ? "fleet.cashHint" : "fleet.onAccountHint")}</p>
        </section>
      </form>
    </DynamicPage>
  );
}

/** A fuel fill: the price per litre, the kilometres since the last fill, and its posting. */
export function FuelDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/fleet/fuel/$id" });
  const entry = useQuery({ queryKey: ["fleet-fuel-entry", id], queryFn: () => api<FuelEntryDto>(`/api/fleet/fuel/${id}`) });
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<FuelEntryDto>(`/api/fleet/fuel/${id}/${action}`),
    onSuccess: (f) => { queryClient.setQueryData(["fleet-fuel-entry", id], f); invalidate(queryClient); } });
  if (entry.isPending) return <PageLoading />;
  if (entry.isError) return <MessageStrip tone="negative">{entry.error.message}</MessageStrip>;
  const f = entry.data;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const may = rightsOn(me, "fleet.fuel");

  return (
    <ObjectPage
      steps={documentSteps(t, f.status)}
      breadcrumb={<Link to="/fleet/fuel">{t("nav.fuel")}</Link>}
      title={f.number ?? t("status.Draft")}
      subtitle={`${f.vehiclePlate} · ${date(f.date)}${f.station ? ` · ${f.station}` : ""}`}
      status={<ObjectStatus tone={DOC_TONE[f.status]}>{t(`status.${f.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("fields.amount"), value: formatMoney(f.amount) },
        { label: t("fleet.litres"), value: `${f.litres.toLocaleString("en-US")} L` },
        { label: t("fleet.perLitre"), value: formatMoney(f.pricePerLitre) },
        { label: t("fleet.kmPerLitre"), value: f.kmPerLitre != null ? String(f.kmPerLitre) : "—" },
      ]}
      actions={<>
        {f.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("fleet.submit")}</button>}
        <LifecycleActions doc={f} canWrite={may.create} open={(mode) => void navigate({ to: "/fleet/fuel/new", search: { [mode]: id } })}
          deletePath={`/api/fleet/fuel/${id}`} onDeleted={() => { invalidate(queryClient); void navigate({ to: "/fleet/fuel" }); }} />
        <More>
          {may.create && <button className="secondary" onClick={() => void navigate({ to: "/fleet/fuel/new", search: { copy: id } })}>{t("copy.action")}</button>}
          {f.status === "Submitted" && may.cancel && <button className="secondary" data-confirm={t("ui.confirmCancel")} onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("fleet.cancelFuel")}</button>}
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={f} link={(to, number) => <Link to="/fleet/fuel/$id" params={{ id: to }}>{number}</Link>} />
        {f.status === "Submitted" && <MessageStrip tone="information">{t(f.payment === "Cash" ? "fleet.postedCash" : "fleet.postedOnAccount",
          { expense: f.expenseAccountCode, paid: f.paidFromAccountCode ?? "" })}</MessageStrip>}
      </>}
      sections={[
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("fleet.vehicle"), value: <Link to="/fleet/vehicles/$id" params={{ id: f.vehicleId }}>{f.vehiclePlate}</Link> },
            { label: t("fleet.driver"), value: f.driverName, hidden: !f.driverName },
            { label: t("fleet.fuelType"), value: t(`fleet.fuelTypes.${f.fuelType}`) },
            { label: t("fleet.time"), value: f.time?.slice(0, 5), hidden: !f.time },
            { label: t("fleet.odometer"), value: km(f.odometerKm) },
            { label: t("fleet.kmSinceLast"), value: km(f.kmSinceLast), hidden: f.kmSinceLast == null },
            { label: t("fleet.fullTank"), value: f.fullTank ? t("ui.yes") : t("ui.no") },
            { label: t("fleet.payment"), value: t(`fleet.payments.${f.payment}`) },
            { label: t("fleet.paidFrom"), value: f.paidFromAccountCode, hidden: !f.paidFromAccountCode },
            { label: t("fleet.expenseAccount"), value: f.expenseAccountCode },
            { label: t("fleet.receipt"), value: f.receiptNumber, hidden: !f.receiptNumber },
            { label: t("fleet.remark"), value: f.remark, hidden: !f.remark },
          ]} />
        ) },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "FuelEntry"),
      ]}
    />
  );
}
