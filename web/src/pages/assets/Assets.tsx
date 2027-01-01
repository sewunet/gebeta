import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formSource, submitOrKeepDraft, type FormMode, documentSteps } from "../../lib/lifecycle";
import { AmendmentNotes, AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { formatAmount, formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { can, rightsOn, type AssetCategoryDto, type AssetDto, type AssetLoanDto, type AssetMovementsDto, type AssetRegisterDto, type CompanyDto, type DepreciationRunDto } from "../../lib/types";
import { Dialog, DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, type Tone, useStepFlow, PageLoading } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { Paged } from "../../ui/Paged";

const TONE: Record<AssetDto["state"], Tone> = { Draft: "critical", InUse: "information", FullyDepreciated: "positive", Disposed: "neutral", Cancelled: "negative" };
const METHODS = ["StraightLine", "DecliningBalance"] as const;
const TAX_CLASSES = ["BuildingsAndStructures", "Intangible", "ComputersAndSoftware", "OtherBusinessAssets", "NotDepreciable"] as const;

function useCategories() {
  const { company } = useSession();
  return useQuery({
    queryKey: ["asset-categories", company?.id],
    queryFn: () => api<AssetCategoryDto[]>(`/api/assets/categories?companyId=${company!.id}`),
    enabled: !!company,
  });
}

function useAssets() {
  const { company } = useSession();
  return useQuery({
    queryKey: ["assets", company?.id],
    queryFn: () => api<AssetDto[]>(`/api/assets/assets?companyId=${company!.id}`),
    enabled: !!company,
  });
}

/** The asset register: every asset with its cost, depreciation and book value, and the totals by category. */
export function AssetList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [state, setState] = useState("held");
  const [search, setSearch] = useState("");
  const assets = useAssets();
  const register = useQuery({
    queryKey: ["assets", "register", company?.id],
    queryFn: () => api<AssetRegisterDto>(`/api/assets/register?companyId=${company!.id}`),
    enabled: !!company,
  });
  const rows = useMemo(() => (assets.data ?? []).filter((a) => (!state || a.state === state || (state === "held" && ["Draft", "InUse", "FullyDepreciated"].includes(a.state)))
    && (!search.trim() || [a.number, a.description, a.tagNumber, a.location, a.custodian, a.categoryName].some((v) => v?.toLowerCase().includes(search.trim().toLowerCase())))),
  [assets.data, state, search]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.assets")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t("assets.searchHint")} /></FilterField>
          <FilterField label={t("fields.status")}>
            <select value={state} onChange={(e) => setState(e.target.value)}>
              <option value="">{t("ui.all")}</option><option value="held">{t("assets.held")}</option>
              {(Object.keys(TONE) as AssetDto["state"][]).map((s) => <option key={s} value={s}>{t(`assets.states.${s}`)}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={register.data && register.data.rows.length > 0 && (
        <MessageStrip tone="information">{t("assets.registerTotals", { cost: formatMoney(register.data.cost), depreciation: formatMoney(register.data.accumulatedDepreciation),
          book: formatMoney(register.data.bookValue) })}</MessageStrip>
      )}
      tableTitle={t("nav.assets")}
      count={rows.length}
      toolbar={can(me, "assets.assets.create") && <button onClick={() => void navigate({ to: "/assets/new" })}>{t("assets.new")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("assets.description")}</th><th>{t("assets.category")}</th><th>{t("assets.availableForUse")}</th>
            <th className="num">{t("assets.cost")}</th><th className="num">{t("assets.accumulated")}</th><th className="num">{t("assets.bookValue")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((a) => (
            <tr key={a.id} className="navigable" onClick={() => void navigate({ to: "/assets/$id", params: { id: a.id } })}>
              <td data-label={t("fields.number")}><Link to="/assets/$id" params={{ id: a.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{a.number}</span>{a.tagNumber && <div className="muted small">{a.tagNumber}</div>}</Link><AmendmentTag doc={a} /></td>
              <td data-label={t("assets.description")}>{a.description}{a.location && <div className="muted small">{a.location}</div>}</td>
              <td data-label={t("assets.category")}>{a.categoryName}</td>
              <td data-label={t("assets.availableForUse")}>{formatDate(a.availableForUse, me.calendar, am)}</td>
              <td data-label={t("assets.cost")} className="num">{formatAmount(a.cost)}</td>
              <td data-label={t("assets.accumulated")} className="num">{formatAmount(a.accumulatedDepreciation)}</td>
              <td data-label={t("assets.bookValue")} className="num strong">{formatAmount(a.bookValue)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={TONE[a.state]}>{t(`assets.states.${a.state}`)}</ObjectStatus>
                {a.onLoanId && <> <ObjectStatus tone="critical">{t("assetLoan.onLoan")}</ObjectStatus></>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{assets.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** A new asset; at cut-over, enter the depreciation already charged in the old system. */
export function AssetCreate() {
  const { mode, sourceId } = formSource(useSearch({ from: "/assets/new" }));
  const source = useQuery({ queryKey: ["asset", sourceId], queryFn: () => api<AssetDto>(`/api/assets/assets/${sourceId}`), enabled: !!sourceId });
  // Why putting a new asset in use was refused: kept here, as the form opens again on the draft it saved.
  const [refused, setRefused] = useState<string | null>(null);
  if (sourceId && source.isPending) return <PageLoading />;
  if (source.isError) return <MessageStrip tone="negative">{source.error.message}</MessageStrip>;
  return <AssetForm key={source.data?.id ?? "new"} mode={mode} was={source.data} refused={refused} onRefused={setRefused} />;
}

/** The asset form: new, a draft being corrected (it keeps its number) or a cancelled asset registered again (the next number). */
function AssetForm({ mode, was, refused, onRefused }: { mode: FormMode; was?: AssetDto; refused: string | null; onRefused: (message: string | null) => void }) {
  const { t } = useTranslation();
  const flow = useStepFlow("asset-create");
  const { company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const categories = useCategories();
  const assets = useAssets();
  const editing = mode === "edit" && !!was;
  const [categoryId, setCategoryId] = useState(was?.categoryId ?? "");
  const category = categories.data?.find((c) => c.id === categoryId);
  const own = was && categoryId === was.categoryId; // the source's own depreciation terms, not the category's defaults
  const create = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = editing ? await put<AssetDto>(`/api/assets/assets/${was.id}`, body) : await post<AssetDto>("/api/assets/assets", body);
      if (!submit) return draft;
      return submitOrKeepDraft(mode, () => post<AssetDto>(`/api/assets/assets/${draft.id}/submit`), () => {
        void queryClient.invalidateQueries({ queryKey: ["assets"] });
        void navigate({ to: "/assets/new", search: { edit: draft.id }, replace: true });
      }).catch((e: unknown) => { if (!editing) onRefused(e instanceof Error ? e.message : String(e)); throw e; });
    },
    onMutate: () => onRefused(null),
    onSuccess: (a) => {
      void queryClient.invalidateQueries({ queryKey: ["assets"] }); void queryClient.invalidateQueries({ queryKey: ["asset"] });
      void navigate({ to: "/assets/$id", params: { id: a.id } });
    },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const save = (submit: boolean) => (e?: FormEvent<HTMLFormElement>) => {
    e?.preventDefault();
    const form = document.getElementById("asset-create") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = Object.fromEntries(new FormData(form)) as Record<string, string>;
    const n = (v?: string) => (v ? Number(v) : null);
    create.mutate({
      submit,
      body: {
        companyId: company.id, description: f.description, categoryId, availableForUse: f.availableForUse, cost: Number(f.cost), residualValue: Number(f.residualValue || 0),
        method: f.method || null, usefulLifeMonths: n(f.usefulLifeMonths), decliningRatePercent: n(f.decliningRatePercent), depreciationStart: f.depreciationStart || null,
        openingAccumulatedDepreciation: Number(f.openingAccumulatedDepreciation || 0), tagNumber: f.tagNumber || null, location: f.location || null,
        custodian: f.custodian || null, parentAssetId: f.parentAssetId || null, purchaseReference: f.purchaseReference || null,
        amendedFromId: mode === "amend" ? was?.id : undefined,
      },
    });
  };

  return (
    <DynamicPage
      title={editing ? was.number ?? t("assets.new") : t("assets.new")}
      breadcrumb={<Link to="/assets">{t("nav.assets")}</Link>}
      footer={flow.footer({ onCancel: () => void navigate({ to: "/assets" }), before: <>{create.isError ? <span className="error">{create.error.message}</span> : refused && <span className="error">{refused}</span>}</>, finish: <><button onClick={() => save(true)()} disabled={create.isPending}>{t("assets.putInUse")}</button>
        <button className="secondary" onClick={() => save(false)()} disabled={create.isPending}>{t("inv.saveDraft")}</button></> })}
    >
      {categories.data?.length === 0 && <MessageStrip tone="critical">{t("assets.noCategories")} <Link to="/assets/categories">{t("nav.assetCategories")}</Link></MessageStrip>}
      <FormModeNote mode={mode} number={was?.number} status={was?.status} />
      <MessageStrip tone="information">{t("assets.purchaseHint")}</MessageStrip>
      {flow.stepper}
      <form id="asset-create" onSubmit={save(true)}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("assets.description")}<span className="required" aria-hidden>*</span><input name="description" required defaultValue={was?.description} /></label>
            <label>{t("assets.category")}<span className="required" aria-hidden>*</span>
              <select value={categoryId} onChange={(e) => setCategoryId(e.target.value)} required>
                <option value="">—</option>{categories.data?.map((c) => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}
              </select>
            </label>
            <label>{t("assets.tagNumber")}<input name="tagNumber" defaultValue={was?.tagNumber} /></label>
            <label>{t("assets.location")}<input name="location" defaultValue={was?.location} /></label>
            <label>{t("assets.custodian")}<input name="custodian" defaultValue={was?.custodian} /></label>
            <label>{t("assets.parent")}
              <select name="parentAssetId" defaultValue={was?.parentAssetId ?? ""} key={`p${assets.data?.length ?? 0}`}>
                <option value="">—</option>
                {assets.data?.filter((a) => a.state !== "Cancelled" && a.state !== "Disposed" && a.id !== was?.id).map((a) => <option key={a.id} value={a.id}>{a.number} · {a.description}</option>)}
              </select>
            </label>
            <label>{t("assets.purchaseReference")}<input name="purchaseReference" placeholder="PINV / GRN" defaultValue={was?.purchaseReference} /></label>
          </div>
        </section>
        <section className="object-section">
          <h2>{t("assets.depreciation")}</h2>
          <div className="form-columns">
            <label>{t("assets.availableForUse")}<span className="required" aria-hidden>*</span><DateField name="availableForUse" defaultValue={was?.availableForUse ?? todayIso()} required /></label>
            <label>{t("assets.cost")}<span className="required" aria-hidden>*</span><input type="number" name="cost" step="0.01" min="0.01" required defaultValue={was?.cost} /></label>
            <label>{t("assets.residualValue")}<input type="number" name="residualValue" step="0.01" min="0" defaultValue={was?.residualValue ?? 0} /></label>
            <label>{t("assets.method")}
              <select name="method" key={category?.id ?? "none"} defaultValue={own ? was.method : category?.method ?? ""}>
                {METHODS.map((m) => <option key={m} value={m}>{t(`assets.methods.${m}`)}</option>)}
              </select>
            </label>
            <label>{t("assets.lifeMonths")}<input type="number" name="usefulLifeMonths" min="1" key={`l${category?.id}`} defaultValue={own ? was.usefulLifeMonths : category?.usefulLifeMonths ?? ""} /></label>
            <label>{t("assets.ratePercent")}<input type="number" name="decliningRatePercent" step="0.01" min="0" key={`r${category?.id}`} defaultValue={own ? was.decliningRatePercent ?? "" : category?.decliningRatePercent ?? ""} /></label>
            <label>{t("assets.depreciationStart")}<DateField name="depreciationStart" defaultValue={was?.depreciationStart} /></label>
            <label>{t("assets.openingAccumulated")}<input type="number" name="openingAccumulatedDepreciation" step="0.01" min="0" defaultValue={was?.openingAccumulatedDepreciation ?? 0} /></label>
          </div>
          <p className="muted small">{t("assets.openingHint")}</p>
        </section>
      </form>
    </DynamicPage>
  );
}

/** Object page of an asset: values, the depreciation schedule (posted and to come), and disposal. */
export function AssetDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/assets/$id" });
  const navigate = useNavigate();
  const [disposing, setDisposing] = useState(false);
  const [dialog, setDialog] = useState<"transfer" | "lend" | "return" | null>(null);
  const [borrower, setBorrower] = useState("");
  const [method, setMethod] = useState("Sale");
  const [wholeSchedule, setWholeSchedule] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const asset = useQuery({ queryKey: ["asset", id], queryFn: () => api<AssetDto>(`/api/assets/assets/${id}`) });
  const done = (a: AssetDto) => { queryClient.setQueryData(["asset", id], a); void queryClient.invalidateQueries({ queryKey: ["assets"] }); setDisposing(false); setNotice(t(`assets.states.${a.state}`)); };
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<AssetDto>(`/api/assets/assets/${id}/${action}`), onSuccess: done });
  const dispose = useMutation({ mutationFn: (body: object) => post<AssetDto>(`/api/assets/assets/${id}/dispose`, body), onSuccess: done });
  // Moves between locations or custodians, and loans (the asset stays on this company's register while lent).
  const movements = useQuery({ queryKey: ["asset", id, "movements"], queryFn: () => api<AssetMovementsDto>(`/api/assets/assets/${id}/movements`) });
  const companies = useQuery({ queryKey: ["companies"], queryFn: () => api<CompanyDto[]>("/api/core/companies"), enabled: dialog === "lend" });
  const moved = (message: string) => {
    setDialog(null); setNotice(message);
    void queryClient.invalidateQueries({ queryKey: ["asset", id] }); void queryClient.invalidateQueries({ queryKey: ["assets"] });
    void queryClient.invalidateQueries({ queryKey: ["asset-loans"] });
  };
  const transfer = useMutation({ mutationFn: (body: object) => post<AssetDto>(`/api/assets/assets/${id}/transfer`, body), onSuccess: () => moved(t("assetLoan.moved")) });
  const lend = useMutation({ mutationFn: (body: object) => post<AssetLoanDto>("/api/assets/loans", body), onSuccess: (l) => moved(t("assetLoan.lent", { number: l.number, to: l.borrowerName })) });
  const giveBack = useMutation({ mutationFn: ({ loanId, ...body }: { loanId: string; date: string; condition: string | null }) => post<AssetLoanDto>(`/api/assets/loans/${loanId}/return`, body),
    onSuccess: (l) => moved(t("assetLoan.returned", { number: l.number })) });
  if (asset.isPending) return <PageLoading />;
  if (asset.isError) return <MessageStrip tone="negative">{asset.error.message}</MessageStrip>;
  const a = asset.data;
  const am = i18n.language === "am";
  const date = (iso: string) => formatDate(iso, me.calendar, am);
  const may = rightsOn(me, "assets.assets");
  const onDispose = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = Object.fromEntries(new FormData(e.currentTarget)) as Record<string, string>;
    dispose.mutate({ date: f.date, method, proceeds: method === "Sale" ? Number(f.proceeds || 0) : 0, proceedsAccountCode: method === "Sale" ? f.proceedsAccountCode || null : null,
      reason: f.reason || null });
  };
  const openLoan = movements.data?.loans.find((l) => l.status === "OnLoan");
  const held = a.state === "InUse" || a.state === "FullyDepreciated";
  const form = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); return Object.fromEntries(new FormData(e.currentTarget)) as Record<string, string>; };
  const onTransfer = (e: FormEvent<HTMLFormElement>) => { const f = form(e); transfer.mutate({ date: f.date, location: f.location || null, custodian: f.custodian || null, reason: f.reason || null }); };
  const onLend = (e: FormEvent<HTMLFormElement>) => {
    const f = form(e);
    lend.mutate({ assetId: id, borrowerCompanyId: borrower && borrower !== "outside" ? borrower : null, borrowerName: borrower === "outside" ? f.borrowerName : null,
      startDate: f.startDate, expectedReturnDate: f.expectedReturnDate || null, remark: f.remark || null });
  };
  const onReturn = (e: FormEvent<HTMLFormElement>) => { const f = form(e); if (openLoan) giveBack.mutate({ loanId: openLoan.id, date: f.date!, condition: f.condition || null }); };
  const posted = a.schedule?.filter((r) => r.posted) ?? [];
  const toCome = a.schedule?.filter((r) => !r.posted) ?? [];
  const shownToCome = wholeSchedule ? toCome : toCome.slice(0, 12);

  return (
    <>
      <ObjectPage
        steps={documentSteps(t, a.status)}
        breadcrumb={<Link to="/assets">{t("nav.assets")}</Link>}
        title={a.number ?? t("status.Draft")}
        subtitle={`${a.description} · ${a.categoryName}`}
        status={<ObjectStatus tone={TONE[a.state]}>{t(`assets.states.${a.state}`)}</ObjectStatus>}
        kpis={[
          { label: t("assets.cost"), value: formatMoney(a.cost) },
          { label: t("assets.accumulated"), value: formatMoney(a.accumulatedDepreciation) },
          { label: t("assets.bookValue"), value: formatMoney(a.bookValue), tone: a.state === "Disposed" ? undefined : "positive" },
          { label: t("assets.depreciatedUpTo"), value: a.depreciatedUpTo ? date(a.depreciatedUpTo) : "—" },
        ]}
        actions={<>
          {a.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("assets.putInUse")}</button>}
          <LifecycleActions doc={a} canWrite={may.create} open={(mode) => void navigate({ to: "/assets/new", search: { [mode]: a.id } })}
            deletePath={`/api/assets/assets/${a.id}`} onDeleted={() => { void queryClient.invalidateQueries({ queryKey: ["assets"] }); void navigate({ to: "/assets" }); }} />
          {held && may.edit && !a.onLoanId && <button className="secondary" onClick={() => setDialog("transfer")}>{t("assetLoan.transfer")}</button>}
          {held && may.create && !a.onLoanId && <button className="secondary" onClick={() => { setBorrower(""); setDialog("lend"); }}>{t("assetLoan.lend")}</button>}
          {a.onLoanId && openLoan && may.edit && <button onClick={() => setDialog("return")}>{t("assetLoan.return")}</button>}
          {held && !a.onLoanId && can(me, "assets.depreciation.post") &&
            <button className="secondary" onClick={() => setDisposing(true)}>{t("assets.dispose")}</button>}
          <More>{a.status === "Submitted" && a.state !== "Disposed" && a.accumulatedDepreciation === a.openingAccumulatedDepreciation && may.cancel &&
            <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("cancelDoc.asset")}</button>}</More>
        </>}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
          <AmendmentNotes doc={a} link={(to, number) => <Link to="/assets/$id" params={{ id: to }} className="mono">{number}</Link>} />
          {openLoan && <MessageStrip tone={openLoan.overdue ? "negative" : "critical"}>
            {t("assetLoan.outOn", { number: openLoan.number, to: openLoan.borrowerName, since: date(openLoan.startDate) })}
            {openLoan.expectedReturnDate && <> {t(openLoan.overdue ? "assetLoan.wasDue" : "assetLoan.due", { date: date(openLoan.expectedReturnDate) })}</>}
          </MessageStrip>}
          {a.state === "Disposed" && <MessageStrip tone="information">{t("assets.disposedOn", { date: date(a.disposedOn!), method: t(`assets.disposalMethods.${a.disposalMethod}`),
            proceeds: formatMoney(a.disposalProceeds ?? 0) })}{a.disposalReason ? ` · ${a.disposalReason}` : ""}</MessageStrip>}
        </>}
        sections={[
          { id: "schedule", title: t("assets.schedule"), content: a.schedule?.length ? (
            <table className="table">
              <thead><tr><th>{t("fields.period")}</th><th className="num">{t("assets.charge")}</th><th className="num">{t("assets.accumulated")}</th>
                <th className="num">{t("assets.bookValue")}</th><th>{t("fields.status")}</th></tr></thead>
              <tbody>{[...posted, ...shownToCome].map((r) => (
                <tr key={r.end} className={r.posted ? "" : "muted"}>
                  <td>{r.label}</td><td className="num">{formatMoney(r.amount)}</td><td className="num">{formatMoney(r.accumulatedAfter)}</td>
                  <td className="num">{formatMoney(r.bookValueAfter)}</td>
                  <td>{r.posted ? <ObjectStatus tone="positive">{t("assets.posted")}</ObjectStatus> : t("assets.toCome")}</td>
                </tr>
              ))}</tbody>
              {toCome.length > 12 && <tfoot><tr><td colSpan={5}>
                <button type="button" className="secondary" onClick={() => setWholeSchedule((w) => !w)}>
                  {wholeSchedule ? t("assets.showNext") : t("assets.showAll", { count: toCome.length })}
                </button>
                {!wholeSchedule && <span className="muted small"> {t("assets.endsAt", { label: toCome[toCome.length - 1]!.label, book: formatMoney(toCome[toCome.length - 1]!.bookValueAfter) })}</span>}
              </td></tr></tfoot>}
            </table>
          ) : <div className="empty">{t("assets.noSchedule")}</div> },
          { id: "general", title: t("ui.general"), content: (
            <Fields items={[
              { label: t("assets.category"), value: a.categoryName },
              { label: t("assets.tagNumber"), value: a.tagNumber, hidden: !a.tagNumber },
              { label: t("assets.location"), value: a.location, hidden: !a.location },
              { label: t("assets.custodian"), value: a.custodian, hidden: !a.custodian },
              { label: t("assets.parent"), value: a.parentAssetId ? <Link to="/assets/$id" params={{ id: a.parentAssetId }}>{a.parentAssetNumber}</Link> : null, hidden: !a.parentAssetId },
              { label: t("assets.purchaseReference"), value: a.purchaseReference, hidden: !a.purchaseReference },
              { label: t("assets.availableForUse"), value: date(a.availableForUse) },
              { label: t("assets.method"), value: `${t(`assets.methods.${a.method}`)}${a.method === "StraightLine" ? ` · ${a.usefulLifeMonths} ${t("assets.months")}` : ` · ${a.decliningRatePercent}%`}` },
              { label: t("assets.depreciationStart"), value: date(a.depreciationStart) },
              { label: t("assets.residualValue"), value: formatMoney(a.residualValue) },
              { label: t("assets.openingAccumulated"), value: formatMoney(a.openingAccumulatedDepreciation), hidden: a.openingAccumulatedDepreciation === 0 },
            ]} />
          ) },
          { id: "movements", title: t("assetLoan.movements"), hidden: !movements.data?.transfers.length && !movements.data?.loans.length, content: movements.data && (<>
            {movements.data.transfers.length > 0 && (
              <table className="table responsive">
                <thead><tr><th>{t("attendance.date")}</th><th>{t("assets.location")}</th><th>{t("assets.custodian")}</th><th>{t("periods.reason")}</th></tr></thead>
                <tbody>{movements.data.transfers.map((m) => (
                  <tr key={m.id}><td data-label={t("attendance.date")}>{date(m.date)}</td>
                    <td data-label={t("assets.location")}>{m.fromLocation ?? "—"} → <strong>{m.toLocation ?? "—"}</strong></td>
                    <td data-label={t("assets.custodian")}>{m.fromCustodian ?? "—"} → <strong>{m.toCustodian ?? "—"}</strong></td>
                    <td data-label={t("periods.reason")}>{m.reason}{m.by && <div className="muted small">{m.by}</div>}</td></tr>
                ))}</tbody>
              </table>
            )}
            {movements.data.loans.length > 0 && <LoanTable loans={movements.data.loans} />}
          </>) },
          ...attachmentsSection(t, me, id),
          ...historySection(t, me, id, "Asset"),
        ]}
      />

      <Dialog open={dialog === "transfer"} title={t("assetLoan.transfer")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="transfer" disabled={transfer.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="transfer" className="dialog-form" onSubmit={onTransfer}>
          <label>{t("attendance.date")}<DateField name="date" defaultValue={todayIso()} min={a.availableForUse} required /></label>
          <label>{t("assets.location")}<input name="location" defaultValue={a.location ?? ""} maxLength={140} /></label>
          <label>{t("assets.custodian")}<input name="custodian" defaultValue={a.custodian ?? ""} maxLength={140} /></label>
          <label>{t("periods.reason")}<input name="reason" maxLength={300} /></label>
          {transfer.isError && <MessageStrip tone="negative">{transfer.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={dialog === "lend"} title={t("assetLoan.lend")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="lend" disabled={lend.isPending}>{t("assetLoan.lend")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="lend" className="dialog-form" onSubmit={onLend}>
          <p className="muted small">{t("assetLoan.lendHint")}</p>
          <label>{t("assetLoan.borrower")}<span className="required" aria-hidden>*</span>
            <select value={borrower} onChange={(e) => setBorrower(e.target.value)} required>
              <option value="" disabled>—</option>
              {companies.data?.filter((c) => c.id !== a.companyId).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
              <option value="outside">{t("assetLoan.outsideParty")}</option>
            </select>
          </label>
          {borrower === "outside" && <label>{t("assetLoan.borrowerName")}<span className="required" aria-hidden>*</span><input name="borrowerName" maxLength={140} required /></label>}
          <label>{t("assetLoan.start")}<DateField name="startDate" defaultValue={todayIso()} min={a.availableForUse} required /></label>
          <label>{t("assetLoan.expectedReturn")}<DateField name="expectedReturnDate" /></label>
          <label>{t("acc.remark")}<input name="remark" maxLength={300} /></label>
          {lend.isError && <MessageStrip tone="negative">{lend.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={dialog === "return"} title={t("assetLoan.return")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="return" disabled={giveBack.isPending}>{t("assetLoan.return")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="return" className="dialog-form" onSubmit={onReturn}>
          <label>{t("attendance.date")}<DateField name="date" defaultValue={todayIso()} min={openLoan?.startDate} required /></label>
          <label>{t("assetLoan.condition")}<input name="condition" maxLength={300} /></label>
          {giveBack.isError && <MessageStrip tone="negative">{giveBack.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={disposing} title={t("assets.dispose")} onClose={() => setDisposing(false)}
        footer={<><button type="submit" form="dispose" disabled={dispose.isPending}>{t("assets.dispose")}</button>
          <button className="secondary" onClick={() => setDisposing(false)}>{t("common.cancel")}</button></>}>
        <form id="dispose" className="dialog-form" onSubmit={onDispose}>
          <p className="muted small">{t("assets.disposeHint", { book: formatMoney(a.bookValue) })}</p>
          <label>{t("attendance.date")}<DateField name="date" defaultValue={todayIso()} required /></label>
          <label>{t("assets.disposalMethod")}
            <select value={method} onChange={(e) => setMethod(e.target.value)}>
              {(["Sale", "Scrap", "Donation", "WriteOff"] as const).map((m) => <option key={m} value={m}>{t(`assets.disposalMethods.${m}`)}</option>)}
            </select>
          </label>
          {method === "Sale" && <>
            <label>{t("assets.proceeds")}<input type="number" name="proceeds" step="0.01" min="0" required /></label>
            <label>{t("assets.proceedsAccount")}<input name="proceedsAccountCode" defaultValue="1120" required /></label>
          </>}
          <label>{t("periods.reason")}<input name="reason" /></label>
          {dispose.isError && <MessageStrip tone="negative">{dispose.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}

/** Asset categories: their accounts, default depreciation and income tax class. */
export function AssetCategories() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const categories = useCategories();
  const [editing, setEditing] = useState<AssetCategoryDto | "new" | null>(null);
  const [method, setMethod] = useState<string>("StraightLine");
  const save = useMutation({
    mutationFn: (category: object) => editing && editing !== "new"
      ? put<AssetCategoryDto>(`/api/assets/categories/${editing.id}`, category)
      : post<AssetCategoryDto>("/api/assets/categories", { companyId: company!.id, category }),
    onSuccess: () => { setEditing(null); void queryClient.invalidateQueries({ queryKey: ["asset-categories"] }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const open = (c: AssetCategoryDto | "new") => { setMethod(c === "new" ? "StraightLine" : c.method); setEditing(c); };
  const current = editing && editing !== "new" ? editing : null;
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = Object.fromEntries(new FormData(e.currentTarget)) as Record<string, string>;
    save.mutate({
      code: f.code, name: f.name, method, usefulLifeMonths: Number(f.usefulLifeMonths || 0), decliningRatePercent: f.decliningRatePercent ? Number(f.decliningRatePercent) : null,
      taxClass: f.taxClass, assetAccountCode: f.assetAccountCode || null, accumulatedDepreciationAccountCode: f.accumulatedDepreciationAccountCode || null,
      depreciationExpenseAccountCode: f.depreciationExpenseAccountCode || null,
    });
  };

  return (
    <ListReport
      title={t("nav.assetCategories")}
      tableTitle={t("nav.assetCategories")}
      count={categories.data?.length}
      toolbar={can(me, "assets.assets.create") && <button onClick={() => open("new")}>{t("assets.newCategory")}</button>}
      messages={<MessageStrip tone="information">{t("assets.taxHint")}</MessageStrip>}
    >
      {categories.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("acc.code")}</th><th>{t("fields.name")}</th><th>{t("assets.method")}</th><th>{t("assets.taxClass")}</th><th>{t("assets.accounts")}</th></tr></thead>
          <tbody>{categories.data.map((c) => (
            <tr key={c.id} className={can(me, "assets.assets.edit") ? "navigable" : ""} onClick={() => can(me, "assets.assets.edit") && open(c)}>
              <td className="mono">{c.code}</td><td>{c.name}</td>
              <td>{t(`assets.methods.${c.method}`)} · {c.method === "StraightLine" ? `${c.usefulLifeMonths} ${t("assets.months")}` : `${c.decliningRatePercent}%`}</td>
              <td>{t(`assets.taxClasses.${c.taxClass}`)}</td>
              <td className="mono small">{c.assetAccountCode} · {c.accumulatedDepreciationAccountCode} · {c.depreciationExpenseAccountCode}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{categories.isPending ? t("common.loading") : t("assets.noCategories")}</div>}

      <Dialog open={editing !== null} title={current ? current.name : t("assets.newCategory")} onClose={() => setEditing(null)}
        footer={<><button type="submit" form="category" disabled={save.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></>}>
        <form id="category" className="dialog-form" onSubmit={onSubmit} key={current?.id ?? "new"}>
          <label>{t("acc.code")}<input name="code" defaultValue={current?.code} required /></label>
          <label>{t("fields.name")}<input name="name" defaultValue={current?.name} required /></label>
          <label>{t("assets.method")}
            <select value={method} onChange={(e) => setMethod(e.target.value)}>{METHODS.map((m) => <option key={m} value={m}>{t(`assets.methods.${m}`)}</option>)}</select>
          </label>
          {method === "StraightLine"
            ? <label>{t("assets.lifeMonths")}<input type="number" name="usefulLifeMonths" min="1" defaultValue={current?.usefulLifeMonths ?? 60} required /></label>
            : <label>{t("assets.ratePercent")}<input type="number" name="decliningRatePercent" step="0.01" min="0.01" max="100" defaultValue={current?.decliningRatePercent ?? 20} required /></label>}
          <label>{t("assets.taxClass")}
            <select name="taxClass" defaultValue={current?.taxClass ?? "OtherBusinessAssets"}>{TAX_CLASSES.map((c) => <option key={c} value={c}>{t(`assets.taxClasses.${c}`)}</option>)}</select>
          </label>
          <label>{t("assets.assetAccount")}<input name="assetAccountCode" defaultValue={current?.assetAccountCode ?? "1500"} /></label>
          <label>{t("assets.accumulatedAccount")}<input name="accumulatedDepreciationAccountCode" defaultValue={current?.accumulatedDepreciationAccountCode ?? "1590"} /></label>
          <label>{t("assets.expenseAccount")}<input name="depreciationExpenseAccountCode" defaultValue={current?.depreciationExpenseAccountCode ?? "6600"} /></label>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </ListReport>
  );
}

/** Monthly depreciation: preview a month, post it (months in order), and cancel the latest. */
export function Depreciation() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [month, setMonth] = useState(todayIso());
  const [cancelling, setCancelling] = useState<DepreciationRunDto | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const runs = useQuery({
    queryKey: ["depreciation", company?.id],
    queryFn: () => api<DepreciationRunDto[]>(`/api/assets/depreciation?companyId=${company!.id}`),
    enabled: !!company,
  });
  const preview = useQuery({
    queryKey: ["depreciation", "preview", company?.id, month],
    queryFn: () => api<DepreciationRunDto>(`/api/assets/depreciation/preview?companyId=${company!.id}&date=${month}`),
    enabled: !!company && !!month,
  });
  const refresh = () => { for (const k of ["depreciation", "assets", "asset", "trial-balance", "journals"]) void queryClient.invalidateQueries({ queryKey: [k] }); };
  const postRun = useMutation({
    mutationFn: () => post<DepreciationRunDto>("/api/assets/depreciation", { companyId: company!.id, date: month }),
    onSuccess: (r) => { setNotice(t("assets.runPosted", { label: r.label, total: formatMoney(r.total), number: r.number })); refresh(); },
  });
  const cancel = useMutation({
    mutationFn: (reason: string) => post<DepreciationRunDto>(`/api/assets/depreciation/${cancelling!.id}/cancel`, { reason }),
    onSuccess: (r) => { setCancelling(null); setNotice(t("assets.runCancelled", { label: r.label })); refresh(); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const latest = runs.data?.find((r) => r.status === "Posted");
  const canPost = can(me, "assets.depreciation.post");
  const p = preview.data;

  return (
    <DynamicPage
      title={t("nav.depreciation")}
      subtitle={company.name}
      header={
        <FilterBar>
          <FilterField label={t("assets.monthOf")}><DateField value={month} onChange={(e) => setMonth(e.target.value)} /></FilterField>
        </FilterBar>
      }
    >
      {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
      {postRun.isError && <MessageStrip tone="negative">{postRun.error.message}</MessageStrip>}
      {latest && <MessageStrip tone="information">{t("assets.postedUpTo", { label: latest.label })}</MessageStrip>}
      <section className="table-card">
        <div className="table-toolbar">
          <strong>{p ? t("assets.previewTitle", { label: p.label }) : t("common.loading")}</strong>
          <span className="muted">{p && t("assets.previewTotal", { count: p.lines.length, total: formatMoney(p.total) })}</span>
          {canPost && <button onClick={() => postRun.mutate()} disabled={postRun.isPending || !p?.lines.length}>{t("assets.post")}</button>}
        </div>
        {p?.lines.length ? (
          <Paged rows={p.lines} text={(l) => `${l.assetNumber} ${l.description}`}>{(part) => (
            <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("assets.description")}</th><th>{t("assets.accounts")}</th><th className="num">{t("assets.charge")}</th></tr></thead>
            <tbody>{part.map((l) => (
              <tr key={l.assetId}>
                <td><Link to="/assets/$id" params={{ id: l.assetId }} className="mono">{l.assetNumber}</Link></td><td>{l.description}</td>
                <td className="mono small">{l.expenseAccountCode} / {l.accumulatedAccountCode}</td><td className="num">{formatMoney(l.amount)}</td>
              </tr>
            ))}</tbody>
            <tfoot><tr><td colSpan={3}>{t("common.total")}</td><td className="num strong">{formatMoney(p.total)}</td></tr></tfoot>
          </table>)}</Paged>
        ) : <div className="empty">{preview.isPending ? t("common.loading") : t("assets.nothingDue")}</div>}
      </section>

      <section className="table-card">
        <div className="table-toolbar"><strong>{t("assets.runs")}</strong></div>
        {runs.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.period")}</th><th className="num">{t("assets.assetsCount")}</th><th className="num">{t("common.total")}</th>
              <th>{t("assets.postedBy")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{runs.data.map((r) => (
              <tr key={r.id} className={r.status === "Cancelled" ? "muted" : ""}>
                <td className="mono">{r.number}</td><td>{r.label}</td><td className="num">{r.lines.length}</td><td className="num">{formatMoney(r.total)}</td>
                <td>{r.postedBy} · {r.postedAt && formatDate(r.postedAt.slice(0, 10), me.calendar, am)}</td>
                <td><ObjectStatus tone={r.status === "Posted" ? "positive" : "negative"}>{t(`assets.runStates.${r.status}`)}{r.cancelReason ? ` · ${r.cancelReason}` : ""}</ObjectStatus></td>
                <td>{can(me, "assets.depreciation.cancel") && r.id === latest?.id && <button className="secondary" onClick={() => setCancelling(r)}>{t("cancelDoc.run")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{t("common.empty")}</div>}
      </section>
      <p className="muted small">{t("assets.runHint")}</p>

      <Dialog open={!!cancelling} title={cancelling ? t("assets.cancelRun", { label: cancelling.label }) : ""} onClose={() => setCancelling(null)}
        footer={<><button type="submit" form="cancel-run" className="danger" disabled={cancel.isPending}>{t("cancelDoc.run")}</button>
          <button className="secondary" onClick={() => setCancelling(null)}>{t("common.close")}</button></>}>
        <form id="cancel-run" className="dialog-form" onSubmit={(e) => { e.preventDefault(); cancel.mutate(String(new FormData(e.currentTarget).get("reason") ?? "")); }}>
          <label>{t("periods.reason")}<input name="reason" required /></label>
          {cancel.isError && <MessageStrip tone="negative">{cancel.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </DynamicPage>
  );
}

/** Loans of assets: number, asset, borrower (or owner, for borrowed-in), dates and status. Shared by the asset page and the loans page. */
export function LoanTable({ loans, onReturn }: { loans: AssetLoanDto[]; onReturn?: (loan: AssetLoanDto) => void }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  return (
    <table className="table responsive">
      <thead><tr><th>{t("fields.number")}</th><th>{t("nav.assets")}</th><th>{t("assetLoan.party")}</th><th>{t("assetLoan.start")}</th><th>{t("assetLoan.expectedReturn")}</th>
        <th>{t("fields.status")}</th><th /></tr></thead>
      <tbody>{loans.map((l) => (
        <tr key={l.id}>
          <td data-label={t("fields.number")} className="mono">{l.number}</td>
          <td data-label={t("nav.assets")}>{l.direction === "Out"
            ? <Link to="/assets/$id" params={{ id: l.assetId }}><span className="mono">{l.assetNumber}</span></Link>
            : <span className="mono">{l.assetNumber}</span>} · {l.assetDescription}</td>
          <td data-label={t("assetLoan.party")}>{l.direction === "Out" ? <>{t("assetLoan.to")} {l.borrowerName}</> : <>{t("assetLoan.from")} {l.ownerName}</>}</td>
          <td data-label={t("assetLoan.start")}>{date(l.startDate)}</td>
          <td data-label={t("assetLoan.expectedReturn")}>{l.expectedReturnDate ? date(l.expectedReturnDate) : "—"}</td>
          <td data-label={t("fields.status")}>
            <ObjectStatus tone={l.status === "OnLoan" ? (l.overdue ? "negative" : "critical") : l.status === "Returned" ? "positive" : "neutral"}>
              {l.status === "OnLoan" && l.overdue ? t("assetLoan.overdue") : t(`assetLoan.status.${l.status}`)}</ObjectStatus>
            {l.returnedOn && <div className="muted small">{date(l.returnedOn)}</div>}
            {(l.closeRemark ?? l.remark) && <div className="muted small">{l.closeRemark ?? l.remark}</div>}
          </td>
          <td className="actions">{l.direction === "Out" && <Link to="/print/asset-loan/$id" params={{ id: l.id }} className="link-button">{t("print.print")}</Link>}
            {onReturn && l.status === "OnLoan" && l.direction === "Out" &&
            <button className="link-button" onClick={() => onReturn(l)}>{t("assetLoan.return")}</button>}</td>
        </tr>
      ))}</tbody>
    </table>
  );
}
