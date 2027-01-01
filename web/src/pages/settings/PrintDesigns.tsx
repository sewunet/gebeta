import { useEffect, useMemo, useState, type ChangeEvent, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, del, post, put } from "../../lib/api";
import { FIELD_NAMES, PRINT_KINDS, readDesign, STANDARD, type PartKind, type PrintDesignSettings, type PrintPart, type SavedDesign } from "../../lib/printDesign";
import { formatDate } from "../../lib/ethiopian";
import { rightsOn } from "../../lib/types";
import { confirmAction, DynamicPage, ListReport, MessageStrip, ObjectStatus, PageLoading } from "../../ui/fiori";
import { VoucherSheet, type VoucherModel } from "../vouchers/Vouchers";

const kindLabel = (t: (k: string) => string, kind: string) => (kind ? t(`pd.kinds.${kind}`) : t("pd.allDocuments"));

/** The company's print designs: which document each is for and which one is the default. */
export function PrintDesigns() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const may = rightsOn(me, "core.print-designs");
  const search = useSearch({ strict: false }) as { kind?: string };
  const queryClient = useQueryClient();
  const designs = useQuery({ queryKey: ["print-designs", company?.id, "all"], queryFn: () => api<SavedDesign[]>(`/api/print-designs?companyId=${company!.id}`), enabled: !!company });
  const refresh = () => queryClient.invalidateQueries({ queryKey: ["print-designs"] });
  const copy = useMutation({
    mutationFn: (d: SavedDesign) => post<SavedDesign>("/api/print-designs", { companyId: d.companyId, name: `${d.name} (${t("pd.copy")})`.slice(0, 120), documentKind: d.documentKind, isDefault: false, design: d.design }),
    onSuccess: refresh,
  });
  const remove = useMutation({ mutationFn: (id: string) => del(`/api/print-designs/${id}`), onSuccess: refresh });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const rows = designs.data ?? [];
  const error = [designs.error, copy.error, remove.error].find(Boolean);

  return (
    <ListReport title={t("nav.printDesigns")} tableTitle={t("nav.printDesigns")} count={rows.length}
      toolbar={may.create && <Link to="/settings/print-designs/$id" params={{ id: "new" }} search={search.kind ? { kind: search.kind } : {}} className="button">{t("pd.new")}</Link>}
      messages={<>
        <MessageStrip tone="information">{t("pd.explain")}</MessageStrip>
        {error && <MessageStrip tone="negative">{error.message}</MessageStrip>}
      </>}>
      {designs.isLoading ? <PageLoading /> : rows.length === 0 ? <p className="muted">{t("pd.none")}</p> : (
        <table className="table responsive">
          <thead><tr><th>{t("fields.name")}</th><th>{t("pd.document")}</th><th>{t("pd.style")}</th><th>{t("pd.changed")}</th><th /></tr></thead>
          <tbody>
            {rows.map((d) => (
              <tr key={d.id}>
                <td data-label={t("fields.name")}><Link to="/settings/print-designs/$id" params={{ id: d.id }}>{d.name}</Link>
                  {d.isDefault && <> <ObjectStatus tone="positive">{t("pd.default")}</ObjectStatus></>}</td>
                <td data-label={t("pd.document")}>{kindLabel(t, d.documentKind)}</td>
                <td data-label={t("pd.style")}>{t(`pd.styles.${readDesign(d.design).style}`)}</td>
                <td data-label={t("pd.changed")}>{d.modifiedAt ? formatDate(d.modifiedAt, "Both", i18n.language === "am") : ""}{d.modifiedBy ? ` · ${d.modifiedBy}` : ""}</td>
                <td className="row-actions">
                  {may.create && <button type="button" className="secondary" onClick={() => copy.mutate(d)}>{t("pd.copy")}</button>}
                  {may.delete && <button type="button" className="secondary danger" onClick={async () => {
                    if (await confirmAction(t("pd.confirmDelete", { name: d.name }), t("common.delete"))) remove.mutate(d.id);
                  }}>{t("common.delete")}</button>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </ListReport>
  );
}

/** A document to show in the preview: a purchase order with three lines, made up. */
function sample(t: (k: string) => string): VoucherModel {
  return {
    title: t("pd.sample.title"), subtitle: t("pd.sample.titleAm"), number: "PO-2019-00042", date: new Date().toISOString().slice(0, 10), status: "Submitted",
    party: { label: t("pd.sample.supplier"), name: "Adama Packaging PLC", tin: "0040000102" },
    fields: [{ label: t("pd.sample.required"), value: "Tir 4, 2019" }, { label: t("pd.sample.store"), value: "MAIN · Main store" }],
    items: [
      { code: "CARTON20", description: t("pd.sample.l1"), uom: "pcs", qty: 2000, rate: 38, amount: 76000 },
      { code: "FILM", description: t("pd.sample.l2"), uom: "kg", qty: 150, rate: 210, amount: 31500 },
      { code: "TAPE", description: t("pd.sample.l3"), uom: "roll", qty: 300, rate: 45, amount: 13500 },
    ],
    priced: true, lines: [], total: 121000, remark: t("pd.sample.remark"),
    signatures: [t("voucher.prepared"), t("voucher.approved"), t("pd.sample.accepted")],
  };
}

const LOGO_LIMIT = 250_000;

/** One design: the settings on the left, the page as it prints on the right, changing as the settings do (Odoo's document layout). */
export function PrintDesignEditor() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const { id } = useParams({ strict: false }) as { id: string };
  const search = useSearch({ strict: false }) as { kind?: string };
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const isNew = id === "new";
  const may = rightsOn(me, "core.print-designs");
  const canSave = isNew ? may.create : may.edit;
  const saved = useQuery({ queryKey: ["print-design", id], queryFn: () => api<SavedDesign>(`/api/print-designs/${id}`), enabled: !isNew });
  const [name, setName] = useState("");
  const [kind, setKind] = useState(search.kind && (PRINT_KINDS as readonly string[]).includes(search.kind) ? search.kind : "");
  const [isDefault, setIsDefault] = useState(true);
  const [d, setD] = useState<PrintDesignSettings>(STANDARD);
  const [logoError, setLogoError] = useState<string | null>(null);
  useEffect(() => {
    if (!saved.data) return;
    setName(saved.data.name); setKind(saved.data.documentKind); setIsDefault(saved.data.isDefault); setD(readDesign(saved.data.design));
  }, [saved.data]);
  const set = <K extends keyof PrintDesignSettings>(key: K, value: PrintDesignSettings[K]) => setD((x) => ({ ...x, [key]: value }));
  const setPart = (i: number, p: Partial<PrintPart>) => setD((x) => ({ ...x, parts: x.parts.map((q, j) => (j === i ? { ...q, ...p } : q)) }));
  const move = (i: number, by: number) => setD((x) => {
    const parts = [...x.parts]; const j = i + by;
    const a = parts[i], b = parts[j];
    if (j < 1 || !a || !b) return x; // the letterhead stays at the top
    parts[i] = b; parts[j] = a;
    return { ...x, parts };
  });
  const addText = () => setD((x) => ({ ...x, parts: [...x.parts.slice(0, -1), { id: `text-${Date.now().toString(36)}`, kind: "text" as PartKind, show: true, heading: "", text: "" }, ...x.parts.slice(-1)] }));
  const model = useMemo(() => sample(t), [t]);

  const saveIt = useMutation({
    mutationFn: () => {
      const body = { name, documentKind: kind, isDefault, design: JSON.stringify(d) };
      return isNew ? post<SavedDesign>("/api/print-designs", { companyId: company!.id, ...body }) : put<SavedDesign>(`/api/print-designs/${id}`, body);
    },
    onSuccess: (r) => {
      queryClient.invalidateQueries({ queryKey: ["print-designs"] });
      queryClient.setQueryData(["print-design", r.id], r);
      if (isNew) navigate({ to: "/settings/print-designs/$id", params: { id: r.id }, replace: true });
    },
  });
  const onLogo = (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    setLogoError(null);
    if (!file) return;
    if (!/^image\/(png|jpeg|svg\+xml|webp)$/.test(file.type)) { setLogoError(t("pd.logoType")); return; }
    const reader = new FileReader();
    reader.onload = () => {
      const url = String(reader.result);
      if (url.length > LOGO_LIMIT) { setLogoError(t("pd.logoSize")); return; }
      set("logo", url);
    };
    reader.readAsDataURL(file);
  };
  const onSubmit = (e: FormEvent) => { e.preventDefault(); saveIt.mutate(); };

  if (!company) return <p>{t("common.noCompany")}</p>;
  if (!isNew && saved.isLoading) return <PageLoading />;
  if (!isNew && saved.error) return <MessageStrip tone="negative">{saved.error.message}</MessageStrip>;

  const field = (label: string, control: React.ReactNode, hint?: string) => <label>{label}{control}{hint && <span className="hint">{hint}</span>}</label>;

  return (
    <DynamicPage title={isNew ? t("pd.new") : name || t("nav.printDesigns")}
      breadcrumb={<Link to="/settings/print-designs">{t("nav.printDesigns")}</Link>}
      footer={<>
        {canSave && <button type="submit" form="print-design">{t("common.save")}</button>}
        <Link to="/settings/print-designs" className="button secondary footer-cancel">{t("common.cancel")}</Link>
        {saveIt.error && <span className="error">{saveIt.error.message}</span>}
        {saveIt.isSuccess && <span className="muted">{t("pd.saved")}</span>}
      </>}>
      <div className="designer">
        <form id="print-design" onSubmit={onSubmit} className="designer-form">
          <fieldset disabled={!canSave}>
          <section className="object-section">
            <h2>{t("pd.document")}</h2>
            <div className="form-columns">
              {field(t("fields.name"), <input value={name} onChange={(e) => setName(e.target.value)} required maxLength={120} />)}
              {field(t("pd.document"), <select value={kind} onChange={(e) => setKind(e.target.value)}>
                <option value="">{t("pd.allDocuments")}</option>
                {PRINT_KINDS.map((k) => <option key={k} value={k}>{t(`pd.kinds.${k}`)}</option>)}
              </select>)}
              <label className="check"><input type="checkbox" checked={isDefault} onChange={(e) => setIsDefault(e.target.checked)} />{t("pd.makeDefault")}</label>
            </div>
          </section>

          <section className="object-section">
            <h2>{t("pd.look")}</h2>
            <div className="style-cards" role="radiogroup" aria-label={t("pd.style")}>
              {(["light", "boxed", "bold", "striped"] as const).map((s) => (
                <label key={s} className={`style-card ${d.style === s ? "on" : ""}`}>
                  <input type="radio" name="style" value={s} checked={d.style === s} onChange={() => set("style", s)} />
                  <span className={`style-thumb thumb-${s}`} aria-hidden><i /><i /><i /><i /></span>
                  {t(`pd.styles.${s}`)}
                </label>
              ))}
            </div>
            <div className="form-columns">
              {field(t("pd.font"), <select value={d.font} onChange={(e) => set("font", e.target.value as PrintDesignSettings["font"])}>
                {(["sans", "serif", "narrow"] as const).map((f) => <option key={f} value={f}>{t(`pd.fonts.${f}`)}</option>)}</select>)}
              {field(t("pd.size"), <input type="number" min={8} max={14} step={0.5} value={d.size} onChange={(e) => set("size", Number(e.target.value) || STANDARD.size)} />)}
              {field(t("pd.primary"), <input type="color" value={d.primary} onChange={(e) => set("primary", e.target.value)} />)}
              {field(t("pd.secondary"), <input type="color" value={d.secondary} onChange={(e) => set("secondary", e.target.value)} />)}
              {field(t("pd.paper"), <select value={d.paper} onChange={(e) => set("paper", e.target.value as PrintDesignSettings["paper"])}>
                {(["A4", "A5", "Letter"] as const).map((p) => <option key={p} value={p}>{p}</option>)}</select>)}
              {field(t("pd.margin"), <input type="number" min={5} max={30} value={d.margin} onChange={(e) => set("margin", Number(e.target.value) || STANDARD.margin)} />)}
              <label className="check"><input type="checkbox" checked={d.landscape} onChange={(e) => set("landscape", e.target.checked)} />{t("pd.landscape")}</label>
              {field(t("pd.titleAlign"), <select value={d.titleAlign} onChange={(e) => set("titleAlign", e.target.value as PrintDesignSettings["titleAlign"])}>
                <option value="left">{t("pd.left")}</option><option value="center">{t("pd.center")}</option></select>)}
              {field(t("pd.dates"), <select value={d.dates} onChange={(e) => set("dates", e.target.value as PrintDesignSettings["dates"])}>
                {(["both", "ethiopian", "gregorian"] as const).map((x) => <option key={x} value={x}>{t(`pd.dateStyles.${x}`)}</option>)}</select>)}
              <label className="check"><input type="checkbox" checked={d.amharicTitle} onChange={(e) => set("amharicTitle", e.target.checked)} />{t("pd.amharicTitle")}</label>
              <label className="check"><input type="checkbox" checked={d.watermark} onChange={(e) => set("watermark", e.target.checked)} />{t("pd.watermark")}</label>
            </div>
          </section>

          <section className="object-section">
            <h2>{t("pd.letterhead")}</h2>
            <div className="form-columns">
              <label>{t("pd.logo")}
                <span className="logo-pick">
                  {d.logo && <img src={d.logo} alt="" />}
                  <input type="file" accept="image/png,image/jpeg,image/svg+xml,image/webp" onChange={onLogo} aria-label={t("pd.logo")} />
                  {d.logo && <button type="button" className="link-button" onClick={() => set("logo", undefined)}>{t("pd.removeLogo")}</button>}
                </span>
              </label>
              {field(t("pd.logoPosition"), <select value={d.logoPosition} onChange={(e) => set("logoPosition", e.target.value as PrintDesignSettings["logoPosition"])}>
                <option value="left">{t("pd.left")}</option><option value="center">{t("pd.center")}</option><option value="right">{t("pd.right")}</option></select>)}
              {field(t("pd.logoHeight"), <input type="number" min={8} max={40} value={d.logoHeight} onChange={(e) => set("logoHeight", Number(e.target.value) || STANDARD.logoHeight)} />)}
              {field(t("pd.tagline"), <input value={d.tagline} maxLength={200} onChange={(e) => set("tagline", e.target.value)} />)}
            </div>
            {logoError && <MessageStrip tone="negative">{logoError}</MessageStrip>}
            <label className="wide">{t("pd.details")}<textarea rows={4} value={d.details} onChange={(e) => set("details", e.target.value)} /></label>
            <label className="wide">{t("pd.footer")}<textarea rows={2} value={d.footer} onChange={(e) => set("footer", e.target.value)} placeholder={t("pd.footerHint")} /></label>
            <label className="check"><input type="checkbox" checked={d.pageNumbers} onChange={(e) => set("pageNumbers", e.target.checked)} />{t("pd.pageNumbers")}</label>
            <p className="hint">{t("pd.fieldsHint")} {FIELD_NAMES.map((f) => <code key={f}>{`{${f}}`}</code>).reduce<React.ReactNode[]>((a, c, i) => (i ? [...a, " ", c] : [c]), [])}</p>
          </section>

          <section className="object-section">
            <h2>{t("pd.parts")}</h2>
            <p className="hint">{t("pd.partsHint")}</p>
            <ol className="part-list">
              {d.parts.map((p, i) => (
                <li key={p.id} className={p.show ? "" : "off"}>
                  <div className="part-row">
                    <label className="check"><input type="checkbox" checked={p.show} onChange={(e) => setPart(i, { show: e.target.checked })} />{t(`pd.partKinds.${p.kind}`)}</label>
                    {p.kind !== "letterhead" && <span className="part-moves">
                      <button type="button" className="secondary" disabled={i <= 1} onClick={() => move(i, -1)} aria-label={t("pd.up")}>↑</button>
                      <button type="button" className="secondary" disabled={i === d.parts.length - 1} onClick={() => move(i, 1)} aria-label={t("pd.down")}>↓</button>
                      {p.kind === "text" && <button type="button" className="secondary danger" onClick={() => setD((x) => ({ ...x, parts: x.parts.filter((_, j) => j !== i) }))}>{t("common.remove")}</button>}
                    </span>}
                  </div>
                  {(p.kind === "party" || p.kind === "lines" || p.kind === "words" || p.kind === "text") && (
                    <input className="part-heading" value={p.heading ?? ""} maxLength={120} placeholder={t("pd.headingPlaceholder")} aria-label={t("pd.heading")}
                      onChange={(e) => setPart(i, { heading: e.target.value })} />
                  )}
                  {p.kind === "text" && <textarea rows={3} value={p.text ?? ""} placeholder={t("pd.textPlaceholder")} aria-label={t("pd.text")} onChange={(e) => setPart(i, { text: e.target.value })} />}
                </li>
              ))}
            </ol>
            <button type="button" className="link-button" onClick={addText}>{t("pd.addText")}</button>
            <label className="wide">{t("pd.signatures")}<textarea rows={3} value={d.signatures} onChange={(e) => set("signatures", e.target.value)} placeholder={t("pd.signaturesHint")} /></label>
          </section>
          </fieldset>
          {!canSave && <MessageStrip tone="information">{t("pd.readOnly")}</MessageStrip>}
        </form>
        <aside className="designer-preview" aria-label={t("pd.preview")}>
          <div className="designer-preview-label">{t("pd.preview")} · {kindLabel(t, kind)}</div>
          <div className="paper-frame">
            <VoucherSheet model={model} settings={d} />
          </div>
        </aside>
      </div>
    </DynamicPage>
  );
}
