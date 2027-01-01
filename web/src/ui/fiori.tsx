/**
 * Page building blocks after the SAP Fiori floorplans, in the Fiori Horizon visual system (tokens in app.css):
 * dynamic page with a header that shrinks on scroll, list report (filter bar + table toolbar), object page
 * (header with key figures, anchor bar, sections), object status, message strip, dialog and footer bar.
 */
import { Children, createContext, useCallback, useContext, useEffect, useLayoutEffect, useRef, useState, type ReactNode, type RefObject } from "react";
import { createPortal } from "react-dom";
import { useTranslation } from "react-i18next";
import { useNavigate, useRouterState } from "@tanstack/react-router";
import type { ListAddress } from "../lib/listAddress";
import { Chatter } from "../app/chatter";
import { compareKeys, dateValue, sortKey } from "../lib/sortKey";
import { Check, ChevronDown, ChevronLeft, ChevronRight, ChevronUp, CircleAlert, CircleCheck, CircleDashed, Clock, Info, Search, Settings2, SlidersHorizontal, X, type LucideIcon } from "lucide-react";
import { readListAddress, setControl, useListAddress, type ListExtras } from "./useListAddress";

/**
 * Where the page is, given by the shell (app/Layout): home and the menu group, the screen the page belongs to, and the favourite star. A page shows it
 * under its title; a page's own breadcrumb (the list a record came from) takes the place of the screen.
 */
export type ShellTrail = { label: string; home: ReactNode; group?: ReactNode; screen?: ReactNode; extra?: ReactNode };
export const ShellTrailContext = createContext<ShellTrail | null>(null);

function Trail({ own }: { own?: ReactNode }) {
  const trail = useContext(ShellTrailContext);
  if (!trail?.group) return own ? <div className="breadcrumb">{own}</div> : null;
  const sep = <ChevronRight className="icon" aria-hidden />;
  return (
    <nav className="breadcrumb" aria-label={trail.label}>
      {trail.home}{sep}<span>{trail.group}</span>{(own ?? trail.screen) && <>{sep}{own ?? trail.screen}</>}{trail.extra}
    </nav>
  );
}

export type Tone = "positive" | "critical" | "negative" | "information" | "neutral";

const TONE_ICON: Record<Tone, LucideIcon> = { positive: CircleCheck, critical: Clock, negative: CircleAlert, information: Info, neutral: CircleDashed };

/** A status as a Horizon pill: tinted background, matching border and an icon, so it does not rely on colour alone (Fiori "object status"). */
export function ObjectStatus({ tone = "neutral", children }: { tone?: Tone; children: ReactNode }) {
  const Glyph = TONE_ICON[tone];
  return <span className={`object-status ${tone}`}><Glyph className="icon" aria-hidden="true" focusable="false" />{children}</span>;
}

export const statusTone = (status: string): Tone =>
  ({ Submitted: "positive", Closed: "positive", Active: "positive", Draft: "critical", Reopened: "critical", Cancelled: "negative", Left: "negative" } as Record<string, Tone>)[status] ?? "neutral";

/**
 * A message strip (Fiori): information, warning or error that stays on the page. A dismissible success message is a message toast instead, as Fiori
 * asks: at the bottom of the screen, gone after a few seconds (hovering keeps it).
 */
export function MessageStrip({ tone = "information", children, onClose }: { tone?: Tone; children: ReactNode; onClose?: () => void }) {
  if (tone === "positive" && onClose) return <MessageToast onClose={onClose}>{children}</MessageToast>;
  return (
    <div className={`message-strip ${tone}`} role={tone === "negative" ? "alert" : "status"}>
      <span>{children}</span>
      {onClose && <button className="link-button" aria-label="Close" onClick={onClose}>×</button>}
    </div>
  );
}

/** Fiori message toast: a short confirmation that something was done, at the bottom centre; it closes itself. */
export function MessageToast({ children, onClose }: { children: ReactNode; onClose: () => void }) {
  const [paused, setPaused] = useState(false);
  const close = useRef(onClose);
  close.current = onClose;
  useEffect(() => {
    if (paused) return;
    const timer = window.setTimeout(() => close.current(), 4_000);
    return () => window.clearTimeout(timer);
  }, [paused, children]);
  return createPortal(
    <div className="message-toast" role="status" aria-live="polite" onMouseEnter={() => setPaused(true)} onMouseLeave={() => setPaused(false)} onClick={onClose}>
      {children}
    </div>,
    document.body,
  );
}

type ConfirmRequest = { message: string; confirmLabel: string; keepLabel?: string; resolve: (ok: boolean) => void };
let showConfirm: ((r: ConfirmRequest) => void) | null = null;

/**
 * Asks before something that cannot simply be undone (Fiori confirmation message box): resolves true when confirmed. Needs a <ConfirmHost/> on the page
 * (the shell has one); without it, the browser's own question. keepLabel is the word for not doing it ("Keep it" unless given).
 */
export function confirmAction(message: string, confirmLabel: string, keepLabel?: string): Promise<boolean> {
  if (!showConfirm) return Promise.resolve(window.confirm(message));
  return new Promise((resolve) => showConfirm!({ message, confirmLabel, keepLabel, resolve }));
}

/**
 * Shows confirmAction's questions. It also guards every button marked data-confirm (a document cancelled, a record removed): the click waits for the
 * confirmation, then goes through. data-confirm holds the question; data-confirm-label the button's word.
 */
export function ConfirmHost() {
  const { t } = useTranslation();
  const [request, setRequest] = useState<ConfirmRequest | null>(null);
  useEffect(() => {
    showConfirm = setRequest;
    const onClick = (e: MouseEvent) => {
      const target = (e.target as HTMLElement | null)?.closest<HTMLElement>("[data-confirm]");
      if (!target || target.dataset.confirmed === "yes" || (target as HTMLButtonElement).disabled) return;
      e.preventDefault();
      e.stopPropagation();
      setRequest({
        message: target.dataset.confirm || t("ui.confirmCancel"), confirmLabel: target.dataset.confirmLabel || target.textContent?.trim() || t("ui.confirm"),
        resolve: (ok) => {
          if (!ok) return;
          target.dataset.confirmed = "yes";
          target.click();
          delete target.dataset.confirmed;
        },
      });
    };
    document.addEventListener("click", onClick, true);
    return () => { showConfirm = null; document.removeEventListener("click", onClick, true); };
  }, [t]);
  const answer = (ok: boolean) => { request?.resolve(ok); setRequest(null); };
  return (
    <Dialog open={!!request} title={t("ui.confirmTitle")} onClose={() => answer(false)} role="alertdialog"
      footer={<><button className="danger" onClick={() => answer(true)}>{request?.confirmLabel}</button>
        <button className="secondary" onClick={() => answer(false)} autoFocus>{request?.keepLabel ?? t("ui.keep")}</button></>}>
      <p className="confirm-message">{request?.message}</p>
    </Dialog>
  );
}

