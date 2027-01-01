import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { FileText, HandCoins, Map as MapIcon, Users } from "lucide-react";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useParties } from "../../lib/queries";
import { can } from "../../lib/types";
import { DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, ObjectPage, ObjectStatus, useStepFlow, PageLoading } from "../../ui/fiori";
import { NewParty } from "../../app/NewParty";
import { DateField } from "../../app/DateField";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import {
  DOC_TONE, fieldsOf, ha, num, plain, tonnes, useCaneFields, useGrowers, useSugarSetup, type GrowerAdvanceDto, type GrowerDto, type GrowerKind, type GrowerStatementDto,
} from "./shared";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["sugar-growers", "sugar-grower", "sugar-statement"]) void queryClient.invalidateQueries({ queryKey: [key] });
};

/** Outgrowers and their cooperatives: the plots they farm for the factory, what they still owe on advances and what the factory owes them. */
export function GrowerList() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [q, setQ] = useState("");
  const [kind, setKind] = useState("");
  const growers = useGrowers();
  const rows = useMemo(() => (growers.data ?? []).filter((g) => (!kind || g.kind === kind)
    && (!q || `${g.code} ${g.name} ${g.village ?? ""} ${g.cooperativeName ?? ""}`.toLowerCase().includes(q.toLowerCase()))), [growers.data, kind, q]);
  const totals = useMemo(() => rows.reduce((a, g) => ({ ha: a.ha + g.plotHa, advances: a.advances + g.advanceBalance, unpaid: a.unpaid + g.unpaid }), { ha: 0, advances: 0, unpaid: 0 }), [rows]);
  if (!company) return <p>{t("common.noCompany")}</p>;

  return (
    <ListReport
      title={t("nav.growers")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input value={q} onChange={(e) => setQ(e.target.value)} placeholder={t("sugar.searchGrowers")} /></FilterField>
          <FilterField label={t("fleet.kind")}>
            <select value={kind} onChange={(e) => setKind(e.target.value)}>
              <option value="">{t("ui.all")}</option>{(["Individual", "Cooperative"] as const).map((k) => <option key={k} value={k}>{t(`sugar.growerKinds.${k}`)}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={rows.length > 0 && <MessageStrip tone="information">
        {t("sugar.growerTotals", { growers: rows.length, ha: plain(totals.ha), advances: formatMoney(totals.advances), unpaid: formatMoney(totals.unpaid) })}
      </MessageStrip>}
      tableTitle={t("nav.growers")}
      count={rows.length}
      toolbar={can(me, "sugar.growers.edit") && <button onClick={() => void navigate({ to: "/sugar/growers/new" })}>{t("sugar.newGrower")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("sugar.code")}</th><th>{t("fields.name")}</th><th>{t("fleet.kind")}</th><th>{t("sugar.cooperative")}</th><th>{t("sugar.village")}</th>
            <th className="num">{t("sugar.plots")}</th><th className="num">{t("sugar.advanceBalance")}</th><th className="num">{t("sugar.unpaid")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((g) => (
            <tr key={g.id} className="navigable" onClick={() => void navigate({ to: "/sugar/growers/$id", params: { id: g.id } })}>
              <td data-label={t("sugar.code")}><Link to="/sugar/growers/$id" params={{ id: g.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{g.code}</span></Link></td>
              <td data-label={t("fields.name")}>{g.name}{g.tin && <div className="muted small">{t("fields.tin")} {g.tin}</div>}</td>
              <td data-label={t("fleet.kind")}>{t(`sugar.growerKinds.${g.kind}`)}</td>
              <td data-label={t("sugar.cooperative")}>{g.cooperativeName ?? "—"}</td>
              <td data-label={t("sugar.village")}>{g.village ?? "—"}</td>
              <td data-label={t("sugar.plots")} className="num">{g.plots ? `${g.plots} · ${ha(g.plotHa)}` : "—"}</td>
              <td data-label={t("sugar.advanceBalance")} className="num">{g.advanceBalance ? formatMoney(g.advanceBalance) : "—"}</td>
              <td data-label={t("sugar.unpaid")} className="num">{g.unpaid ? formatMoney(g.unpaid) : "—"}</td>
              <td data-label={t("fields.status")}>{g.isActive ? <ObjectStatus tone="positive">{t("status.Active")}</ObjectStatus> : <ObjectStatus tone="neutral">{t("status.Inactive")}</ObjectStatus>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{growers.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** A grower registered against a supplier: the contract, the cooperative, the levy and where the money is paid. */
export function GrowerForm() {
  const { t } = useTranslation();
  const flow = useStepFlow("grower-form");
  const { company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { edit } = useSearch({ from: "/sugar/growers/new" });
  const source = useQuery({ queryKey: ["sugar-grower", edit], queryFn: () => api<GrowerDto>(`/api/sugar/growers/${edit}`), enabled: !!edit });
  const growers = useGrowers();
  const parties = useParties();
  const [kind, setKind] = useState<GrowerKind | null>(null);
  const [coopId, setCoopId] = useState<string | null>(null);
  const [partyId, setPartyId] = useState<string | null>(null);
  const [adding, setAdding] = useState(false);
  const save = useMutation({
    mutationFn: (body: object) => (edit ? put<GrowerDto>(`/api/sugar/growers/${edit}`, body) : post<GrowerDto>("/api/sugar/growers", body)),
    onSuccess: (g) => { invalidate(queryClient); void navigate({ to: "/sugar/growers/$id", params: { id: g.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const s = source.data;
  if (edit && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  if (growers.isPending || parties.isPending) return <PageLoading />;
  const k = kind ?? s?.kind ?? "Individual";
  const coop = coopId ?? s?.cooperativeId ?? "";
  const taken = new Set(growers.data?.map((g) => g.partyId));
  const suppliers = parties.data?.filter((p) => p.type !== "Customer" && (!taken.has(p.id) || p.id === s?.partyId)) ?? [];
  const pid = partyId ?? s?.partyId ?? "";
  const party = parties.data?.find((p) => p.id === pid);
  const cooperatives = growers.data?.filter((g) => g.kind === "Cooperative" && g.id !== s?.id && (g.isActive || g.id === s?.cooperativeId)) ?? [];
  const hasMembers = !!s && growers.data?.some((g) => g.cooperativeId === s.id);

  const submit = () => {
    const form = document.getElementById("grower-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({
      companyId: company.id, partyId: pid, code: f.code, kind: k, cooperativeId: k === "Individual" && coop ? coop : null,
      levyPerTonne: k === "Cooperative" ? num(f.levyPerTonne) : null, payToCooperative: k === "Individual" && !!coop && f.payToCooperative === "on",
      contractNumber: f.contractNumber ?? null, contractDate: f.contractDate ?? null, landHa: num(f.landHa), village: f.village ?? null,
      bankName: f.bankName ?? null, bankAccount: f.bankAccount ?? null, remark: f.remark ?? null, isActive: s ? f.isActive === "on" : true,
    });
  };

  return (
    <DynamicPage
      title={s ? t("sugar.editGrower", { name: s.name }) : t("sugar.newGrower")}
      breadcrumb={<Link to="/sugar/growers">{t("nav.growers")}</Link>}
      footer={flow.footer({ onCancel: () => void (s ? navigate({ to: "/sugar/growers/$id", params: { id: s.id } }) : navigate({ to: "/sugar/growers" })), before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <><button onClick={submit} disabled={save.isPending || !pid}>{t("common.save")}</button></> })}
    >
      <NewParty open={adding} type="Supplier" onClose={() => setAdding(false)} onSaved={(p) => { setAdding(false); setPartyId(p.id); }} />
      {flow.stepper}
      <form id="grower-form" onSubmit={(e) => { e.preventDefault(); submit(); }} key={s?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("sugar.supplier")}<span className="required" aria-hidden>*</span>
              <select required value={pid} disabled={!!s} onChange={(e) => (e.target.value === "+" ? setAdding(true) : setPartyId(e.target.value))}>
                <option value="">—</option>
                {suppliers.map((p) => <option key={p.id} value={p.id}>{p.name}{p.tin ? ` · ${p.tin}` : ""}</option>)}
                <option value="+">{t("inv.newSupplier")}…</option>
              </select>
            </label>
            <label>{t("sugar.code")}<span className="required" aria-hidden>*</span><input name="code" required maxLength={30} defaultValue={s?.code ?? ""} placeholder="OG-014" /></label>
            <label>{t("fleet.kind")}
              <select value={k} disabled={hasMembers} onChange={(e) => setKind(e.target.value as GrowerKind)}>
                {(["Individual", "Cooperative"] as const).map((x) => <option key={x} value={x}>{t(`sugar.growerKinds.${x}`)}</option>)}
              </select>
            </label>
            {k === "Individual" && <label>{t("sugar.cooperative")}
              <select value={coop} onChange={(e) => setCoopId(e.target.value)}>
                <option value="">{t("sugar.noCooperative")}</option>{cooperatives.map((g) => <option key={g.id} value={g.id}>{g.code} · {g.name}</option>)}
              </select>
            </label>}
            {k === "Cooperative" && <label>{t("sugar.levyPerTonne")}<input type="number" name="levyPerTonne" step="0.01" min="0" defaultValue={s?.levyPerTonne || ""} /></label>}
            <label>{t("sugar.landHa")}<input type="number" name="landHa" step="0.01" min="0.01" defaultValue={s?.landHa ?? ""} /></label>
            <label>{t("sugar.village")}<input name="village" maxLength={140} defaultValue={s?.village ?? ""} /></label>
            {s && <label className="check"><input type="checkbox" name="isActive" defaultChecked={s.isActive} /> {t("status.Active")}</label>}
          </div>
          {party && <p className="muted small">{t(party.transactionType === "B2B" || party.transactionType === "B2G" ? "sugar.withheldOn" : "sugar.notWithheldOn",
            { type: party.transactionType })}{!party.tin && (party.transactionType === "B2B" || party.transactionType === "B2G") && ` ${t("sugar.noTinWarning")}`}</p>}
        </section>
        <section className="object-section">
          <h2>{t("sugar.contract")}</h2>
          <div className="form-columns">
            <label>{t("sugar.contractNumber")}<input name="contractNumber" maxLength={60} defaultValue={s?.contractNumber ?? ""} /></label>
            <label>{t("sugar.contractDate")}<DateField name="contractDate" defaultValue={s?.contractDate ?? ""} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={s?.remark ?? ""} /></label>
          </div>
        </section>
        <section className="object-section">
          <h2>{t("sugar.payment")}</h2>
          <div className="form-columns">
            <label>{t("sugar.bankName")}<input name="bankName" maxLength={100} defaultValue={s?.bankName ?? ""} placeholder="CBE" /></label>
            <label>{t("sugar.bankAccount")}<input name="bankAccount" maxLength={40} defaultValue={s?.bankAccount ?? ""} /></label>
            {k === "Individual" && !!coop && <label className="check"><input type="checkbox" name="payToCooperative" defaultChecked={s?.payToCooperative ?? false} /> {t("sugar.payToCooperative")}</label>}
          </div>
        </section>
      </form>
    </DynamicPage>
  );
}

/** A grower: the plots, the members of a cooperative, the advances and the statement of what the factory owes. */
export function GrowerDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const { id } = useParams({ from: "/sugar/growers/$id" });
  const grower = useQuery({ queryKey: ["sugar-grower", id], queryFn: () => api<GrowerDto>(`/api/sugar/growers/${id}`) });
  const growers = useGrowers();
  const fields = useCaneFields();
  const setup = useSugarSetup();
  const advances = useQuery({ queryKey: ["sugar-advances", grower.data?.companyId, id],
    queryFn: () => api<GrowerAdvanceDto[]>(`/api/sugar/advances?companyId=${grower.data!.companyId}&growerId=${id}`), enabled: !!grower.data && can(me, "sugar.advances.read") });
  const campaign = setup.data?.campaigns.find((c) => c.isCurrent);
  const [from, setFrom] = useState<string | null>(null);
  const [to, setTo] = useState(todayIso());
  const start = from ?? campaign?.startsOn ?? `${todayIso().slice(0, 4)}-01-01`;
  const statement = useQuery({ queryKey: ["sugar-statement", id, start, to],
    queryFn: () => api<GrowerStatementDto>(`/api/sugar/growers/${id}/statement?from=${start}&to=${to}`), enabled: !setup.isPending && start <= to });
  if (grower.isPending) return <PageLoading />;
  if (grower.isError) return <MessageStrip tone="negative">{grower.error.message}</MessageStrip>;
  const g = grower.data;
  const am = i18n.language === "am";
  const date = (iso?: string | null) => (iso ? formatDate(iso, me.calendar, am) : "—");
  const plots = fields.data?.filter((f) => f.growerId === id) ?? [];
  const members = g.kind === "Cooperative" ? growers.data?.filter((m) => m.cooperativeId === id) ?? [] : [];
  const mayAdvance = can(me, "sugar.advances.create") && g.isActive;
  const st = statement.data;

  return (
    <ObjectPage
      breadcrumb={<Link to="/sugar/growers">{t("nav.growers")}</Link>}
      title={g.name}
      subtitle={`${g.code} · ${t(`sugar.growerKinds.${g.kind}`)}${g.cooperativeName ? ` · ${g.cooperativeName}` : ""}`}
      status={g.isActive ? <ObjectStatus tone="positive">{t("status.Active")}</ObjectStatus> : <ObjectStatus tone="neutral">{t("status.Inactive")}</ObjectStatus>}
      kpis={[
        { label: t("sugar.plots"), value: `${g.plots} · ${ha(g.plotHa)}` },
        { label: t("sugar.advanceBalance"), value: formatMoney(g.advanceBalance), tone: g.advanceBalance > 0 ? "critical" : undefined },
        { label: t("sugar.unpaid"), value: formatMoney(g.unpaid), tone: g.unpaid > 0 ? "information" : undefined },
        ...(st ? [{ label: t("sugar.unpaidTonnes"), value: tonnes(st.unpaidTonnes) }] : []),
      ]}
      quickActions={[
        { key: "advance", label: t("sugar.newAdvance"), icon: HandCoins, tone: "amber", hidden: !mayAdvance,
          link: (className, content) => <Link to="/sugar/advances/new" search={{ grower: id }} className={className}>{content}</Link> },
        { key: "statement", label: t("sugar.statement"), icon: FileText, tone: "blue", section: "statement" },
        { key: "plots", label: t("sugar.plots"), icon: MapIcon, tone: "green", section: "plots" },
        { key: "members", label: t("sugar.members"), icon: Users, tone: "purple", section: "members" },
      ]}
      actions={can(me, "sugar.growers.edit") && <button className="secondary" onClick={() => void navigate({ to: "/sugar/growers/new", search: { edit: id } })}>{t("ui.edit")}</button>}
      messages={g.kind === "Individual" && !g.cooperativeId && !g.bankAccount && <MessageStrip tone="critical">{t("sugar.noBankAccount")}</MessageStrip>}
      sections={[
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("fields.tin"), value: g.tin ?? "—" },
            { label: t("sugar.withholding"), value: t(g.isSubjectToWithholding ? "sugar.withheld" : "sugar.notWithheld") },
            { label: t("sugar.cooperative"), value: g.cooperativeId ? <Link to="/sugar/growers/$id" params={{ id: g.cooperativeId }}>{g.cooperativeName}</Link> : null, hidden: !g.cooperativeId },
            { label: t("sugar.levyPerTonne"), value: formatMoney(g.levyPerTonne), hidden: g.kind !== "Cooperative" },
            { label: t("sugar.contractNumber"), value: g.contractNumber, hidden: !g.contractNumber },
            { label: t("sugar.contractDate"), value: date(g.contractDate), hidden: !g.contractDate },
            { label: t("sugar.landHa"), value: ha(g.landHa), hidden: g.landHa == null },
            { label: t("sugar.village"), value: g.village, hidden: !g.village },
            { label: t("sugar.bankName"), value: g.bankName, hidden: !g.bankName },
            { label: t("sugar.bankAccount"), value: g.bankAccount ? <span className="mono">{g.bankAccount}</span> : null, hidden: !g.bankAccount },
            { label: t("sugar.paidThrough"), value: g.payToCooperative ? g.cooperativeName : null, hidden: !g.payToCooperative },
            { label: t("sugar.supplier"), value: <Link to="/accounting/parties/$id" params={{ id: g.partyId }}>{g.name}</Link> },
            { label: t("fleet.remark"), value: g.remark, hidden: !g.remark },
          ]} />
        ) },
        { id: "plots", title: t("sugar.plots"), content: plots.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("sugar.field")}</th><th>{t("sugar.section")}</th><th className="num">{t("sugar.netArea")}</th><th>{t("sugar.crop")}</th><th className="num">{t("sugar.caneTonnes")}</th></tr></thead>
            <tbody>{plots.map((f) => (
              <tr key={f.id} className="navigable" onClick={() => void navigate({ to: "/sugar/fields/$id", params: { id: f.id } })}>
                <td data-label={t("sugar.field")}><Link to="/sugar/fields/$id" params={{ id: f.id }} className="mono strong-link" onClick={(e) => e.stopPropagation()}>{f.number}</Link></td>
                <td data-label={t("sugar.section")}>{f.sectionCode}</td>
                <td data-label={t("sugar.netArea")} className="num">{ha(f.netHa)}</td>
                <td data-label={t("sugar.crop")}>{f.currentCrop ? `${f.currentCrop.varietyCode} · ${t(f.currentCrop.cycle === 0 ? "sugar.plantCane" : "sugar.ratoonN", { n: f.currentCrop.cycle })}` : t("sugar.fieldState.Fallow")}</td>
                <td data-label={t("sugar.caneTonnes")} className="num">{tonnes(f.currentCrop?.tonnes)}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{t("sugar.noPlots")}</div> },
        { id: "members", title: t("sugar.members"), hidden: g.kind !== "Cooperative", content: members.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("sugar.code")}</th><th>{t("fields.name")}</th><th className="num">{t("sugar.plots")}</th><th>{t("sugar.paidThrough")}</th><th className="num">{t("sugar.unpaid")}</th></tr></thead>
            <tbody>{members.map((m) => (
              <tr key={m.id} className="navigable" onClick={() => void navigate({ to: "/sugar/growers/$id", params: { id: m.id } })}>
                <td data-label={t("sugar.code")}><Link to="/sugar/growers/$id" params={{ id: m.id }} className="mono strong-link" onClick={(e) => e.stopPropagation()}>{m.code}</Link></td>
                <td data-label={t("fields.name")}>{m.name}</td>
                <td data-label={t("sugar.plots")} className="num">{m.plots} · {ha(m.plotHa)}</td>
                <td data-label={t("sugar.paidThrough")}>{m.payToCooperative ? t("sugar.cooperative") : t("sugar.ownAccount")}</td>
                <td data-label={t("sugar.unpaid")} className="num">{formatMoney(m.unpaid)}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{t("sugar.noMembers")}</div> },
        { id: "advances", title: t("nav.growerAdvances"), hidden: !can(me, "sugar.advances.read"), content: advances.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("fleet.kind")}</th><th>{t("sugar.description")}</th><th className="num">{t("fields.amount")}</th>
              <th className="num">{t("sugar.balance")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{advances.data.map((a) => (
              <tr key={a.id} className="navigable" onClick={() => void navigate({ to: "/sugar/advances/$id", params: { id: a.id } })}>
                <td data-label={t("fields.number")}><Link to="/sugar/advances/$id" params={{ id: a.id }} className="mono strong-link" onClick={(e) => e.stopPropagation()}>{a.number ?? t("status.Draft")}</Link></td>
                <td data-label={t("fleet.date")}>{date(a.date)}</td>
                <td data-label={t("fleet.kind")}>{t(`sugar.advanceKinds.${a.kind}`)}</td>
                <td data-label={t("sugar.description")}>{a.description}</td>
                <td data-label={t("fields.amount")} className="num">{formatMoney(a.amount)}</td>
                <td data-label={t("sugar.balance")} className="num">{formatMoney(a.balance)}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[a.status]}>{t(`status.${a.status}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{advances.isPending && advances.fetchStatus !== "idle" ? t("common.loading") : t("common.empty")}</div> },
        { id: "statement", title: t("sugar.statement"), content: (
          <>
            <FilterBar>
              <FilterField label={t("fleet.from")}><DateField value={start} onChange={(e) => setFrom(e.target.value)} /></FilterField>
              <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
            </FilterBar>
            {statement.isError && <MessageStrip tone="negative">{statement.error.message}</MessageStrip>}
            {st && <>
              <MessageStrip tone={st.owed > 0 ? "information" : st.owed < 0 ? "critical" : "positive"}>
                {st.owed > 0 ? t("sugar.factoryOwes", { amount: formatMoney(st.owed) }) : st.owed < 0 ? t("sugar.growerOwes", { amount: formatMoney(-st.owed) }) : t("sugar.allSettled")}
              </MessageStrip>
              <table className="table responsive">
                <thead><tr><th>{t("fleet.date")}</th><th>{t("fields.number")}</th><th>{t("sugar.description")}</th><th className="num">{t("sugar.caneTonnes")}</th>
                  <th className="num">{t("fields.amount")}</th><th className="num">{t("sugar.owed")}</th></tr></thead>
                <tbody>
                  <tr className="muted"><td colSpan={5}>{t("sugar.opening")}</td><td className="num">{formatMoney(st.opening)}</td></tr>
                  {st.lines.map((l, i) => (
                    <tr key={i}>
                      <td data-label={t("fleet.date")}>{date(l.date)}</td>
                      <td data-label={t("fields.number")} className="mono">{l.documentId && l.number ? <StatementLink kind={l.kind} id={l.documentId} number={l.number} /> : l.number ?? "—"}</td>
                      <td data-label={t("sugar.description")}>{t(`sugar.statementKinds.${l.kind}`)} · {l.description}</td>
                      <td data-label={t("sugar.caneTonnes")} className="num">{l.tonnes != null ? plain(l.tonnes, 3) : ""}</td>
                      <td data-label={t("fields.amount")} className="num">{l.amount ? formatMoney(l.amount) : ""}</td>
                      <td data-label={t("sugar.owed")} className="num">{formatMoney(l.owed)}</td>
                    </tr>
                  ))}
                </tbody>
                <tfoot><tr className="strong"><td colSpan={3}>{t("sugar.statementTotals", { gross: formatMoney(st.gross), deductions: formatMoney(st.deductions), paid: formatMoney(st.paid) })}</td>
                  <td className="num">{plain(st.tonnes, 3)}</td><td /><td className="num">{formatMoney(st.owed)}</td></tr></tfoot>
              </table>
            </>}
          </>
        ) },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "Grower"),
      ]}
    />
  );
}

function StatementLink({ kind, id, number }: { kind: string; id: string; number: string }) {
  if (kind === "Cane") return <Link to="/sugar/tickets/$id" params={{ id }}>{number}</Link>;
  if (kind === "Advance") return <Link to="/sugar/advances/$id" params={{ id }}>{number}</Link>;
  return <Link to="/sugar/payment-runs/$id" params={{ id }}>{number}</Link>;
}
