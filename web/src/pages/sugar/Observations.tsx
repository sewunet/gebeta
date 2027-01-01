import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { Trash2 } from "lucide-react";
import { useSession } from "../../app/context";
import { api, del, post, put } from "../../lib/api";
import { formatDate, todayIso } from "../../lib/ethiopian";
import { can } from "../../lib/types";
import { DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, useStepFlow, PageLoading } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { cropName, fieldsOf, ha, num, plain, tonnes, useCaneFields } from "./shared";
import { OBSERVATION_KINDS, useEstateSetup, type FieldObservationDto, type ObservationKind } from "./Estate";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["sugar-observations", "sugar-observation", "sugar-observation-report", "sugar-fields", "sugar-field"]) void queryClient.invalidateQueries({ queryKey: [key] });
};

/** The reading an observation gives, in a few words. */
function useSummary() {
  const { t } = useTranslation();
  return (o: FieldObservationDto) => {
    switch (o.kind) {
      case "YieldEstimate": return t("sugar.summary.yield", { tch: plain(o.tch), stalks: plain(o.stalksPerHa, 0) });
      case "Growth": return t("sugar.summary.growth", { height: plain(o.averageHeightCm, 1), stalks: plain(o.averageStalks, 1), n: o.pickets.length });
      case "Weather": return t("sugar.summary.weather", { rain: plain(o.rainfallMm, 1), max: plain(o.tempMaxC, 1), min: plain(o.tempMinC, 1) });
      case "SoilMoisture": return t("sugar.summary.moisture", { condition: o.moisture ? t(`sugar.moistures.${o.moisture}`) : "—", depth: plain(o.depthCm, 0) });
      case "Smut": return t("sugar.summary.smut", { whips: plain(o.whipsPerHa, 1), area: plain(o.areaInspectedHa) });
    }
  };
}

const monthsAgo = (n: number) => {
  const d = new Date();
  d.setMonth(d.getMonth() - n);
  return d.toISOString().slice(0, 10);
};

