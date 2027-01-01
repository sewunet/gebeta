import { useEffect, useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../../app/context";
import { post } from "../../../lib/api";
import { formatMoney } from "../../../lib/ethiopian";
import type { InvoiceTotalsDto } from "../../../lib/types";
import type { Kind } from "./shared";

type TotalsLine = { quantity: string; rate: string; isService: boolean; vatApplicable: boolean };

/** The value once it has stopped changing for a moment. */
function useSettled(value: string, wait = 350) {
  const [settled, setSettled] = useState(value);
  useEffect(() => { const timer = window.setTimeout(() => setSettled(value), wait); return () => window.clearTimeout(timer); }, [value, wait]);
  return settled;
}

/** VAT, withholding and what is to be paid while an invoice is typed. The server works them out with the rules it saves with (POST /invoices/totals). */
export function InvoiceTotals({ kind, partyId, postingDate, customerWithholds, lines }: { kind: Kind; partyId: string; postingDate: string; customerWithholds: boolean; lines: TotalsLine[] }) {
  const { t } = useTranslation();
  const { company } = useSession();
  const counted = lines.filter((l) => Number(l.quantity) > 0 && Number(l.rate) > 0)
    .map((l) => ({ quantity: Number(l.quantity), rate: Number(l.rate), isService: l.isService, vatApplicable: l.vatApplicable }));
  const ready = !!partyId && counted.length > 0;
  const asked = JSON.stringify({ kind, companyId: company?.id, partyId, postingDate, customerWithholds, lines: counted });
  const body = useSettled(asked);
  const totals = useQuery({
    queryKey: ["invoice-totals", body], queryFn: () => post<InvoiceTotalsDto>("/api/accounting/invoices/totals", JSON.parse(body) as object),
    enabled: ready && body === asked, placeholderData: keepPreviousData, retry: false,
  });
  if (!ready) return <p className="muted small invoice-totals-hint">{t("inv.totalsNeed")}</p>;
  if (totals.isError) return <p className="error">{totals.error.message}</p>;
  const x = totals.data;
  const old = body !== asked || totals.isPlaceholderData || !x; // what is shown is not yet for what is typed
  const row = (label: string, amount: number | undefined, strong = false) =>
    <div className={strong ? "strong" : undefined}><dt>{label}</dt><dd>{amount === undefined ? "…" : formatMoney(amount)}</dd></div>;
  return (
    <dl className={`invoice-totals ${old ? "old" : ""}`} aria-busy={old} aria-label={t("inv.totals")}>
      {row(t("inv.net"), x?.netTotal)}
      {!x?.totAmount && row(t("inv.vat"), x?.vatAmount)}
      {!!x?.totAmount && row(t("inv.turnoverTax"), x.totAmount)}
      {row(x?.totAmount ? t("inv.grandTotalTot") : t("inv.grandTotal"), x?.grandTotal, !x?.withholdingAmount)}
      {!!x?.withholdingAmount && <>
        {row(`${t("inv.withholding")} (${x.withholdingRatePercent}%)`, -x.withholdingAmount)}
        {row(t("inv.payable"), x.payableAmount, true)}
      </>}
    </dl>
  );
}
