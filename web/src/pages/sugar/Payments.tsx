import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { Banknote, Landmark, Printer, Users } from "lucide-react";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatAmount, formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { formSource, keepsParticulars, submitOrKeepDraft, documentSteps } from "../../lib/lifecycle";
import { can, rightsOn } from "../../lib/types";
import { Dialog, DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, PageLoading } from "../../ui/fiori";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { Voucher } from "../vouchers/Vouchers";
import { DOC_TONE, fieldsOf, plain, tonnes, useGrowers, useSugarSetup, type AdvanceKind, type CanePaymentRunDto, type GrowerAdvanceDto, type PaymentLineDto } from "./shared";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["sugar-advances", "sugar-advance", "sugar-runs", "sugar-run", "sugar-growers", "sugar-grower", "sugar-statement", "sugar-tickets", "sugar-ticket", "sugar-job-cards", "sugar-job-card"]) {
    void queryClient.invalidateQueries({ queryKey: [key] });
  }
};

/** Advances to growers: cash or inputs given before the harvest, recovered from the cane payments oldest first. */
export function AdvanceList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [growerId, setGrowerId] = useState("");
  const [open, setOpen] = useState(false);
  const growers = useGrowers();
  const advances = useQuery({
    queryKey: ["sugar-advances", company?.id, growerId],
    queryFn: () => api<GrowerAdvanceDto[]>(`/api/sugar/advances?companyId=${company!.id}${growerId ? `&growerId=${growerId}` : ""}`),
    enabled: !!company,
  });
  const rows = useMemo(() => (advances.data ?? []).filter((a) => !open || (a.status === "Submitted" && a.balance > 0)), [advances.data, open]);
  const owed = rows.filter((a) => a.status === "Submitted").reduce((s, a) => s + a.balance, 0);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.growerAdvances")}
      filters={
        <FilterBar>
          <FilterField label={t("sugar.grower")}>
            <select value={growerId} onChange={(e) => setGrowerId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{growers.data?.map((g) => <option key={g.id} value={g.id}>{g.code} · {g.name}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("fields.status")}>
            <select value={open ? "open" : ""} onChange={(e) => setOpen(e.target.value === "open")}>
              <option value="">{t("ui.all")}</option><option value="open">{t("sugar.stillOwed")}</option>
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={owed > 0 && <MessageStrip tone="information">{t("sugar.advancesOwed", { amount: formatMoney(owed) })}</MessageStrip>}
      tableTitle={t("nav.growerAdvances")}
      count={rows.length}
      toolbar={can(me, "sugar.advances.create") && <button onClick={() => void navigate({ to: "/sugar/advances/new" })}>{t("sugar.newAdvance")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("sugar.grower")}</th><th>{t("fleet.kind")}</th><th>{t("sugar.description")}</th>
            <th className="num">{t("fields.amount")}</th><th className="num">{t("sugar.recovered")}</th><th className="num">{t("sugar.balance")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((a) => (
            <tr key={a.id} className="navigable" onClick={() => void navigate({ to: "/sugar/advances/$id", params: { id: a.id } })}>
              <td data-label={t("fields.number")}><Link to="/sugar/advances/$id" params={{ id: a.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{a.number ?? t("status.Draft")}</span></Link></td>
              <td data-label={t("fleet.date")}>{formatDate(a.date, me.calendar, am)}</td>
              <td data-label={t("sugar.grower")}>{a.growerName}<div className="muted small mono">{a.growerCode}</div></td>
              <td data-label={t("fleet.kind")}>{t(`sugar.advanceKinds.${a.kind}`)}</td>
              <td data-label={t("sugar.description")}>{a.description}</td>
              <td data-label={t("fields.amount")} className="num">{formatMoney(a.amount)}</td>
              <td data-label={t("sugar.recovered")} className="num">{a.recovered ? formatMoney(a.recovered) : "—"}</td>
              <td data-label={t("sugar.balance")} className="num">{formatMoney(a.balance)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[a.status]}>{t(`status.${a.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{advances.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** An advance: new, a draft edited, or a cancelled advance corrected under a new number. */
export function AdvanceForm() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/sugar/advances/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["sugar-advance", sourceId], queryFn: () => api<GrowerAdvanceDto>(`/api/sugar/advances/${sourceId}`), enabled: !!sourceId });
  const growers = useGrowers();
  const mayPost = can(me, "sugar.advances.submit");
  const save = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = mode === "edit" ? await put<GrowerAdvanceDto>(`/api/sugar/advances/${sourceId}`, body)
        : await post<GrowerAdvanceDto>("/api/sugar/advances", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
      return submit ? submitOrKeepDraft(mode, () => post<GrowerAdvanceDto>(`/api/sugar/advances/${draft.id}/submit`),
        () => { invalidate(queryClient); void navigate({ to: "/sugar/advances/new", search: { edit: draft.id }, replace: true }); }) : draft;
    },
    onSuccess: (x) => { invalidate(queryClient); void navigate({ to: "/sugar/advances/$id", params: { id: x.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const s = source.data;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  if (growers.isPending) return <PageLoading />;
  const startGrower = s?.growerId ?? search.grower ?? "";
  const submit = (postIt: boolean) => {
    const form = document.getElementById("advance-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({ submit: postIt, body: {
      companyId: company.id, growerId: f.growerId, date: f.date, kind: f.kind as AdvanceKind, description: f.description, amount: Number(f.amount), paidFromAccount: f.paidFromAccount,
    } });
  };
  const back = () => void (keeps && sourceId ? navigate({ to: "/sugar/advances/$id", params: { id: sourceId } }) : navigate({ to: "/sugar/advances" }));
  const disabled = save.isPending || (mode === "edit" && s?.status !== "Draft");

  return (
    <DynamicPage
      title={mode === "edit" && s ? t("sugar.editAdvance", { number: s.number ?? t("status.Draft") }) : t("sugar.newAdvance")}
      breadcrumb={<Link to="/sugar/advances">{t("nav.growerAdvances")}</Link>}
      footer={<>
        {save.isError && <span className="error">{save.error.message}</span>}
        {mayPost && <button onClick={() => submit(true)} disabled={disabled}>{t("fleet.saveAndSubmit")}</button>}
        <button className={mayPost ? "secondary" : undefined} onClick={() => submit(false)} disabled={disabled}>{t("inv.saveDraft")}</button>
        <button className="secondary" onClick={back}>{t("common.cancel")}</button>
      </>}
    >
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      <form id="advance-form" onSubmit={(e) => { e.preventDefault(); submit(mayPost); }} key={s?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("sugar.grower")}<span className="required" aria-hidden>*</span>
              <select name="growerId" required defaultValue={startGrower}>
                <option value="">—</option>{growers.data?.filter((g) => g.isActive || g.id === startGrower).map((g) => <option key={g.id} value={g.id}>{g.code} · {g.name}</option>)}
              </select>
            </label>
            <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={keeps && s ? s.date : todayIso()} /></label>
            <label>{t("fleet.kind")}
              <select name="kind" defaultValue={s?.kind === "Inputs" ? "Inputs" : "Cash"}>{(["Cash", "Inputs"] as const).map((k) => <option key={k} value={k}>{t(`sugar.advanceKinds.${k}`)}</option>)}</select>
            </label>
            <label>{t("fields.amount")}<span className="required" aria-hidden>*</span><input type="number" name="amount" step="0.01" min="0.01" required defaultValue={keeps ? s?.amount ?? "" : ""} /></label>
            <label>{t("sugar.paidFromAccount")}<span className="required" aria-hidden>*</span><input name="paidFromAccount" required maxLength={20} defaultValue={s?.paidFromAccount ?? "1110"} /></label>
            <label className="wide">{t("sugar.description")}<span className="required" aria-hidden>*</span><input name="description" required maxLength={200} defaultValue={keeps ? s?.description ?? "" : ""} placeholder={t("sugar.advancePlaceholder")} /></label>
          </div>
          <p className="muted small">{t("sugar.advanceHint")}</p>
        </section>
      </form>
    </DynamicPage>
  );
}

/** An advance: what was given, what has been recovered from the cane payments and what is still owed. */
export function AdvanceDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/sugar/advances/$id" });
  const advance = useQuery({ queryKey: ["sugar-advance", id], queryFn: () => api<GrowerAdvanceDto>(`/api/sugar/advances/${id}`) });
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<GrowerAdvanceDto>(`/api/sugar/advances/${id}/${action}`),
    onSuccess: (x) => { queryClient.setQueryData(["sugar-advance", id], x); invalidate(queryClient); } });
  if (advance.isPending) return <PageLoading />;
  if (advance.isError) return <MessageStrip tone="negative">{advance.error.message}</MessageStrip>;
  const a = advance.data;
  const may = rightsOn(me, "sugar.advances");
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const carried = a.kind === "CarriedForward";

  return (
    <ObjectPage
      steps={documentSteps(t, a.status)}
      breadcrumb={<Link to="/sugar/advances">{t("nav.growerAdvances")}</Link>}
      title={a.number ?? t("status.Draft")}
      subtitle={`${a.growerName} · ${date(a.date)}`}
      status={<ObjectStatus tone={DOC_TONE[a.status]}>{t(`status.${a.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("fields.amount"), value: formatMoney(a.amount) },
        { label: t("sugar.recovered"), value: formatMoney(a.recovered) },
        { label: t("sugar.balance"), value: formatMoney(a.balance), tone: a.balance > 0 && a.status === "Submitted" ? "critical" : undefined },
      ]}
      actions={!carried && <>
        {a.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("fleet.submit")}</button>}
        <LifecycleActions doc={a} canWrite={may.create} open={(mode) => void navigate({ to: "/sugar/advances/new", search: { [mode]: id } })}
          deletePath={`/api/sugar/advances/${id}`} onDeleted={() => { invalidate(queryClient); void navigate({ to: "/sugar/advances" }); }} />
        <More>
          {a.status === "Submitted" && may.cancel && a.recovered === 0 && <button className="secondary" data-confirm={t("ui.confirmCancel")} onClick={() => act.mutate("cancel")}
            disabled={act.isPending}>{t("sugar.cancelAdvance")}</button>}
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={a} link={(to, number) => <Link to="/sugar/advances/$id" params={{ id: to }}>{number}</Link>} />
        {carried && a.fromRunId && <MessageStrip tone="information">{t("sugar.carriedNote")} <Link to="/sugar/payment-runs/$id" params={{ id: a.fromRunId }}>{t("sugar.openRun")}</Link></MessageStrip>}
        {a.status === "Submitted" && a.recovered > 0 && <MessageStrip tone="information">{t("sugar.recoveredNote")}</MessageStrip>}
      </>}
      sections={[
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("sugar.grower"), value: <Link to="/sugar/growers/$id" params={{ id: a.growerId }}>{a.growerCode} · {a.growerName}</Link> },
            { label: t("fleet.kind"), value: t(`sugar.advanceKinds.${a.kind}`) },
            { label: t("sugar.description"), value: a.description },
            { label: t("sugar.paidFromAccount"), value: a.paidFromAccount, hidden: !a.paidFromAccount },
          ]} />
        ) },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "GrowerAdvance"),
      ]}
    />
  );
}

