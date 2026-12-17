import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { api } from "../../lib/api";
import type { LeaveRuleDto } from "../../lib/types";
import { Dialog } from "../../ui/fiori";

/** The leave types and the rules of the Labour Proclamation Gebeta applies to them, shown from the leave page. */
export function LeaveRulesButton() {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const rules = useQuery({ queryKey: ["leave-rules"], queryFn: () => api<LeaveRuleDto[]>("/api/hr/leave-rules"), enabled: open });
  return (
    <>
      <button className="secondary" onClick={() => setOpen(true)}>{t("leaveRules.button")}</button>
      <Dialog open={open} title={t("leaveRules.title")} onClose={() => setOpen(false)}>
        <table className="table">
          <thead><tr><th>{t("fields.type")}</th><th>{t("leaveRules.paid")}</th><th>{t("leaveRules.counting")}</th><th className="num">{t("leaveRules.maximum")}</th><th>{t("leaveRules.basis")}</th></tr></thead>
          <tbody>{rules.data?.map((r) => (
            <tr key={r.type}>
              <td>{t(`leave.types.${r.type}`, { defaultValue: r.type })}</td>
              <td>{t(r.isPaid ? "ui.yes" : "ui.no")}</td>
              <td>{t(`leaveRules.countingKind.${r.counting}`, { defaultValue: r.counting })}{r.usesBalance && <span className="muted"> · {t("leaveRules.fromBalance")}</span>}</td>
              <td className="num">{r.maximumDays ?? "—"}</td>
              <td className="small">{r.legalBasis}</td>
            </tr>
          ))}</tbody>
        </table>
      </Dialog>
    </>
  );
}
