import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { ethiopianMonthOf, fiscalYearOf, formatMoney, todayIso } from "../../lib/ethiopian";
import type { DowntimeReportDto } from "../../lib/types";
import { FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { DateField } from "../../app/DateField";

const hours = (h: number) => h.toLocaleString(undefined, { maximumFractionDigits: 2 });
const percent = (p?: number | null) => (p == null ? "—" : `${(p * 100).toLocaleString(undefined, { maximumFractionDigits: 1 })}%`);

/**
 * Downtime per machine over a period: breakdown hours apart from planned stops, mean time to repair and between failures, availability from job-card running
 * hours, labour and spare parts. Periods: the Ethiopian month, the fiscal year (Hamle–Sene), or any dates (the crushing season).
 */
export function DowntimeReport() {
  const { t } = useTranslation();
  const { company } = useSession();
  const month = ethiopianMonthOf(todayIso());
  const year = fiscalYearOf(todayIso());
  const [from, setFrom] = useState(month.from);
  const [to, setTo] = useState(month.to);
  const report = useQuery({
    queryKey: ["downtime", company?.id, from, to],
    queryFn: () => api<DowntimeReportDto>(`/api/manufacturing/reports/downtime?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && !!from && !!to,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const set = (p: { from: string; to: string }) => { setFrom(p.from); setTo(p.to); };
  const r = report.data;

  return (
    <ListReport title={t("nav.downtime")} tableTitle={t("dt.machines")} count={r?.machines.length}
      filters={<FilterBar>
        <FilterField label={t("wo.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
        <FilterField label={t("wo.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
        <FilterField label={t("dt.period")}>
          <div className="segmented">
            <button type="button" className={from === month.from && to === month.to ? "on" : ""} onClick={() => set(month)}>{t("dt.thisMonth")}</button>
            <button type="button" className={from === year.from && to === year.to ? "on" : ""} onClick={() => set(year)}>{t("dt.fiscalYear", { label: year.label })}</button>
          </div>
        </FilterField>
      </FilterBar>}
      messages={<>
        {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
        {r && (
          <div className="kpis kpis-gap" role="group" aria-label={t("dt.totals")}>
            <div><div className="kpi-label">{t("dt.breakdowns")}</div><div className="kpi-value">{r.breakdowns}</div></div>
            <div><div className="kpi-label">{t("dt.breakdownHours")}</div><div className={`kpi-value${r.breakdownHours > 0 ? " negative" : ""}`}>{hours(r.breakdownHours)}</div></div>
            <div><div className="kpi-label">{t("dt.plannedHours")}</div><div className="kpi-value">{hours(r.plannedHours)}</div></div>
            <div><div className="kpi-label">{t("dt.labour")}</div><div className="kpi-value">{hours(r.labourHours)}</div></div>
            <div><div className="kpi-label">{t("dt.parts")}</div><div className="kpi-value">{formatMoney(r.partsValue)}</div></div>
          </div>
        )}
      </>}>
      {r?.machines.length ? (
        <div className="table-scroll">
          <table className="table responsive">
            <thead><tr>
              <th>{t("repair.equipment")}</th><th className="num">{t("dt.breakdowns")}</th><th className="num">{t("dt.breakdownHours")}</th><th className="num">{t("dt.plannedHours")}</th>
              <th className="num">{t("dt.running")}</th><th className="num" title={t("dt.mttrHint")}>MTTR</th><th className="num" title={t("dt.mtbfHint")}>MTBF</th>
              <th className="num" title={t("dt.availabilityHint")}>{t("dt.availability")}</th><th className="num">{t("dt.labour")}</th><th className="num">{t("dt.parts")}</th>
            </tr></thead>
            <tbody>{r.machines.map((m) => (
              <tr key={m.workstationId ?? m.equipment}>
                <td data-label={t("repair.equipment")} className="strong-link">{m.equipment}
                  {m.stillDown > 0 && <> <ObjectStatus tone="negative">{t("dt.stillDown")}</ObjectStatus></>}</td>
                <td data-label={t("dt.breakdowns")} className="num">{m.breakdowns}</td>
                <td data-label={t("dt.breakdownHours")} className="num">{hours(m.breakdownHours)}</td>
                <td data-label={t("dt.plannedHours")} className="num">{hours(m.plannedHours)}</td>
                <td data-label={t("dt.running")} className="num">{m.workstationId ? hours(m.runningHours) : "—"}</td>
                <td data-label="MTTR" className="num">{m.mttr == null ? "—" : `${hours(m.mttr)} h`}</td>
                <td data-label="MTBF" className="num">{m.mtbf == null ? "—" : `${hours(m.mtbf)} h`}</td>
                <td data-label={t("dt.availability")} className="num">{percent(m.availability)}</td>
                <td data-label={t("dt.labour")} className="num">{hours(m.labourHours)}</td>
                <td data-label={t("dt.parts")} className="num">{formatMoney(m.partsValue)}</td>
              </tr>
            ))}</tbody>
          </table>
        </div>
      ) : <div className="empty">{report.isPending ? t("common.loading") : t("dt.none")}</div>}
      <p className="muted small" style={{ padding: "0 16px 12px" }}>{t("dt.hint")}</p>
    </ListReport>
  );
}
