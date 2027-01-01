import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { api } from "../../lib/api";
import type { EligibilityDto } from "../../lib/types";
import { MessageStrip, ObjectStatus } from "../../ui/fiori";

/** Who may borrow: each check the institution makes on the member and the product, passed or not, with what a failure needs. */
export function EligibilityChecks({ memberId, productId, loanId, failedOnly }: { memberId?: string; productId?: string; loanId?: string; failedOnly?: boolean }) {
  const { t } = useTranslation();
  const query = useQuery({
    queryKey: ["mf-eligibility", memberId, productId, loanId],
    queryFn: () => api<EligibilityDto>(`/api/microfinance/members/${memberId}/eligibility?productId=${productId}${loanId ? `&loanId=${loanId}` : ""}`),
    enabled: !!memberId && !!productId,
  });
  if (!memberId || !productId) return null;
  if (query.isError) return <MessageStrip tone="negative">{query.error.message}</MessageStrip>;
  const e = query.data;
  if (!e) return null;
  const checks = failedOnly ? e.checks.filter((c) => !c.passed) : e.checks;
  if (failedOnly && checks.length === 0) return null;
  return (
    <div className="eligibility" aria-live="polite">
      <MessageStrip tone={e.eligible ? "positive" : "critical"}>{t(e.eligible ? "mf.eligible" : "mf.notEligible")}</MessageStrip>
      <ul className="checklist">
        {checks.map((c) => (
          <li key={c.code}>
            <ObjectStatus tone={c.passed ? "positive" : "negative"}>{t(`mf.checks.${c.code}`)}</ObjectStatus>
            <span className={c.passed ? "muted small" : "small"}>{c.message}</span>
          </li>
        ))}
      </ul>
    </div>
  );
}
