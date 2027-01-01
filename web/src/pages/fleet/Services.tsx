import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { formSource, keepsParticulars, submitOrKeepDraft, documentSteps } from "../../lib/lifecycle";
import { can, rightsOn, type FleetPayment, type ServiceRecordDto } from "../../lib/types";
import { DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, useStepFlow, PageLoading } from "../../ui/fiori";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { AccountPicker, DOC_TONE, SERVICE_KINDS, fieldsOf, km, num, useVehicles } from "./shared";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["fleet-services", "fleet-vehicles", "fleet-vehicle", "fleet-costs", "fleet-due"]) void queryClient.invalidateQueries({ queryKey: [key] });
};

/** Services and repairs: garage, parts and labour, and when the next service is due. */
export function ServiceList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [from, setFrom] = useState(`${todayIso().slice(0, 4)}-01-01`);
  const [to, setTo] = useState(todayIso());
  const [vehicleId, setVehicleId] = useState("");
  const vehicles = useVehicles();
  const services = useQuery({
    queryKey: ["fleet-services", company?.id, from, to, vehicleId],
    queryFn: () => api<ServiceRecordDto[]>(`/api/fleet/services?companyId=${company!.id}&from=${from}&to=${to}${vehicleId ? `&vehicleId=${vehicleId}` : ""}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const rows = services.data ?? [];
  const total = rows.filter((s) => s.status === "Submitted").reduce((a, s) => a + s.total, 0);

  return (
    <ListReport
      title={t("nav.vehicleServices")}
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
      messages={total > 0 && <MessageStrip tone="information">{t("fleet.serviceTotal", { amount: formatMoney(total) })}</MessageStrip>}
      tableTitle={t("nav.vehicleServices")}
      count={rows.length}
      toolbar={can(me, "fleet.services.create") && <button onClick={() => void navigate({ to: "/fleet/services/new" })}>{t("fleet.newService")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("fleet.vehicle")}</th><th>{t("fleet.serviceKind")}</th><th>{t("fleet.garage")}</th>
            <th className="num">{t("fleet.total")}</th><th>{t("fleet.nextService")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((s) => (
            <tr key={s.id} className="navigable" onClick={() => void navigate({ to: "/fleet/services/$id", params: { id: s.id } })}>
              <td data-label={t("fields.number")}><Link to="/fleet/services/$id" params={{ id: s.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{s.number ?? t("status.Draft")}</span></Link></td>
              <td data-label={t("fleet.date")}>{formatDate(s.date, me.calendar, am)}</td>
              <td data-label={t("fleet.vehicle")} className="mono">{s.vehiclePlate}</td>
              <td data-label={t("fleet.serviceKind")}>{t(`fleet.serviceKinds.${s.kind}`)}<div className="muted small">{s.description}</div></td>
              <td data-label={t("fleet.garage")}>{s.garage ?? "—"}</td>
              <td data-label={t("fleet.total")} className="num">{formatMoney(s.total)}</td>
              <td data-label={t("fleet.nextService")}>{s.nextServiceKm != null ? km(s.nextServiceKm) : s.nextServiceDate ? formatDate(s.nextServiceDate, me.calendar, am) : "—"}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[s.status]}>{t(`status.${s.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{services.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** A service or repair: new, a draft edited, or a cancelled one corrected under a new number. */
export function ServiceForm() {
  const { t } = useTranslation();
  const flow = useStepFlow("service-form");
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/fleet/services/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["fleet-service", sourceId], queryFn: () => api<ServiceRecordDto>(`/api/fleet/services/${sourceId}`), enabled: !!sourceId });
  const vehicles = useVehicles();
  const s = source.data;
  const [payment, setPayment] = useState<FleetPayment | null>(null);
  const mayPost = can(me, "fleet.services.submit");
  const save = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = mode === "edit" ? await put<ServiceRecordDto>(`/api/fleet/services/${sourceId}`, body)
        : await post<ServiceRecordDto>("/api/fleet/services", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
      return submit ? submitOrKeepDraft(mode, () => post<ServiceRecordDto>(`/api/fleet/services/${draft.id}/submit`),
        () => { invalidate(queryClient); void navigate({ to: "/fleet/services/new", search: { edit: draft.id }, replace: true }); }) : draft;
    },
    onSuccess: (r) => { invalidate(queryClient); void navigate({ to: "/fleet/services/$id", params: { id: r.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const pay = payment ?? s?.payment ?? "Cash";
  const submit = (andPost: boolean) => {
    const form = document.getElementById("service-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({
      submit: andPost,
      body: {
        companyId: company.id, vehicleId: f.vehicleId, date: f.date, kind: f.kind, garage: f.garage ?? null, odometerKm: num(f.odometerKm), description: f.description,
        partsCost: Number(f.partsCost ?? 0), labourCost: Number(f.labourCost ?? 0), payment: pay, paidFromAccountCode: pay === "Cash" ? f.paidFromAccountCode ?? null : null,
        expenseAccountCode: f.expenseAccountCode ?? null, receiptNumber: f.receiptNumber ?? null, nextServiceKm: num(f.nextServiceKm), nextServiceDate: f.nextServiceDate ?? null,
        remark: f.remark ?? null,
      },
    });
  };
  const back = () => void (keeps && sourceId ? navigate({ to: "/fleet/services/$id", params: { id: sourceId } }) : navigate({ to: "/fleet/services" }));
  const startVehicle = s?.vehicleId ?? search.vehicle ?? "";
  const blocked = save.isPending || (mode === "edit" && s?.status !== "Draft");

  return (
    <DynamicPage
      title={keeps ? t(`lifecycle.${mode}Title`, { number: s?.number ?? "" }) : t("fleet.newService")}
      breadcrumb={<Link to="/fleet/services">{t("nav.vehicleServices")}</Link>}
      footer={flow.footer({ onCancel: back, before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <>{mayPost && <button onClick={() => submit(true)} disabled={blocked}>{t("fleet.saveAndSubmit")}</button>}
        <button className={mayPost ? "secondary" : undefined} onClick={() => submit(false)} disabled={blocked}>{t("inv.saveDraft")}</button></> })}
    >
      {s && mode === "copy" && <MessageStrip tone="information">{t("copy.from", { number: s.number ?? "" })}</MessageStrip>}
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {flow.stepper}
      <form id="service-form" onSubmit={(e) => { e.preventDefault(); submit(mayPost); }} key={s?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("fleet.vehicle")}<span className="required" aria-hidden>*</span>
              <select name="vehicleId" required defaultValue={startVehicle}>
                <option value="">—</option>
                {vehicles.data?.filter((v) => v.status !== "Retired" || v.id === startVehicle).map((v) => <option key={v.id} value={v.id}>{v.plateNumber} · {v.make} {v.model} · {km(v.odometerKm)}</option>)}
              </select>
            </label>
            <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={keeps && s ? s.date : todayIso()} /></label>
            <label>{t("fleet.serviceKind")}<select name="kind" defaultValue={s?.kind ?? "Service"}>{SERVICE_KINDS.map((k) => <option key={k} value={k}>{t(`fleet.serviceKinds.${k}`)}</option>)}</select></label>
            <label>{t("fleet.garage")}<input name="garage" defaultValue={s?.garage ?? ""} /></label>
            <label>{t("fleet.odometer")}<input type="number" name="odometerKm" min="0" defaultValue={keeps ? s?.odometerKm ?? "" : ""} /></label>
            <label className="wide">{t("fleet.workDone")}<span className="required" aria-hidden>*</span><input name="description" required defaultValue={s?.description ?? ""} /></label>
            <label>{t("fleet.parts")}<input type="number" name="partsCost" step="0.01" min="0" defaultValue={s?.partsCost ?? 0} /></label>
            <label>{t("fleet.labour")}<input type="number" name="labourCost" step="0.01" min="0" defaultValue={s?.labourCost ?? 0} /></label>
          </div>
        </section>
        <section className="object-section">
          <h2>{t("fleet.nextService")}</h2>
          <div className="form-columns">
            <label>{t("fleet.nextServiceKm")}<input type="number" name="nextServiceKm" min="0" defaultValue={keeps ? s?.nextServiceKm ?? "" : ""} /></label>
            <label>{t("fleet.nextServiceDate")}<DateField name="nextServiceDate" defaultValue={keeps ? s?.nextServiceDate ?? undefined : undefined} /></label>
          </div>
          <p className="muted small">{t("fleet.nextServiceHint")}</p>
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
            <label>{t("fleet.expenseAccount")}<AccountPicker name="expenseAccountCode" kind="expense" defaultValue={s?.expenseAccountCode} placeholder="6500" /></label>
            <label>{t("fleet.receipt")}<input name="receiptNumber" defaultValue={keeps ? s?.receiptNumber ?? "" : ""} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" defaultValue={s?.remark ?? ""} /></label>
          </div>
          <p className="muted small">{t(pay === "Cash" ? "fleet.cashHint" : "fleet.onAccountHint")}</p>
        </section>
      </form>
    </DynamicPage>
  );
}

/** A service or repair and its posting. */
export function ServiceDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/fleet/services/$id" });
  const record = useQuery({ queryKey: ["fleet-service", id], queryFn: () => api<ServiceRecordDto>(`/api/fleet/services/${id}`) });
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<ServiceRecordDto>(`/api/fleet/services/${id}/${action}`),
    onSuccess: (r) => { queryClient.setQueryData(["fleet-service", id], r); invalidate(queryClient); } });
  if (record.isPending) return <PageLoading />;
  if (record.isError) return <MessageStrip tone="negative">{record.error.message}</MessageStrip>;
  const s = record.data;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const may = rightsOn(me, "fleet.services");

  return (
    <ObjectPage
      steps={documentSteps(t, s.status)}
      breadcrumb={<Link to="/fleet/services">{t("nav.vehicleServices")}</Link>}
      title={s.number ?? t("status.Draft")}
      subtitle={`${s.vehiclePlate} · ${t(`fleet.serviceKinds.${s.kind}`)} · ${date(s.date)}`}
      status={<ObjectStatus tone={DOC_TONE[s.status]}>{t(`status.${s.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("fleet.total"), value: formatMoney(s.total) },
        { label: t("fleet.parts"), value: formatMoney(s.partsCost) },
        { label: t("fleet.labour"), value: formatMoney(s.labourCost) },
        { label: t("fleet.nextService"), value: s.nextServiceKm != null ? km(s.nextServiceKm) : s.nextServiceDate ? date(s.nextServiceDate) : "—" },
      ]}
      actions={<>
        {s.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("fleet.submit")}</button>}
        <LifecycleActions doc={s} canWrite={may.create} open={(mode) => void navigate({ to: "/fleet/services/new", search: { [mode]: id } })}
          deletePath={`/api/fleet/services/${id}`} onDeleted={() => { invalidate(queryClient); void navigate({ to: "/fleet/services" }); }} />
        <More>
          {may.create && <button className="secondary" onClick={() => void navigate({ to: "/fleet/services/new", search: { copy: id } })}>{t("copy.action")}</button>}
          {s.status === "Submitted" && may.cancel && <button className="secondary" data-confirm={t("ui.confirmCancel")} onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("fleet.cancelService")}</button>}
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={s} link={(to, number) => <Link to="/fleet/services/$id" params={{ id: to }}>{number}</Link>} />
        {s.status === "Submitted" && <MessageStrip tone="information">{t(s.payment === "Cash" ? "fleet.postedCash" : "fleet.postedOnAccount",
          { expense: s.expenseAccountCode, paid: s.paidFromAccountCode ?? "" })}</MessageStrip>}
      </>}
      sections={[
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("fleet.vehicle"), value: <Link to="/fleet/vehicles/$id" params={{ id: s.vehicleId }}>{s.vehiclePlate}</Link> },
            { label: t("fleet.workDone"), value: s.description },
            { label: t("fleet.garage"), value: s.garage, hidden: !s.garage },
            { label: t("fleet.odometer"), value: km(s.odometerKm), hidden: s.odometerKm == null },
            { label: t("fleet.nextServiceDate"), value: s.nextServiceDate ? date(s.nextServiceDate) : null, hidden: !s.nextServiceDate },
            { label: t("fleet.payment"), value: t(`fleet.payments.${s.payment}`) },
            { label: t("fleet.paidFrom"), value: s.paidFromAccountCode, hidden: !s.paidFromAccountCode },
            { label: t("fleet.expenseAccount"), value: s.expenseAccountCode },
            { label: t("fleet.receipt"), value: s.receiptNumber, hidden: !s.receiptNumber },
            { label: t("fleet.remark"), value: s.remark, hidden: !s.remark },
          ]} />
        ) },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "ServiceRecord"),
      ]}
    />
  );
}
