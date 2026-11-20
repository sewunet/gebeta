import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { formatDate, formatMoney } from "../../lib/ethiopian";
import type { TaxTableDto } from "../../lib/types";
import { DynamicPage, MessageStrip, ObjectStatus } from "../../ui/fiori";

/** The employment income tax tables Gebeta applies, each from its date (the older one is kept for back pay of earlier months). */
export function TaxTables() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const tables = useQuery({ queryKey: ["tax-tables"], queryFn: () => api<TaxTableDto[]>("/api/payroll/tax-tables") });
  const am = i18n.language === "am";
  return (
    <DynamicPage title={t("nav.taxTables")}>
      <MessageStrip tone="information">{t("tax.hint")}</MessageStrip>
      {tables.isError && <MessageStrip tone="negative">{tables.error.message}</MessageStrip>}
      {tables.data?.map((tb) => (
        <section key={tb.code} className="object-section">
          <h2>{tb.name} {!tb.validTo && <ObjectStatus tone="positive">{t("tax.current")}</ObjectStatus>}</h2>
          <p className="muted small">{t("tax.valid", { from: formatDate(tb.validFrom, me.calendar, am), to: tb.validTo ? formatDate(tb.validTo, me.calendar, am) : t("tax.now") })} · {tb.legalSource}</p>
          <table className="table">
            <thead><tr><th className="num">{t("tax.over")}</th><th className="num">{t("tax.upTo")}</th><th className="num">{t("tax.rate")}</th><th className="num">{t("tax.deduction")}</th></tr></thead>
            <tbody>{tb.slabs.map((s) => (
              <tr key={s.over}><td className="num">{formatMoney(s.over)}</td><td className="num">{s.upTo == null ? "—" : formatMoney(s.upTo)}</td>
                <td className="num">{s.ratePercent}%</td><td className="num">{formatMoney(s.deduction)}</td></tr>
            ))}</tbody>
          </table>
          <p className="muted small">{t("tax.formula")}</p>
        </section>
      ))}
    </DynamicPage>
  );
}