/**
 * Shrinks the page header once the content scrolls under it. Two thresholds (snap below SNAP_AT, expand only back near the top) so the
 * header cannot flip on every scroll event; the page is padded by the height the header gives up (see DynamicPage), so snapping never
 * shortens the page, pulls the scroll position back and un-snaps it again (the "shaking" this used to cause).
 */
const SNAP_AT = 64;
const EXPAND_AT = 8;

function useScrolled() {
  const [scrolled, setScrolled] = useState(false);
  useEffect(() => {
    let frame = 0;
    const onScroll = () => {
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(() => setScrolled((was) => (was ? window.scrollY > EXPAND_AT : window.scrollY > SNAP_AT)));
    };
    window.addEventListener("scroll", onScroll, { passive: true });
    return () => { cancelAnimationFrame(frame); window.removeEventListener("scroll", onScroll); };
  }, []);
  return scrolled;
}

export type Kpi = { label: string; value: ReactNode; tone?: Tone };

/**
 * A full-screen page with a title area, actions at the top right, header content and the page body. The filters in its header are kept in the page address
 * (useListAddress); a list report adds its own parts with address.
 */
export function DynamicPage({ title, tab, subtitle, breadcrumb, actions, actionsRef, header, footer, bar, address, children }: {
  /** The element holding the actions. */ actionsRef?: RefObject<HTMLDivElement | null>;
  title: ReactNode; /** A shorter or more discreet name for the browser tab; the title unless given. */ tab?: string; subtitle?: ReactNode; breadcrumb?: ReactNode; actions?: ReactNode; header?: ReactNode; footer?: ReactNode; address?: ListExtras; children: ReactNode;
  /** A form's buttons, in the bar under the title, for a form that is not the page body's own (the ERPNext form). */ bar?: ReactNode;
}) {
  const scrolled = useScrolled();
  const page = useRef<HTMLDivElement>(null);
  const head = useRef<HTMLElement>(null);
  useListAddress(head, address);
  const fullHeight = useRef(0);
  const snapped = useRef(scrolled);
  snapped.current = scrolled;
  useEffect(() => {
    // The anchor bar sticks right under the header, whatever its height. While snapped, the page keeps the height the header gave up
    // as padding at the bottom, so the document never gets shorter under the reader.
    if (!head.current || typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(([entry]) => {
      const height = Math.round(entry!.borderBoxSize[0]!.blockSize);
      if (!snapped.current) fullHeight.current = height;
      page.current?.style.setProperty("--header-h", `${height}px`);
      page.current?.style.setProperty("--snap-gap", `${snapped.current ? Math.max(0, fullHeight.current - height) : 0}px`);
    });
    observer.observe(head.current);
    return () => observer.disconnect();
  }, []);
  // A page whose body is a form is an Odoo form sheet: its buttons ride in the header, above the sheet, and stay in reach while scrolling.
  const [formPage, setFormPage] = useState(false);
  useLayoutEffect(() => { setFormPage(!!page.current?.querySelector(":scope > .page-body > form")); });
  const bottom = footer && !formPage;
  return (
    <div ref={page} className={`dynamic-page ${bottom ? "has-footer" : ""} ${formPage ? "form-page" : ""}`}>
      <header ref={head} className={`page-header ${scrolled ? "snapped" : ""}`}>
        <div className="page-title-row">
          <div className="page-title">
            <h1 data-tab={tab}>{title}</h1>
            <Trail own={breadcrumb} />
            {subtitle && <div className="page-subtitle">{subtitle}</div>}
          </div>
          {(actions || actionsRef) && <div ref={actionsRef} className="page-actions">{actions}</div>}
        </div>
        {header && <div className="page-header-content">{header}</div>}
        {bar ? <div className="control-bar" role="toolbar">{bar}</div> : footer && formPage && <div className="control-bar" role="toolbar">{footer}</div>}
      </header>
      <div className="page-body">{children}</div>
      {bottom && <footer className="footer-bar">{footer}</footer>}
    </div>
  );
}

/** While a record loads: the shape of a page (title, steps, a card) in quiet grey, so nothing jumps when it arrives. */
export function PageLoading() {
  const { t } = useTranslation();
  return (
    <div className="page-loading" role="status" aria-live="polite">
      <span className="sr-only">{t("common.loading")}</span>
      <div className="skeleton skeleton-title" /><div className="skeleton skeleton-line" />
      <div className="skeleton skeleton-card" /><div className="skeleton skeleton-card tall" />
    </div>
  );
}

/** Filter fields with their labels above, as in the Fiori filter bar. */
export function FilterBar({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  const bar = useRef<HTMLDivElement>(null);
  const first = useRef<Map<Element, string>>(new Map());
  const [open, setOpen] = useState(false);
  const [state, setState] = useState({ folded: 0, changed: 0 });
  // On a phone everything but the first field (the search box, on most lists) waits behind one button, which says how many filters differ from how the page opens.
  useEffect(() => {
    const fields = Array.from(bar.current?.querySelectorAll<HTMLElement>(":scope > .filter-field") ?? []).slice(1);
    const controls = fields.map((f) => f.querySelector<HTMLInputElement | HTMLSelectElement>("select:not([data-helper]), input:not([data-helper])")).filter((c) => !!c);
    const value = (c: HTMLInputElement | HTMLSelectElement) => (c instanceof HTMLInputElement && c.type === "checkbox" ? String(c.checked) : c.value);
    for (const c of controls) if (!first.current.has(c)) first.current.set(c, value(c));
    const now = { folded: controls.length, changed: controls.filter((c) => first.current.get(c) !== value(c)).length };
    setState((was) => (was.folded === now.folded && was.changed === now.changed ? was : now));
  });
  return (
    <div ref={bar} className={`filter-bar ${state.folded > 1 && !open ? "folded" : ""}`}>
      {children}
      {state.folded > 1 && (
        <button type="button" className="secondary filter-fold" aria-expanded={open} onClick={() => setOpen(!open)}>
          <SlidersHorizontal className="icon" aria-hidden="true" focusable="false" />{t(open ? "ui.hideFilters" : "ui.filters")}
          {state.changed > 0 && !open && <span className="fold-count">{t("ui.filtersChanged", { count: state.changed })}</span>}
        </button>
      )}
    </div>
  );
}

/** Actions of a document that are seldom needed or cannot simply be undone (cancelling it), behind one "More" button. Shows nothing when there are none. */
export function More({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const box = useRef<HTMLSpanElement>(null);
  useEffect(() => {
    if (!open) return;
    box.current?.querySelector<HTMLElement>(".more-menu button:not(:disabled), .more-menu a")?.focus();
    const away = (e: MouseEvent) => { if (!box.current?.contains(e.target as Node)) setOpen(false); };
    document.addEventListener("mousedown", away);
    return () => document.removeEventListener("mousedown", away);
  }, [open]);
  if (!Children.toArray(children).length) return null;
  // The menu stays in the page while closed: a confirmed action (data-confirm) clicks its button again afterwards.
  return (
    <span ref={box} className="more" onKeyDown={(e) => { if (e.key === "Escape" && open) { e.preventDefault(); e.stopPropagation(); setOpen(false); box.current?.querySelector("button")?.focus(); } }}>
      <button type="button" className="secondary" aria-haspopup="true" aria-expanded={open} onClick={() => setOpen(!open)}>{t("ui.more")}<ChevronDown className="icon" aria-hidden="true" focusable="false" /></button>
      <span className="more-menu" hidden={!open} onClickCapture={() => setOpen(false)}>{children}</span>
    </span>
  );
}

export function FilterField({ label, children }: { label: string; children: ReactNode }) {
  return <label className="filter-field"><span>{label}</span>{children}</label>;
}

const PAGE_SIZES = [25, 50, 100, 0] as const; // 0: all rows
const PAGE_SIZE_KEY = "gebeta.pageSize";

function storedPageSize(): number {
  try {
    const saved = localStorage.getItem(PAGE_SIZE_KEY);
    const n = saved === null ? NaN : Number(saved);
    return (PAGE_SIZES as readonly number[]).includes(n) ? n : 25;
  } catch {
    return 25;
  }
}

/** Lists with fewer rows than this show no search box and no pager. */
const TOOLS_FROM = 10;

/** Which columns a viewer shows, and in what order: by the column's place in the page's own table (its data-col). */
export type ColumnPrefs = { order: number[] | null; hidden: number[] };
export type SortState = { column: number; descending: boolean } | null;
export type ColumnInfo = { col: number; label: string };

const readJson = <T,>(key: string, fallback: T): T => {
  try { const raw = localStorage.getItem(key); return raw ? (JSON.parse(raw) as T) : fallback; } catch { return fallback; }
};
const writeJson = (key: string, value: unknown) => {
  try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* private window: not remembered */ }
};

/** The cell of a row that belongs to column <paramref name="col"/> (its place in the page's own table, kept when columns are moved). */
const cellOf = (row: HTMLTableRowElement | undefined, col: number) => Array.from(row?.cells ?? []).find((c) => c.dataset.col === String(col));

/**
 * Search, sorting, paging and column settings for the table a list report renders, whatever page it is: rows are matched on their text and shown a page
 * at a time; columns can be hidden and moved. A row with the class "detail" (an expanded row under another) goes with the row above it. The page's own
 * filters still decide what the table holds; all of this only acts on what it shows.
 */
function useTableTools(container: React.RefObject<HTMLDivElement | null>, columnsKey: string, opened: ListAddress | null) {
  const [query, setQueryState] = useState(opened?.query ?? "");
  const [page, setPage] = useState(opened?.page ?? 0);
  const [size, setSizeState] = useState(storedPageSize);
  const [stats, setStats] = useState({ total: 0, matching: 0 });
  const [sort, setSortState] = useState<SortState>(opened?.sort ?? null);
  const [columns, setColumnsState] = useState<ColumnPrefs>(() => readJson(columnsKey, { order: null, hidden: [] }));
  const [columnInfo, setColumnInfo] = useState<ColumnInfo[]>([]);

  // A click (or Enter) on a column header sorts by it; again, the other way.
  useEffect(() => {
    const root = container.current;
    if (!root) return;
    const header = (e: Event) => {
      const th = (e.target as HTMLElement).closest("th");
      const head = root.querySelector("table")?.tHead;
      return th && head?.contains(th) && th.classList.contains("sortable") ? th : null;
    };
    const toggle = (th: HTMLTableCellElement) => {
      const column = Number(th.dataset.col ?? th.cellIndex);
      setSortState((was) => (was?.column === column ? { column, descending: !was.descending } : { column, descending: false }));
      setPage(0);
    };
    const onClick = (e: MouseEvent) => { const th = header(e); if (th) toggle(th); };
    const onKey = (e: KeyboardEvent) => { const th = header(e); if (th && (e.key === "Enter" || e.key === " ")) { e.preventDefault(); toggle(th); } };
    root.addEventListener("click", onClick);
    root.addEventListener("keydown", onKey);
    return () => { root.removeEventListener("click", onClick); root.removeEventListener("keydown", onKey); };
  }, [container]);

  useEffect(() => {
    const root = container.current;
    if (!root) return;
    const apply = () => {
      const table = root.querySelector("table");
      const body = table?.tBodies[0];
      const headRow = table?.tHead?.rows[0];
      const width = headRow?.cells.length ?? 0;
      const groups: HTMLTableRowElement[][] = [];
      for (const row of Array.from(body?.rows ?? [])) {
        const owner = row.classList.contains("detail") ? groups.at(-1) : undefined;
        if (owner) owner.push(row);
        else groups.push([row]);
      }

      // Columns: each cell keeps the place it had in the page's own table (data-col); then the viewer's order and hidden columns.
      const rows = [headRow, ...groups.map((g) => g[0])].filter((r): r is HTMLTableRowElement => !!r && r.cells.length === width);
      for (const row of rows) {
        Array.from(row.cells).forEach((c, i) => { if (c.dataset.col === undefined) c.dataset.col = String(i); });
        {
          // The viewer's order, or else the page's own (moved columns go back when the order is reset).
          const cells = Array.from(row.cells);
          const known = (columns.order ?? []).map((col) => cells.find((c) => c.dataset.col === String(col))).filter((c): c is HTMLTableCellElement => !!c);
          const rest = cells.filter((c) => !known.includes(c)).sort((a, b) => Number(a.dataset.col) - Number(b.dataset.col));
          const wanted = [...known, ...rest];
          if (wanted.some((c, i) => c !== cells[i])) for (const c of wanted) row.appendChild(c);
        }
        for (const c of Array.from(row.cells)) c.hidden = columns.hidden.includes(Number(c.dataset.col));
      }
      const info = Array.from(headRow?.cells ?? []).map((c) => ({ col: Number(c.dataset.col), label: (c.textContent ?? "").trim() }))
        .filter((c) => c.label).sort((a, b) => a.col - b.col);
      setColumnInfo((was) => (JSON.stringify(was) === JSON.stringify(info) ? was : info));

      // A cell holding only a date in both calendars shows them on two lines (app.css td[data-date]).
      for (const g of groups) for (const cell of Array.from(g[0]?.cells ?? [])) {
        const text = cell.textContent ?? "";
        if (text.trim() === "—") cell.dataset.none = ""; else delete cell.dataset.none; // a phone leaves it out
        if (text.includes("\n(") && /^[^\n]+\n\([^\n]+\)$/.test(text.trim()) && dateValue(text) !== null) cell.dataset.date = "";
      }

      // Headers with a title can sort; the sorted one says which way (aria-sort, and the arrow in app.css).
      for (const th of Array.from(headRow?.cells ?? [])) {
        const can = groups.length > 1 && (th.textContent ?? "").trim() !== "";
        th.classList.toggle("sortable", can);
        if (can) th.tabIndex = 0;
        const state = sort && th.dataset.col === String(sort.column) ? (sort.descending ? "descending" : "ascending") : null;
        if (state) th.setAttribute("aria-sort", state);
        else th.removeAttribute("aria-sort");
      }

      if (sort && body) {
        const keyed = groups.map((g, i) => ({ g, i, key: sortKey(cellOf(g[0], sort.column)?.textContent ?? "") }));
        keyed.sort((a, b) => (sort.descending ? -compareKeys(a.key, b.key) : compareKeys(a.key, b.key)) || a.i - b.i);
        const sorted = keyed.map((k) => k.g);
        if (sorted.some((g, i) => g !== groups[i])) {
          for (const g of sorted) for (const r of g) body.appendChild(r); // the page re-renders in its own order; this runs again after
          groups.splice(0, groups.length, ...sorted);
        }
      }

      const needle = query.trim().toLocaleLowerCase();
      const matching = groups.filter((g) => !needle || g.some((r) => (r.textContent ?? "").replaceAll("\u00a0", " ").toLocaleLowerCase().includes(needle)));
      const pages = size === 0 ? 1 : Math.max(1, Math.ceil(matching.length / size));
      const current = Math.min(page, pages - 1);
      const shown = new Set(groups.length < TOOLS_FROM ? groups : size === 0 ? matching : matching.slice(current * size, current * size + size));
      for (const g of groups) for (const r of g) r.hidden = !shown.has(g);
      if (current !== page && groups.length >= TOOLS_FROM) setPage(current); // not while the rows are still loading: the page may come from the address
      setStats((was) => (was.total === groups.length && was.matching === matching.length ? was : { total: groups.length, matching: matching.length }));
    };

    apply();
    const observer = new MutationObserver(apply); // the page re-renders its rows (new data, its own filters)
    observer.observe(root, { childList: true, subtree: true });
    return () => observer.disconnect();
  }, [container, query, page, size, sort, columns]);

  const setSize = (n: number) => {
    setSizeState(n);
    setPage(0);
    try { localStorage.setItem(PAGE_SIZE_KEY, String(n)); } catch { /* private window: not remembered */ }
  };
  const setColumns = (c: ColumnPrefs) => { setColumnsState(c); writeJson(columnsKey, c); };

  return {
    query, setQuery: (q: string) => { setQueryState(q); setPage(0); }, page, setPage, size, setSize, sort, setSort: (s: SortState) => { setSortState(s); setPage(0); },
    columns, setColumns, columnInfo, ...stats, active: stats.total >= TOOLS_FROM,
  };
}

/** A saved view of a list (Fiori variant): its filters, search, sorting, columns, page size and which filters show. */
type ListView = { name: string; query: string; sort: SortState; size: number; filters: Record<string, string>; columns: ColumnPrefs; hiddenFilters: string[] };
type ListViews = { views: ListView[]; defaultName: string | null };

/** The filter fields of a list's filter bar, by their label, with the control that holds each value. */
function filterFields(head: HTMLElement | null) {
  return Array.from(head?.querySelectorAll<HTMLElement>(".filter-field") ?? []).map((field) => ({
    field, label: (field.querySelector("span")?.textContent ?? field.textContent ?? "").trim(),
    control: field.querySelector<HTMLInputElement | HTMLSelectElement>("select:not([data-helper]), input:not([data-helper])"),
  })).filter((f) => f.label && f.control);
}

/**
 * List report (Fiori floorplan): filters in the header with "adapt filters", the view menu by the title (saved views), and a table card with its own
 * toolbar (title with count, search, table settings, the page's actions) and a pager under the table.
 */
export function ListReport({ title, filters, tableTitle, count, toolbar, actions, messages, children }: {
  title: ReactNode; filters?: ReactNode; tableTitle: string; count?: number; toolbar?: ReactNode; actions?: ReactNode; messages?: ReactNode; children: ReactNode;
}) {
  const { t } = useTranslation();
  const listKey = `${typeof window === "undefined" ? "" : window.location.pathname}|${tableTitle}`;
  const body = useRef<HTMLDivElement>(null);
  const search = useRef<HTMLInputElement>(null);
  const [opened] = useState(readListAddress);
  const tools = useTableTools(body, `gebeta.columns.${listKey}`, opened);
  const head = useRef<HTMLDivElement>(null);
  const [ownSearch, setOwnSearch] = useState(false);
  const [hiddenFilters, setHiddenFiltersState] = useState<string[]>(() => readJson(`gebeta.filters.${listKey}`, []));
  const [views, setViewsState] = useState<ListViews>(() => readJson(`gebeta.views.${listKey}`, { views: [], defaultName: null }));
  const [viewName, setViewName] = useState<string | null>(() => {
    const name = opened ? opened.view ?? views.defaultName : null;
    return views.views.some((v) => v.name === name) ? name : null;
  });
  const [dialog, setDialog] = useState<"filters" | "columns" | "save" | "manage" | null>(null);
  const [viewMenu, setViewMenu] = useState(false);
  const standardFilters = useRef<Record<string, string> | null>(null);
  const [filterLabels, setFilterLabels] = useState<string[]>([]);

  const setHiddenFilters = (h: string[]) => { setHiddenFiltersState(h); writeJson(`gebeta.filters.${listKey}`, h); };
  const setViews = (v: ListViews) => { setViewsState(v); writeJson(`gebeta.views.${listKey}`, v); };

  // The filter bar: remember its first values (the standard view), show only the filters the viewer keeps; a page with its own search keeps it.
  useEffect(() => {
    const fields = filterFields(head.current);
    if (!standardFilters.current && fields.length) standardFilters.current = Object.fromEntries(fields.map((f) => [f.label, f.control!.value]));
    setFilterLabels((was) => { const now = fields.map((f) => f.label); return JSON.stringify(was) === JSON.stringify(now) ? was : now; });
    for (const f of fields) f.field.hidden = hiddenFilters.includes(f.label);
    setOwnSearch(!!head.current?.querySelector('input[type="search"]'));
  });

  const snapshot = (): Record<string, string> => Object.fromEntries(filterFields(head.current).map((f) => [f.label, f.control!.value]));
  const applyFilters = (values: Record<string, string>) => { for (const f of filterFields(head.current)) if (values[f.label] !== undefined) setControl(f.control!, values[f.label]!); };
  const applyView = (v: ListView | null) => {
    setViewMenu(false);
    if (!v) {
      setViewName(null);
      applyFilters(standardFilters.current ?? {});
      tools.setQuery(""); tools.setSort(null); tools.setColumns({ order: null, hidden: [] }); setHiddenFilters([]);
      return;
    }
    setViewName(v.name);
    setHiddenFilters(v.hiddenFilters);
    applyFilters(v.filters);
    tools.setQuery(v.query); tools.setSort(v.sort); tools.setColumns(v.columns); tools.setSize(v.size);
  };

  // The viewer's default view opens with the list (once its filter bar is there), unless the address says how the list was left.
  const applied = useRef(false);
  useEffect(() => {
    if (applied.current || opened || !views.defaultName || (filters && filterLabels.length === 0)) return;
    const v = views.views.find((x) => x.name === views.defaultName);
    if (!v) return;
    applied.current = true;
    applyView(v);
  }, [filterLabels, views.defaultName]); // eslint-disable-line react-hooks/exhaustive-deps

  const saveView = (name: string, makeDefault: boolean) => {
    const view: ListView = { name, query: tools.query, sort: tools.sort, size: tools.size, filters: snapshot(), columns: tools.columns, hiddenFilters };
    setViews({ views: [...views.views.filter((v) => v.name !== name), view].sort((a, b) => a.name.localeCompare(b.name)), defaultName: makeDefault ? name : views.defaultName });
    setViewName(name);
  };

  // What the list adds to the page address. The view is there when it is not the one that opens by itself.
  const address: ListExtras = {
    value: { query: tools.query, sort: tools.sort ?? undefined, page: tools.page, view: viewName !== views.defaultName ? viewName ?? "" : undefined },
    restore: (a) => {
      setViewName(a.view ? a.view : a.view === "" ? null : views.defaultName);
      tools.setQuery(a.query ?? ""); tools.setSort(a.sort ?? null); tools.setPage(a.page ?? 0);
    },
  };

  const filtered = tools.active && tools.query.trim() !== "";
  const first = tools.size === 0 ? 1 : tools.page * tools.size + 1;
  const last = tools.size === 0 ? tools.matching : Math.min(tools.matching, (tools.page + 1) * tools.size);
  const pages = tools.size === 0 ? 1 : Math.max(1, Math.ceil(tools.matching / tools.size));

  // "/" jumps to the search box, as in most web apps; not while typing elsewhere.
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const target = e.target as HTMLElement | null;
      const box = search.current ?? head.current?.querySelector<HTMLInputElement>('input[type="search"]');
      if (e.key !== "/" || !box || target?.closest("input, textarea, select, [contenteditable]")) return;
      e.preventDefault();
      box.focus();
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  const viewTitle = (
    <span className="title-with-views">
      {title}
      <span className="view-menu">
        <button type="button" className="view-button" aria-haspopup="menu" aria-expanded={viewMenu} onClick={() => setViewMenu((v) => !v)}>
          {viewName ?? t("views.standard")}{views.defaultName && viewName === views.defaultName ? " ★" : ""}<ChevronDown className="icon" aria-hidden="true" focusable="false" />
        </button>
        {viewMenu && (
          <div className="popover view-popover" role="menu" onMouseLeave={() => setViewMenu(false)}>
            <button type="button" role="menuitem" className={`view-item ${viewName === null ? "on" : ""}`} onClick={() => applyView(null)}>{t("views.standard")}</button>
            {views.views.map((v) => (
              <button type="button" role="menuitem" key={v.name} className={`view-item ${viewName === v.name ? "on" : ""}`} onClick={() => applyView(v)}>
                {v.name}{views.defaultName === v.name && <span className="muted small"> · {t("views.default")}</span>}
              </button>
            ))}
            <div className="view-actions">
              <button type="button" className="link-button" onClick={() => { setViewMenu(false); setDialog("save"); }}>{t("views.saveAs")}</button>
              {views.views.length > 0 && <button type="button" className="link-button" onClick={() => { setViewMenu(false); setDialog("manage"); }}>{t("views.manage")}</button>}
            </div>
          </div>
        )}
      </span>
    </span>
  );

  return (
    <DynamicPage title={viewTitle} actions={actions} address={address} header={filters && <div ref={head}>{filters}</div>}>
      {messages}
      <section className="table-card">
        <div className="table-toolbar">
          <h2>{tableTitle}{count !== undefined && <span className="count"> ({filtered ? t("ui.matchingOf", { matching: tools.matching, total: count }) : count})</span>}</h2>
          <div className="toolbar-actions">
            {tools.active && !ownSearch && (
              <label className="table-search">
                <Search className="icon" aria-hidden="true" focusable="false" />
                <input ref={search} type="search" value={tools.query} onChange={(e) => tools.setQuery(e.target.value)} placeholder={t("ui.searchList")}
                  aria-label={t("ui.searchList")} />
              </label>
            )}
            {toolbar}
            {filterLabels.length > 0 && (
              <button type="button" className="icon-button tool-button" onClick={() => setDialog("filters")} aria-label={t("views.adaptFilters")} title={t("views.adaptFilters")}>
                <SlidersHorizontal className="icon" aria-hidden="true" focusable="false" />
              </button>
            )}
            {tools.columnInfo.length > 1 && (
              <button type="button" className="icon-button tool-button" onClick={() => setDialog("columns")} aria-label={t("views.tableSettings")} title={t("views.tableSettings")}>
                <Settings2 className="icon" aria-hidden="true" focusable="false" />
              </button>
            )}
          </div>
        </div>
        <div ref={body}>{children}</div>
        {filtered && tools.matching === 0 && <div className="empty">{t("ui.noMatch", { query: tools.query.trim() })}</div>}
        {tools.active && tools.matching > 0 && (
          <div className="table-pager">
            <span className="muted small">{t("ui.showing", { first, last, total: tools.matching })}</span>
            <span className="pager-controls">
              <label className="muted small">{t("ui.perPage")}{" "}
                <select value={tools.size} onChange={(e) => tools.setSize(Number(e.target.value))}>
                  {PAGE_SIZES.map((n) => <option key={n} value={n}>{n === 0 ? t("ui.all") : n}</option>)}
                </select>
              </label>
              <button className="secondary icon-button" onClick={() => tools.setPage(tools.page - 1)} disabled={tools.page === 0} aria-label={t("ui.previousPage")}>
                <ChevronLeft className="icon" aria-hidden="true" focusable="false" />
              </button>
              <span className="small">{tools.page + 1} / {pages}</span>
              <button className="secondary icon-button" onClick={() => tools.setPage(tools.page + 1)} disabled={tools.page >= pages - 1} aria-label={t("ui.nextPage")}>
                <ChevronRight className="icon" aria-hidden="true" focusable="false" />
              </button>
            </span>
          </div>
        )}
      </section>

      <Dialog open={dialog === "filters"} title={t("views.adaptFilters")} onClose={() => setDialog(null)}
        footer={<><button onClick={() => setDialog(null)}>{t("common.close")}</button>
          <button className="secondary" onClick={() => { applyFilters(standardFilters.current ?? {}); setHiddenFilters([]); }}>{t("views.resetFilters")}</button></>}>
        <p className="muted small">{t("views.adaptHint")}</p>
        <ul className="plain-list check-list">{filterLabels.map((label) => (
          <li key={label}><label className="check">
            <input type="checkbox" checked={!hiddenFilters.includes(label)}
              onChange={(e) => setHiddenFilters(e.target.checked ? hiddenFilters.filter((x) => x !== label) : [...hiddenFilters, label])} /> {label}
          </label></li>
        ))}</ul>
      </Dialog>

      <ColumnSettings open={dialog === "columns"} onClose={() => setDialog(null)} info={tools.columnInfo} prefs={tools.columns} onChange={tools.setColumns} />

      <SaveViewDialog open={dialog === "save"} onClose={() => setDialog(null)} existing={views.views.map((v) => v.name)} current={viewName}
        onSave={(name, makeDefault) => { saveView(name, makeDefault); setDialog(null); }} />

      <Dialog open={dialog === "manage"} title={t("views.manage")} onClose={() => setDialog(null)}
        footer={<button onClick={() => setDialog(null)}>{t("common.close")}</button>}>
        <table className="table">
          <thead><tr><th>{t("views.name")}</th><th>{t("views.default")}</th><th /></tr></thead>
          <tbody>
            <tr><td>{t("views.standard")}</td><td><input type="radio" name="default-view" checked={!views.defaultName} onChange={() => setViews({ ...views, defaultName: null })}
              aria-label={t("views.default")} /></td><td /></tr>
            {views.views.map((v) => (
              <tr key={v.name}>
                <td>{v.name}</td>
                <td><input type="radio" name="default-view" checked={views.defaultName === v.name} onChange={() => setViews({ ...views, defaultName: v.name })} aria-label={t("views.default")} /></td>
                <td className="actions"><button type="button" className="link-button" onClick={() => {
                  setViews({ views: views.views.filter((x) => x.name !== v.name), defaultName: views.defaultName === v.name ? null : views.defaultName });
                  if (viewName === v.name) setViewName(null);
                }}>{t("views.delete")}</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      </Dialog>
    </DynamicPage>
  );
}

/** Table settings (Fiori): which columns show, and their order; reset brings the page's own order back. */
function ColumnSettings({ open, onClose, info, prefs, onChange }: { open: boolean; onClose: () => void; info: ColumnInfo[]; prefs: ColumnPrefs; onChange: (p: ColumnPrefs) => void }) {
  const { t } = useTranslation();
  const order = [...(prefs.order ?? []).filter((c) => info.some((i) => i.col === c)), ...info.map((i) => i.col).filter((c) => !(prefs.order ?? []).includes(c))];
  const move = (index: number, by: number) => {
    const next = [...order];
    const [item] = next.splice(index, 1);
    next.splice(index + by, 0, item!);
    onChange({ ...prefs, order: next });
  };
  return (
    <Dialog open={open} title={t("views.tableSettings")} onClose={onClose}
      footer={<><button onClick={onClose}>{t("common.close")}</button><button className="secondary" onClick={() => onChange({ order: null, hidden: [] })}>{t("views.resetColumns")}</button></>}>
      <p className="muted small">{t("views.columnsHint")}</p>
      <ul className="plain-list column-list">{order.map((col, i) => {
        const label = info.find((x) => x.col === col)?.label ?? "";
        const shown = !prefs.hidden.includes(col);
        return (
          <li key={col}>
            <label className="check"><input type="checkbox" checked={shown} disabled={shown && info.length - prefs.hidden.length <= 1}
              onChange={(e) => onChange({ ...prefs, hidden: e.target.checked ? prefs.hidden.filter((x) => x !== col) : [...prefs.hidden, col] })} /> {label}</label>
            <span className="column-move">
              <button type="button" className="secondary icon-button" onClick={() => move(i, -1)} disabled={i === 0} aria-label={t("views.moveUp", { column: label })}>
                <ChevronUp className="icon" aria-hidden="true" focusable="false" /></button>
              <button type="button" className="secondary icon-button" onClick={() => move(i, 1)} disabled={i === order.length - 1} aria-label={t("views.moveDown", { column: label })}>
                <ChevronDown className="icon" aria-hidden="true" focusable="false" /></button>
            </span>
          </li>
        );
      })}</ul>
    </Dialog>
  );
}

/** Saves the list as it is now under a name (a new view, or replacing one). */
function SaveViewDialog({ open, onClose, existing, current, onSave }: {
  open: boolean; onClose: () => void; existing: string[]; current: string | null; onSave: (name: string, makeDefault: boolean) => void;
}) {
  const { t } = useTranslation();
  const [name, setName] = useState("");
  const [makeDefault, setMakeDefault] = useState(false);
  useEffect(() => { if (open) { setName(current ?? ""); setMakeDefault(false); } }, [open, current]);
  const trimmed = name.trim();
  return (
    <Dialog open={open} title={t("views.saveAs")} onClose={onClose}
      footer={<><button onClick={() => onSave(trimmed, makeDefault)} disabled={!trimmed || trimmed.length > 60}>{t("common.save")}</button>
        <button className="secondary" onClick={onClose}>{t("common.cancel")}</button></>}>
      <form className="dialog-form" onSubmit={(e) => { e.preventDefault(); if (trimmed) onSave(trimmed, makeDefault); }}>
        <label>{t("views.name")}<span className="required" aria-hidden>*</span><input value={name} onChange={(e) => setName(e.target.value)} maxLength={60} required autoFocus /></label>
        {existing.includes(trimmed) && <p className="muted small">{t("views.replaces", { name: trimmed })}</p>}
        <label className="check"><input type="checkbox" checked={makeDefault} onChange={(e) => setMakeDefault(e.target.checked)} /> {t("views.makeDefault")}</label>
        <p className="muted small">{t("views.saveHint")}</p>
      </form>
    </Dialog>
  );
}

export type Section = { id: string; title: string; content: ReactNode; hidden?: boolean;
  /** The record the section belongs to: set by the History and Attachments sections, so the form's side panel can show the record's notes. */ recordId?: string;
  /** Shown in the side panel beside the sheet (history, attachments), not as a tab. */ aside?: boolean };

/**
 * An extra action of an object page, shown as a plain button in its action bar: it runs onClick, or is the link that link draws (a router link, a tel:
 * link) with the button's class and content. One that only jumps to a section of the page is left out: the tabs already do that.
 */
export type QuickAction = {
  key: string; label: string; /** Not shown: the action bar is text only. */ icon?: LucideIcon; tone?: "blue" | "green" | "amber" | "purple" | "red" | "slate";
  hidden?: boolean; disabled?: boolean; onClick?: () => void; section?: string; link?: (className: string, content: ReactNode) => ReactNode;
  /** With onClick: the address it leads to, so it can also be opened in a new tab. */ href?: string;
};

function ExtraAction({ a }: { a: QuickAction }) {
  const className = "button secondary";
  if (a.link) return <>{a.link(className, a.label)}</>;
  if (a.href && !a.disabled) {
    return (
      <a href={a.href} className={className} onClick={(e) => {
        if (e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return; // a new tab or window opens the address itself
        e.preventDefault(); a.onClick?.();
      }}>{a.label}</a>
    );
  }
  return <button type="button" className="secondary" disabled={a.disabled} onClick={a.onClick}>{a.label}</button>;
}

/**
 * One step in the life of a record: done, where it is now, still to come, or where it stopped (rejected, cancelled, written off). The steps run left to
 * right under the title, so anyone sees at a glance how far a document has come and what comes next.
 */
export type LifeStep = { key: string; label: string; state: "done" | "current" | "todo" | "stopped"; hint?: string };

export function LifeSteps({ steps, label, statusbar }: { steps: LifeStep[]; label?: string; /** The Odoo status bar: the state the record is in, highlighted. */ statusbar?: boolean }) {
  const { t } = useTranslation();
  if (steps.length < 2) return null;
  if (statusbar) {
    // The state it is in: where it stopped, or the last step reached.
    const at = steps.findIndex((s) => s.state === "stopped") >= 0 ? steps.findIndex((s) => s.state === "stopped") : steps.map((s) => s.state).lastIndexOf("done");
    return (
      <ol className="statusbar" aria-label={label ?? t("ui.lifeSteps")}>
        {steps.map((s, i) => (
          <li key={s.key} className={`${s.state}${i === at ? " at" : ""}`} aria-current={i === at ? "step" : undefined} title={s.hint}>{s.label}</li>
        ))}
      </ol>
    );
  }
  return (
    <ol className="life-steps" aria-label={label ?? t("ui.lifeSteps")}>
      {steps.map((s, i) => (
        <li key={s.key} className={s.state} aria-current={s.state === "current" ? "step" : undefined} title={s.hint}>
          <span className="life-dot" aria-hidden>{s.state === "done" ? <Check className="icon" /> : s.state === "stopped" ? <X className="icon" /> : i + 1}</span>
          <span className="life-label">{s.label}</span>
        </li>
      ))}
    </ol>
  );
}

/** A message for the next object page to show once: the result of a step form that saved and moved on (submitted, or kept as a draft). */
let flashed: { tone: Tone; text: string } | null = null;
export function flash(text: string, tone: Tone = "positive") { flashed = { tone, text }; }
/** The message left by flash(), once: the page that shows it takes it. */
export function takeFlash() { const f = flashed; flashed = null; return f; }

/** Object page: header with the record's life as steps and its key figures, then its sections as tabs, one shown at a time. */
export function ObjectPage({ title, tab, subtitle, breadcrumb, status, steps, kpis, filters, actions, messages, sections, footer, quickActions }: {
  title: ReactNode; tab?: string; subtitle?: ReactNode; breadcrumb?: ReactNode; status?: ReactNode; kpis?: Kpi[]; filters?: ReactNode; actions?: ReactNode; messages?: ReactNode;
  /** The record's life as steps (LifeSteps), under the title. */ steps?: LifeStep[];
  sections: Section[]; footer?: ReactNode;
  /** Extra actions, shown after the page's own in the action bar as plain buttons; those that only jump to a section are left out. */
  quickActions?: QuickAction[];
}) {
  const [notice, setNotice] = useState(takeFlash);
  // Every record shows as an Odoo form: a sheet with its status bar, and notes, files and activity beside it.
  const all = sections.filter((s) => !s.hidden);
  const asides = all.filter((s) => s.aside);
  const recordId = sections.find((s) => s.recordId)?.recordId;
  const visible = all.filter((s) => !s.aside);
  // Real tabs: one section at a time. The open tab is the address's #fragment, so a link or Back opens the same tab; choosing one replaces the
  // address rather than adding to the history.
  const hash = useRouterState({ select: (r) => r.location.hash });
  const navigate = useNavigate();
  const [chosen, setChosen] = useState(() => decodeURIComponent(hash));
  useEffect(() => { setChosen(decodeURIComponent(hash)); }, [hash]);
  const active = visible.find((s) => s.id === chosen)?.id ?? visible[0]?.id;
  const tabs = useRef<HTMLDivElement>(null);
  const select = (id: string, focus = false) => {
    setChosen(id);
    void navigate({ to: ".", hash: id, replace: true, resetScroll: false, search: (old: Record<string, unknown>) => old } as never);
    if (focus) tabs.current?.querySelector<HTMLElement>(`#tab-${CSS.escape(id)}`)?.focus();
  };
  const onTabKey = (e: React.KeyboardEvent) => {
    const i = visible.findIndex((s) => s.id === active);
    const to = e.key === "ArrowRight" ? i + 1 : e.key === "ArrowLeft" ? i - 1 : e.key === "Home" ? 0 : e.key === "End" ? visible.length - 1 : null;
    if (to === null) return;
    e.preventDefault();
    select(visible[(to + visible.length) % visible.length]!.id, true);
  };
  const tabbed = visible.length > 1;

  const extra = (quickActions ?? []).filter((a) => !a.hidden && (a.link || a.onClick));
  const body = <>
    {tabbed && <div ref={tabs} className="object-tabs" role="tablist" aria-label={typeof title === "string" ? title : undefined} onKeyDown={onTabKey}>
      {visible.map((s) => (
        <button key={s.id} id={`tab-${s.id}`} type="button" role="tab" aria-selected={active === s.id} aria-controls={`section-${s.id}`}
          tabIndex={active === s.id ? 0 : -1} className={active === s.id ? "on" : ""} onClick={() => select(s.id)}>{s.title}</button>
      ))}
    </div>}
    {notice && <MessageStrip tone={notice.tone} onClose={() => setNotice(null)}>{notice.text}</MessageStrip>}
    {messages}
    {visible.map((s) => (
      <section key={s.id} id={`section-${s.id}`} className={tabbed ? "object-section tab-panel" : "object-section"} hidden={tabbed && s.id !== active}
        role={tabbed ? "tabpanel" : undefined} aria-labelledby={tabbed ? `tab-${s.id}` : undefined}>
        <h2>{s.title}</h2>
        {s.content}
      </section>
    ))}
  </>;

  const allActions = actions || extra.length ? <>{actions}{extra.map((a) => <ExtraAction key={a.key} a={a} />)}</> : null;
  return (
    <DynamicPage title={title} tab={tab} breadcrumb={breadcrumb} footer={footer}>
      {(allActions || (steps && steps.length > 1)) && (
        <div className="sheet-bar">
          <div className="page-actions sheet-actions">{allActions}</div>
          {steps && <LifeSteps steps={steps} statusbar />}
        </div>
      )}
      <div className={recordId || asides.length ? "sheet-layout with-aside" : "sheet-layout"}>
        <article className="sheet">
          <div className="sheet-top">
            <div className="sheet-heading">
              <div className="sheet-title">{title}</div>
              {(subtitle || status) && <div className="sheet-subtitle">{subtitle}{status && <span className="title-status">{status}</span>}</div>}
            </div>
            {kpis?.length ? (
              <div className="stat-boxes">
                {kpis.map((k) => <div key={k.label} className={`stat-box ${k.tone ?? ""}`}><span className="stat-value">{k.value}</span><span className="stat-label">{k.label}</span></div>)}
              </div>
            ) : null}
          </div>
          {filters}
          {body}
        </article>
        {(recordId || asides.length > 0) && <Chatter id={recordId} asides={asides} />}
      </div>
    </DynamicPage>
  );
}

/** Label/value pairs in a responsive grid (Fiori "form" in display mode). */
export function Fields({ items }: { items: { label: string; value: ReactNode; hidden?: boolean }[] }) {
  return (
    <dl className="fields">
      {items.filter((i) => !i.hidden).map((i, n) => (
        <div key={`${n}-${i.label}`}><dt>{i.label}</dt><dd>{i.value ?? "—"}</dd></div>
      ))}
    </dl>
  );
}

/**
 * A modal dialog; <paramref name="wide"/> for tables (an evaluation, a list of costs) that need more than the form width. It always closes: the × in its
 * header, Escape, or a click outside it, which first asks before throwing away anything typed into it.
 */
export function Dialog({ open, title, onClose, footer, children, wide, role, steps, live }: {
  open: boolean; title: string; onClose: () => void; footer?: ReactNode; children: ReactNode; wide?: boolean; role?: "alertdialog";
  /** What is typed in it is kept as it is typed (a row editor): closing it never asks to throw anything away. */ live?: boolean;
  /** The life of the record the dialog shows (LifeSteps), above its content. */ steps?: LifeStep[];
}) {
  const { t } = useTranslation();
  const ref = useRef<HTMLDialogElement>(null);
  const dirty = useRef(false);
  // Closing it because `open` turned false (another dialog takes its place) is not the user closing it: onClose is only for that.
  const wanted = useRef(open);
  wanted.current = open;
  useEffect(() => {
    const d = ref.current;
    if (!d) return;
    if (open && !d.open) { dirty.current = false; d.showModal(); }
    if (!open && d.open) d.close();
  }, [open]);
  // A click on the backdrop lands on the dialog element itself, outside its box.
  const onBackdrop = (e: React.MouseEvent<HTMLDialogElement>) => {
    if (e.target !== e.currentTarget) return;
    const box = e.currentTarget.getBoundingClientRect();
    const inside = e.clientX >= box.left && e.clientX <= box.right && e.clientY >= box.top && e.clientY <= box.bottom;
    if (inside) return;
    if (!dirty.current || live) { onClose(); return; }
    void confirmAction(t("ui.discardChanges"), t("ui.discard")).then((ok) => { if (ok) onClose(); });
  };
  return (
    <dialog ref={ref} className={wide ? "fiori-dialog wide" : "fiori-dialog"} onClose={() => { if (wanted.current) onClose(); }} onCancel={(e) => { e.preventDefault(); onClose(); }} onMouseDown={onBackdrop}
      onInput={() => { dirty.current = true; }} aria-label={title} role={role}>
      <header>
        <span className="dialog-title">{title}</span>
        <button type="button" className="dialog-close" aria-label={t("common.close")} title={t("common.close")} onClick={onClose}><X className="icon" aria-hidden="true" focusable="false" /></button>
      </header>
      <div className="dialog-body">{steps && <LifeSteps steps={steps} />}{children}</div>
      {/* Fiori: a dialog always ends in a footer with a way out. */}
      <footer>{footer ?? <button className="secondary" onClick={onClose}>{t("common.close")}</button>}</footer>
    </dialog>
  );
}

/** A launchpad tile: title, subtitle, a key figure and a footer line; the whole tile is a link. */
export function Tile({ title, subtitle, value, unit, footer, tone, onOpen }: {
  title: string; subtitle?: string; value?: ReactNode; unit?: string; footer?: string; tone?: Tone; onOpen: () => void;
}) {
  return (
    <button className="tile" onClick={onOpen}>
      <div className="tile-title">{title}</div>
      {subtitle && <div className="tile-subtitle">{subtitle}</div>}
      <div className="tile-kpi">
        {value !== undefined && <span className={`tile-value ${tone ?? ""}`}>{value}</span>}
        {unit && <span className="tile-unit">{unit}</span>}
      </div>
      {footer && <div className="tile-footer">{footer}</div>}
    </button>
  );
}

/** Save and Cancel for an object page in edit mode (Fiori footer bar). */
export function EditFooter({ form, saving, error, onCancel, saveLabel, cancelLabel }: {
  form: string; saving: boolean; error?: string; onCancel: () => void; saveLabel: string; cancelLabel: string;
}) {
  return <>
    {error && <span className="error">{error}</span>}
    <button type="submit" form={form} disabled={saving}>{saveLabel}</button>
    <button className="secondary" onClick={onCancel}>{cancelLabel}</button>
  </>;
}

/**
 * A form on one sheet (the Odoo form): every part of it shows at once, top to bottom, and its buttons sit in the bar above it. These helpers once
 * drew the form in steps; they keep their names so every form keeps working, and now draw it whole.
 */
export type FormSteps = {
  index: number; count: number; isLast: boolean; formRef: RefObject<HTMLFormElement | null>;
  go: (i: number) => void; next: () => void; back: () => void;
  /** Checks the form, then submits it; how says which button it was (read it in onSubmit). */ finish: (how?: string) => void;
  how: RefObject<string | undefined>;
};

export function useFormSteps(count: number): FormSteps {
  const formRef = useRef<HTMLFormElement>(null);
  const how = useRef<string | undefined>(undefined);
  const noop = useCallback(() => {}, []);
  return {
    index: 0, count, isLast: true, formRef, how, go: noop, next: noop, back: noop,
    finish: (h) => {
      const form = formRef.current;
      if (!form) return;
      if (!form.checkValidity()) { form.reportValidity(); return; }
      how.current = h;
      form.requestSubmit();
    },
  };
}

/** Kept for the forms that drew steps: a sheet has none. */
export function FormStepper(_: { steps: FormSteps; titles: string[] }) { return null; }

/** A part of the sheet. */
export function FormStep({ index, children }: { steps: FormSteps; index: number; children: ReactNode }) {
  return <div data-form-step={index}>{children}</div>;
}

/** The form's buttons: the form's own (finish), then Cancel; give them type="button" and call steps.finish(how). */
export function FormStepFooter({ finish, onCancel, error }: { steps: FormSteps; finish: ReactNode; onCancel: () => void; error?: string }) {
  const { t } = useTranslation();
  return <>
    {finish}
    <button type="button" className="secondary footer-cancel" onClick={onCancel}>{t("common.cancel")}</button>
    {error && <span className="error" role="alert">{error}</span>}
  </>;
}

/**
 * Any new-record form as one sheet: its sections show together, and flow.footer(...) gives the page its buttons (drawn in the bar above the sheet):
 * the form's own (Save draft, Save and submit), then Cancel. flow.stepper is kept for the forms that place it, and draws nothing.
 */
export function useStepFlow(_formId: string) {
  const { t } = useTranslation();
  return {
    stepper: null as ReactNode,
    index: 0, count: 1, active: false,
    footer: ({ finish, onCancel, error, before }: { finish: ReactNode; onCancel: () => void; error?: ReactNode; /** Shown as it is: an error, a running total. */ before?: ReactNode }) => <>
      {finish}
      <button type="button" className="secondary footer-cancel" onClick={onCancel}>{t("common.cancel")}</button>
      {error ? <span className="error" role="alert">{error}</span> : null}
      {before}
    </>,
  };
}
