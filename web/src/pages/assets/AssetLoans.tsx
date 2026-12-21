import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { todayIso } from "../../lib/ethiopian";
import { can, type AssetLoanDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip } from "../../ui/fiori";
import { LoanTable } from "./Assets";
import { DateField } from "../../app/DateField";

/** Assets lent out to sister companies or outside parties, and assets borrowed in, with overdue loans first. */
export function AssetLoans() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [show, setShow] = useState("open");
  const [returning, setReturning] = useState<AssetLoanDto | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const loans = useQuery({
    queryKey: ["asset-loans", company?.id],
    queryFn: () => api<AssetLoanDto[]>(`/api/assets/loans?companyId=${company!.id}`),
    enabled: !!company,
  });
  const giveBack = useMutation({
    mutationFn: (body: { date: string; condition: string | null }) => post<AssetLoanDto>(`/api/assets/loans/${returning!.id}/return`, body),
    onSuccess: (l) => {
      setReturning(null);
      setNotice(t("assetLoan.returned", { number: l.number }));
      void queryClient.invalidateQueries({ queryKey: ["asset-loans"] });
      void queryClient.invalidateQueries({ queryKey: ["asset", l.assetId] });
      void queryClient.invalidateQueries({ queryKey: ["assets"] });
    },
  });
  const rows = useMemo(() => (loans.data ?? [])
    .filter((l) => show === "all" || (show === "open" && l.status === "OnLoan") || (show === "overdue" && l.overdue) || (show === "in" && l.direction === "In"))
    .sort((a, b) => Number(b.overdue) - Number(a.overdue)), [loans.data, show]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const overdue = loans.data?.filter((l) => l.overdue).length ?? 0;
  const onReturn = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    giveBack.mutate({ date: String(f.get("date")), condition: String(f.get("condition") ?? "") || null });
  };

  return (
    <>
      <ListReport
        title={t("nav.assetLoans")}
        filters={
          <FilterBar>
            <FilterField label={t("fields.status")}>
              <select value={show} onChange={(e) => setShow(e.target.value)}>
                {(["open", "overdue", "in", "all"] as const).map((s) => <option key={s} value={s}>{t(`assetLoan.show.${s}`)}</option>)}
              </select>
            </FilterField>
          </FilterBar>
        }
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {overdue > 0 && <MessageStrip tone="negative">{t("assetLoan.overdueCount", { count: overdue })}</MessageStrip>}
          <MessageStrip tone="information">{t("assetLoan.listHint")}</MessageStrip>
        </>}
        tableTitle={t("nav.assetLoans")}
        count={rows.length}
      >
        {rows.length
          ? <LoanTable loans={rows} onReturn={can(me, "assets.assets.edit") ? setReturning : undefined} />
          : <div className="empty">{loans.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={!!returning} title={returning ? `${t("assetLoan.return")} · ${returning.assetNumber}` : ""} onClose={() => setReturning(null)}
        footer={<><button type="submit" form="loan-return" disabled={giveBack.isPending}>{t("assetLoan.return")}</button>
          <button className="secondary" onClick={() => setReturning(null)}>{t("common.cancel")}</button></>}>
        <form id="loan-return" className="dialog-form" onSubmit={onReturn}>
          <label>{t("attendance.date")}<DateField name="date" defaultValue={todayIso()} min={returning?.startDate} required /></label>
          <label>{t("assetLoan.condition")}<input name="condition" maxLength={300} /></label>
          {giveBack.isError && <MessageStrip tone="negative">{giveBack.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}
