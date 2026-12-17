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
 * A sales order passes its net amount (`orderNet`): Selling adds VAT as the customer will pay it. An invoice passes what the customer pays (`amount`).
 */
export function CreditWarning({ customerId, amount = 0, againstOrder, orderNet }: { customerId?: string; amount?: number; againstOrder?: string | null; orderNet?: number }) {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const forOrder = orderNet !== undefined;
  const value = forOrder ? orderNet : amount;
  const check = useQuery({
    queryKey: ["credit", customerId, forOrder ? "order" : "doc", value, againstOrder ?? ""],
    queryFn: () => api<CreditCheckDto>(forOrder
      ? `/api/selling/sales-orders/credit-check?companyId=${company!.id}&customerId=${customerId}&netAmount=${value}`
      : `/api/core/parties/${customerId}/credit?companyId=${company!.id}&amount=${value}${againstOrder ? `&againstOrder=${encodeURIComponent(againstOrder)}` : ""}`),
    enabled: !!company && !!customerId && value > 0 && can(me, forOrder ? "selling.orders.read" : "core.parties.read"),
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
