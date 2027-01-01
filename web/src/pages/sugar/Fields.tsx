import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { ClipboardList, Droplets, Eye, Scale, Sprout } from "lucide-react";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { can } from "../../lib/types";
import { DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, PageLoading } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { CROP_TONE, IRRIGATION, fieldsOf, ha, num, plain, tonnes, useCaneFields, useGrowers, useSugarSetup, type CaneFieldDto, type CropDto } from "./shared";
import { CropPlanSection, proceduresFor, useEstateSetup } from "./Estate";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["sugar-fields", "sugar-field", "sugar-setup", "sugar-yield"]) void queryClient.invalidateQueries({ queryKey: [key] });
};

/** The estate's fields: section, area and the cane on each. */
export function FieldList() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [sectionId, setSectionId] = useState("");
  const [state, setState] = useState("");
  const [q, setQ] = useState("");
  const [owner, setOwner] = useState("");
  const setup = useSugarSetup();
  const fields = useCaneFields();
  const rows = useMemo(() => (fields.data ?? []).filter((f) =>
    (!sectionId || f.sectionId === sectionId)
    && (!owner || (owner === "estate" ? !f.growerId : owner === "growers" ? !!f.growerId : f.growerId === owner))
    && (!state || (state === "Fallow" ? f.isActive && !f.currentCrop : state === "Inactive" ? !f.isActive : f.currentCrop?.status === state))
    && (!q || f.number.toLowerCase().includes(q.toLowerCase()) || (f.currentCrop?.varietyCode ?? "").toLowerCase().includes(q.toLowerCase())
      || (f.growerName ?? "").toLowerCase().includes(q.toLowerCase()))), [fields.data, sectionId, state, q, owner]);
  const totals = useMemo(() => rows.reduce((a, f) => ({ net: a.net + f.netHa, cane: a.cane + (f.currentCrop?.areaHa ?? 0) }), { net: 0, cane: 0 }), [rows]);
  if (!company) return <p>{t("common.noCompany")}</p>;

  return (
    <ListReport
      title={t("nav.caneFields")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input value={q} onChange={(e) => setQ(e.target.value)} placeholder={t("sugar.searchFields")} /></FilterField>
          <FilterField label={t("sugar.section")}>
            <select value={sectionId} onChange={(e) => setSectionId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{setup.data?.sections.map((s) => <option key={s.id} value={s.id}>{s.code} · {s.name}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("sugar.owner")}>
            <select value={owner} onChange={(e) => setOwner(e.target.value)}>
              <option value="">{t("ui.all")}</option><option value="estate">{t("sugar.estateOwn")}</option><option value="growers">{t("sugar.allGrowers")}</option>
            </select>
          </FilterField>
          <FilterField label={t("fields.status")}>
            <select value={state} onChange={(e) => setState(e.target.value)}>
              <option value="">{t("ui.all")}</option>
              {["Growing", "Harvesting", "Fallow", "Inactive"].map((s) => <option key={s} value={s}>{t(`sugar.fieldState.${s}`)}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={rows.length > 0 && <MessageStrip tone="information">{t("sugar.fieldTotals", { fields: rows.length, net: plain(totals.net), cane: plain(totals.cane) })}</MessageStrip>}
      tableTitle={t("nav.caneFields")}
      count={rows.length}
      toolbar={can(me, "sugar.fields.create") && <button onClick={() => void navigate({ to: "/sugar/fields/new" })}>{t("sugar.newField")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("sugar.field")}</th><th>{t("sugar.section")}</th><th>{t("sugar.owner")}</th><th className="num">{t("sugar.netArea")}</th><th>{t("sugar.crop")}</th><th>{t("sugar.variety")}</th>
            <th className="num">{t("sugar.age")}</th><th className="num">{t("sugar.estTch")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((f) => {
            const c = f.currentCrop;
            return (
              <tr key={f.id} className="navigable" onClick={() => void navigate({ to: "/sugar/fields/$id", params: { id: f.id } })}>
                <td data-label={t("sugar.field")}><Link to="/sugar/fields/$id" params={{ id: f.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{f.number}</span></Link></td>
                <td data-label={t("sugar.section")}>{f.sectionCode}</td>
                <td data-label={t("sugar.owner")}>{f.growerName ?? <span className="muted">{t("sugar.estateOwn")}</span>}</td>
                <td data-label={t("sugar.netArea")} className="num">{ha(f.netHa)}</td>
                <td data-label={t("sugar.crop")}>{c ? t(c.cycle === 0 ? "sugar.plantCane" : "sugar.ratoonN", { n: c.cycle }) : "—"}</td>
                <td data-label={t("sugar.variety")}>{c?.varietyCode ?? "—"}</td>
                <td data-label={t("sugar.age")} className="num">{c ? t("sugar.months", { n: plain(c.ageMonths, 1) }) : "—"}</td>
                <td data-label={t("sugar.estTch")} className="num">{plain(c?.estimatedTch)}</td>
                <td data-label={t("fields.status")}>{!f.isActive ? <ObjectStatus tone="neutral">{t("sugar.fieldState.Inactive")}</ObjectStatus>
                  : c ? <ObjectStatus tone={CROP_TONE[c.status]}>{t(`sugar.cropStatus.${c.status}`)}</ObjectStatus>
                  : <ObjectStatus tone="critical">{t("sugar.fieldState.Fallow")}</ObjectStatus>}</td>
              </tr>
            );
          })}</tbody>
        </table>
      ) : <div className="empty">{fields.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** A new field, or one edited (?edit=id). */
export function FieldForm() {
  const { t } = useTranslation();
  const { company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { edit } = useSearch({ from: "/sugar/fields/new" });
  const source = useQuery({ queryKey: ["sugar-field", edit], queryFn: () => api<CaneFieldDto>(`/api/sugar/fields/${edit}`), enabled: !!edit });
  const setup = useSugarSetup();
  const growers = useGrowers();
  const estate = useEstateSetup();
  const save = useMutation({
    mutationFn: (field: object) => edit ? put<CaneFieldDto>(`/api/sugar/fields/${edit}`, field) : post<CaneFieldDto>("/api/sugar/fields", { companyId: company!.id, field }),
    onSuccess: (f) => { invalidate(queryClient); void navigate({ to: "/sugar/fields/$id", params: { id: f.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const s = source.data;
  if (edit && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  if (setup.isPending || growers.isPending || estate.isPending) return <PageLoading />; // the pickers open on the field's own choices
  const submit = () => {
    const form = document.getElementById("field-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({
      number: f.number, sectionId: f.sectionId, grossHa: Number(f.grossHa), netHa: Number(f.netHa), soilType: f.soilType ?? null, irrigation: f.irrigation,
      canal: f.canal ?? null, canalId: f.canalId ?? null, village: f.village ?? null, latitude: num(f.latitude), longitude: num(f.longitude), supervisor: f.supervisor ?? null, remark: f.remark ?? null,
      growerId: f.growerId ?? null,
    });
  };
  const sections = setup.data?.sections.filter((x) => x.isActive || x.id === s?.sectionId) ?? [];
  const canals = estate.data?.canals.filter((c) => c.isActive || c.id === s?.canalId) ?? [];

  return (
    <DynamicPage
      title={s ? t("sugar.editField", { number: s.number }) : t("sugar.newField")}
      breadcrumb={<Link to="/sugar/fields">{t("nav.caneFields")}</Link>}
      footer={<>
        {save.isError && <span className="error">{save.error.message}</span>}
        <button onClick={submit} disabled={save.isPending}>{t("common.save")}</button>
        <button className="secondary" onClick={() => void (s ? navigate({ to: "/sugar/fields/$id", params: { id: s.id } }) : navigate({ to: "/sugar/fields" }))}>{t("common.cancel")}</button>
      </>}
    >
      {setup.data && !sections.length && <MessageStrip tone="critical">{t("sugar.noSections")} <Link to="/sugar/setup">{t("nav.estateSetup")}</Link></MessageStrip>}
      <form id="field-form" onSubmit={(e) => { e.preventDefault(); submit(); }} key={s?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("sugar.fieldNumber")}<span className="required" aria-hidden>*</span><input name="number" required maxLength={30} defaultValue={s?.number ?? ""} /></label>
            <label>{t("sugar.section")}<span className="required" aria-hidden>*</span>
              <select name="sectionId" required defaultValue={s?.sectionId ?? ""}>
                <option value="">—</option>{sections.map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name}</option>)}
              </select>
            </label>
            <label>{t("sugar.owner")}
              <select name="growerId" defaultValue={s?.growerId ?? ""} disabled={!!s?.currentCrop}>
                <option value="">{t("sugar.estateOwn")}</option>
                {growers.data?.filter((g) => g.isActive || g.id === s?.growerId).map((g) => <option key={g.id} value={g.id}>{g.code} · {g.name}</option>)}
              </select>
              {s?.currentCrop && <input type="hidden" name="growerId" value={s.growerId ?? ""} />}
            </label>
            <label>{t("sugar.grossArea")}<span className="required" aria-hidden>*</span><input type="number" name="grossHa" step="0.01" min="0.01" required defaultValue={s?.grossHa ?? ""} /></label>
            <label>{t("sugar.netArea")}<span className="required" aria-hidden>*</span><input type="number" name="netHa" step="0.01" min="0.01" required defaultValue={s?.netHa ?? ""} /></label>
            <label>{t("sugar.irrigation")}
              <select name="irrigation" defaultValue={s?.irrigation ?? "Furrow"}>{IRRIGATION.map((m) => <option key={m} value={m}>{t(`sugar.irrigations.${m}`)}</option>)}</select>
            </label>
            <label>{t("sugar.soil")}<input name="soilType" maxLength={60} defaultValue={s?.soilType ?? ""} placeholder="Vertisol" /></label>
            {canals.length ? (
              <label>{t("sugar.canal")}
                <select name="canalId" defaultValue={s?.canalId ?? ""}>
                  <option value="">—</option>{canals.map((c) => <option key={c.id} value={c.id}>{c.code} · {c.name} · {t(`sugar.canalLevels.${c.level}`)}</option>)}
                </select>
              </label>
            ) : <label>{t("sugar.canal")}<input name="canal" maxLength={60} defaultValue={s?.canal ?? ""} /></label>}
            <label>{t("sugar.village")}<input name="village" maxLength={140} defaultValue={s?.village ?? ""} /></label>
            <label>{t("sugar.latitude")}<input type="number" name="latitude" step="0.000001" min="-90" max="90" defaultValue={s?.latitude ?? ""} placeholder="8.5412" /></label>
            <label>{t("sugar.longitude")}<input type="number" name="longitude" step="0.000001" min="-180" max="180" defaultValue={s?.longitude ?? ""} placeholder="39.2687" /></label>
            <label>{t("sugar.supervisor")}<input name="supervisor" maxLength={140} defaultValue={s?.supervisor ?? ""} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={s?.remark ?? ""} /></label>
          </div>
          <p className="muted small">{t("sugar.netAreaHint")}</p>
        </section>
      </form>
    </DynamicPage>
  );
}

type Step = "plant" | "ratoon" | "finish" | "abandon" | "estimate";

/** A field and its crops: plant, finish the harvest, ratoon or abandon, and what each crop cost and gave. */
export function FieldDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/sugar/fields/$id" });
  const [step, setStep] = useState<Step | null>(null);
  const field = useQuery({ queryKey: ["sugar-field", id], queryFn: () => api<CaneFieldDto>(`/api/sugar/fields/${id}`) });
  const setup = useSugarSetup();
  const estate = useEstateSetup();
  const act = useMutation({
    mutationFn: ({ path, body }: { path: string; body?: object }) => post<CaneFieldDto>(`/api/sugar/fields/${id}/${path}`, body ?? {}),
    onSuccess: (f) => { queryClient.setQueryData(["sugar-field", id], f); invalidate(queryClient); setStep(null); },
  });
  if (field.isPending) return <PageLoading />;
  if (field.isError) return <MessageStrip tone="negative">{field.error.message}</MessageStrip>;
  const f = field.data;
  const date = (iso?: string | null) => (iso ? formatDate(iso, me.calendar, i18n.language === "am") : "—");
  const c = f.currentCrop;
  const latest = f.crops[0];
  const mayEdit = can(me, "sugar.fields.edit");
  const label = (crop: CropDto) => t(crop.cycle === 0 ? "sugar.plantCane" : "sugar.ratoonN", { n: crop.cycle });
  const run = (path: string) => (e: React.FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const v = fieldsOf(e.currentTarget);
    const body: Record<string, unknown> = {};
    for (const [k, value] of Object.entries(v)) body[k] = ["areaHa", "estimatedTch"].includes(k) ? num(value) : value ?? null;
    act.mutate({ path, body });
  };

  const procedureSelect = (plantCane: boolean) => {
    const choices = proceduresFor(estate.data?.procedures ?? [], plantCane);
    return choices.length > 0 && (
      <label>{t("sugar.planFrom")}
        <select name="procedureId" defaultValue={choices.length === 1 ? choices[0]?.id : ""}>
          <option value="">{t("sugar.noPlanChoice")}</option>{choices.map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name}</option>)}
        </select>
      </label>
    );
  };

  const stepForm = step && (
    <form className="card inline-step" onSubmit={run(step === "finish" ? "finish-harvest" : step)}>
      <h3>{t(`sugar.steps.${step}`)}</h3>
      <div className="form-columns">
        {step === "plant" && <>
          <label>{t("sugar.variety")}<span className="required" aria-hidden>*</span>
            <select name="varietyId" required defaultValue="">
              <option value="">—</option>{setup.data?.varieties.filter((v) => v.isActive).map((v) => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}
            </select>
          </label>
          <label>{t("sugar.plantedOn")}<span className="required" aria-hidden>*</span><DateField name="plantedOn" required defaultValue={todayIso()} /></label>
          <label>{t("sugar.cropArea")}<input type="number" name="areaHa" step="0.01" min="0.01" max={f.netHa} placeholder={String(f.netHa)} /></label>
          <label>{t("sugar.estTch")}<input type="number" name="estimatedTch" step="0.1" min="0" max="400" /></label>
          {procedureSelect(true)}
        </>}
        {step === "ratoon" && <>
          <label>{t("sugar.ratoonedOn")}<DateField name="startedOn" defaultValue={latest?.harvestEndedOn ?? todayIso()} /></label>
          <label>{t("sugar.estTch")}<input type="number" name="estimatedTch" step="0.1" min="0" max="400" placeholder={latest?.estimatedTch != null ? String(latest.estimatedTch) : ""} /></label>
          {procedureSelect(false)}
        </>}
        {step === "finish" && <label>{t("sugar.harvestEnded")}<span className="required" aria-hidden>*</span><DateField name="endedOn" required defaultValue={todayIso()} /></label>}
        {step === "abandon" && <>
          <label>{t("sugar.lostOn")}<span className="required" aria-hidden>*</span><DateField name="on" required defaultValue={todayIso()} /></label>
          <label className="wide">{t("sugar.lostReason")}<span className="required" aria-hidden>*</span><input name="reason" required maxLength={300} /></label>
        </>}
        {step === "estimate" && <label>{t("sugar.estTch")}<input type="number" name="estimatedTch" step="0.1" min="0" max="400" defaultValue={c?.estimatedTch ?? ""} /></label>}
      </div>
      {step === "finish" && <p className="muted small">{t("sugar.finishHint")}</p>}
      <div className="button-row">
        <button type="submit" disabled={act.isPending}>{t(`sugar.steps.${step}`)}</button>
        <button type="button" className="secondary" onClick={() => setStep(null)}>{t("common.cancel")}</button>
      </div>
    </form>
  );

  return (
    <ObjectPage
      breadcrumb={<Link to="/sugar/fields">{t("nav.caneFields")}</Link>}
      title={f.number}
      subtitle={`${f.sectionCode} · ${ha(f.netHa)}${c ? ` · ${label(c)} ${c.varietyCode}` : ""}`}
      status={!f.isActive ? <ObjectStatus tone="neutral">{t("sugar.fieldState.Inactive")}</ObjectStatus>
        : c ? <ObjectStatus tone={CROP_TONE[c.status]}>{t(`sugar.cropStatus.${c.status}`)}</ObjectStatus>
        : <ObjectStatus tone="critical">{t("sugar.fieldState.Fallow")}</ObjectStatus>}
      kpis={c ? [
        { label: t("sugar.age"), value: t("sugar.months", { n: plain(c.ageMonths, 1) }) },
        { label: t("sugar.caneTonnes"), value: tonnes(c.tonnes) },
        { label: t("sugar.tch"), value: plain(c.tch) },
        { label: t("sugar.costSoFar"), value: formatMoney(c.totalCost) },
      ] : []}
      quickActions={[
        { key: "job", label: t("sugar.newJobCard"), icon: ClipboardList, tone: "blue", hidden: !f.isActive || !can(me, "sugar.job-cards.create"),
          link: (className, content) => <Link to="/sugar/job-cards/new" search={{ field: id }} className={className}>{content}</Link> },
        { key: "weigh", label: t("sugar.weighCane"), icon: Scale, tone: "green", hidden: !c || !can(me, "sugar.weighbridge.create"),
          link: (className, content) => <Link to="/sugar/tickets/new" search={{ field: id }} className={className}>{content}</Link> },
        { key: "water", label: t("sugar.newIrrigation"), icon: Droplets, tone: "blue", hidden: !c || f.irrigation === "Rainfed" || !can(me, "sugar.irrigation.create"),
          link: (className, content) => <Link to="/sugar/irrigation/new" search={{ field: id }} className={className}>{content}</Link> },
        { key: "observe", label: t("sugar.newObservation"), icon: Eye, tone: "amber", hidden: !c || !can(me, "sugar.observations.edit"),
          link: (className, content) => <Link to="/sugar/observations/new" search={{ field: id }} className={className}>{content}</Link> },
        { key: "crops", label: t("sugar.crops"), icon: Sprout, tone: "purple", section: "crops" },
      ]}
      actions={mayEdit && <>
        {f.isActive && !c && <button onClick={() => setStep("plant")}>{t("sugar.steps.plant")}</button>}
        {f.isActive && !c && latest?.status === "Harvested" && <button onClick={() => setStep("ratoon")}>{t("sugar.steps.ratoon")}</button>}
        {c?.status === "Harvesting" && <button onClick={() => setStep("finish")}>{t("sugar.steps.finish")}</button>}
        <button className="secondary" onClick={() => void navigate({ to: "/sugar/fields/new", search: { edit: id } })}>{t("ui.edit")}</button>
        <More>
          {c && <button className="secondary" onClick={() => setStep("estimate")}>{t("sugar.steps.estimate")}</button>}
          {!c && latest?.status === "Harvested" && <button className="secondary" data-confirm={t("sugar.confirmReopen")}
            onClick={() => act.mutate({ path: "reopen-harvest" })}>{t("sugar.reopenHarvest")}</button>}
          {c && <button className="secondary danger" onClick={() => setStep("abandon")}>{t("sugar.steps.abandon")}</button>}
          <button className="secondary" onClick={() => act.mutate({ path: "active", body: { isActive: !f.isActive } })}>{t(f.isActive ? "sugar.deactivate" : "sugar.activate")}</button>
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        {stepForm}
      </>}
      sections={[
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("sugar.section"), value: f.sectionCode },
            { label: t("sugar.owner"), value: f.growerId ? <Link to="/sugar/growers/$id" params={{ id: f.growerId }}>{f.growerName}</Link> : t("sugar.estateOwn") },
            { label: t("sugar.grossArea"), value: ha(f.grossHa) },
            { label: t("sugar.netArea"), value: ha(f.netHa) },
            { label: t("sugar.irrigation"), value: t(`sugar.irrigations.${f.irrigation}`) },
            { label: t("sugar.soil"), value: f.soilType, hidden: !f.soilType },
            { label: t("sugar.canal"), value: f.canal, hidden: !f.canal },
            { label: t("sugar.village"), value: f.village, hidden: !f.village },
            { label: t("sugar.location"), value: f.latitude != null && f.longitude != null
              ? <a href={`https://www.openstreetmap.org/?mlat=${f.latitude}&mlon=${f.longitude}#map=15/${f.latitude}/${f.longitude}`} target="_blank" rel="noreferrer">{f.latitude}, {f.longitude}</a>
              : null, hidden: f.latitude == null },
            { label: t("sugar.supervisor"), value: f.supervisor, hidden: !f.supervisor },
            { label: t("fleet.remark"), value: f.remark, hidden: !f.remark },
          ]} />
        ) },
        ...(c ? [{ id: "crop", title: t("sugar.currentCrop"), content: (
          <Fields items={[
            { label: t("sugar.crop"), value: label(c) },
            { label: t("sugar.variety"), value: c.varietyCode },
            { label: c.cycle === 0 ? t("sugar.plantedOn") : t("sugar.ratoonedOn"), value: date(c.startedOn) },
            { label: t("sugar.cropArea"), value: ha(c.areaHa) },
            { label: t("sugar.estTch"), value: plain(c.estimatedTch), hidden: c.estimatedTch == null },
            { label: t("sugar.harvestStarted"), value: date(c.harvestStartedOn), hidden: !c.harvestStartedOn },
            { label: t("sugar.loads"), value: String(c.loads), hidden: !c.loads },
            { label: t("sugar.machineCost"), value: formatMoney(c.machineCost) },
            { label: t("sugar.fuelCost"), value: formatMoney(c.fuelCost) },
            { label: t("sugar.labourCost"), value: formatMoney(c.labourCost) },
            { label: t("sugar.materialCost"), value: formatMoney(c.materialCost) },
            { label: t("sugar.costPerHa"), value: c.costPerHa != null ? formatMoney(c.costPerHa) : "—" },
          ]} />
        ) }] : []),
        ...(c ? [{ id: "plan", title: t("sugar.cropPlan"), content: <CropPlanSection field={f} crop={c} /> }] : []),
        { id: "crops", title: t("sugar.crops"), content: f.crops.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("sugar.crop")}</th><th>{t("sugar.variety")}</th><th>{t("sugar.started")}</th><th>{t("sugar.harvestEnded")}</th><th className="num">{t("sugar.age")}</th>
              <th className="num">{t("sugar.caneTonnes")}</th><th className="num">{t("sugar.tch")}</th><th className="num">{t("sugar.tchm")}</th><th className="num">{t("sugar.costPerTonne")}</th>
              <th>{t("fields.status")}</th></tr></thead>
            <tbody>{f.crops.map((x) => (
              <tr key={x.id}>
                <td data-label={t("sugar.crop")}>{label(x)}</td>
                <td data-label={t("sugar.variety")}>{x.varietyCode}</td>
                <td data-label={t("sugar.started")}>{date(x.startedOn)}</td>
                <td data-label={t("sugar.harvestEnded")}>{x.status === "Abandoned" ? `${date(x.abandonedOn)} · ${x.abandonReason ?? ""}` : date(x.harvestEndedOn)}</td>
                <td data-label={t("sugar.age")} className="num">{plain(x.ageMonths, 1)}</td>
                <td data-label={t("sugar.caneTonnes")} className="num">{tonnes(x.tonnes)}</td>
                <td data-label={t("sugar.tch")} className="num">{plain(x.tch)}</td>
                <td data-label={t("sugar.tchm")} className="num">{plain(x.tchm)}</td>
                <td data-label={t("sugar.costPerTonne")} className="num">{x.costPerTonne != null ? formatMoney(x.costPerTonne) : "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={CROP_TONE[x.status]}>{t(`sugar.cropStatus.${x.status}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{t("sugar.noCrops")}</div> },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "CaneField"),
      ]}
    />
  );
}
