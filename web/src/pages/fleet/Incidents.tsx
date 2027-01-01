import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { DateField } from "../../app/DateField";
import { api, del, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { can, type ClaimStatus, type IncidentDto, type IncidentKind } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { fieldsOf, num, useDrivers, useVehicles } from "./shared";

export const INCIDENT_KINDS: IncidentKind[] = ["Accident", "TrafficFine", "Theft", "Damage", "Other"];
export const CLAIM_STATUSES: ClaimStatus[] = ["None", "Lodged", "Approved", "Rejected", "Settled"];
const KIND_TONE: Record<IncidentKind, Tone> = { Accident: "negative", TrafficFine: "critical", Theft: "negative", Damage: "critical", Other: "neutral" };
const CLAIM_TONE: Record<ClaimStatus, Tone> = { None: "neutral", Lodged: "information", Approved: "information", Rejected: "negative", Settled: "positive" };

/** Accidents, traffic fines, thefts and damage: the police report, the insurance claim, and what the driver pays back. */
export function IncidentList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const vehicles = useVehicles();
  const drivers = useDrivers();
  const [show, setShow] = useState("open");
  const [kindFilter, setKindFilter] = useState("");
  const [vehicle, setVehicle] = useState("");
  const [editing, setEditing] = useState<IncidentDto | "new" | null>(null);
  const [kind, setKind] = useState<IncidentKind>("Accident");
  const [claim, setClaim] = useState<ClaimStatus>("None");
  const incidents = useQuery({
    queryKey: ["fleet-incidents", company?.id, show, vehicle],
    queryFn: () => api<IncidentDto[]>(`/api/fleet/incidents?companyId=${company!.id}${show ? `&open=${show === "open"}` : ""}${vehicle ? `&vehicleId=${vehicle}` : ""}`),
    enabled: !!company,
  });
  const rows = useMemo(() => (incidents.data ?? []).filter((i) => !kindFilter || i.kind === kindFilter), [incidents.data, kindFilter]);
  const refresh = () => { void queryClient.invalidateQueries({ queryKey: ["fleet-incidents"] }); void queryClient.invalidateQueries({ queryKey: ["fleet-driver-scores"] }); };
  const save = useMutation({
    mutationFn: (incident: object) => (editing && editing !== "new"
      ? put<IncidentDto>(`/api/fleet/incidents/${editing.id}`, incident)
      : post<IncidentDto>("/api/fleet/incidents", { companyId: company!.id, incident })),
    onSuccess: () => { refresh(); setEditing(null); },
  });
  const act = useMutation({
    mutationFn: async ({ id, action }: { id: string; action: "close" | "reopen" | "delete" }) => {
      if (action === "delete") await del(`/api/fleet/incidents/${id}`);
      else await post<IncidentDto>(`/api/fleet/incidents/${id}/${action}`, action === "close" ? { on: todayIso() } : undefined);
    },
    onSuccess: () => { refresh(); setEditing(null); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const d = editing && editing !== "new" ? editing : null;
  const open = (target: IncidentDto | "new") => {
    setKind(target === "new" ? "Accident" : target.kind);
    setClaim(target === "new" ? "None" : target.claimStatus);
    save.reset();
    act.reset();
    setEditing(target);
  };
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = fieldsOf(e.currentTarget);
    save.mutate({
      kind, vehicleId: f.vehicleId, driverId: f.driverId ?? null, occurredOn: f.occurredOn, occurredAt: f.occurredAt ?? null, place: f.place ?? null,
      description: f.description, policeReference: f.policeReference ?? null, thirdParty: f.thirdParty ?? null, injuries: f.injuries === "on",
      fineAmount: kind === "TrafficFine" ? num(f.fineAmount) : null, repairCost: num(f.repairCost), insurer: f.insurer ?? null, claimNumber: f.claimNumber ?? null,
      claimStatus: claim, claimedAmount: num(f.claimedAmount), settledAmount: claim === "Settled" ? num(f.settledAmount) : null,
      recoverFromDriver: num(f.recoverFromDriver), remark: f.remark ?? null,
    });
  };
  const mayEdit = can(me, "fleet.incidents.edit");
  const readOnly = !!d && (d.isClosed || !mayEdit);
  const insured = kind !== "TrafficFine";

  return (
    <>
      <ListReport
        title={t("nav.incidents")}
        filters={
          <FilterBar>
            <FilterField label={t("fields.status")}>
              <select value={show} onChange={(e) => setShow(e.target.value)}>
                <option value="open">{t("fleet.openIncidents")}</option><option value="closed">{t("fleet.closedIncidents")}</option><option value="">{t("ui.all")}</option>
              </select>
            </FilterField>
            <FilterField label={t("fleet.kind")}>
              <select value={kindFilter} onChange={(e) => setKindFilter(e.target.value)}>
                <option value="">{t("ui.all")}</option>{INCIDENT_KINDS.map((k) => <option key={k} value={k}>{t(`fleet.incidentKinds.${k}`)}</option>)}
              </select>
            </FilterField>
            <FilterField label={t("fleet.vehicle")}>
              <select value={vehicle} onChange={(e) => setVehicle(e.target.value)}>
                <option value="">{t("ui.all")}</option>{vehicles.data?.map((v) => <option key={v.id} value={v.id}>{v.plateNumber}</option>)}
              </select>
            </FilterField>
          </FilterBar>
        }
        messages={incidents.isError && <MessageStrip tone="negative">{incidents.error.message}</MessageStrip>}
        tableTitle={t("nav.incidents")}
        count={rows.length}
        toolbar={can(me, "fleet.incidents.create") && <button onClick={() => open("new")}>{t("fleet.newIncident")}</button>}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fleet.number")}</th><th>{t("fleet.date")}</th><th>{t("fleet.kind")}</th><th>{t("fleet.vehicle")}</th><th>{t("fleet.driver")}</th>
              <th>{t("fleet.whatHappened")}</th><th>{t("fleet.claim")}</th><th className="num">{t("fleet.netCost")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((r) => (
              <tr key={r.id} className="navigable" onClick={() => open(r)}>
                <td data-label={t("fleet.number")} className="mono">{r.number}</td>
                <td data-label={t("fleet.date")}>{formatDate(r.occurredOn, me.calendar, am)}{r.occurredAt && <span className="muted small"> {r.occurredAt.slice(0, 5)}</span>}</td>
                <td data-label={t("fleet.kind")}><ObjectStatus tone={KIND_TONE[r.kind]}>{t(`fleet.incidentKinds.${r.kind}`)}</ObjectStatus>{r.injuries && <span className="muted small"> · {t("fleet.injuries")}</span>}</td>
                <td data-label={t("fleet.vehicle")}><Link to="/fleet/vehicles/$id" params={{ id: r.vehicleId }} className="mono" onClick={(e) => e.stopPropagation()}>{r.vehiclePlate}</Link></td>
                <td data-label={t("fleet.driver")}>{r.driverName ?? "—"}</td>
                <td data-label={t("fleet.whatHappened")}>{r.description}{r.place && <div className="muted small">{r.place}</div>}</td>
                <td data-label={t("fleet.claim")}>{r.claimStatus === "None" ? "—" : <ObjectStatus tone={CLAIM_TONE[r.claimStatus]}>{t(`fleet.claimStatuses.${r.claimStatus}`)}</ObjectStatus>}</td>
                <td data-label={t("fleet.netCost")} className="num">{formatMoney(r.netCost)}</td>
                <td data-label={t("fields.status")}>{r.isClosed
                  ? <ObjectStatus tone="positive">{t("fleet.closed")}</ObjectStatus>
                  : <ObjectStatus tone={(r.daysOpen ?? 0) > 30 ? "critical" : "information"}>{t("fleet.openDays", { count: r.daysOpen ?? 0 })}</ObjectStatus>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{incidents.isPending ? t("common.loading") : t("fleet.noIncidents")}</div>}
      </ListReport>
      <Dialog wide open={editing !== null} title={d ? `${d.number} · ${t(`fleet.incidentKinds.${d.kind}`)}` : t("fleet.newIncident")} onClose={() => setEditing(null)} footer={<>
        {(save.isError || act.isError) && <span className="error">{(save.error ?? act.error)?.message}</span>}
        {!readOnly && <button type="submit" form="incident-form" disabled={save.isPending}>{t("common.save")}</button>}
        {d && mayEdit && !d.isClosed && <button className="secondary" disabled={act.isPending} onClick={() => act.mutate({ id: d.id, action: "close" })}>{t("fleet.closeIncident")}</button>}
        {d && mayEdit && d.isClosed && <button className="secondary" disabled={act.isPending} onClick={() => act.mutate({ id: d.id, action: "reopen" })}>{t("fleet.reopen")}</button>}
        {d && !d.isClosed && can(me, "fleet.incidents.create") && <button className="danger" disabled={act.isPending}
          onClick={() => window.confirm(t("fleet.confirmDeleteIncident", { number: d.number })) && act.mutate({ id: d.id, action: "delete" })}>{t("fleet.deleteIncident")}</button>}
        <button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button>
      </>}>
        {d?.isClosed && <MessageStrip tone="information">{t("fleet.incidentClosed", { date: d.closedOn ? formatDate(d.closedOn, me.calendar, am) : "" })}</MessageStrip>}
        <form id="incident-form" onSubmit={onSubmit} className="form-columns" key={d?.id ?? String(editing)}>
          <fieldset disabled={readOnly} className="contents">
            <label>{t("fleet.kind")}<span className="required" aria-hidden>*</span>
              <select value={kind} onChange={(e) => setKind(e.target.value as IncidentKind)}>
                {INCIDENT_KINDS.map((k) => <option key={k} value={k}>{t(`fleet.incidentKinds.${k}`)}</option>)}
              </select>
            </label>
            <label>{t("fleet.vehicle")}<span className="required" aria-hidden>*</span>
              <select name="vehicleId" required defaultValue={d?.vehicleId ?? ""}>
                <option value="" disabled>—</option>{vehicles.data?.map((v) => <option key={v.id} value={v.id}>{v.plateNumber} · {v.make} {v.model}</option>)}
              </select>
            </label>
            <label>{t("fleet.driver")}
              <select name="driverId" defaultValue={d?.driverId ?? ""}>
                <option value="">—</option>{drivers.data?.map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}
              </select>
            </label>
            <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="occurredOn" required defaultValue={d?.occurredOn ?? todayIso()} /></label>
            <label>{t("fleet.time")}<input type="time" name="occurredAt" defaultValue={d?.occurredAt?.slice(0, 5) ?? ""} /></label>
            <label>{t("fleet.place")}<input name="place" defaultValue={d?.place ?? ""} /></label>
            <label className="wide">{t("fleet.whatHappened")}<span className="required" aria-hidden>*</span><textarea name="description" required rows={2} defaultValue={d?.description ?? ""} /></label>
            <label>{kind === "TrafficFine" ? t("fleet.penaltyReceipt") : t("fleet.policeReport")}<input name="policeReference" defaultValue={d?.policeReference ?? ""} /></label>
            {kind === "TrafficFine"
              ? <label>{t("fleet.fineAmount")}<span className="required" aria-hidden>*</span><input type="number" name="fineAmount" step="0.01" min="0.01" required defaultValue={d?.fineAmount ?? ""} /></label>
              : <label>{t("fleet.thirdParty")}<input name="thirdParty" defaultValue={d?.thirdParty ?? ""} placeholder={t("fleet.thirdPartyHint")} /></label>}
            {kind !== "TrafficFine" && <label className="check"><input type="checkbox" name="injuries" defaultChecked={d?.injuries ?? false} /> {t("fleet.injuries")}</label>}
            <label>{t("fleet.repairCost")}<input type="number" name="repairCost" step="0.01" min="0" defaultValue={d?.repairCost ?? ""} /></label>
            {insured && <>
              <label>{t("fleet.claim")}
                <select value={claim} onChange={(e) => setClaim(e.target.value as ClaimStatus)}>
                  {CLAIM_STATUSES.map((c) => <option key={c} value={c}>{t(`fleet.claimStatuses.${c}`)}</option>)}
                </select>
              </label>
              {claim !== "None" && <>
                <label>{t("fleet.insurer")}<span className="required" aria-hidden>*</span><input name="insurer" required defaultValue={d?.insurer ?? ""} /></label>
                <label>{t("fleet.claimNumber")}<span className="required" aria-hidden>*</span><input name="claimNumber" required defaultValue={d?.claimNumber ?? ""} /></label>
                <label>{t("fleet.claimedAmount")}<input type="number" name="claimedAmount" step="0.01" min="0" defaultValue={d?.claimedAmount ?? ""} /></label>
              </>}
              {claim === "Settled" && <label>{t("fleet.settledAmount")}<span className="required" aria-hidden>*</span>
                <input type="number" name="settledAmount" step="0.01" min="0" required defaultValue={d?.settledAmount ?? ""} /></label>}
            </>}
            <label>{t("fleet.recoverFromDriver")}<input type="number" name="recoverFromDriver" step="0.01" min="0" defaultValue={d?.recoverFromDriver ?? ""} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" defaultValue={d?.remark ?? ""} /></label>
          </fieldset>
          <p className="muted small wide">{kind === "TrafficFine" ? t("fleet.fineHint") : t("fleet.incidentHint")}</p>
        </form>
      </Dialog>
    </>
  );
}
