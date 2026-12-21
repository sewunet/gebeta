import { useTranslation } from "react-i18next";
import type { ErrorComponentProps } from "@tanstack/react-router";

/**
 * Shown in place of a screen that failed. Its buttons load the page afresh, so they work even when the menu itself failed, and pick up a newer Gebeta
 * when the open one was replaced on the server.
 */
export function ScreenFailed({ error }: ErrorComponentProps) {
  const { t } = useTranslation();
  return (
    <div className="problem" role="alert">
      <h1>{t("problem.failed")}</h1>
      <p>{t("problem.failedHint")}</p>
      <div className="problem-actions">
        <button onClick={() => window.location.reload()}>{t("problem.reload")}</button>
        <button className="secondary" onClick={() => window.location.assign("/")}>{t("problem.home")}</button>
      </div>
      <details><summary>{t("problem.details")}</summary><code>{error instanceof Error ? error.message : String(error)}</code></details>
    </div>
  );
}

/** An address no screen has: mistyped, or from an old link. */
export function ScreenMissing() {
  const { t } = useTranslation();
  return (
    <div className="problem">
      <h1>{t("problem.missing")}</h1>
      <p>{t("problem.missingHint")}</p>
      <p><code>{window.location.pathname}</code></p>
      <div className="problem-actions">
        <button onClick={() => window.location.assign("/")}>{t("problem.home")}</button>
        <button className="secondary" onClick={() => window.history.back()}>{t("common.back")}</button>
      </div>
    </div>
  );
}
