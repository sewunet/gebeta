import { Link, useNavigate } from "@tanstack/react-router";
import { useState, type FormEvent } from "react";
import { keepPreviousData, useMutation, useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { can } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip } from "../../ui/fiori";
import { letterOf, SHOWN, type Letter, type LetterPage } from "./model";
import { LetterFields, LetterTable, Pager } from "./parts";
import { DateField } from "../../app/DateField";

/** The Documentation Office's register of letters that arrived, and the form that adds one. */
export function Letters() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [filter, setFilter] = useState({ show: "open", search: "", from: "", to: "", page: 1 });
  const [registering, setRegistering] = useState(false);
  const set = (change: Partial<typeof filter>) => setFilter((f) => ({ ...f, page: 1, ...change }));
  const query = new URLSearchParams(Object.entries(filter).filter(([, v]) => v !== "").map(([k, v]) => [k, String(v)]));
  const letters = useQuery({ queryKey: ["letters", company?.id, filter], enabled: !!company, placeholderData: keepPreviousData,
    queryFn: () => api<LetterPage>(`/api/letters/incoming?companyId=${company!.id}&${query.toString()}`) });
  const register = useMutation({
    mutationFn: (body: object) => post<Letter>("/api/letters/incoming", { companyId: company!.id, letter: body }),
    onSuccess: (l) => void navigate({ to: "/letters/incoming/$id", params: { id: l.id } }), // its page is where the scan is added and the letter dispatched
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const onRegister = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); register.mutate(letterOf(new FormData(e.currentTarget))); };
  const rows = letters.data?.items ?? [];

  return (
    <>
      <ListReport title={t("nav.incomingLetters")} tableTitle={t("nav.incomingLetters")} count={letters.data?.total ?? 0}
        filters={<FilterBar>
          <FilterField label={t("letters.search")}><input type="search" value={filter.search} placeholder={t("letters.searchHint")} onChange={(e) => set({ search: e.target.value })} /></FilterField>
          <FilterField label={t("fields.status")}><select value={filter.show} onChange={(e) => set({ show: e.target.value })}>
            {SHOWN.map((s) => <option key={s} value={s}>{t(s === "all" ? "ui.all" : s === "open" || s === "overdue" ? `letters.${s}` : `letters.statuses.${s}`)}</option>)}</select></FilterField>
          <FilterField label={t("periods.from")}><DateField value={filter.from} onChange={(e) => set({ from: e.target.value })} /></FilterField>
          <FilterField label={t("periods.to")}><DateField value={filter.to} onChange={(e) => set({ to: e.target.value })} /></FilterField>
        </FilterBar>}
        messages={letters.isError && <MessageStrip tone="negative">{letters.error.message}</MessageStrip>}
        toolbar={<>
          <Link className="button secondary" to="/print/letter-register" search={{ kind: "Incoming", from: filter.from, to: filter.to }}>{t("letters.printRegister")}</Link>
          {can(me, "documents.incoming.create") && <button onClick={() => setRegistering(true)}>{t("letters.register")}</button>}
        </>}>
        {rows.length ? <LetterTable rows={rows} /> : <div className="empty">{letters.isPending ? t("common.loading") : t("letters.none")}</div>}
        <Pager page={filter.page} total={letters.data?.total ?? 0} onPage={(page) => set({ page })} />
      </ListReport>
      <Dialog open={registering} title={t("letters.register")} onClose={() => setRegistering(false)}
        footer={<><button type="submit" form="letter-register" disabled={register.isPending}>{t("letters.registerAndNumber")}</button>
          <button className="secondary" onClick={() => setRegistering(false)}>{t("common.cancel")}</button></>}>
        {registering && <form id="letter-register" className="dialog-form" onSubmit={onRegister}>
          {register.isError && <MessageStrip tone="negative">{register.error.message}</MessageStrip>}
          <LetterFields />
        </form>}
      </Dialog>
    </>
  );
}

/** Letters sent to the signed-in person, or to a department they lead. */
export function MyLetters() {
  const { t } = useTranslation();
  const { company } = useSession();
  const [all, setAll] = useState(false);
  const [page, setPage] = useState(1);
  const letters = useQuery({ queryKey: ["my-letters", company?.id, all, page], enabled: !!company, placeholderData: keepPreviousData,
    queryFn: () => api<LetterPage>(`/api/letters/mine?companyId=${company!.id}&all=${all}&page=${page}`) });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const rows = letters.data?.items ?? [];
  return (
    <ListReport title={t("nav.myLetters")} tableTitle={t(all ? "letters.allMine" : "letters.waiting")} count={letters.data?.total ?? 0}
      filters={<FilterBar><FilterField label={t("letters.show")}><select value={String(all)} onChange={(e) => { setAll(e.target.value === "true"); setPage(1); }}>
        <option value="false">{t("letters.waiting")}</option><option value="true">{t("letters.allMine")}</option></select></FilterField></FilterBar>}
      messages={letters.isError && <MessageStrip tone="negative">{letters.error.message}</MessageStrip>}>
      {rows.length ? <LetterTable rows={rows} /> : <div className="empty">{letters.isPending ? t("common.loading") : t(all ? "letters.none" : "letters.nothingWaiting")}</div>}
      <Pager page={page} total={letters.data?.total ?? 0} onPage={setPage} />
    </ListReport>
  );
}