/** Cane payment runs: what each grower is paid for the cane weighed up to a date, after the factory's services, the levy, withholding and advances. */
export function RunList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const setup = useSugarSetup();
  const [campaignId, setCampaignId] = useState<string | null>(null);
  const cid = campaignId ?? setup.data?.campaigns.find((c) => c.isCurrent)?.id ?? "";
  const runs = useQuery({
    queryKey: ["sugar-runs", company?.id, cid],
    queryFn: () => api<CanePaymentRunDto[]>(`/api/sugar/payment-runs?companyId=${company!.id}${cid ? `&campaignId=${cid}` : ""}`),
    enabled: !!company && !setup.isPending,
  });
  const rows = runs.data ?? [];
  const unpaid = rows.filter((r) => r.status === "Submitted" && !r.paidOn).reduce((s, r) => s + r.net, 0);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.canePayments")}
      filters={
        <FilterBar>
          <FilterField label={t("sugar.campaign")}>
            <select value={cid} onChange={(e) => setCampaignId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{setup.data?.campaigns.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={unpaid > 0 && <MessageStrip tone="critical">{t("sugar.runsToPay", { amount: formatMoney(unpaid) })}</MessageStrip>}
      tableTitle={t("nav.canePayments")}
      count={rows.length}
      toolbar={can(me, "sugar.payments.create") && <button onClick={() => void navigate({ to: "/sugar/payment-runs/new" })}>{t("sugar.newRun")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("sugar.periodTo")}</th><th className="num">{t("sugar.growers")}</th><th className="num">{t("sugar.caneTonnes")}</th>
            <th className="num">{t("sugar.gross")}</th><th className="num">{t("sugar.netPay")}</th><th>{t("sugar.paidOn")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.id} className="navigable" onClick={() => void navigate({ to: "/sugar/payment-runs/$id", params: { id: r.id } })}>
              <td data-label={t("fields.number")}><Link to="/sugar/payment-runs/$id" params={{ id: r.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{r.number ?? t("status.Draft")}</span></Link></td>
              <td data-label={t("fleet.date")}>{formatDate(r.date, me.calendar, am)}</td>
              <td data-label={t("sugar.periodTo")}>{formatDate(r.periodTo, me.calendar, am)}<div className="muted small">{r.campaignName}</div></td>
              <td data-label={t("sugar.growers")} className="num">{r.lines.length}</td>
              <td data-label={t("sugar.caneTonnes")} className="num">{tonnes(r.tonnes)}</td>
              <td data-label={t("sugar.gross")} className="num">{formatMoney(r.gross)}</td>
              <td data-label={t("sugar.netPay")} className="num strong">{formatMoney(r.net)}</td>
              <td data-label={t("sugar.paidOn")}>{r.paidOn ? formatDate(r.paidOn, me.calendar, am) : "—"}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[r.status]}>{t(`status.${r.status}`)}</ObjectStatus>
                {r.status === "Submitted" && !r.paidOn && <> <ObjectStatus tone="critical">{t("sugar.toPay")}</ObjectStatus></>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{runs.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** A payment run: the campaign and the date the cane is paid up to. The lines are worked out from the tickets, job cards and advances. */
export function RunForm() {
  const { t } = useTranslation();
  const { company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/sugar/payment-runs/new" });
  const { mode, sourceId } = formSource(search);
  const source = useQuery({ queryKey: ["sugar-run", sourceId], queryFn: () => api<CanePaymentRunDto>(`/api/sugar/payment-runs/${sourceId}`), enabled: !!sourceId });
  const setup = useSugarSetup();
  const save = useMutation({
    mutationFn: (body: object) => (mode === "edit" ? put<CanePaymentRunDto>(`/api/sugar/payment-runs/${sourceId}`, body)
      : post<CanePaymentRunDto>("/api/sugar/payment-runs", mode === "amend" ? { ...body, amendedFromId: sourceId } : body)),
    onSuccess: (x) => { invalidate(queryClient); void navigate({ to: "/sugar/payment-runs/$id", params: { id: x.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const s = source.data;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  if (setup.isPending) return <PageLoading />;
  const campaigns = setup.data?.campaigns ?? [];
  const submit = () => {
    const form = document.getElementById("run-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({ companyId: company.id, campaignId: f.campaignId, periodTo: f.periodTo, date: f.date, remark: f.remark ?? null });
  };

  return (
    <DynamicPage
      title={mode === "edit" && s ? t("sugar.editRun", { number: s.number ?? t("status.Draft") }) : t("sugar.newRun")}
      breadcrumb={<Link to="/sugar/payment-runs">{t("nav.canePayments")}</Link>}
      footer={<>
        {save.isError && <span className="error">{save.error.message}</span>}
        <button onClick={submit} disabled={save.isPending || (mode === "edit" && s?.status !== "Draft")}>{t("sugar.calculate")}</button>
        <button className="secondary" onClick={() => void (sourceId ? navigate({ to: "/sugar/payment-runs/$id", params: { id: sourceId } }) : navigate({ to: "/sugar/payment-runs" }))}>{t("common.cancel")}</button>
      </>}
    >
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {!setup.data?.prices.length && <MessageStrip tone="critical">{t("sugar.noPrices")} <Link to="/sugar/setup">{t("nav.estateSetup")}</Link></MessageStrip>}
      <form id="run-form" onSubmit={(e) => { e.preventDefault(); submit(); }} key={s?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("sugar.campaign")}<span className="required" aria-hidden>*</span>
              <select name="campaignId" required defaultValue={s?.campaignId ?? campaigns.find((c) => c.isCurrent)?.id ?? ""}>
                <option value="">—</option>{campaigns.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
              </select>
            </label>
            <label>{t("sugar.periodTo")}<span className="required" aria-hidden>*</span><DateField name="periodTo" required defaultValue={s?.periodTo ?? todayIso()} /></label>
            <label>{t("sugar.runDate")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={s?.date ?? todayIso()} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={s?.remark ?? ""} /></label>
          </div>
          <p className="muted small">{t("sugar.runHint")}</p>
        </section>
      </form>
    </DynamicPage>
  );
}

/** The bank list: one transfer for each account paid, members paid through their cooperative added to its transfer. */
function transfers(lines: PaymentLineDto[]) {
  const byPayee = new Map<string, { payTo: string; bankName?: string | null; bankAccount?: string | null; growers: number; net: number }>();
  for (const l of lines.filter((x) => x.net > 0)) {
    const key = `${l.payTo}|${l.bankAccount ?? ""}`;
    const was = byPayee.get(key) ?? { payTo: l.payTo, bankName: l.bankName, bankAccount: l.bankAccount, growers: 0, net: 0 };
    byPayee.set(key, { ...was, growers: was.growers + 1, net: was.net + l.net });
  }
  return [...byPayee.values()].sort((a, b) => a.payTo.localeCompare(b.payTo));
}

/** A payment run: each grower's cane, what is taken off, what is paid; submitted to the ledger, paid from the bank, or cancelled with everything put back. */
export function RunDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/sugar/payment-runs/$id" });
  const run = useQuery({ queryKey: ["sugar-run", id], queryFn: () => api<CanePaymentRunDto>(`/api/sugar/payment-runs/${id}`) });
  const [paying, setPaying] = useState(false);
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<CanePaymentRunDto>(`/api/sugar/payment-runs/${id}/${action}`),
    onSuccess: (x) => { queryClient.setQueryData(["sugar-run", id], x); invalidate(queryClient); } });
  const recalc = useMutation({
    mutationFn: (r: CanePaymentRunDto) => put<CanePaymentRunDto>(`/api/sugar/payment-runs/${id}`, { companyId: r.companyId, campaignId: r.campaignId, periodTo: r.periodTo, date: r.date, remark: r.remark ?? null }),
    onSuccess: (x) => { queryClient.setQueryData(["sugar-run", id], x); invalidate(queryClient); },
  });
  const pay = useMutation({ mutationFn: (body: object) => post<CanePaymentRunDto>(`/api/sugar/payment-runs/${id}/pay`, body),
    onSuccess: (x) => { queryClient.setQueryData(["sugar-run", id], x); invalidate(queryClient); setPaying(false); } });
  if (run.isPending) return <PageLoading />;
  if (run.isError) return <MessageStrip tone="negative">{run.error.message}</MessageStrip>;
  const r = run.data;
  const may = rightsOn(me, "sugar.payments");
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const bank = transfers(r.lines);

  return (
    <>
    <Dialog open={paying} title={t("sugar.recordPayment")} onClose={() => { pay.reset(); setPaying(false); }}
      footer={<><button type="submit" form="pay-form" disabled={pay.isPending}>{t("common.save")}</button>
        <button className="secondary" onClick={() => { pay.reset(); setPaying(false); }}>{t("common.cancel")}</button></>}>
      {paying && <form id="pay-form" className="dialog-form" onSubmit={(e) => {
        e.preventDefault(); const f = fieldsOf(e.currentTarget); pay.mutate({ paidOn: f.paidOn, account: f.account, reference: f.reference ?? null });
      }}>
        <p>{t("sugar.payNote", { amount: formatMoney(r.net), transfers: bank.length })}</p>
        <label>{t("sugar.paidOn")}<DateField name="paidOn" required defaultValue={todayIso() < r.date ? r.date : todayIso()} /></label>
        <label>{t("sugar.bankAccountCode")}<input name="account" required maxLength={20} defaultValue="1120" /></label>
        <label>{t("sugar.reference")}<input name="reference" maxLength={100} placeholder="CBE batch 7781" /></label>
        {pay.isError && <MessageStrip tone="negative">{pay.error.message}</MessageStrip>}
      </form>}
    </Dialog>
    <ObjectPage
      steps={documentSteps(t, r.status)}
      breadcrumb={<Link to="/sugar/payment-runs">{t("nav.canePayments")}</Link>}
      title={r.number ?? t("status.Draft")}
      subtitle={`${r.campaignName} · ${t("sugar.caneTo", { date: date(r.periodTo) })}`}
      status={<>
        <ObjectStatus tone={DOC_TONE[r.status]}>{t(`status.${r.status}`)}</ObjectStatus>
        {r.status === "Submitted" && <> <ObjectStatus tone={r.paidOn ? "positive" : "critical"}>{r.paidOn ? t("sugar.paid") : t("sugar.toPay")}</ObjectStatus></>}
      </>}
      kpis={[
        { label: t("sugar.caneTonnes"), value: tonnes(r.tonnes) },
        { label: t("sugar.gross"), value: formatMoney(r.gross) },
        { label: t("sugar.deductions"), value: formatMoney(r.charges + r.levy + r.withholding + r.advancesRecovered) },
        { label: t("sugar.netPay"), value: formatMoney(r.net), tone: "positive" },
      ]}
      quickActions={[
        { key: "growers", label: t("sugar.growers"), icon: Users, tone: "blue", section: "lines" },
        { key: "bank", label: t("sugar.bankList"), icon: Landmark, tone: "green", section: "bank" },
        { key: "print", label: t("sugar.printRun"), icon: Printer, tone: "slate",
          link: (className, content) => <Link to="/print/payment-run/$id" params={{ id }} className={className}>{content}</Link> },
      ]}
      actions={<>
        {r.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("fleet.submit")}</button>}
        {r.status === "Submitted" && !r.paidOn && may.submit && <button onClick={() => setPaying(true)}><Banknote className="icon" aria-hidden /> {t("sugar.recordPayment")}</button>}
        {r.status === "Draft" && may.create && <button className="secondary" onClick={() => recalc.mutate(r)} disabled={recalc.isPending}>{t("sugar.recalculate")}</button>}
        <LifecycleActions doc={r} canWrite={may.create} open={(mode) => void navigate({ to: "/sugar/payment-runs/new", search: { [mode]: id } })}
          deletePath={`/api/sugar/payment-runs/${id}`} onDeleted={() => { invalidate(queryClient); void navigate({ to: "/sugar/payment-runs" }); }} />
        <More>
          {r.status === "Submitted" && may.cancel && <button className="secondary" data-confirm={t("sugar.confirmCancelRun")} onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("sugar.cancelRun")}</button>}
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        {recalc.isError && <MessageStrip tone="negative">{recalc.error.message}</MessageStrip>}
        <AmendmentNotes doc={r} link={(to, number) => <Link to="/sugar/payment-runs/$id" params={{ id: to }}>{number}</Link>} />
        {r.status === "Draft" && <MessageStrip tone="information">{t("sugar.draftRunNote")}</MessageStrip>}
        {r.carriedForward > 0 && <MessageStrip tone="critical">{t("sugar.carriedForwardNote", { amount: formatMoney(r.carriedForward) })}</MessageStrip>}
        {r.paidOn && <MessageStrip tone="positive">{t("sugar.paidNote", { date: date(r.paidOn), account: r.paidFromAccount ?? "", reference: r.paymentReference ?? "—" })}</MessageStrip>}
      </>}
      sections={[
        { id: "lines", title: t("sugar.growersInBirr"), content: (
          <div className="table-scroll">
            <table className="table responsive">
              <thead><tr><th>{t("sugar.grower")}</th><th className="num">{t("sugar.caneTonnes")}</th><th className="num">{t("sugar.gross")}</th>
                <th className="num">{t("sugar.services")}</th><th className="num">{t("sugar.levy")}</th><th className="num">{t("sugar.wht")}</th><th className="num">{t("sugar.advancesRecovered")}</th>
                <th className="num">{t("sugar.netPay")}</th></tr></thead>
              <tbody>{r.lines.map((l) => (
                <tr key={l.growerId}>
                  <td data-label={t("sugar.grower")}><Link to="/sugar/growers/$id" params={{ id: l.growerId }}>{l.growerName}</Link>
                    <div className="muted small"><span className="mono">{l.growerCode}</span> · {t("sugar.loadsN", { n: l.loads })}{l.cooperativeName ? ` · ${l.cooperativeName}` : ""}</div></td>
                  <td data-label={t("sugar.caneTonnes")} className="num">{plain(l.tonnes, 3)}</td>
                  <td data-label={t("sugar.gross")} className="num">{formatAmount(l.gross)}
                    {l.quality !== 0 && <div className={`small ${l.quality < 0 ? "error" : "muted"}`}>{t("sugar.qualityOf", { amount: `${l.quality > 0 ? "+" : ""}${formatAmount(l.quality)}` })}</div>}</td>
                  <td data-label={t("sugar.services")} className="num" title={t("sugar.chargesTitle", { cutting: formatAmount(l.cutting), haulage: formatAmount(l.haulage), services: formatAmount(l.services) })}>
                    {l.charges ? formatAmount(l.charges) : "—"}</td>
                  <td data-label={t("sugar.levy")} className="num">{l.levy ? formatAmount(l.levy) : "—"}</td>
                  <td data-label={t("sugar.wht")} className="num">{l.withholding ? <>{formatAmount(l.withholding)}<div className="muted small">{plain(l.withholdingRatePercent)}%</div></> : "—"}</td>
                  <td data-label={t("sugar.advancesRecovered")} className="num">{l.advancesRecovered ? formatAmount(l.advancesRecovered) : "—"}</td>
                  <td data-label={t("sugar.netPay")} className="num strong">{formatAmount(l.net)}{l.carriedForward > 0 && <div className="error small">{t("sugar.carried", { amount: formatAmount(l.carriedForward) })}</div>}</td>
                </tr>
              ))}</tbody>
              <tfoot><tr className="strong">
                <td>{t("common.total")}</td><td className="num">{plain(r.tonnes, 3)}</td><td className="num">{formatAmount(r.gross)}</td>
                <td className="num">{formatAmount(r.charges)}</td><td className="num">{formatAmount(r.levy)}</td><td className="num">{formatAmount(r.withholding)}</td>
                <td className="num">{formatAmount(r.advancesRecovered)}</td><td className="num">{formatAmount(r.net)}</td>
              </tr></tfoot>
            </table>
          </div>
        ) },
        { id: "bank", title: t("sugar.bankList"), content: bank.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("sugar.payTo")}</th><th>{t("sugar.bankName")}</th><th>{t("sugar.bankAccount")}</th><th className="num">{t("sugar.growers")}</th><th className="num">{t("fields.amount")}</th></tr></thead>
            <tbody>{bank.map((b) => (
              <tr key={`${b.payTo}|${b.bankAccount ?? ""}`}>
                <td data-label={t("sugar.payTo")}>{b.payTo}</td>
                <td data-label={t("sugar.bankName")}>{b.bankName ?? "—"}</td>
                <td data-label={t("sugar.bankAccount")} className={b.bankAccount ? "mono" : "error"}>{b.bankAccount ?? t("sugar.noAccount")}</td>
                <td data-label={t("sugar.growers")} className="num">{b.growers}</td>
                <td data-label={t("fields.amount")} className="num strong">{formatMoney(b.net)}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{t("sugar.nothingToPay")}</div> },
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("sugar.campaign"), value: r.campaignName },
            { label: t("sugar.periodTo"), value: date(r.periodTo) },
            { label: t("sugar.runDate"), value: date(r.date) },
            { label: t("fleet.remark"), value: r.remark, hidden: !r.remark },
          ]} />
        ) },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "CanePaymentRun"),
      ]}
    />
    </>
  );
}

/** The run as signed on paper: every grower's line, the totals and the bank list. */
export function PrintRun() {
  const { t, i18n } = useTranslation();
  const { id } = useParams({ from: "/print/payment-run/$id" });
  const run = useQuery({ queryKey: ["sugar-run", id], queryFn: () => api<CanePaymentRunDto>(`/api/sugar/payment-runs/${id}`) });
  if (!run.data) return run.error ? <MessageStrip tone="negative">{run.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const r = run.data;
  const date = (iso: string) => formatDate(iso, "Both", i18n.language === "am").replace("\n", " ");
  return (
    <Voucher back={<Link to="/sugar/payment-runs/$id" params={{ id }} className="back">← {r.number ?? t("status.Draft")}</Link>} model={{
      title: t("sugar.printTitle"), subtitle: t("sugar.printTitleAm"), number: r.number ?? undefined, date: r.date, status: r.status, total: r.net, lines: [],
      fields: [
        { label: t("sugar.campaign"), value: r.campaignName },
        { label: t("sugar.periodTo"), value: date(r.periodTo) },
        ...(r.paidOn ? [{ label: t("sugar.paidOn"), value: `${date(r.paidOn)} · ${r.paymentReference ?? ""}` }] : []),
      ],
      body: <>
        <table className="table">
          <thead><tr><th>{t("sugar.grower")}</th><th className="num">{t("sugar.caneTonnes")}</th><th className="num">{t("sugar.gross")}</th><th className="num">{t("sugar.deductions")}</th>
            <th className="num">{t("sugar.netPay")}</th><th>{t("print.signature")}</th></tr></thead>
          <tbody>{r.lines.map((l) => (
            <tr key={l.growerId}>
              <td>{l.growerCode} · {l.growerName}<div className="small mono">{l.payTo !== l.growerName ? `${l.payTo} · ` : ""}{l.bankName ?? ""} {l.bankAccount ?? ""}</div></td>
              <td className="num">{plain(l.tonnes, 3)}</td><td className="num">{formatAmount(l.gross)}</td>
              <td className="num">{formatAmount(l.charges + l.levy + l.withholding + l.advancesRecovered)}</td><td className="num">{formatAmount(l.net)}</td><td className="sign-cell" />
            </tr>
          ))}</tbody>
          <tfoot><tr className="strong"><td>{t("common.total")}</td><td className="num">{plain(r.tonnes, 3)}</td><td className="num">{formatAmount(r.gross)}</td>
            <td className="num">{formatAmount(r.charges + r.levy + r.withholding + r.advancesRecovered)}</td><td className="num">{formatAmount(r.net)}</td><td /></tr></tfoot>
        </table>
        <table className="table">
          <tbody>
            <tr><td>{t("sugar.services")}</td><td className="num">{formatAmount(r.charges)}</td></tr>
            <tr><td>{t("sugar.levy")}</td><td className="num">{formatAmount(r.levy)}</td></tr>
            <tr><td>{t("sugar.wht")}</td><td className="num">{formatAmount(r.withholding)}</td></tr>
            <tr><td>{t("sugar.advancesRecovered")}</td><td className="num">{formatAmount(r.advancesRecovered)}</td></tr>
            {r.carriedForward > 0 && <tr><td>{t("sugar.carriedForward")}</td><td className="num">{formatAmount(r.carriedForward)}</td></tr>}
          </tbody>
        </table>
      </>,
      note: r.withholding > 0 ? t("sugar.printWhtNote") : undefined,
      signatures: [t("sugar.preparedBy"), t("sugar.checkedBy"), t("voucher.approved"), t("print.cashier")],
    }} />
  );
}
