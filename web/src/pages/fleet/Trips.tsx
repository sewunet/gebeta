import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { ethiopianMonthOf, formatDate, todayIso } from "../../lib/ethiopian";
import { formSource, keepsParticulars, documentSteps } from "../../lib/lifecycle";
import { can, rightsOn, type TripDto, type TripState } from "../../lib/types";
import { Dialog, DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, PageLoading } from "../../ui/fiori";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { TRIP_TONE, fieldsOf, km, useDrivers, useVehicles } from "./shared";
import { TripGps, useTripGps } from "./GpsParts";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["fleet-trips", "fleet-vehicles", "fleet-vehicle", "fleet-costs"]) void queryClient.invalidateQueries({ queryKey: [key] });
};

/** Trips (movement orders): requested, approved and out, back with their readings. */
export function TripList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const month = ethiopianMonthOf(todayIso());
  const [from, setFrom] = useState(month.from);
  const [to, setTo] = useState(month.to);
  const [state, setState] = useState("");
  const trips = useQuery({
    queryKey: ["fleet-trips", company?.id, from, to],
    queryFn: () => api<TripDto[]>(`/api/fleet/trips?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const rows = (trips.data ?? []).filter((r) => !state || r.state === state || (state === "overdue" && r.overdue));
  const out = (trips.data ?? []).filter((r) => r.state === "Approved");

  return (
    <ListReport
      title={t("nav.trips")}
      filters={
        <FilterBar>
          <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
          <FilterField label={t("fields.status")}>
            <select value={state} onChange={(e) => setState(e.target.value)}>
              <option value="">{t("ui.all")}</option>
              {(Object.keys(TRIP_TONE) as TripState[]).map((s) => <option key={s} value={s}>{t(`fleet.tripStates.${s}`)}</option>)}
              <option value="overdue">{t("fleet.overdue")}</option>
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={out.length > 0 && <MessageStrip tone={out.some((r) => r.overdue) ? "critical" : "information"}>
        {t("fleet.outNow", { count: out.length, overdue: out.filter((r) => r.overdue).length })}</MessageStrip>}
      tableTitle={t("nav.trips")}
      count={rows.length}
      toolbar={can(me, "fleet.trips.create") && <button onClick={() => void navigate({ to: "/fleet/trips/new" })}>{t("fleet.newTrip")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.departure")}</th><th>{t("fleet.vehicle")}</th><th>{t("fleet.driver")}</th><th>{t("fleet.destination")}</th>
            <th className="num">{t("fleet.distance")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.id} className="navigable" onClick={() => void navigate({ to: "/fleet/trips/$id", params: { id: r.id } })}>
              <td data-label={t("fields.number")}><Link to="/fleet/trips/$id" params={{ id: r.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{r.number ?? t("fleet.tripStates.Requested")}</span></Link></td>
              <td data-label={t("fleet.departure")}>{formatDate(r.departure, me.calendar, am)}{r.expectedReturn && <div className="muted small">→ {formatDate(r.expectedReturn, me.calendar, am)}</div>}</td>
              <td data-label={t("fleet.vehicle")} className="mono">{r.vehiclePlate}</td>
              <td data-label={t("fleet.driver")}>{r.driverName}</td>
              <td data-label={t("fleet.destination")}>{r.destination}<div className="muted small">{r.purpose}</div></td>
              <td data-label={t("fleet.distance")} className="num">{km(r.distanceKm)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={TRIP_TONE[r.state]}>{t(`fleet.tripStates.${r.state}`)}</ObjectStatus>
                {r.overdue && <> <ObjectStatus tone="negative">{t("fleet.overdue")}</ObjectStatus></>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{trips.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** A trip request: new, a request edited before approval, or a cancelled trip requested again under a new number. */
export function TripForm() {
  const { t } = useTranslation();
  const { company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/fleet/trips/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["fleet-trip", sourceId], queryFn: () => api<TripDto>(`/api/fleet/trips/${sourceId}`), enabled: !!sourceId });
  const vehicles = useVehicles();
  const drivers = useDrivers();
  const s = source.data;
  const save = useMutation({
    mutationFn: (body: object) => (mode === "edit" ? put<TripDto>(`/api/fleet/trips/${sourceId}`, body)
      : post<TripDto>("/api/fleet/trips", mode === "amend" ? { ...body, amendedFromId: sourceId } : body)),
    onSuccess: (r) => { invalidate(queryClient); void navigate({ to: "/fleet/trips/$id", params: { id: r.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = fieldsOf(e.currentTarget);
    save.mutate({
      companyId: company.id, vehicleId: f.vehicleId, driverId: f.driverId, departure: f.departure, expectedReturn: f.expectedReturn ?? null, purpose: f.purpose,
      origin: f.origin ?? null, destination: f.destination, requestedBy: f.requestedBy ?? null, passengers: f.passengers ?? null,
    });
  };
  const back = () => void (keeps && sourceId ? navigate({ to: "/fleet/trips/$id", params: { id: sourceId } }) : navigate({ to: "/fleet/trips" }));

  return (
    <DynamicPage
      title={keeps ? t(`lifecycle.${mode}Title`, { number: s?.number ?? "" }) : t("fleet.newTrip")}
      breadcrumb={<Link to="/fleet/trips">{t("nav.trips")}</Link>}
      footer={<>
        {save.isError && <span className="error">{save.error.message}</span>}
        <button type="submit" form="trip-form" disabled={save.isPending || (mode === "edit" && s?.status !== "Draft")}>{t("fleet.request")}</button>
        <button className="secondary" onClick={back}>{t("common.cancel")}</button>
      </>}
    >
      {s && mode === "copy" && <MessageStrip tone="information">{t("copy.from", { number: s.number ?? "" })}</MessageStrip>}
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      <form id="trip-form" onSubmit={onSubmit} key={s?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("fleet.vehicle")}<span className="required" aria-hidden>*</span>
              <select name="vehicleId" required defaultValue={s?.vehicleId ?? ""}>
                <option value="">—</option>
                {vehicles.data?.filter((v) => v.status === "Active" || v.id === s?.vehicleId).map((v) => (
                  <option key={v.id} value={v.id}>{v.plateNumber} · {v.make} {v.model}{v.onTripNumber ? ` · ${t("fleet.onTrip")}` : ""}</option>
                ))}
              </select>
            </label>
            <label>{t("fleet.driver")}<span className="required" aria-hidden>*</span>
              <select name="driverId" required defaultValue={s?.driverId ?? ""}>
                <option value="">—</option>
                {drivers.data?.filter((d) => d.isActive || d.id === s?.driverId).map((d) => (
                  <option key={d.id} value={d.id}>{d.name}{d.daysLeft < 0 ? ` · ${t("fleet.licenceExpired")}` : ""}</option>
                ))}
              </select>
            </label>
            <label>{t("fleet.departure")}<span className="required" aria-hidden>*</span><DateField name="departure" required defaultValue={keeps && s ? s.departure : todayIso()} /></label>
            <label>{t("fleet.expectedReturn")}<DateField name="expectedReturn" defaultValue={keeps ? s?.expectedReturn ?? undefined : undefined} /></label>
            <label>{t("fleet.origin")}<input name="origin" defaultValue={s?.origin ?? ""} /></label>
            <label>{t("fleet.destination")}<span className="required" aria-hidden>*</span><input name="destination" required defaultValue={s?.destination ?? ""} /></label>
            <label className="wide">{t("fleet.purpose")}<span className="required" aria-hidden>*</span><input name="purpose" required defaultValue={s?.purpose ?? ""} /></label>
            <label>{t("fleet.requestedBy")}<input name="requestedBy" defaultValue={s?.requestedBy ?? ""} /></label>
            <label className="wide">{t("fleet.passengers")}<input name="passengers" defaultValue={s?.passengers ?? ""} /></label>
          </div>
          <p className="muted small">{t("fleet.tripHint")}</p>
        </section>
      </form>
    </DynamicPage>
  );
}

/** A trip: approval sends the vehicle out, completion brings it back with its readings. */
export function TripDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/fleet/trips/$id" });
  const [completing, setCompleting] = useState(false);
  const trip = useQuery({ queryKey: ["fleet-trip", id], queryFn: () => api<TripDto>(`/api/fleet/trips/${id}`) });
  const vehicle = useVehicles();
  const gps = useTripGps(trip.data, vehicle.data?.some((v) => v.id === trip.data?.vehicleId && v.trackerDeviceId != null) ?? false);
  const done = (r: TripDto) => { queryClient.setQueryData(["fleet-trip", id], r); invalidate(queryClient); setCompleting(false); };
  const act = useMutation({ mutationFn: (action: "approve" | "cancel") => post<TripDto>(`/api/fleet/trips/${id}/${action}`), onSuccess: done });
  const complete = useMutation({ mutationFn: (body: object) => post<TripDto>(`/api/fleet/trips/${id}/complete`, body), onSuccess: done });
  if (trip.isPending) return <PageLoading />;
  if (trip.isError) return <MessageStrip tone="negative">{trip.error.message}</MessageStrip>;
  const r = trip.data;
  const date = (iso: string | null) => (iso ? formatDate(iso, me.calendar, i18n.language === "am") : "—");
  const may = rightsOn(me, "fleet.trips");
  const reading = vehicle.data?.find((v) => v.id === r.vehicleId)?.odometerKm;
  const onComplete = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = fieldsOf(e.currentTarget);
    complete.mutate({ returnedOn: f.returnedOn, odometerOut: Number(f.odometerOut), odometerIn: Number(f.odometerIn), remark: f.remark ?? null });
  };

  return (
    <>
      <ObjectPage
        steps={documentSteps(t, r.status)}
        breadcrumb={<Link to="/fleet/trips">{t("nav.trips")}</Link>}
        title={r.number ?? t("fleet.tripStates.Requested")}
        subtitle={`${r.vehiclePlate} · ${r.origin ? `${r.origin} → ` : ""}${r.destination}`}
        status={<>
          <ObjectStatus tone={TRIP_TONE[r.state]}>{t(`fleet.tripStates.${r.state}`)}</ObjectStatus>
          {r.overdue && <> <ObjectStatus tone="negative">{t("fleet.overdue")}</ObjectStatus></>}
        </>}
        kpis={[
          { label: t("fleet.departure"), value: date(r.departure) },
          { label: t("fleet.expectedReturn"), value: date(r.expectedReturn), tone: r.overdue ? "negative" : undefined },
          { label: t("fleet.returned"), value: date(r.returnedOn) },
          { label: t("fleet.distance"), value: km(r.distanceKm) },
        ]}
        actions={<>
          {r.state === "Requested" && may.approve && <button onClick={() => act.mutate("approve")} disabled={act.isPending}>{t("fleet.approve")}</button>}
          {r.state === "Approved" && may.edit && <button onClick={() => setCompleting(true)}>{t("fleet.complete")}</button>}
          <LifecycleActions doc={r} canWrite={may.create} open={(mode) => void navigate({ to: "/fleet/trips/new", search: { [mode]: id } })}
            deletePath={`/api/fleet/trips/${id}`} onDeleted={() => { invalidate(queryClient); void navigate({ to: "/fleet/trips" }); }} />
          <More>
            {may.create && <button className="secondary" onClick={() => void navigate({ to: "/fleet/trips/new", search: { copy: id } })}>{t("copy.action")}</button>}
            {r.state === "Approved" && may.cancel && <button className="secondary" data-confirm={t("ui.confirmCancel")} onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("fleet.cancelTrip")}</button>}
          </More>
        </>}
        messages={<>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
          <AmendmentNotes doc={r} link={(to, number) => <Link to="/fleet/trips/$id" params={{ id: to }}>{number}</Link>} />
        </>}
        sections={[
          { id: "gps", title: t("fleet.gps"), hidden: !gps.data && !gps.error, content: <TripGps gps={gps.data} error={gps.error} /> },
          { id: "general", title: t("ui.general"), content: (
            <Fields items={[
              { label: t("fleet.vehicle"), value: <Link to="/fleet/vehicles/$id" params={{ id: r.vehicleId }}>{r.vehiclePlate}</Link> },
              { label: t("fleet.driver"), value: r.driverName },
              { label: t("fleet.purpose"), value: r.purpose },
              { label: t("fleet.requestedBy"), value: r.requestedBy, hidden: !r.requestedBy },
              { label: t("fleet.passengers"), value: r.passengers, hidden: !r.passengers },
              { label: t("fleet.approvedBy"), value: r.approvedBy, hidden: !r.approvedBy },
              { label: t("fleet.odometerOut"), value: km(r.odometerOut), hidden: r.odometerOut == null },
              { label: t("fleet.odometerIn"), value: km(r.odometerIn), hidden: r.odometerIn == null },
              { label: t("fleet.returnRemark"), value: r.returnRemark, hidden: !r.returnRemark },
            ]} />
          ) },
          ...attachmentsSection(t, me, id),
          ...historySection(t, me, id, "Trip"),
        ]}
      />
      <Dialog open={completing} title={t("fleet.complete")} onClose={() => setCompleting(false)} footer={<>
        {complete.isError && <span className="error">{complete.error.message}</span>}
        <button type="submit" form="complete-form" disabled={complete.isPending}>{t("common.save")}</button>
        <button className="secondary" onClick={() => setCompleting(false)}>{t("common.cancel")}</button>
      </>}>
        <form id="complete-form" onSubmit={onComplete} className="form-columns">
          <label>{t("fleet.returned")}<span className="required" aria-hidden>*</span><DateField name="returnedOn" required defaultValue={todayIso()} /></label>
          <label>{t("fleet.odometerOut")}<span className="required" aria-hidden>*</span><input type="number" name="odometerOut" min="0" required defaultValue={gps.data?.startKm ?? reading ?? ""} key={`out${gps.data?.startKm}`} /></label>
          <label>{t("fleet.odometerIn")}<span className="required" aria-hidden>*</span><input type="number" name="odometerIn" min="0" required defaultValue={gps.data?.endKm ?? ""} key={`in${gps.data?.endKm}`} /></label>
          {gps.data?.endKm != null && <p className="muted small wide">{t("fleet.readingsFromGps", { km: gps.data.distanceKm.toLocaleString("en-US") })}</p>}
          <label className="wide">{t("fleet.returnRemark")}<input name="remark" /></label>
        </form>
      </Dialog>
    </>
  );
}
