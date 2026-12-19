import { useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { ChevronLeft, ChevronRight, Search } from "lucide-react";

/**
 * A long table inside a page that is not a list report (the employees of a payroll run), 25 rows at a time. With text (what a row can be found by) it also
 * has a search box. It only decides which rows are drawn: totals and what is typed into them belong to the page, which keeps all of them.
 */
export function Paged<T>({ rows, text, size = 25, children }: { rows: T[]; text?: (row: T) => string; size?: number; children: (shown: T[]) => ReactNode }) {
  const { t } = useTranslation();
  const [query, setQuery] = useState("");
  const [page, setPage] = useState(0);
  if (rows.length <= size) return <>{children(rows)}</>;
  const needle = query.trim().toLocaleLowerCase();
  const found = needle && text ? rows.filter((r) => text(r).toLocaleLowerCase().includes(needle)) : rows;
  const pages = Math.max(1, Math.ceil(found.length / size));
  const at = Math.min(page, pages - 1); // the rows can become fewer under it
  return (
    <>
      {text && <label className="table-search paged-search"><Search className="icon" aria-hidden="true" focusable="false" />
        <input type="search" data-helper value={query} onChange={(e) => { setQuery(e.target.value); setPage(0); }} onKeyDown={(e) => { if (e.key === "Enter") e.preventDefault(); }}
          placeholder={t("ui.searchRows")} aria-label={t("ui.searchRows")} /></label>}
      {found.length ? children(found.slice(at * size, (at + 1) * size)) : <div className="empty">{t("ui.noMatch", { query: query.trim() })}</div>}
      {pages > 1 && <div className="table-pager">
        <span className="muted small">{t("ui.showing", { first: at * size + 1, last: Math.min(found.length, (at + 1) * size), total: found.length })}</span>
        <span className="pager-controls">
          <button type="button" className="secondary icon-button" onClick={() => setPage(at - 1)} disabled={at === 0} aria-label={t("ui.previousPage")}><ChevronLeft className="icon" aria-hidden="true" focusable="false" /></button>
          <span className="small">{at + 1} / {pages}</span>
          <button type="button" className="secondary icon-button" onClick={() => setPage(at + 1)} disabled={at >= pages - 1} aria-label={t("ui.nextPage")}><ChevronRight className="icon" aria-hidden="true" focusable="false" /></button>
        </span>
      </div>}
    </>
  );
}
