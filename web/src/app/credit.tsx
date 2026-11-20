import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "./context";
import { api } from "../lib/api";
import { formatMoney } from "../lib/ethiopian";
import { can, type CreditCheckDto } from "../lib/types";
import { MessageStrip } from "../ui/fiori";

/**
 * The customer's credit position with this document added (GET /api/core/parties/{id}/credit). Shown only when the customer has a limit and the
 * document takes them over it: a warning for a credit controller, who may still submit, an error for everyone else.
 */
export function CreditWarning({ customerId, amount, againstOrder }: { customerId?: string; amount: number; againstOrder?: string | null }) {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const check = useQuery({
    queryKey: ["credit", customerId, amount, againstOrder ?? ""],
    queryFn: () => api<CreditCheckDto>(`/api/core/parties/${customerId}/credit?companyId=${company!.id}&amount=${amount}${againstOrder ? `&againstOrder=${encodeURIComponent(againstOrder)}` : ""}`),
    enabled: !!company && !!customerId && amount > 0 && can(me, "core.parties.read"),
  });
  const c = check.data;
  if (!c || !c.overLimit || c.limit == null) return null;
  return (
    <MessageStrip tone={c.canOverride ? "critical" : "negative"}>
      {t("credit.over", { name: c.customerName, after: formatMoney(c.after), limit: formatMoney(c.limit), now: formatMoney(c.exposure) })}{" "}
      {c.canOverride ? t("credit.mayOverride") : t("credit.needsController")}
    </MessageStrip>
  );
}
