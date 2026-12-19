import { Link } from "@tanstack/react-router";
import { useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { can } from "../../lib/types";
import { FilterBar, FilterField, ListReport, MessageStrip } from "../../ui/fiori";
import { BOXES, OUTGOING_SHOWN, type OutgoingPage } from "./model";
import { OutgoingTable, Pager } from "./parts";
import { DateField } from "../../app/DateField";

/** The Documentation Office's register of letters and memos, from their signer's approval on. */
export function OutgoingLetters() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const [filter, setFilter] = useState({ show: "open", kind: "", search: "", from: "", to: "", page: 1 });
  const set = (change: Partial<typeof filter>) => setFilter((f) => ({ ...f, page: 1, ...change }));
  const query = new URLSearchParams(Object.entries(filter).filter(([, v]) => v !== "").map(([k, v]) => [k, String(v)]));
  const letters = useQuery({ queryKey: ["outgoing", company?.id, filter], enabled: !!company, placeholderData: keepPreviousData,
    queryFn: () => api<OutgoingPage>(`/api/letters/outgoing?companyId=${company!.id}&${query.toString()}`) });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const rows = letters.data?.items ?? [];
  return (
    <ListReport title={t("nav.outgoingLetters")} tableTitle={t("nav.outgoingLetters")} count={letters.data?.total ?? 0}
      filters={<FilterBar>
        <FilterField label={t("letters.search")}><input type="search" value={filter.search} placeholder={t("letters.searchOutHint")} onChange={(e) => set({ search: e.target.value })} /></FilterField>
        <FilterField label={t("fields.status")}><select value={filter.show} onChange={(e) => set({ show: e.target.value })}>
          {OUTGOING_SHOWN.map((s) => <option key={s} value={s}>{t(s === "all" ? "ui.all" : s === "open" ? "letters.toSend" : s === "undelivered" ? "letters.undelivered" : `letters.outStatuses.${s}`)}</option>)}</select></FilterField>
        <FilterField label={t("letters.kind")}><select value={filter.kind} onChange={(e) => set({ kind: e.target.value })}>
          <option value="">{t("ui.all")}</option><option value="Letter">{t("letters.outKinds.Letter")}</option><option value="Memo">{t("letters.outKinds.Memo")}</option></select></FilterField>
        <FilterField label={t("periods.from")}><DateField value={filter.from} onChange={(e) => set({ from: e.target.value })} /></FilterField>
        <FilterField label={t("periods.to")}><DateField value={filter.to} onChange={(e) => set({ to: e.target.value })} /></FilterField>
      </FilterBar>}
      messages={letters.isError && <MessageStrip tone="negative">{letters.error.message}</MessageStrip>}
      toolbar={<>
        <Link className="button secondary" to="/print/letter-register" search={{ kind: filter.kind === "Memo" ? "Memos" : "Letters", from: filter.from, to: filter.to }}>{t("letters.printRegister")}</Link>
        {can(me, "documents.letters.work") && <Link className="button" to="/letters/outgoing/new" search={{}}>{t("letters.write")}</Link>}
      </>}>
      {rows.length ? <OutgoingTable rows={rows} /> : <div className="empty">{letters.isPending ? t("common.loading") : t("letters.none")}</div>}
      <Pager page={filter.page} total={letters.data?.total ?? 0} onPage={(page) => set({ page })} />
    </ListReport>
  );
}

/** What the signed-in person has to approve, what they wrote, and the memos and copies they received. */
export function MyWriting() {
  const { t } = useTranslation();
  const { company } = useSession();
  const [box, setBox] = useState<(typeof BOXES)[number]>("Waiting");
  const [page, setPage] = useState(1);
  const letters = useQuery({ queryKey: ["my-outgoing", company?.id, box, page], enabled: !!company, placeholderData: keepPreviousData,
    queryFn: () => api<OutgoingPage>(`/api/letters/outgoing/mine?companyId=${company!.id}&box=${box}&page=${page}`) });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const rows = letters.data?.items ?? [];
  return (
    <ListReport title={t("nav.myWriting")} tableTitle={t(`letters.boxes.${box}`)} count={letters.data?.total ?? 0}
      filters={<FilterBar><FilterField label={t("letters.show")}><select value={box} onChange={(e) => { setBox(e.target.value as typeof box); setPage(1); }}>
        {BOXES.map((b) => <option key={b} value={b}>{t(`letters.boxes.${b}`)}</option>)}</select></FilterField></FilterBar>}
      messages={letters.isError && <MessageStrip tone="negative">{letters.error.message}</MessageStrip>}
      toolbar={<Link className="button" to="/letters/outgoing/new" search={{}}>{t("letters.write")}</Link>}>
      {rows.length ? <OutgoingTable rows={rows} /> : <div className="empty">{letters.isPending ? t("common.loading") : t(box === "Waiting" ? "letters.nothingToApprove" : "letters.none")}</div>}
      <Pager page={page} total={letters.data?.total ?? 0} onPage={setPage} />
    </ListReport>
  );
}
