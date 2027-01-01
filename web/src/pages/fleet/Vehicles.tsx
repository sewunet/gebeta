import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { can, rightsOn, type FuelEntryDto, type ServiceRecordDto, type TripDto, type VehicleDto, type VehicleStatus } from "../../lib/types";
import { Dialog, DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, useStepFlow, PageLoading } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { VehicleGps, useVehicleGpsShown } from "./GpsParts";
import { DOC_TONE, DOCUMENT_KINDS, FUEL_TYPES, TRIP_TONE, VEHICLE_KINDS, VEHICLE_TONE, daysTone, fieldsOf, km, num, useDrivers, useVehicles } from "./shared";

/** The fleet: every vehicle with its reading, its papers and whether it is out on a trip. */
export function VehicleList() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [status, setStatus] = useState("Active");
  const [search, setSearch] = useState("");
  const vehicles = useVehicles();
  const rows = useMemo(() => (vehicles.data ?? []).filter((v) => (!status || v.status === status)
    && (!search.trim() || [v.plateNumber, v.make, v.model, v.department, v.defaultDriverName, v.libreNumber].some((x) => x?.toLowerCase().includes(search.trim().toLowerCase())))),
  [vehicles.data, status, search]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const worst = (v: VehicleDto) => Math.min(...v.documents.filter((d) => d.current).map((d) => d.daysLeft));

  return (
    <ListReport
      title={t("nav.vehicles")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t("fleet.searchVehicles")} /></FilterField>
          <FilterField label={t("fields.status")}>
            <select value={status} onChange={(e) => setStatus(e.target.value)}>
              <option value="">{t("ui.all")}</option>
              {(Object.keys(VEHICLE_TONE) as VehicleStatus[]).map((s) => <option key={s} value={s}>{t(`fleet.vehicleStatus.${s}`)}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      tableTitle={t("nav.vehicles")}
      count={rows.length}
      toolbar={can(me, "fleet.vehicles.create") && <button onClick={() => void navigate({ to: "/fleet/vehicles/new" })}>{t("fleet.newVehicle")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fleet.plate")}</th><th>{t("fleet.vehicle")}</th><th>{t("fleet.department")}</th><th>{t("fleet.driver")}</th>
            <th className="num">{t("fleet.odometer")}</th><th>{t("fleet.papers")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((v) => {
            const days = worst(v);
            return (
              <tr key={v.id} className="navigable" onClick={() => void navigate({ to: "/fleet/vehicles/$id", params: { id: v.id } })}>
                <td data-label={t("fleet.plate")}><Link to="/fleet/vehicles/$id" params={{ id: v.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{v.plateNumber}</span></Link></td>
                <td data-label={t("fleet.vehicle")}>{v.make} {v.model}{v.year && <span className="muted"> · {v.year}</span>}<div className="muted small">{t(`fleet.kinds.${v.kind}`)}</div></td>
                <td data-label={t("fleet.department")}>{v.department ?? "—"}</td>
                <td data-label={t("fleet.driver")}>{v.defaultDriverName ?? "—"}</td>
                <td data-label={t("fleet.odometer")} className="num">{km(v.odometerKm)}</td>
                <td data-label={t("fleet.papers")}>{Number.isFinite(days) ? <ObjectStatus tone={daysTone(days)}>{days < 0 ? t("fleet.expired") : t("fleet.daysLeft", { count: days })}</ObjectStatus> : <span className="muted">{t("fleet.noPapers")}</span>}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={VEHICLE_TONE[v.status]}>{t(`fleet.vehicleStatus.${v.status}`)}</ObjectStatus>
                  {v.onTripNumber && <> <ObjectStatus tone="information">{t("fleet.onTrip")}</ObjectStatus></>}</td>
              </tr>
            );
          })}</tbody>
        </table>
      ) : <div className="empty">{vehicles.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** A new vehicle, or a vehicle's particulars changed (?edit=id). */
export function VehicleForm() {
  const { t } = useTranslation();
  const flow = useStepFlow("vehicle-form");
  const { company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { edit } = useSearch({ from: "/fleet/vehicles/new" });
  const source = useQuery({ queryKey: ["fleet-vehicle", edit], queryFn: () => api<VehicleDto>(`/api/fleet/vehicles/${edit}`), enabled: !!edit });
  const drivers = useDrivers();
  const save = useMutation({
    mutationFn: ({ vehicle, odometerKm }: { vehicle: object; odometerKm: number }) =>
      edit ? put<VehicleDto>(`/api/fleet/vehicles/${edit}`, vehicle) : post<VehicleDto>("/api/fleet/vehicles", { companyId: company!.id, vehicle, odometerKm }),
    onSuccess: (v) => {
      void queryClient.invalidateQueries({ queryKey: ["fleet-vehicles"] });
      queryClient.setQueryData(["fleet-vehicle", v.id], v);
      void navigate({ to: "/fleet/vehicles/$id", params: { id: v.id } });
    },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (edit && !source.data) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const v = source.data;
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = fieldsOf(e.currentTarget);
    save.mutate({
      odometerKm: Number(f.odometerKm ?? 0),
      vehicle: {
        plateNumber: f.plateNumber, make: f.make, model: f.model, year: num(f.year), kind: f.kind, fuelType: f.fuelType, tankCapacityLitres: num(f.tankCapacityLitres), monthlyFuelLitres: num(f.monthlyFuelLitres),
        chassisNumber: f.chassisNumber ?? null, engineNumber: f.engineNumber ?? null, libreNumber: f.libreNumber ?? null, assetNumber: f.assetNumber ?? null,
        department: f.department ?? null, defaultDriverId: f.defaultDriverId ?? null, remark: f.remark ?? null,
      },
    });
  };
  const back = () => void (edit ? navigate({ to: "/fleet/vehicles/$id", params: { id: edit } }) : navigate({ to: "/fleet/vehicles" }));

  return (
    <DynamicPage
      title={v ? t("fleet.editVehicle", { plate: v.plateNumber }) : t("fleet.newVehicle")}
      breadcrumb={<Link to="/fleet/vehicles">{t("nav.vehicles")}</Link>}
      footer={flow.footer({ onCancel: back, before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <><button type="submit" form="vehicle-form" disabled={save.isPending}>{t("common.save")}</button></> })}
    >
      {flow.stepper}
      <form id="vehicle-form" onSubmit={onSubmit} key={v?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("fleet.plate")}<span className="required" aria-hidden>*</span><input name="plateNumber" required defaultValue={v?.plateNumber} placeholder="3-A12345 AA" /></label>
            <label>{t("fleet.make")}<span className="required" aria-hidden>*</span><input name="make" required defaultValue={v?.make} placeholder="Toyota" /></label>
            <label>{t("fleet.model")}<span className="required" aria-hidden>*</span><input name="model" required defaultValue={v?.model} placeholder="Hilux" /></label>
            <label>{t("fleet.year")}<input type="number" name="year" min="1950" max="2100" defaultValue={v?.year ?? ""} /></label>
            <label>{t("fleet.kind")}<select name="kind" defaultValue={v?.kind ?? "Pickup"}>{VEHICLE_KINDS.map((k) => <option key={k} value={k}>{t(`fleet.kinds.${k}`)}</option>)}</select></label>
            <label>{t("fleet.fuelType")}<select name="fuelType" defaultValue={v?.fuelType ?? "Diesel"}>{FUEL_TYPES.map((k) => <option key={k} value={k}>{t(`fleet.fuelTypes.${k}`)}</option>)}</select></label>
            <label>{t("fleet.tank")}<input type="number" name="tankCapacityLitres" step="0.01" min="0" defaultValue={v?.tankCapacityLitres ?? ""} /></label>
            <label>{t("fleet.monthlyQuota")}<input type="number" name="monthlyFuelLitres" step="0.1" min="0" defaultValue={v?.monthlyFuelLitres ?? ""} placeholder={t("fleet.noQuota")} /></label>
            {!v && <label>{t("fleet.odometer")}<input type="number" name="odometerKm" min="0" defaultValue="0" /></label>}
            <label>{t("fleet.department")}<input name="department" defaultValue={v?.department ?? ""} /></label>
            <label>{t("fleet.defaultDriver")}
              <select name="defaultDriverId" defaultValue={v?.defaultDriverId ?? ""}>
                <option value="">—</option>{drivers.data?.filter((d) => d.isActive || d.id === v?.defaultDriverId).map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
              </select>
            </label>
          </div>
        </section>
        <section className="object-section">
          <h2>{t("fleet.identification")}</h2>
          <div className="form-columns">
            <label>{t("fleet.libre")}<input name="libreNumber" defaultValue={v?.libreNumber ?? ""} /></label>
            <label>{t("fleet.chassis")}<input name="chassisNumber" defaultValue={v?.chassisNumber ?? ""} /></label>
            <label>{t("fleet.engine")}<input name="engineNumber" defaultValue={v?.engineNumber ?? ""} /></label>
            <label>{t("fleet.assetNumber")}<input name="assetNumber" defaultValue={v?.assetNumber ?? ""} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" defaultValue={v?.remark ?? ""} /></label>
          </div>
          <p className="muted small">{t("fleet.assetHint")}</p>
        </section>
      </form>
    </DynamicPage>
  );
}

/** A vehicle: its papers, reading and next service, and its fuel, services and trips. */
export function VehicleDetail() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/fleet/vehicles/$id" });
  const [adding, setAdding] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const gpsShown = useVehicleGpsShown();
  const vehicle = useQuery({ queryKey: ["fleet-vehicle", id], queryFn: () => api<VehicleDto>(`/api/fleet/vehicles/${id}`) });
  const fuel = useQuery({ queryKey: ["fleet-fuel", "vehicle", id], queryFn: () => api<FuelEntryDto[]>(`/api/fleet/fuel?companyId=${company!.id}&vehicleId=${id}`),
    enabled: !!company && can(me, "fleet.fuel.read") });
  const services = useQuery({ queryKey: ["fleet-services", "vehicle", id], queryFn: () => api<ServiceRecordDto[]>(`/api/fleet/services?companyId=${company!.id}&vehicleId=${id}`),
    enabled: !!company && can(me, "fleet.services.read") });
  const trips = useQuery({ queryKey: ["fleet-trips", "vehicle", id], queryFn: () => api<TripDto[]>(`/api/fleet/trips?companyId=${company!.id}&vehicleId=${id}`),
    enabled: !!company && can(me, "fleet.trips.read") });
  const done = (v: VehicleDto, message?: string) => {
    queryClient.setQueryData(["fleet-vehicle", id], v);
    void queryClient.invalidateQueries({ queryKey: ["fleet-vehicles"] });
    void queryClient.invalidateQueries({ queryKey: ["fleet-due"] });
    setAdding(false);
    if (message) setNotice(message);
  };
  const setStatus = useMutation({ mutationFn: (status: VehicleStatus) => post<VehicleDto>(`/api/fleet/vehicles/${id}/status`, { status }),
    onSuccess: (v) => done(v, t(`fleet.vehicleStatus.${v.status}`)) });
  const addDocument = useMutation({ mutationFn: (body: object) => post<VehicleDto>(`/api/fleet/vehicles/${id}/documents`, body), onSuccess: (v) => done(v, t("fleet.paperAdded")) });
  const removeDocument = useMutation({ mutationFn: (documentId: string) => api<VehicleDto>(`/api/fleet/vehicle-documents/${documentId}`, { method: "DELETE" }), onSuccess: (v) => done(v) });
  if (vehicle.isPending) return <PageLoading />;
  if (vehicle.isError) return <MessageStrip tone="negative">{vehicle.error.message}</MessageStrip>;
  const v = vehicle.data;
  const am = i18n.language === "am";
  const date = (iso: string | null) => (iso ? formatDate(iso, me.calendar, am) : "—");
  const may = rightsOn(me, "fleet.vehicles");
  const onAdd = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = fieldsOf(e.currentTarget);
    addDocument.mutate({ kind: f.kind, reference: f.reference ?? null, issuer: f.issuer ?? null, issuedOn: f.issuedOn ?? null, expiresOn: f.expiresOn, cost: num(f.cost), remark: f.remark ?? null });
  };
  const serviceDue = v.nextServiceKm != null ? v.nextServiceKm - v.odometerKm : null;
  const papers = [...v.documents].sort((a, b) => Number(b.current) - Number(a.current) || a.expiresOn.localeCompare(b.expiresOn));

  return (
    <>
      <ObjectPage
        breadcrumb={<Link to="/fleet/vehicles">{t("nav.vehicles")}</Link>}
        title={v.plateNumber}
        subtitle={`${v.make} ${v.model}${v.year ? ` · ${v.year}` : ""} · ${t(`fleet.kinds.${v.kind}`)}`}
        status={<ObjectStatus tone={VEHICLE_TONE[v.status]}>{t(`fleet.vehicleStatus.${v.status}`)}</ObjectStatus>}
        kpis={[
          { label: t("fleet.odometer"), value: km(v.odometerKm) },
          { label: t("fleet.nextService"), value: v.nextServiceKm != null ? km(v.nextServiceKm) : date(v.nextServiceDate),
            tone: serviceDue != null && serviceDue <= 0 ? "negative" : serviceDue != null && serviceDue <= 1000 ? "critical" : undefined },
          { label: t("fleet.tank"), value: v.tankCapacityLitres ? `${v.tankCapacityLitres} L` : "—" },
          ...(v.monthlyFuelLitres ? [{ label: t("fleet.monthlyQuota"), value: `${v.monthlyFuelLitres} L` }] : []),
          { label: t("fleet.driver"), value: v.defaultDriverName ?? "—" },
        ]}
        actions={<>
          {may.edit && <button className="secondary" onClick={() => void navigate({ to: "/fleet/vehicles/new", search: { edit: id } })}>{t("lifecycle.edit")}</button>}
          {may.edit && v.status !== "Retired" && <button className="secondary" onClick={() => setAdding(true)}>{t("fleet.addPaper")}</button>}
          {can(me, "fleet.fuel.create") && v.status !== "Retired" && <button className="secondary" onClick={() => void navigate({ to: "/fleet/fuel/new", search: { vehicle: id } })}>{t("fleet.newFuel")}</button>}
          {may.edit && <More>
            {v.status !== "Active" && <button className="secondary" onClick={() => setStatus.mutate("Active")}>{t("fleet.backInService")}</button>}
            {v.status === "Active" && <button className="secondary" onClick={() => setStatus.mutate("OutOfService")}>{t("fleet.outOfService")}</button>}
            {v.status !== "Retired" && <button className="secondary" data-confirm={t("fleet.confirmRetire")} onClick={() => setStatus.mutate("Retired")}>{t("fleet.retire")}</button>}
          </More>}
        </>}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {setStatus.isError && <MessageStrip tone="negative">{setStatus.error.message}</MessageStrip>}
          {removeDocument.isError && <MessageStrip tone="negative">{removeDocument.error.message}</MessageStrip>}
          {v.onTripId && <MessageStrip tone="information">{t("fleet.outOnTrip")} <Link to="/fleet/trips/$id" params={{ id: v.onTripId }}>{v.onTripNumber}</Link></MessageStrip>}
        </>}
        sections={[
          { id: "papers", title: t("fleet.papers"), content: papers.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("fleet.paper")}</th><th>{t("fleet.reference")}</th><th>{t("fleet.issuer")}</th><th>{t("fleet.expires")}</th>
                <th className="num">{t("fleet.cost")}</th><th>{t("fields.status")}</th><th /></tr></thead>
              <tbody>{papers.map((d) => (
                <tr key={d.id} className={d.current ? "" : "muted"}>
                  <td data-label={t("fleet.paper")}>{t(`fleet.documentKinds.${d.kind}`)}</td>
                  <td data-label={t("fleet.reference")}>{d.reference ?? "—"}</td>
                  <td data-label={t("fleet.issuer")}>{d.issuer ?? "—"}</td>
                  <td data-label={t("fleet.expires")}>{date(d.expiresOn)}</td>
                  <td data-label={t("fleet.cost")} className="num">{d.cost != null ? formatMoney(d.cost) : "—"}</td>
                  <td data-label={t("fields.status")}>{d.current
                    ? <ObjectStatus tone={daysTone(d.daysLeft)}>{d.daysLeft < 0 ? t("fleet.expired") : t("fleet.daysLeft", { count: d.daysLeft })}</ObjectStatus>
                    : t("fleet.renewed")}</td>
                  <td>{may.edit && <button className="secondary small" data-confirm={t("fleet.confirmRemovePaper")} onClick={() => removeDocument.mutate(d.id)}>{t("lifecycle.delete")}</button>}</td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("fleet.noPapersHint")}</div> },
          { id: "gps", title: t("fleet.gps"), hidden: !gpsShown, content: <VehicleGps vehicle={v} onChanged={(changed, message) => done(changed, message)} /> },
          { id: "general", title: t("ui.general"), content: (
            <Fields items={[
              { label: t("fleet.fuelType"), value: t(`fleet.fuelTypes.${v.fuelType}`) },
              { label: t("fleet.department"), value: v.department, hidden: !v.department },
              { label: t("fleet.libre"), value: v.libreNumber, hidden: !v.libreNumber },
              { label: t("fleet.chassis"), value: v.chassisNumber, hidden: !v.chassisNumber },
              { label: t("fleet.engine"), value: v.engineNumber, hidden: !v.engineNumber },
              { label: t("fleet.assetNumber"), value: v.assetNumber, hidden: !v.assetNumber },
              { label: t("fleet.readOn"), value: date(v.odometerReadOn), hidden: !v.odometerReadOn },
              { label: t("fleet.nextServiceDate"), value: date(v.nextServiceDate), hidden: !v.nextServiceDate },
              { label: t("fleet.remark"), value: v.remark, hidden: !v.remark },
            ]} />
          ) },
          { id: "fuel", title: t("nav.fuel"), hidden: !fuel.data?.length, content: (
            <table className="table responsive">
              <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th className="num">{t("fleet.litres")}</th><th className="num">{t("fields.amount")}</th>
                <th className="num">{t("fleet.odometer")}</th><th className="num">{t("fleet.kmPerLitre")}</th><th>{t("fields.status")}</th></tr></thead>
              <tbody>{fuel.data?.slice(0, 20).map((f) => (
                <tr key={f.id} className="navigable" onClick={() => void navigate({ to: "/fleet/fuel/$id", params: { id: f.id } })}>
                  <td data-label={t("fields.number")} className="mono">{f.number ?? t("status.Draft")}</td><td data-label={t("fleet.date")}>{date(f.date)}</td>
                  <td data-label={t("fleet.litres")} className="num">{f.litres}</td><td data-label={t("fields.amount")} className="num">{formatMoney(f.amount)}</td>
                  <td data-label={t("fleet.odometer")} className="num">{km(f.odometerKm)}</td><td data-label={t("fleet.kmPerLitre")} className="num">{f.kmPerLitre ?? "—"}</td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[f.status]}>{t(`status.${f.status}`)}</ObjectStatus></td>
                </tr>
              ))}</tbody>
            </table>
          ) },
          { id: "services", title: t("nav.vehicleServices"), hidden: !services.data?.length, content: (
            <table className="table responsive">
              <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("fleet.serviceKind")}</th><th>{t("fleet.garage")}</th>
                <th className="num">{t("fleet.total")}</th><th>{t("fields.status")}</th></tr></thead>
              <tbody>{services.data?.slice(0, 20).map((s) => (
                <tr key={s.id} className="navigable" onClick={() => void navigate({ to: "/fleet/services/$id", params: { id: s.id } })}>
                  <td data-label={t("fields.number")} className="mono">{s.number ?? t("status.Draft")}</td><td data-label={t("fleet.date")}>{date(s.date)}</td>
                  <td data-label={t("fleet.serviceKind")}>{t(`fleet.serviceKinds.${s.kind}`)}</td><td data-label={t("fleet.garage")}>{s.garage ?? "—"}</td>
                  <td data-label={t("fleet.total")} className="num">{formatMoney(s.total)}</td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[s.status]}>{t(`status.${s.status}`)}</ObjectStatus></td>
                </tr>
              ))}</tbody>
            </table>
          ) },
          { id: "trips", title: t("nav.trips"), hidden: !trips.data?.length, content: (
            <table className="table responsive">
              <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.departure")}</th><th>{t("fleet.destination")}</th><th>{t("fleet.driver")}</th>
                <th className="num">{t("fleet.distance")}</th><th>{t("fields.status")}</th></tr></thead>
              <tbody>{trips.data?.slice(0, 20).map((r) => (
                <tr key={r.id} className="navigable" onClick={() => void navigate({ to: "/fleet/trips/$id", params: { id: r.id } })}>
                  <td data-label={t("fields.number")} className="mono">{r.number ?? "—"}</td><td data-label={t("fleet.departure")}>{date(r.departure)}</td>
                  <td data-label={t("fleet.destination")}>{r.destination}</td><td data-label={t("fleet.driver")}>{r.driverName}</td>
                  <td data-label={t("fleet.distance")} className="num">{km(r.distanceKm)}</td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={TRIP_TONE[r.state]}>{t(`fleet.tripStates.${r.state}`)}</ObjectStatus></td>
                </tr>
              ))}</tbody>
            </table>
          ) },
          ...attachmentsSection(t, me, id),
          ...historySection(t, me, id, "Vehicle"),
        ]}
      />
      <Dialog open={adding} title={t("fleet.addPaper")} onClose={() => setAdding(false)} footer={<>
        {addDocument.isError && <span className="error">{addDocument.error.message}</span>}
        <button type="submit" form="paper-form" disabled={addDocument.isPending}>{t("common.save")}</button>
        <button className="secondary" onClick={() => setAdding(false)}>{t("common.cancel")}</button>
      </>}>
        <form id="paper-form" onSubmit={onAdd} className="form-columns">
          <label>{t("fleet.paper")}<select name="kind" defaultValue="AnnualInspection">{DOCUMENT_KINDS.map((k) => <option key={k} value={k}>{t(`fleet.documentKinds.${k}`)}</option>)}</select></label>
          <label>{t("fleet.reference")}<input name="reference" /></label>
          <label>{t("fleet.issuer")}<input name="issuer" /></label>
          <label>{t("fleet.issued")}<DateField name="issuedOn" defaultValue={todayIso()} /></label>
          <label>{t("fleet.expires")}<span className="required" aria-hidden>*</span><DateField name="expiresOn" required /></label>
          <label>{t("fleet.cost")}<input type="number" name="cost" step="0.01" min="0" /></label>
          <label className="wide">{t("fleet.remark")}<input name="remark" /></label>
        </form>
        <p className="muted small">{t("fleet.paperHint")}</p>
      </Dialog>
    </>
  );
}
