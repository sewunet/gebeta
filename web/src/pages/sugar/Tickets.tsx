import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, todayIso } from "../../lib/ethiopian";
import { formSource, keepsParticulars, submitOrKeepDraft, documentSteps } from "../../lib/lifecycle";
import { can, rightsOn } from "../../lib/types";
import { Dialog, DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, useStepFlow, PageLoading } from "../../ui/fiori";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { DOC_TONE, METHODS, cropName, eat, eatParts, fieldsOf, num, plain, tonnes, useCaneFields, useGrowers, useSugarSetup, type HarvestMethod, type WeighbridgeTicketDto } from "./shared";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["sugar-tickets", "sugar-ticket", "sugar-fields", "sugar-field", "sugar-supply", "sugar-yield"]) void queryClient.invalidateQueries({ queryKey: [key] });
};

const kg = (value: number) => `${value.toLocaleString("en-US")} kg`;

/** Weighbridge tickets: each load of cane, the field it came from and its net weight. */
export function TicketList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [from, setFrom] = useState(todayIso());
  const [to, setTo] = useState(todayIso());
  const [fieldId, setFieldId] = useState("");
  const fields = useCaneFields();
  const tickets = useQuery({
    queryKey: ["sugar-tickets", company?.id, from, to, fieldId],
    queryFn: () => api<WeighbridgeTicketDto[]>(`/api/sugar/tickets?companyId=${company!.id}&from=${from}&to=${to}${fieldId ? `&fieldId=${fieldId}` : ""}`),
    enabled: !!company,
  });
  const rows = tickets.data ?? [];
  const total = useMemo(() => rows.filter((x) => x.status === "Submitted").reduce((a, x) => ({ loads: a.loads + 1, t: a.t + x.netTonnes, stale: a.stale + (x.isStale ? x.netTonnes : 0) }),
    { loads: 0, t: 0, stale: 0 }), [rows]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.weighbridge")}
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
      messages={total.loads > 0 && <MessageStrip tone={total.stale > 0 ? "critical" : "information"}>
        {t("sugar.ticketTotals", { loads: total.loads, tonnes: plain(total.t, 3) })}{total.stale > 0 && ` ${t("sugar.staleTotal", { tonnes: plain(total.stale, 3) })}`}
      </MessageStrip>}
      tableTitle={t("nav.weighbridge")}
      count={rows.length}
      toolbar={can(me, "sugar.weighbridge.create") && <button onClick={() => void navigate({ to: "/sugar/tickets/new" })}>{t("sugar.weighCane")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("sugar.weighedAt")}</th><th>{t("sugar.field")}</th><th>{t("sugar.method")}</th><th>{t("sugar.haulage")}</th>
            <th className="num">{t("sugar.gross")}</th><th className="num">{t("sugar.tare")}</th><th className="num">{t("sugar.net")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((x) => {
            const at = eatParts(x.weighedAt);
            return (
              <tr key={x.id} className="navigable" onClick={() => void navigate({ to: "/sugar/tickets/$id", params: { id: x.id } })}>
                <td data-label={t("fields.number")}><Link to="/sugar/tickets/$id" params={{ id: x.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{x.number ?? t("status.Draft")}</span></Link></td>
                <td data-label={t("sugar.weighedAt")}>{formatDate(x.date, me.calendar, am)} {at.time}</td>
                <td data-label={t("sugar.field")} className="mono">{x.fieldNumber}{x.cropLabel && <div className="muted small">{cropName(t, x.cropLabel)}</div>}</td>
                <td data-label={t("sugar.method")}>{t(`sugar.methods.${x.method}`)}{x.hoursSinceBurn != null && <div className={x.isStale ? "error small" : "muted small"}>{t("sugar.hoursSinceBurn", { h: plain(x.hoursSinceBurn, 1) })}</div>}</td>
                <td data-label={t("sugar.haulage")} className="mono">{x.haulage ?? "—"}{x.driver && <div className="muted small">{x.driver}</div>}</td>
                <td data-label={t("sugar.gross")} className="num">{kg(x.grossKg)}</td>
                <td data-label={t("sugar.tare")} className="num">{kg(x.tareKg)}</td>
                <td data-label={t("sugar.net")} className="num">{tonnes(x.netTonnes)}</td>
                <td data-label={t("fields.status")}>
                  <ObjectStatus tone={DOC_TONE[x.status]}>{t(`status.${x.status}`)}</ObjectStatus>
                  {x.isStale && <> <ObjectStatus tone="critical">{t("sugar.stale")}</ObjectStatus></>}
                </td>
              </tr>
            );
          })}</tbody>
        </table>
      ) : <div className="empty">{tickets.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** A load weighed: new, a draft edited, or a cancelled ticket corrected under a new number. */
export function TicketForm() {
  const { t } = useTranslation();
  const flow = useStepFlow("ticket-form");
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/sugar/tickets/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["sugar-ticket", sourceId], queryFn: () => api<WeighbridgeTicketDto>(`/api/sugar/tickets/${sourceId}`), enabled: !!sourceId });
  const setup = useSugarSetup();
  const fields = useCaneFields();
  const s = source.data;
  const [method, setMethod] = useState<HarvestMethod | null>(null);
  const [haulageId, setHaulageId] = useState<string | null>(null);
  const [gross, setGross] = useState("");
  const [tare, setTare] = useState("");
  const [fieldId, setFieldId] = useState<string | null>(null);
  const mayPost = can(me, "sugar.weighbridge.submit");
  const save = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = mode === "edit" ? await put<WeighbridgeTicketDto>(`/api/sugar/tickets/${sourceId}`, body)
        : await post<WeighbridgeTicketDto>("/api/sugar/tickets", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
      return submit ? submitOrKeepDraft(mode, () => post<WeighbridgeTicketDto>(`/api/sugar/tickets/${draft.id}/submit`),
        () => { invalidate(queryClient); void navigate({ to: "/sugar/tickets/new", search: { edit: draft.id }, replace: true }); }) : draft;
    },
    onSuccess: (x) => { invalidate(queryClient); void navigate({ to: "/sugar/tickets/$id", params: { id: x.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  // The field and machine lists open on the record given (from the field page, or the card copied): wait for them, or the choice is lost.
  if (fields.isPending || setup.isPending) return <PageLoading />;
  const m = method ?? s?.method ?? "BurntManual";
  const hId = haulageId ?? s?.haulageMachineId ?? "";
  const weighed = keeps && s ? eatParts(s.weighedAt) : { date: todayIso(), time: eatParts(new Date().toISOString()).time };
  const burnt = s?.burntAt ? eatParts(s.burntAt) : null;
  const g = Number(gross || s?.grossKg || 0);
  const tr = Number(tare || s?.tareKg || 0);
  const startField = s?.fieldId ?? search.field ?? "";
  const chosen = fields.data?.find((f) => f.id === (fieldId ?? startField));
  const grower = chosen?.growerName ? chosen : null; // an outgrower's plot: the factory's cutting and haulage are charged, and the pol prices the cane
  const submit = (postIt: boolean) => {
    const form = document.getElementById("ticket-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({
      submit: postIt,
      body: {
        companyId: company.id, fieldId: f.fieldId, weighedAt: eat(f.weighedOn!, f.weighedTime!), method: m,
        burntAt: m === "BurntManual" && f.burntOn && f.burntTime ? eat(f.burntOn, f.burntTime) : null, haulageMachineId: hId || null,
        truckPlate: hId ? null : f.truckPlate ?? null, trailer: f.trailer ?? null, driver: f.driver ?? null, grossKg: Number(f.grossKg), tareKg: Number(f.tareKg), remark: f.remark ?? null,
        factoryCut: !!grower && f.factoryCut === "on", factoryHauled: !!grower && f.factoryHauled === "on", pol: grower ? num(f.pol) : null,
      },
    });
  };
  const back = () => void (keeps && sourceId ? navigate({ to: "/sugar/tickets/$id", params: { id: sourceId } }) : navigate({ to: "/sugar/tickets" }));
  const disabled = save.isPending || (mode === "edit" && s?.status !== "Draft");
  const inCrop = fields.data?.filter((f) => f.currentCrop || f.id === startField) ?? [];

  return (
    <DynamicPage
      title={keeps ? t(`lifecycle.${mode}Title`, { number: s?.number ?? "" }) : t("sugar.weighCane")}
      breadcrumb={<Link to="/sugar/tickets">{t("nav.weighbridge")}</Link>}
      footer={flow.footer({ onCancel: back, before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <>{mayPost && <button onClick={() => submit(true)} disabled={disabled}>{t("fleet.saveAndSubmit")}</button>}
        <button className={mayPost ? "secondary" : undefined} onClick={() => submit(false)} disabled={disabled}>{t("inv.saveDraft")}</button></> })}
    >
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {flow.stepper}
      <form id="ticket-form" onSubmit={(e) => { e.preventDefault(); submit(mayPost); }} key={s?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("sugar.load")}</h2>
          <div className="form-columns">
            <label>{t("sugar.field")}<span className="required" aria-hidden>*</span>
              <select name="fieldId" required defaultValue={startField} onChange={(e) => setFieldId(e.target.value)}>
                <option value="">—</option>
                {inCrop.map((f) => <option key={f.id} value={f.id}>{f.number} · {f.sectionCode}{f.currentCrop ? ` · ${f.currentCrop.varietyCode} ${t(f.currentCrop.cycle === 0 ? "sugar.plantCane" : "sugar.ratoonN", { n: f.currentCrop.cycle })}` : ""}</option>)}
              </select>
            </label>
            <label>{t("sugar.weighedOn")}<span className="required" aria-hidden>*</span><DateField name="weighedOn" required defaultValue={weighed.date} /></label>
            <label>{t("sugar.weighedTime")}<span className="required" aria-hidden>*</span><input type="time" name="weighedTime" required defaultValue={weighed.time} /></label>
            <label>{t("sugar.method")}
              <select value={m} onChange={(e) => setMethod(e.target.value as HarvestMethod)}>{METHODS.map((x) => <option key={x} value={x}>{t(`sugar.methods.${x}`)}</option>)}</select>
            </label>
            {m === "BurntManual" && <>
              <label>{t("sugar.burntOn")}<span className="required" aria-hidden>*</span><DateField name="burntOn" required defaultValue={burnt?.date ?? todayIso()} /></label>
              <label>{t("sugar.burntTime")}<span className="required" aria-hidden>*</span><input type="time" name="burntTime" required defaultValue={burnt?.time ?? ""} /></label>
            </>}
          </div>
          {m === "BurntManual" && <p className="muted small">{t("sugar.staleHint", { hours: setup.data?.settings.staleAfterHours ?? 48 })}</p>}
        </section>
        <section className="object-section">
          <h2>{t("sugar.haulage")}</h2>
          <div className="form-columns">
            <label>{t("sugar.estateMachine")}
              <select value={hId} onChange={(e) => setHaulageId(e.target.value)}>
                <option value="">{t("sugar.hiredTruck")}</option>{setup.data?.machines.filter((x) => x.isActive || x.id === hId).map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name}</option>)}
              </select>
            </label>
            {!hId && <label>{t("sugar.truckPlate")}<input name="truckPlate" maxLength={20} defaultValue={s && !s.haulageMachineId ? s.haulage ?? "" : ""} /></label>}
            <label>{t("sugar.trailer")}<input name="trailer" maxLength={30} defaultValue={s?.trailer ?? ""} /></label>
            <label>{t("fleet.driver")}<input name="driver" maxLength={140} defaultValue={s?.driver ?? ""} /></label>
          </div>
        </section>
        <section className="object-section">
          <h2>{t("sugar.weights")}</h2>
          <div className="form-columns">
            <label>{t("sugar.grossKg")}<span className="required" aria-hidden>*</span>
              <input type="number" name="grossKg" step="1" min="1" required defaultValue={keeps ? s?.grossKg ?? "" : ""} onChange={(e) => setGross(e.target.value)} /></label>
            <label>{t("sugar.tareKg")}<span className="required" aria-hidden>*</span>
              <input type="number" name="tareKg" step="1" min="1" required defaultValue={keeps ? s?.tareKg ?? "" : ""} onChange={(e) => setTare(e.target.value)} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={s?.remark ?? ""} /></label>
          </div>
          {g > tr && tr > 0 && <p className="strong">{t("sugar.netIs", { kg: (g - tr).toLocaleString("en-US"), t: plain((g - tr) / 1000, 3) })}</p>}
        </section>
        {grower && <section className="object-section" key={grower.id}>
          <h2>{t("sugar.outgrowerCane", { name: grower.growerName })}</h2>
          <div className="form-columns">
            <label className="check"><input type="checkbox" name="factoryCut" defaultChecked={s?.factoryCut ?? false} /> {t("sugar.factoryCut")}</label>
            <label className="check"><input type="checkbox" name="factoryHauled" defaultChecked={s?.factoryHauled ?? !!hId} /> {t("sugar.factoryHauled")}</label>
            <label>{t("sugar.pol")}<input type="number" name="pol" step="0.01" min="1" max="30" defaultValue={s?.pol ?? ""} placeholder="13.2" /></label>
          </div>
          <p className="muted small">{t("sugar.outgrowerCaneHint")}</p>
        </section>}
      </form>
    </DynamicPage>
  );
}

/** A weighbridge ticket: the load, its weights and how long after burning it was weighed. */
export function TicketDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/sugar/tickets/$id" });
  const ticket = useQuery({ queryKey: ["sugar-ticket", id], queryFn: () => api<WeighbridgeTicketDto>(`/api/sugar/tickets/${id}`) });
  const growers = useGrowers();
  const [polOpen, setPolOpen] = useState(false);
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<WeighbridgeTicketDto>(`/api/sugar/tickets/${id}/${action}`),
    onSuccess: (x) => { queryClient.setQueryData(["sugar-ticket", id], x); invalidate(queryClient); } });
  const pol = useMutation({ mutationFn: (value: number | null) => post<WeighbridgeTicketDto>(`/api/sugar/tickets/${id}/pol`, { pol: value }),
    onSuccess: (x) => { queryClient.setQueryData(["sugar-ticket", id], x); invalidate(queryClient); setPolOpen(false); } });
  if (ticket.isPending) return <PageLoading />;
  if (ticket.isError) return <MessageStrip tone="negative">{ticket.error.message}</MessageStrip>;
  const x = ticket.data;
  const may = rightsOn(me, "sugar.weighbridge");
  const am = i18n.language === "am";
  const at = (instant: string) => { const p = eatParts(instant); return `${formatDate(p.date, me.calendar, am)} ${p.time}`; };
  const grower = x.growerId ? growers.data?.find((g) => g.id === x.growerId) : undefined;
  const mayPol = !!x.growerId && x.status !== "Cancelled" && !x.paymentRunId && may.create;

  return (
    <>
    <Dialog open={polOpen} title={t("sugar.recordPol")} onClose={() => { pol.reset(); setPolOpen(false); }}
      footer={<><button type="submit" form="pol-form" disabled={pol.isPending}>{t("common.save")}</button>
        <button className="secondary" onClick={() => { pol.reset(); setPolOpen(false); }}>{t("common.cancel")}</button></>}>
      {polOpen && <form id="pol-form" className="dialog-form" onSubmit={(e) => { e.preventDefault(); const v = fieldsOf(e.currentTarget).pol; pol.mutate(v === undefined ? null : Number(v)); }}>
        <label>{t("sugar.pol")}<input type="number" name="pol" step="0.01" min="1" max="30" defaultValue={x.pol ?? ""} autoFocus /></label>
        <p className="muted small">{t("sugar.polHint")}</p>
        {pol.isError && <MessageStrip tone="negative">{pol.error.message}</MessageStrip>}
      </form>}
    </Dialog>
    <ObjectPage
      steps={documentSteps(t, x.status)}
      breadcrumb={<Link to="/sugar/tickets">{t("nav.weighbridge")}</Link>}
      title={x.number ?? t("status.Draft")}
      subtitle={`${x.fieldNumber} · ${at(x.weighedAt)}`}
      status={<>
        <ObjectStatus tone={DOC_TONE[x.status]}>{t(`status.${x.status}`)}</ObjectStatus>
        {x.isStale && <> <ObjectStatus tone="critical">{t("sugar.stale")}</ObjectStatus></>}
      </>}
      kpis={[
        { label: t("sugar.net"), value: tonnes(x.netTonnes) },
        { label: t("sugar.gross"), value: kg(x.grossKg) },
        { label: t("sugar.tare"), value: kg(x.tareKg) },
        { label: t("sugar.sinceBurn"), value: x.hoursSinceBurn != null ? `${plain(x.hoursSinceBurn, 1)} h` : "—" },
        ...(x.growerId ? [{ label: t("sugar.pol"), value: plain(x.pol) }] : []),
      ]}
      actions={<>
        {x.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("fleet.submit")}</button>}
        <LifecycleActions doc={x} canWrite={may.create} open={(mode) => void navigate({ to: "/sugar/tickets/new", search: { [mode]: id } })}
          deletePath={`/api/sugar/tickets/${id}`} onDeleted={() => { invalidate(queryClient); void navigate({ to: "/sugar/tickets" }); }} />
        {mayPol && <button className="secondary" onClick={() => setPolOpen(true)}>{t("sugar.recordPol")}</button>}
        <More>
          {x.status === "Submitted" && may.cancel && !x.paymentRunId && <button className="secondary" data-confirm={t("ui.confirmCancel")} onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("sugar.cancelTicket")}</button>}
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={x} link={(to, number) => <Link to="/sugar/tickets/$id" params={{ id: to }}>{number}</Link>} />
        {x.isStale && <MessageStrip tone="critical">{t("sugar.staleNote", { h: plain(x.hoursSinceBurn, 1) })}</MessageStrip>}
        {x.paymentRunId && <MessageStrip tone="information">{t("sugar.ticketPaid")} <Link to="/sugar/payment-runs/$id" params={{ id: x.paymentRunId }}>{t("sugar.openRun")}</Link></MessageStrip>}
        {x.growerId && x.pol == null && x.status === "Submitted" && !x.paymentRunId && <MessageStrip tone="critical">{t("sugar.noPol")}</MessageStrip>}
      </>}
      sections={[
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("sugar.field"), value: <Link to="/sugar/fields/$id" params={{ id: x.fieldId }}>{x.fieldNumber}</Link> },
            { label: t("sugar.crop"), value: cropName(t, x.cropLabel) },
            { label: t("sugar.grower"), value: x.growerId ? <Link to="/sugar/growers/$id" params={{ id: x.growerId }}>{grower?.name ?? "…"}</Link> : t("sugar.estateOwn") },
            { label: t("sugar.factoryServices"), value: [x.factoryCut && t("sugar.factoryCut"), x.factoryHauled && t("sugar.factoryHauled")].filter(Boolean).join(" · "),
              hidden: !x.factoryCut && !x.factoryHauled },
            { label: t("sugar.method"), value: t(`sugar.methods.${x.method}`) },
            { label: t("sugar.burntAt"), value: x.burntAt ? at(x.burntAt) : null, hidden: !x.burntAt },
            { label: t("sugar.weighedAt"), value: at(x.weighedAt) },
            { label: t("sugar.haulage"), value: x.haulage, hidden: !x.haulage },
            { label: t("sugar.trailer"), value: x.trailer, hidden: !x.trailer },
            { label: t("fleet.driver"), value: x.driver, hidden: !x.driver },
            { label: t("fleet.remark"), value: x.remark, hidden: !x.remark },
          ]} />
        ) },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "WeighbridgeTicket"),
      ]}
    />
    </>
  );
}