/** What the agronomists saw: yield samples, growth pickets, the weather, soil moisture and smut. */
export function ObservationList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const fields = useCaneFields();
  const summary = useSummary();
  const [kind, setKind] = useState("");
  const [fieldId, setFieldId] = useState("");
  const [from, setFrom] = useState(monthsAgo(3));
  const list = useQuery({
    queryKey: ["sugar-observations", company?.id, kind, fieldId, from],
    queryFn: () => api<FieldObservationDto[]>(`/api/sugar/observations?companyId=${company!.id}${kind ? `&kind=${kind}` : ""}${fieldId ? `&fieldId=${fieldId}` : ""}${from ? `&from=${from}` : ""}`),
    enabled: !!company,
  });
  const rows = list.data ?? [];
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.observations")}
      filters={
        <FilterBar>
          <FilterField label={t("fleet.kind")}>
            <select value={kind} onChange={(e) => setKind(e.target.value)}>
              <option value="">{t("ui.all")}</option>{OBSERVATION_KINDS.map((k) => <option key={k} value={k}>{t(`sugar.observationKinds.${k}`)}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("sugar.field")}>
            <select value={fieldId} onChange={(e) => setFieldId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{fields.data?.map((f) => <option key={f.id} value={f.id}>{f.number} · {f.sectionCode}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
        </FilterBar>
      }
      tableTitle={t("nav.observations")}
      count={rows.length}
      toolbar={<>
        <Link to="/sugar/observation-report" className="button secondary">{t("nav.observationReport")}</Link>
        {can(me, "sugar.observations.edit") && <button onClick={() => void navigate({ to: "/sugar/observations/new" })}>{t("sugar.newObservation")}</button>}
      </>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fleet.date")}</th><th>{t("fleet.kind")}</th><th>{t("sugar.where")}</th><th>{t("sugar.crop")}</th><th>{t("sugar.reading")}</th><th>{t("sugar.observedBy")}</th></tr></thead>
          <tbody>{rows.map((o) => (
            <tr key={o.id} className="navigable" onClick={() => void navigate({ to: "/sugar/observations/$id", params: { id: o.id } })}>
              <td data-label={t("fleet.date")}><Link to="/sugar/observations/$id" params={{ id: o.id }} className="row-link" onClick={(e) => e.stopPropagation()}>{formatDate(o.date, me.calendar, am)}</Link></td>
              <td data-label={t("fleet.kind")}><ObjectStatus tone="information">{t(`sugar.observationKinds.${o.kind}`)}</ObjectStatus></td>
              <td data-label={t("sugar.where")} className="mono">{o.fieldNumber ?? o.stationCode ?? "—"}</td>
              <td data-label={t("sugar.crop")}>{o.cropLabel ? `${cropName(t, o.cropLabel)} · ${t("sugar.months", { n: plain(o.cropAgeMonths, 1) })}` : "—"}</td>
              <td data-label={t("sugar.reading")}>{summary(o)}</td>
              <td data-label={t("sugar.observedBy")}>{o.observedBy ?? ""}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

type Picket = { key: number; number: string; heightCm: string; stalks: string };
let nextKey = 1;

/** An observation: new (of a kind, at a field or station), or one corrected (?edit=id). */
export function ObservationForm() {
  const { t } = useTranslation();
  const flow = useStepFlow("observation-form");
  const { company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/sugar/observations/new" });
  const source = useQuery({ queryKey: ["sugar-observation", search.edit], queryFn: () => api<FieldObservationDto>(`/api/sugar/observations/${search.edit}`), enabled: !!search.edit });
  const fields = useCaneFields();
  const estate = useEstateSetup();
  const s = source.data;
  const [kind, setKind] = useState<ObservationKind | null>(null);
  const [pickets, setPickets] = useState<Picket[] | null>(null);
  const [sample, setSample] = useState<Record<string, string>>({});
  const save = useMutation({
    mutationFn: (body: object) => (search.edit ? put<FieldObservationDto>(`/api/sugar/observations/${search.edit}`, body) : post<FieldObservationDto>("/api/sugar/observations", body)),
    onSuccess: (o) => { invalidate(queryClient); void navigate({ to: "/sugar/observations/$id", params: { id: o.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (search.edit && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  if (fields.isPending || estate.isPending) return <PageLoading />;
  const k: ObservationKind = kind ?? s?.kind ?? (search.kind as ObservationKind | undefined) ?? "YieldEstimate";
  const rows = pickets ?? (s?.pickets.length ? s.pickets : [1, 2, 3, 4, 5].map((n) => ({ number: n, heightCm: 0, stalks: null })))
    .map((p) => ({ key: nextKey++, number: String(p.number), heightCm: p.heightCm ? String(p.heightCm) : "", stalks: p.stalks != null ? String(p.stalks) : "" }));
  const setP = (key: number, change: Partial<Picket>) => setPickets(rows.map((p) => (p.key === key ? { ...p, ...change } : p)));
  const value = (name: string, fallback: number | null | undefined) => sample[name] ?? (fallback != null ? String(fallback) : "");
  const setV = (name: string) => (e: React.ChangeEvent<HTMLInputElement>) => setSample({ ...sample, [name]: e.target.value });
  const m2 = (Number(value("rowSpacingM", s?.rowSpacingM ?? 1.45)) || 0) * (Number(value("sampleLengthM", s?.sampleLengthM ?? 10)) || 0) * (Number(value("rows", s?.sampleRows ?? 3)) || 0);
  const tch = m2 ? (Number(value("stalkCount", s?.stalkCount)) || 0) * (Number(value("stalkWeightKg", s?.stalkWeightKg)) || 0) / m2 * 10 : 0;

  const submit = () => {
    const form = document.getElementById("observation-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    const n = (name: string) => num(f[name]);
    save.mutate({
      companyId: company.id, kind: k, date: f.date, fieldId: f.fieldId ?? null, stationId: f.stationId ?? null, observedBy: f.observedBy ?? null, remark: f.remark ?? null,
      updateCropEstimate: f.updateCropEstimate === "on",
      yield: k === "YieldEstimate" ? { rowSpacingM: n("rowSpacingM"), sampleLengthM: n("sampleLengthM"), rows: n("rows"), stalkCount: n("stalkCount"), stalkWeightKg: n("stalkWeightKg") } : null,
      growth: k === "Growth" ? { standardHeightCm: n("standardHeightCm"),
        pickets: rows.filter((p) => p.heightCm).map((p) => ({ number: Number(p.number), heightCm: Number(p.heightCm), stalks: p.stalks === "" ? null : Number(p.stalks) })) } : null,
      weather: k === "Weather" ? { rainfallMm: n("rainfallMm"), tempMaxC: n("tempMaxC"), tempMinC: n("tempMinC"), humidityPercent: n("humidityPercent"), evaporationMm: n("evaporationMm"),
        windKmh: n("windKmh") } : null,
      moisture: k === "SoilMoisture" ? { depthCm: n("depthCm"), condition: f.condition, moisturePercent: n("moisturePercent") } : null,
      smut: k === "Smut" ? { areaInspectedHa: n("areaInspectedHa"), stoolsUprooted: n("stoolsUprooted"), whipsUprooted: n("whipsUprooted"), labourers: n("labourers") } : null,
    });
  };
  const back = () => void (s ? navigate({ to: "/sugar/observations/$id", params: { id: s.id } }) : navigate({ to: "/sugar/observations" }));
  const atField = k !== "Weather";
  const growing = fields.data?.filter((f) => f.isActive && (k === "SoilMoisture" || !!f.currentCrop) || f.id === s?.fieldId) ?? [];

  return (
    <DynamicPage
      title={s ? t("sugar.editObservation") : t("sugar.newObservation")}
      breadcrumb={<Link to="/sugar/observations">{t("nav.observations")}</Link>}
      footer={flow.footer({ onCancel: back, before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <><button onClick={submit} disabled={save.isPending}>{t("common.save")}</button></> })}
    >
      {flow.stepper}
      <form id="observation-form" onSubmit={(e) => { e.preventDefault(); submit(); }} key={`${s?.id ?? "new"}-${k}`}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("fleet.kind")}<span className="required" aria-hidden>*</span>
              <select value={k} disabled={!!s} onChange={(e) => setKind(e.target.value as ObservationKind)}>
                {OBSERVATION_KINDS.map((x) => <option key={x} value={x}>{t(`sugar.observationKinds.${x}`)}</option>)}
              </select>
            </label>
            <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={s?.date ?? todayIso()} /></label>
            {atField ? (
              <label>{t("sugar.field")}<span className="required" aria-hidden>*</span>
                <select name="fieldId" required defaultValue={s?.fieldId ?? search.field ?? ""}>
                  <option value="">—</option>{growing.map((f) => <option key={f.id} value={f.id}>{f.number} · {f.sectionCode}{f.currentCrop ? ` · ${f.currentCrop.varietyCode}` : ""}</option>)}
                </select>
              </label>
            ) : (
              <label>{t("sugar.station")}
                <select name="stationId" defaultValue={s?.stationId ?? estate.data?.stations.find((x) => x.isActive)?.id ?? ""}>
                  <option value="">—</option>{estate.data?.stations.filter((x) => x.isActive || x.id === s?.stationId).map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name}</option>)}
                </select>
              </label>
            )}
            <label>{t("sugar.observedBy")}<input name="observedBy" maxLength={140} defaultValue={s?.observedBy ?? ""} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={s?.remark ?? ""} /></label>
          </div>
        </section>
        <section className="object-section">
          <h2>{t(`sugar.observationKinds.${k}`)}</h2>
          {k === "YieldEstimate" && <>
            <div className="form-columns">
              <label>{t("sugar.rowSpacing")}<span className="required" aria-hidden>*</span><input type="number" name="rowSpacingM" step="0.01" min="0.5" max="3" required value={value("rowSpacingM", s?.rowSpacingM ?? 1.45)} onChange={setV("rowSpacingM")} /></label>
              <label>{t("sugar.sampleLength")}<span className="required" aria-hidden>*</span><input type="number" name="sampleLengthM" step="0.1" min="1" max="100" required value={value("sampleLengthM", s?.sampleLengthM ?? 10)} onChange={setV("sampleLengthM")} /></label>
              <label>{t("sugar.sampleRows")}<span className="required" aria-hidden>*</span><input type="number" name="rows" step="1" min="1" max="20" required value={value("rows", s?.sampleRows ?? 3)} onChange={setV("rows")} /></label>
              <label>{t("sugar.stalkCount")}<span className="required" aria-hidden>*</span><input type="number" name="stalkCount" step="1" min="1" required value={value("stalkCount", s?.stalkCount)} onChange={setV("stalkCount")} /></label>
              <label>{t("sugar.stalkWeight")}<span className="required" aria-hidden>*</span><input type="number" name="stalkWeightKg" step="0.001" min="0.01" max="10" required value={value("stalkWeightKg", s?.stalkWeightKg)} onChange={setV("stalkWeightKg")} /></label>
              <label>{t("sugar.tch")}<output className="field-value strong">{plain(tch)}</output></label>
            </div>
            <label className="check"><input type="checkbox" name="updateCropEstimate" defaultChecked={!s} /> {t("sugar.updateCropEstimate")}</label>
            <p className="muted small">{t("sugar.yieldSampleHint")}</p>
          </>}
          {k === "Growth" && <>
            <table className="table lines">
              <thead><tr><th className="num">{t("sugar.picket")}</th><th className="num">{t("sugar.heightCm")}</th><th className="num">{t("sugar.stalksPerM")}</th><th /></tr></thead>
              <tbody>{rows.map((p) => (
                <tr key={p.key}>
                  <td className="num"><input type="number" min="1" step="1" value={p.number} onChange={(e) => setP(p.key, { number: e.target.value })} aria-label={t("sugar.picket")} /></td>
                  <td className="num"><input type="number" min="1" max="800" step="0.1" value={p.heightCm} onChange={(e) => setP(p.key, { heightCm: e.target.value })} aria-label={t("sugar.heightCm")} /></td>
                  <td className="num"><input type="number" min="0" step="1" value={p.stalks} onChange={(e) => setP(p.key, { stalks: e.target.value })} aria-label={t("sugar.stalksPerM")} /></td>
                  <td><button type="button" className="icon-button" onClick={() => setPickets(rows.filter((x) => x.key !== p.key))} aria-label={t("ui.remove")}><Trash2 size={16} /></button></td>
                </tr>
              ))}</tbody>
            </table>
            <button type="button" className="secondary" onClick={() => setPickets([...rows, { key: nextKey++, number: String(rows.length + 1), heightCm: "", stalks: "" }])}>{t("sugar.addPicket")}</button>
            <div className="form-columns"><label>{t("sugar.standardHeight")}<input type="number" name="standardHeightCm" step="0.1" min="0" defaultValue={s?.standardHeightCm ?? ""} /></label></div>
          </>}
          {k === "Weather" && <div className="form-columns">
            <label>{t("sugar.rainfall")}<input type="number" name="rainfallMm" step="0.1" min="0" max="500" defaultValue={s?.rainfallMm ?? ""} /></label>
            <label>{t("sugar.tempMax")}<input type="number" name="tempMaxC" step="0.1" min="-10" max="60" defaultValue={s?.tempMaxC ?? ""} /></label>
            <label>{t("sugar.tempMin")}<input type="number" name="tempMinC" step="0.1" min="-10" max="60" defaultValue={s?.tempMinC ?? ""} /></label>
            <label>{t("sugar.humidity")}<input type="number" name="humidityPercent" step="0.1" min="0" max="100" defaultValue={s?.humidityPercent ?? ""} /></label>
            <label>{t("sugar.evaporation")}<input type="number" name="evaporationMm" step="0.1" min="0" max="50" defaultValue={s?.evaporationMm ?? ""} /></label>
            <label>{t("sugar.wind")}<input type="number" name="windKmh" step="0.1" min="0" max="300" defaultValue={s?.windKmh ?? ""} /></label>
          </div>}
          {k === "SoilMoisture" && <div className="form-columns">
            <label>{t("sugar.depthCm")}<span className="required" aria-hidden>*</span><input type="number" name="depthCm" step="1" min="1" max="300" required defaultValue={s?.depthCm ?? 30} /></label>
            <label>{t("sugar.condition")}<select name="condition" defaultValue={s?.moisture ?? "Moist"}>{(["Dry", "Moist", "Wet"] as const).map((c) => <option key={c} value={c}>{t(`sugar.moistures.${c}`)}</option>)}</select></label>
            <label>{t("sugar.moisturePct")}<input type="number" name="moisturePercent" step="0.1" min="0" max="100" defaultValue={s?.moisturePercent ?? ""} /></label>
          </div>}
          {k === "Smut" && <div className="form-columns">
            <label>{t("sugar.areaInspected")}<span className="required" aria-hidden>*</span><input type="number" name="areaInspectedHa" step="0.01" min="0.01" required defaultValue={s?.areaInspectedHa ?? ""} /></label>
            <label>{t("sugar.stoolsUprooted")}<input type="number" name="stoolsUprooted" step="1" min="0" defaultValue={s?.stoolsUprooted ?? 0} /></label>
            <label>{t("sugar.whipsUprooted")}<span className="required" aria-hidden>*</span><input type="number" name="whipsUprooted" step="1" min="0" required defaultValue={s?.whipsUprooted ?? ""} /></label>
            <label>{t("sugar.labourers")}<input type="number" name="labourers" step="1" min="0" defaultValue={s?.labourers ?? ""} /></label>
          </div>}
        </section>
      </form>
    </DynamicPage>
  );
}

/** An observation and its reading. */
export function ObservationDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/sugar/observations/$id" });
  const summary = useSummary();
  const record = useQuery({ queryKey: ["sugar-observation", id], queryFn: () => api<FieldObservationDto>(`/api/sugar/observations/${id}`) });
  const remove = useMutation({ mutationFn: () => del(`/api/sugar/observations/${id}`),
    onSuccess: () => void navigate({ to: "/sugar/observations" }).then(() => invalidate(queryClient)) });
  if (record.isPending) return <PageLoading />;
  if (record.isError) return <MessageStrip tone="negative">{record.error.message}</MessageStrip>;
  const o = record.data;
  const mayEdit = can(me, "sugar.observations.edit");
  const items = (pairs: [string, string | null | undefined][]) => pairs.map(([label, value]) => ({ label, value: value ?? "—" }));

  return (
    <ObjectPage
      breadcrumb={<Link to="/sugar/observations">{t("nav.observations")}</Link>}
      title={t(`sugar.observationKinds.${o.kind}`)}
      subtitle={`${o.fieldNumber ?? o.stationCode ?? ""} · ${formatDate(o.date, me.calendar, i18n.language === "am")}`}
      status={<ObjectStatus tone="information">{summary(o)}</ObjectStatus>}
      actions={mayEdit && <>
        <button className="secondary" onClick={() => void navigate({ to: "/sugar/observations/new", search: { edit: id } })}>{t("ui.edit")}</button>
        <More><button className="secondary danger" data-confirm={t("sugar.confirmDeleteObservation")} onClick={() => remove.mutate()} disabled={remove.isPending}>{t("sugar.deleteObservation")}</button></More>
      </>}
      messages={remove.isError && <MessageStrip tone="negative">{remove.error.message}</MessageStrip>}
      sections={[
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("sugar.field"), value: o.fieldId ? <Link to="/sugar/fields/$id" params={{ id: o.fieldId }}>{o.fieldNumber}</Link> : "—", hidden: !o.fieldId },
            { label: t("sugar.station"), value: o.stationCode, hidden: !o.stationCode },
            { label: t("sugar.crop"), value: o.cropLabel ? `${cropName(t, o.cropLabel)} · ${t("sugar.months", { n: plain(o.cropAgeMonths, 1) })}` : null, hidden: !o.cropLabel },
            { label: t("sugar.observedBy"), value: o.observedBy, hidden: !o.observedBy },
            { label: t("fleet.remark"), value: o.remark, hidden: !o.remark },
          ]} />
        ) },
        { id: "reading", title: t("sugar.reading"), content: (
          <>
            {o.kind === "YieldEstimate" && <Fields items={items([
              [t("sugar.rowSpacing"), `${plain(o.rowSpacingM)} m`], [t("sugar.sampleLength"), `${plain(o.sampleLengthM)} m`], [t("sugar.sampleRows"), String(o.sampleRows ?? "")],
              [t("sugar.stalkCount"), String(o.stalkCount ?? "")], [t("sugar.stalkWeight"), `${plain(o.stalkWeightKg, 3)} kg`], [t("sugar.tch"), plain(o.tch)],
              [t("sugar.stalksPerHa"), plain(o.stalksPerHa, 0)]])} />}
            {o.kind === "Growth" && <>
              <Fields items={items([[t("sugar.averageHeight"), `${plain(o.averageHeightCm, 1)} cm`], [t("sugar.averageStalks"), plain(o.averageStalks, 1)],
                [t("sugar.standardHeight"), o.standardHeightCm != null ? `${plain(o.standardHeightCm, 1)} cm` : null]])} />
              <table className="table"><thead><tr><th className="num">{t("sugar.picket")}</th><th className="num">{t("sugar.heightCm")}</th><th className="num">{t("sugar.stalksPerM")}</th></tr></thead>
                <tbody>{o.pickets.map((p) => <tr key={p.number}><td className="num">{p.number}</td><td className="num">{plain(p.heightCm, 1)}</td><td className="num">{p.stalks ?? "—"}</td></tr>)}</tbody></table>
            </>}
            {o.kind === "Weather" && <Fields items={items([[t("sugar.rainfall"), plain(o.rainfallMm, 1)], [t("sugar.tempMax"), plain(o.tempMaxC, 1)], [t("sugar.tempMin"), plain(o.tempMinC, 1)],
              [t("sugar.humidity"), plain(o.humidityPercent, 1)], [t("sugar.evaporation"), plain(o.evaporationMm, 1)], [t("sugar.wind"), plain(o.windKmh, 1)]])} />}
            {o.kind === "SoilMoisture" && <Fields items={items([[t("sugar.depthCm"), plain(o.depthCm, 0)], [t("sugar.condition"), o.moisture ? t(`sugar.moistures.${o.moisture}`) : null],
              [t("sugar.moisturePct"), plain(o.moisturePercent, 1)]])} />}
            {o.kind === "Smut" && <Fields items={items([[t("sugar.areaInspected"), ha(o.areaInspectedHa)], [t("sugar.stoolsUprooted"), String(o.stoolsUprooted ?? 0)],
              [t("sugar.whipsUprooted"), String(o.whipsUprooted ?? 0)], [t("sugar.whipsPerHa"), plain(o.whipsPerHa, 1)], [t("sugar.labourers"), o.labourers != null ? String(o.labourers) : null]])} />}
          </>
        ) },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "FieldObservation"),
      ]}
    />
  );
}

type ObservationReportDto = {
  from: string; to: string;
  weatherMonths: { month: string; station: string; readings: number; rainfallMm: number; rainDays: number; avgTempMaxC?: number | null; avgTempMinC?: number | null;
    avgHumidityPercent?: number | null; evaporationMm: number }[];
  rainDays: { date: string; station: string; rainfallMm: number }[];
  growth: { fieldId: string; fieldNumber: string; cropId: string; cropLabel: string; varietyCode: string; date: string; ageMonths: number; averageHeightCm?: number | null;
    averageStalks?: number | null; standardHeightCm?: number | null }[];
  yield: { fieldId: string; fieldNumber: string; cropId: string; cropLabel: string; areaHa: number; lastDate: string; samples: number; tch: number; estimatedTonnes: number;
    cropEstimatedTch?: number | null }[];
  smut: { fieldId: string; fieldNumber: string; cropLabel?: string | null; date: string; areaInspectedHa: number; stoolsUprooted: number; whipsUprooted: number; whipsPerHa?: number | null }[];
  moisture: { fieldId: string; fieldNumber: string; date: string; depthCm: number; condition: string; moisturePercent?: number | null; lastIrrigated?: string | null }[];
};

/** The observations of a period: monthly weather by station, cane growth by age, yield estimates and the tonnes to come, smut and soil moisture. */
export function ObservationReport() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const [from, setFrom] = useState(monthsAgo(12));
  const [to, setTo] = useState(todayIso());
  const report = useQuery({
    queryKey: ["sugar-observation-report", company?.id, from, to],
    queryFn: () => api<ObservationReportDto>(`/api/sugar/reports/observations?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && !!from && !!to,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const r = report.data;
  const date = (iso?: string | null) => (iso ? formatDate(iso, me.calendar, i18n.language === "am") : "—");
  const wettest = Math.max(1, ...(r?.weatherMonths.map((m) => m.rainfallMm) ?? [1]));
  const expected = r?.yield.reduce((a, y) => a + y.estimatedTonnes, 0) ?? 0;

  return (
    <DynamicPage title={t("nav.observationReport")}>
      <FilterBar>
        <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
        <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
      </FilterBar>
      {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
      {r && <>
        <section className="card">
          <h2>{t("sugar.weatherByMonth")}</h2>
          {r.weatherMonths.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("sugar.month")}</th><th>{t("sugar.station")}</th><th className="num">{t("sugar.rainfall")}</th><th className="num">{t("sugar.rainDays")}</th>
                <th className="num">{t("sugar.tempMax")}</th><th className="num">{t("sugar.tempMin")}</th><th className="num">{t("sugar.humidity")}</th><th className="num">{t("sugar.evaporation")}</th>
                <th style={{ width: "22%" }} /></tr></thead>
              <tbody>{r.weatherMonths.map((m) => (
                <tr key={`${m.month}-${m.station}`}><td data-label={t("sugar.month")}>{m.month}</td><td data-label={t("sugar.station")}>{m.station}</td>
                  <td data-label={t("sugar.rainfall")} className="num">{plain(m.rainfallMm, 1)}</td><td data-label={t("sugar.rainDays")} className="num">{m.rainDays}</td>
                  <td data-label={t("sugar.tempMax")} className="num">{plain(m.avgTempMaxC, 1)}</td><td data-label={t("sugar.tempMin")} className="num">{plain(m.avgTempMinC, 1)}</td>
                  <td data-label={t("sugar.humidity")} className="num">{plain(m.avgHumidityPercent, 1)}</td><td data-label={t("sugar.evaporation")} className="num">{plain(m.evaporationMm, 1)}</td>
                  <td><div className="bar"><span style={{ width: `${m.rainfallMm / wettest * 100}%` }} /></div></td></tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("sugar.noWeather")}</div>}
        </section>
        <section className="card">
          <h2>{t("sugar.yieldEstimates")}</h2>
          {r.yield.length ? <>
            <p className="strong">{t("sugar.expectedCane", { tonnes: tonnes(expected) })}</p>
            <table className="table responsive">
              <thead><tr><th>{t("sugar.field")}</th><th>{t("sugar.crop")}</th><th className="num">{t("sugar.area")}</th><th className="num">{t("sugar.samples")}</th><th className="num">{t("sugar.tch")}</th>
                <th className="num">{t("sugar.cropEstimate")}</th><th className="num">{t("sugar.expected")}</th><th>{t("sugar.lastSampled")}</th></tr></thead>
              <tbody>{r.yield.map((y) => (
                <tr key={y.cropId}><td data-label={t("sugar.field")}><Link to="/sugar/fields/$id" params={{ id: y.fieldId }} className="mono">{y.fieldNumber}</Link></td>
                  <td data-label={t("sugar.crop")}>{cropName(t, y.cropLabel)}</td><td data-label={t("sugar.area")} className="num">{ha(y.areaHa)}</td>
                  <td data-label={t("sugar.samples")} className="num">{y.samples}</td><td data-label={t("sugar.tch")} className="num">{plain(y.tch)}</td>
                  <td data-label={t("sugar.cropEstimate")} className="num">{plain(y.cropEstimatedTch)}</td><td data-label={t("sugar.expected")} className="num">{tonnes(y.estimatedTonnes)}</td>
                  <td data-label={t("sugar.lastSampled")}>{date(y.lastDate)}</td></tr>
              ))}</tbody>
            </table>
          </> : <div className="empty">{t("common.empty")}</div>}
        </section>
        <section className="card">
          <h2>{t("sugar.growthByAge")}</h2>
          {r.growth.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("sugar.field")}</th><th>{t("sugar.crop")}</th><th>{t("fleet.date")}</th><th className="num">{t("sugar.age")}</th><th className="num">{t("sugar.averageHeight")}</th>
                <th className="num">{t("sugar.standardHeight")}</th><th className="num">{t("sugar.averageStalks")}</th></tr></thead>
              <tbody>{r.growth.map((g, i) => (
                <tr key={i}><td data-label={t("sugar.field")} className="mono">{g.fieldNumber}</td><td data-label={t("sugar.crop")}>{cropName(t, g.cropLabel)} · {g.varietyCode}</td>
                  <td data-label={t("fleet.date")}>{date(g.date)}</td><td data-label={t("sugar.age")} className="num">{plain(g.ageMonths, 1)}</td>
                  <td data-label={t("sugar.averageHeight")} className={`num${g.standardHeightCm != null && g.averageHeightCm != null && g.averageHeightCm < g.standardHeightCm * 0.9 ? " error" : ""}`}>{plain(g.averageHeightCm, 1)}</td>
                  <td data-label={t("sugar.standardHeight")} className="num">{plain(g.standardHeightCm, 1)}</td><td data-label={t("sugar.averageStalks")} className="num">{plain(g.averageStalks, 1)}</td></tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("common.empty")}</div>}
        </section>
        <div className="two-columns">
          <section className="card">
            <h2>{t("sugar.observationKinds.Smut")}</h2>
            {r.smut.length ? (
              <table className="table">
                <thead><tr><th>{t("sugar.field")}</th><th>{t("fleet.date")}</th><th className="num">{t("sugar.areaInspected")}</th><th className="num">{t("sugar.whipsPerHa")}</th></tr></thead>
                <tbody>{r.smut.map((x, i) => <tr key={i}><td className="mono">{x.fieldNumber}</td><td>{date(x.date)}</td><td className="num">{ha(x.areaInspectedHa)}</td><td className="num">{plain(x.whipsPerHa, 1)}</td></tr>)}</tbody>
              </table>
            ) : <div className="empty">{t("common.empty")}</div>}
          </section>
          <section className="card">
            <h2>{t("sugar.observationKinds.SoilMoisture")}</h2>
            {r.moisture.length ? (
              <table className="table">
                <thead><tr><th>{t("sugar.field")}</th><th>{t("fleet.date")}</th><th>{t("sugar.condition")}</th><th>{t("sugar.lastIrrigated")}</th></tr></thead>
                <tbody>{r.moisture.map((x, i) => <tr key={i}><td className="mono">{x.fieldNumber}</td><td>{date(x.date)}</td>
                  <td>{t(`sugar.moistures.${x.condition}`)} · {plain(x.depthCm, 0)} cm{x.moisturePercent != null && ` · ${plain(x.moisturePercent, 1)} %`}</td><td>{date(x.lastIrrigated)}</td></tr>)}</tbody>
              </table>
            ) : <div className="empty">{t("common.empty")}</div>}
          </section>
        </div>
        {r.rainDays.length > 0 && (
          <section className="card">
            <h2>{t("sugar.rainDaysList")}</h2>
            <p className="rain-days">{r.rainDays.map((d, i) => <span key={i} className="field-chip tone-information">{date(d.date)} · {d.station} · {plain(d.rainfallMm, 1)} mm</span>)}</p>
          </section>
        )}
      </>}
    </DynamicPage>
  );
}
