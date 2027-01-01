import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { can, type LoanDto, type MemberDto, type SavingsAccountDto, type ShareTransactionDto } from "../../lib/types";
import { Dialog, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, PageLoading } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { LOAN_TONE, fieldsOf, invalidateMicrofinance, useBranches, useMembers, useSavingsProducts } from "./shared";

/** Members of the SACCO or clients of the MFI: who they are, their branch, and what they have saved and owe. */
export function MemberList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState("Active");
  const [branchId, setBranchId] = useState("");
  const [adding, setAdding] = useState(false);
  const members = useMembers(status);
  const branches = useBranches();
  const rows = useMemo(() => (members.data ?? []).filter((m) => (!branchId || m.branchId === branchId)
    && (!search.trim() || [m.fullName, m.number, m.phone, m.nationalId, m.groupName].some((x) => x?.toLowerCase().includes(search.trim().toLowerCase())))),
  [members.data, search, branchId]);
  const totals = useMemo(() => rows.reduce((a, m) => ({ savings: a.savings + m.savings, loans: a.loans + m.loansOutstanding }), { savings: 0, loans: 0 }), [rows]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <>
      <ListReport
        title={t("nav.members")}
        filters={
          <FilterBar>
            <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t("mf.searchHint")} /></FilterField>
            <FilterField label={t("mf.branch")}>
              <select value={branchId} onChange={(e) => setBranchId(e.target.value)}>
                <option value="">{t("ui.all")}</option>{branches.data?.map((b) => <option key={b.id} value={b.id}>{b.name}</option>)}
              </select>
            </FilterField>
            <FilterField label={t("fields.status")}>
              <select value={status} onChange={(e) => setStatus(e.target.value)}>
                <option value="">{t("ui.all")}</option><option value="Active">{t("mf.memberStatus.Active")}</option><option value="Exited">{t("mf.memberStatus.Exited")}</option>
              </select>
            </FilterField>
          </FilterBar>
        }
        messages={rows.length > 0 && <MessageStrip tone="information">{t("mf.memberTotals", { count: rows.length, savings: formatMoney(totals.savings), loans: formatMoney(totals.loans) })}</MessageStrip>}
        tableTitle={t("nav.members")}
        count={rows.length}
        toolbar={can(me, "microfinance.members.create") && <button onClick={() => setAdding(true)}>{t("mf.newMember")}</button>}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.name")}</th><th>{t("mf.branch")}</th><th>{t("mf.phone")}</th><th>{t("mf.joinedOn")}</th>
              <th className="num">{t("mf.savings")}</th><th className="num">{t("mf.loansOutstanding")}</th></tr></thead>
            <tbody>{rows.map((m) => (
              <tr key={m.id} className="navigable" onClick={() => void navigate({ to: "/savings-loans/members/$id", params: { id: m.id } })}>
                <td data-label={t("fields.number")}><Link to="/savings-loans/members/$id" params={{ id: m.id }} className="row-link" onClick={(e) => e.stopPropagation()}>
                  <span className="mono strong-link">{m.number}</span></Link></td>
                <td data-label={t("fields.name")} className="strong">{m.fullName}{m.groupName && <div className="muted small">{m.groupName}</div>}
                  {m.status === "Exited" && <span className="muted small"> · {t("mf.memberStatus.Exited")}</span>}</td>
                <td data-label={t("mf.branch")}>{m.branchName}</td>
                <td data-label={t("mf.phone")}>{m.phone ?? "—"}</td>
                <td data-label={t("mf.joinedOn")}>{formatDate(m.joinedOn, me.calendar, am)}</td>
                <td data-label={t("mf.savings")} className="num">{formatMoney(m.savings)}</td>
                <td data-label={t("mf.loansOutstanding")} className="num">{m.loansOutstanding ? formatMoney(m.loansOutstanding) : "—"}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{members.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>
      <MemberDialog open={adding} onClose={() => setAdding(false)} onSaved={(m) => { setAdding(false); void navigate({ to: "/savings-loans/members/$id", params: { id: m.id } }); }} />
    </>
  );
}

/** A new member, or one whose particulars change. */
function MemberDialog({ open, member, onClose, onSaved }: { open: boolean; member?: MemberDto; onClose: () => void; onSaved: (m: MemberDto) => void }) {
  const { t } = useTranslation();
  const { company } = useSession();
  const queryClient = useQueryClient();
  const branches = useBranches();
  const save = useMutation({
    mutationFn: (body: object) => (member ? put<MemberDto>(`/api/microfinance/members/${member.id}`, body) : post<MemberDto>("/api/microfinance/members", body)),
    onSuccess: (m) => { invalidateMicrofinance(queryClient); queryClient.setQueryData(["mf-member", m.id], m); onSaved(m); },
  });
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = fieldsOf(e.currentTarget);
    save.mutate({
      companyId: company!.id, firstName: f.firstName, fatherName: f.fatherName, grandfatherName: f.grandfatherName ?? null, gender: f.gender, dateOfBirth: f.dateOfBirth ?? null,
      phone: f.phone ?? null, nationalId: f.nationalId ?? null, address: f.address ?? null, branchId: f.branchId, joinedOn: f.joinedOn, employer: f.employer ?? null,
      groupName: f.groupName ?? null, remark: f.remark ?? null, language: f.language ?? "am",
    });
  };
  const m = member;
  return (
    <Dialog open={open} wide title={m ? m.fullName : t("mf.newMember")} onClose={onClose} footer={<>
      {save.isError && <span className="error">{save.error.message}</span>}
      <button type="submit" form="member-form" disabled={save.isPending}>{t("common.save")}</button>
      <button className="secondary" onClick={onClose}>{t("common.cancel")}</button>
    </>}>
      <form id="member-form" onSubmit={onSubmit} className="form-columns" key={m?.id ?? String(open)}>
        <label>{t("mf.firstName")}<span className="required" aria-hidden>*</span><input name="firstName" required defaultValue={m?.firstName} /></label>
        <label>{t("mf.fatherName")}<span className="required" aria-hidden>*</span><input name="fatherName" required defaultValue={m?.fatherName} /></label>
        <label>{t("mf.grandfatherName")}<input name="grandfatherName" defaultValue={m?.grandfatherName ?? ""} /></label>
        <label>{t("mf.gender")}<span className="required" aria-hidden>*</span>
          <select name="gender" required defaultValue={m?.gender ?? ""}>
            <option value="">—</option><option value="Female">{t("mf.genders.Female")}</option><option value="Male">{t("mf.genders.Male")}</option>
          </select>
        </label>
        <label>{t("mf.dateOfBirth")}<DateField name="dateOfBirth" defaultValue={m?.dateOfBirth ?? ""} /></label>
        <label>{t("mf.phone")}<input name="phone" type="tel" defaultValue={m?.phone ?? ""} placeholder="09…" /></label>
        <label>{t("mf.nationalId")}<input name="nationalId" defaultValue={m?.nationalId ?? ""} title={t("mf.nationalIdHint")} /></label>
        <label>{t("mf.branch")}<span className="required" aria-hidden>*</span>
          <select name="branchId" required defaultValue={m?.branchId ?? (branches.data?.length === 1 ? branches.data[0]?.id : "")}>
            <option value="">—</option>{branches.data?.filter((b) => b.isActive || b.id === m?.branchId).map((b) => <option key={b.id} value={b.id}>{b.name}</option>)}
          </select>
        </label>
        <label>{t("mf.joinedOn")}<span className="required" aria-hidden>*</span><DateField name="joinedOn" required defaultValue={m?.joinedOn ?? todayIso()} /></label>
        <label>{t("mf.employer")}<input name="employer" defaultValue={m?.employer ?? ""} /></label>
        <label>{t("mf.group")}<input name="groupName" defaultValue={m?.groupName ?? ""} title={t("mf.groupHint")} /></label>
        <label>{t("mf.smsLanguage")}<select name="language" defaultValue={m?.language ?? "am"}><option value="am">አማርኛ</option><option value="en">English</option></select></label>
        <label className="wide">{t("mf.address")}<input name="address" defaultValue={m?.address ?? ""} placeholder={t("mf.addressHint")} /></label>
        <label className="wide">{t("mf.remark")}<input name="remark" defaultValue={m?.remark ?? ""} /></label>
      </form>
      <p className="muted small">{t("mf.memberHint")}</p>
    </Dialog>
  );
}

/** A member: particulars, savings accounts with their balances, and loans. */
export function MemberDetail() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/savings-loans/members/$id" });
  const [editing, setEditing] = useState(false);
  const [opening, setOpening] = useState(false);
  const [exiting, setExiting] = useState(false);
  const member = useQuery({ queryKey: ["mf-member", id], queryFn: () => api<MemberDto>(`/api/microfinance/members/${id}`) });
  const accounts = useQuery({ queryKey: ["mf-accounts", company?.id, id],
    queryFn: () => api<SavingsAccountDto[]>(`/api/microfinance/savings-accounts?companyId=${company!.id}&memberId=${id}`), enabled: !!company });
  const loans = useQuery({ queryKey: ["mf-loans", company?.id, id], queryFn: () => api<LoanDto[]>(`/api/microfinance/loans?companyId=${company!.id}&memberId=${id}`),
    enabled: !!company && can(me, "microfinance.loans.read") });
  const products = useSavingsProducts();
  const shares = useQuery({ queryKey: ["mf-share-transactions", company?.id, id],
    queryFn: () => api<ShareTransactionDto[]>(`/api/microfinance/share-transactions?companyId=${company!.id}&memberId=${id}`), enabled: !!company });
  const open = useMutation({
    mutationFn: (body: object) => post<SavingsAccountDto>("/api/microfinance/savings-accounts", body),
    onSuccess: (a) => { invalidateMicrofinance(queryClient); setOpening(false); void navigate({ to: "/savings-loans/accounts/$id", params: { id: a.id } }); },
  });
  const exit = useMutation({
    mutationFn: (on: string) => post<MemberDto>(`/api/microfinance/members/${id}/exit`, { on }),
    onSuccess: (m) => { queryClient.setQueryData(["mf-member", id], m); invalidateMicrofinance(queryClient); setExiting(false); },
  });
  if (member.isPending) return <PageLoading />;
  if (member.isError) return <MessageStrip tone="negative">{member.error.message}</MessageStrip>;
  const m = member.data;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const held = new Set((accounts.data ?? []).filter((a) => a.status === "Open").map((a) => a.productId));
  const openable = (products.data ?? []).filter((p) => p.isActive && !held.has(p.id));
  const active = m.status === "Active";

  return (
    <>
      <ObjectPage
        breadcrumb={<Link to="/savings-loans/members">{t("nav.members")}</Link>}
        title={m.fullName}
        subtitle={`${m.number} · ${m.branchName}${m.groupName ? ` · ${m.groupName}` : ""}`}
        status={<ObjectStatus tone={active ? "positive" : "neutral"}>{t(`mf.memberStatus.${m.status}`)}</ObjectStatus>}
        kpis={[
          { label: t("mf.savings"), value: formatMoney(m.savings) },
          { label: t("mf.loansOutstanding"), value: formatMoney(m.loansOutstanding), tone: m.loansOutstanding ? "information" : undefined },
          { label: t("mf.shares"), value: m.shares ? t("mf.sharesCount", { count: m.shares }) : "—" },
          { label: t("mf.joinedOn"), value: date(m.joinedOn) },
        ]}
        actions={<>
          {active && can(me, "microfinance.loans.create") && <button onClick={() => void navigate({ to: "/savings-loans/loans/new", search: { member: id } })}>{t("mf.applyLoan")}</button>}
          {active && can(me, "microfinance.savings.open") && openable.length > 0 && <button className="secondary" onClick={() => setOpening(true)}>{t("mf.openAccount")}</button>}
          {can(me, "microfinance.members.edit") && <More>
            <button className="secondary" onClick={() => setEditing(true)}>{t("lifecycle.edit")}</button>
            {active && <button className="secondary" onClick={() => setExiting(true)}>{t("mf.exitMember")}</button>}
          </More>}
        </>}
        messages={!active && m.exitedOn && <MessageStrip tone="information">{t("mf.exitedOn", { date: date(m.exitedOn) })}</MessageStrip>}
        sections={[
          { id: "savings", title: t("mf.savingsAccounts"), content: accounts.data?.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("fields.number")}</th><th>{t("mf.product")}</th><th>{t("mf.openedOn")}</th><th>{t("fields.status")}</th><th className="num">{t("mf.balance")}</th></tr></thead>
              <tbody>{accounts.data.map((a) => (
                <tr key={a.id} className="navigable" onClick={() => void navigate({ to: "/savings-loans/accounts/$id", params: { id: a.id } })}>
                  <td data-label={t("fields.number")} className="mono">{a.number}</td>
                  <td data-label={t("mf.product")}>{a.productCode} · {t(`mf.kinds.${a.kind}`)}</td>
                  <td data-label={t("mf.openedOn")}>{date(a.openedOn)}</td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={a.status === "Open" ? "positive" : "neutral"}>{t(`mf.accountStatus.${a.status}`)}</ObjectStatus></td>
                  <td data-label={t("mf.balance")} className="num strong">{formatMoney(a.balance)}</td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("mf.noAccounts")}</div> },
          { id: "loans", title: t("nav.mfLoans"), hidden: !can(me, "microfinance.loans.read"), content: loans.data?.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("fields.number")}</th><th>{t("mf.product")}</th><th>{t("mf.appliedOn")}</th><th className="num">{t("mf.principal")}</th>
                <th className="num">{t("mf.outstanding")}</th><th>{t("fields.status")}</th></tr></thead>
              <tbody>{loans.data.map((l) => (
                <tr key={l.id} className="navigable" onClick={() => void navigate({ to: "/savings-loans/loans/$id", params: { id: l.id } })}>
                  <td data-label={t("fields.number")} className="mono">{l.number ?? t("status.Draft")}</td>
                  <td data-label={t("mf.product")}>{l.productCode}</td>
                  <td data-label={t("mf.appliedOn")}>{date(l.appliedOn)}</td>
                  <td data-label={t("mf.principal")} className="num">{formatMoney(l.principal)}</td>
                  <td data-label={t("mf.outstanding")} className="num">{l.status === "Active" ? formatMoney(l.outstanding) : "—"}</td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={LOAN_TONE[l.status]}>{t(`mf.loanStatus.${l.status}`)}</ObjectStatus>
                    {l.daysInArrears > 0 && <div className="muted small">{t("mf.daysLate", { count: l.daysInArrears })}</div>}</td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("mf.noLoans")}</div> },
          { id: "general", title: t("ui.general"), content: (
            <Fields items={[
              { label: t("mf.gender"), value: t(`mf.genders.${m.gender}`) },
              { label: t("mf.dateOfBirth"), value: m.dateOfBirth ? date(m.dateOfBirth) : null, hidden: !m.dateOfBirth },
              { label: t("mf.phone"), value: m.phone, hidden: !m.phone },
              { label: t("mf.nationalId"), value: m.nationalId, hidden: !m.nationalId },
              { label: t("mf.address"), value: m.address, hidden: !m.address },
              { label: t("mf.employer"), value: m.employer, hidden: !m.employer },
              { label: t("mf.group"), value: m.groupName, hidden: !m.groupName },
              { label: t("mf.remark"), value: m.remark, hidden: !m.remark },
              { label: t("mf.smsLanguage"), value: m.language === "en" ? "English" : "አማርኛ" },
            ]} />
          ) },
          { id: "shares", title: t("mf.shares"), content: shares.data?.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("fleet.date")}</th><th>{t("fields.number")}</th><th>{t("mf.entry")}</th><th className="num">{t("mf.shares")}</th><th className="num">{t("fields.amount")}</th><th>{t("fields.status")}</th></tr></thead>
              <tbody>{shares.data.map((x) => (
                <tr key={x.id} className={x.status === "Cancelled" ? "muted" : undefined}>
                  <td data-label={t("fleet.date")}>{date(x.date)}</td>
                  <td data-label={t("fields.number")} className="mono">{x.number}</td>
                  <td data-label={t("mf.entry")}>{t(`mf.shareKinds.${x.kind}`)}{x.takenOn && ` · ${t("mf.oldSystem")}`}{x.reference && <div className="muted small">{x.reference}</div>}</td>
                  <td data-label={t("mf.shares")} className="num">{x.kind === "Redemption" ? -x.shares : x.shares}</td>
                  <td data-label={t("fields.amount")} className="num">{formatMoney(x.amount)}</td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={x.status === "Submitted" ? "positive" : "negative"}>{t(`status.${x.status}`)}</ObjectStatus></td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("mf.noShares")} {can(me, "microfinance.shares.transact") && active && <Link to="/savings-loans/shares">{t("nav.mfShares")}</Link>}</div> },
          ...attachmentsSection(t, me, id),
          ...historySection(t, me, id, "Member"),
        ]}
      />
      <MemberDialog open={editing} member={m} onClose={() => setEditing(false)} onSaved={() => setEditing(false)} />
      <Dialog open={opening} title={t("mf.openAccount")} onClose={() => setOpening(false)} footer={<>
        {open.isError && <span className="error">{open.error.message}</span>}
        <button type="submit" form="open-form" disabled={open.isPending}>{t("mf.openAccount")}</button>
        <button className="secondary" onClick={() => setOpening(false)}>{t("common.cancel")}</button>
      </>}>
        <form id="open-form" className="form-columns" onSubmit={(e) => {
          e.preventDefault();
          const f = fieldsOf(e.currentTarget);
          open.mutate({ memberId: id, productId: f.productId, openedOn: f.openedOn });
        }}>
          <label>{t("mf.product")}<span className="required" aria-hidden>*</span>
            <select name="productId" required>{openable.map((p) => <option key={p.id} value={p.id}>{p.code} · {p.name}</option>)}</select>
          </label>
          <label>{t("mf.openedOn")}<span className="required" aria-hidden>*</span><DateField name="openedOn" required defaultValue={todayIso()} /></label>
        </form>
      </Dialog>
      <Dialog open={exiting} title={t("mf.exitMember")} onClose={() => setExiting(false)} footer={<>
        {exit.isError && <span className="error">{exit.error.message}</span>}
        <button type="submit" form="exit-form" className="danger" disabled={exit.isPending}>{t("mf.exitMember")}</button>
        <button className="secondary" onClick={() => setExiting(false)}>{t("common.cancel")}</button>
      </>}>
        <form id="exit-form" className="form-columns" onSubmit={(e) => { e.preventDefault(); exit.mutate(fieldsOf(e.currentTarget).on!); }}>
          <label>{t("mf.exitDate")}<span className="required" aria-hidden>*</span><DateField name="on" required defaultValue={todayIso()} /></label>
        </form>
        <p className="muted small">{t("mf.exitHint")}</p>
      </Dialog>
    </>
  );
}
