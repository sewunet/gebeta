/**
 * The ERPNext form body, the same in every module (docs/erpnext-parity.md): the record's tabs; in each tab, sections under headings with their fields
 * in one to three columns, labels above the fields; child tables as grids with row numbers, Add row, Delete and a full row editor; a Connections tab.
 * Gebeta's own parts stay as they were: the header (the action bar with the status bar beside it, and in the sheet the record's name, subtitle,
 * status and key figures), the button bar of a new or edited form, and the side panel with notes, attachments and activity.
 */
import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode, type RefObject } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useRouterState } from "@tanstack/react-router";
import type { TFunction } from "i18next";
import { ArrowDown, ArrowUp, ChevronDown, ChevronRight, PencilLine } from "lucide-react";
import { Dialog, DynamicPage, LifeSteps, MessageStrip, takeFlash, type Kpi, type LifeStep, type Section } from "./fiori";
import { Chatter } from "../app/chatter";
import { RelatedDocuments } from "../app/related";

/**
 * A field of the form: its label above it, a red star when it must be filled. With children it is an input (the label names it); with value it is
 * read only. Leave it out (hidden) where the document has nothing to show.
 */
export function Field({ label, required, value, children, hidden, strong }: {
  label: string; required?: boolean; value?: ReactNode; children?: ReactNode; hidden?: boolean; /** A total. */ strong?: boolean;
}) {
  if (hidden) return null;
  const head = <span className="doc-label">{label}{required && <span className="required" aria-hidden>*</span>}</span>;
  if (children !== undefined) return <label className="doc-field">{head}{children}</label>;
  return <div className="doc-field" role="group" aria-label={label}>{head}<span className={strong ? "doc-value total" : "doc-value"}>{value ?? "—"}</span></div>;
}

/** A part of a tab: a heading (optional), then either fields in columns (each entry one column, stacked top to bottom) or content across the width. */
export type FormSection = {
  id: string; title?: string; hidden?: boolean;
  /** Folds under its heading; only for parts with nothing required in them. */ collapsible?: boolean; collapsed?: boolean;
  columns?: ReactNode[]; content?: ReactNode;
};
export type FormTab = { id: string; title: string; hidden?: boolean; sections: FormSection[] };

function SectionView({ s }: { s: FormSection }) {
  const [open, setOpen] = useState(!s.collapsed);
  const id = useId();
  const columns = s.columns?.filter((c) => c !== null && c !== undefined && c !== false);
  return (
    <section className="doc-section" aria-labelledby={s.title ? `${id}-h` : undefined}>
      {s.title && <h2 id={`${id}-h`}>{s.collapsible
        ? <button type="button" className="doc-section-toggle" aria-expanded={open} aria-controls={`${id}-b`} onClick={() => setOpen(!open)}>
            {open ? <ChevronDown className="icon" aria-hidden="true" focusable="false" /> : <ChevronRight className="icon" aria-hidden="true" focusable="false" />}{s.title}</button>
        : s.title}</h2>}
      <div id={`${id}-b`} hidden={!open}>
        {columns?.length ? <div className={`doc-columns cols-${Math.min(columns.length, 3)}`}>{columns.map((c, i) => <div key={i} className="doc-column">{c}</div>)}</div> : null}
        {s.content}
      </div>
    </section>
  );
}

/** The Connections tab: the documents made from this one and those it was made from (GET /api/documents/{id}/related). */
export function connectionsTab(t: TFunction, id: string | undefined, number?: string | null): FormTab[] {
  return id ? [{ id: "connections", title: t("erp.connections"), sections: [{ id: "connections", content: <RelatedDocuments id={id} number={number ?? undefined} /> }] }] : [];
}

/**
 * A record or a new-record form: Gebeta's header over the ERPNext form body. On a record, `actions` and `steps` (the status bar) make the bar above
 * the sheet, and the sheet opens with the record's name, `subtitle`, `status` and `kpis`. On a new or edited form, `bar` is its button bar under the
 * title, and `form` makes the tabs one HTML form whose buttons name it. `recordId` and `asides` (attachments) make the side panel: a box for notes,
 * the files and the activity, beside the sheet on a wide screen and below it otherwise.
 */
export function DocForm({ title, tab, breadcrumb, subtitle, status, kpis, actions, bar, messages, tabs, steps, recordId, asides, form }: {
  title: ReactNode; tab?: string; breadcrumb?: ReactNode; subtitle?: ReactNode; status?: ReactNode; kpis?: Kpi[];
  /** The record's buttons, in the bar above the sheet: the next step filled, the rest secondary or under More. */ actions?: ReactNode;
  /** A new or edited form's buttons, under the title (Save and submit, Save draft, Cancel). */ bar?: ReactNode;
  messages?: ReactNode; tabs: FormTab[];
  /** The record's life (Draft › Submitted › Paid), as the status bar. */ steps?: LifeStep[];
  recordId?: string; asides?: Section[];
  form?: { id: string; ref?: RefObject<HTMLFormElement | null>; onSubmit: (e: FormEvent<HTMLFormElement>) => void };
}) {
  const [notice, setNotice] = useState(takeFlash);
  const visible = tabs.filter((x) => !x.hidden);
  // The open tab is the address's #fragment, so a link or Back opens the same tab; choosing one replaces the address rather than adding to the history.
  const hash = useRouterState({ select: (r) => r.location.hash });
  const navigate = useNavigate();
  const [chosen, setChosen] = useState(() => decodeURIComponent(hash));
  useEffect(() => { setChosen(decodeURIComponent(hash)); }, [hash]);
  const active = visible.find((x) => x.id === chosen)?.id ?? visible[0]?.id;
  const tabList = useRef<HTMLDivElement>(null);
  const select = (id: string, focus = false) => {
    setChosen(id);
    void navigate({ to: ".", hash: id, replace: true, resetScroll: false, search: (old: Record<string, unknown>) => old } as never);
    if (focus) tabList.current?.querySelector<HTMLElement>(`#doctab-${CSS.escape(id)}`)?.focus();
  };
  const onTabKey = (e: React.KeyboardEvent) => {
    const i = visible.findIndex((x) => x.id === active);
    const to = e.key === "ArrowRight" ? i + 1 : e.key === "ArrowLeft" ? i - 1 : e.key === "Home" ? 0 : e.key === "End" ? visible.length - 1 : null;
    if (to === null) return;
    e.preventDefault();
    select(visible[(to + visible.length) % visible.length]!.id, true);
  };
  const tabbed = visible.length > 1;
  const parts = asides?.filter((s) => !s.hidden) ?? [];
  const panel = !!recordId || parts.length > 0;
  const statusbar = !!steps && steps.length > 1;
  const top = !!(subtitle || status || kpis?.length) && !form;

  // A form keeps every tab in the page (hidden ones too), so what is typed in one tab is saved with the others.
  const inside = <>
    {top && (
      <div className="sheet-top doc-top">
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
    )}
    {tabbed && (
      <div ref={tabList} className="doc-tabs" role="tablist" aria-label={typeof title === "string" ? title : tab} onKeyDown={onTabKey}>
        {visible.map((x) => (
          <button key={x.id} id={`doctab-${x.id}`} type="button" role="tab" aria-selected={active === x.id} aria-controls={`docpanel-${x.id}`}
            tabIndex={active === x.id ? 0 : -1} className={active === x.id ? "on" : ""} onClick={() => select(x.id)}>{x.title}</button>
        ))}
      </div>
    )}
    {(notice || messages) && (
      <div className="doc-messages">
        {notice && <MessageStrip tone={notice.tone} onClose={() => setNotice(null)}>{notice.text}</MessageStrip>}
        {messages}
      </div>
    )}
    {visible.map((x) => (
      <div key={x.id} id={`docpanel-${x.id}`} className="doc-panel" hidden={tabbed && x.id !== active}
        role={tabbed ? "tabpanel" : undefined} aria-labelledby={tabbed ? `doctab-${x.id}` : undefined}>
        {x.sections.filter((s) => !s.hidden).map((s) => <SectionView key={s.id} s={s} />)}
      </div>
    ))}
  </>;

  return (
    <DynamicPage title={title} tab={tab ?? (typeof title === "string" ? title : undefined)} breadcrumb={breadcrumb} bar={bar}>
      <div className="doc-form">
        {(actions || statusbar) && (
          <div className="sheet-bar">
            <div className="page-actions sheet-actions">{actions}</div>
            {statusbar && <LifeSteps steps={steps} statusbar />}
          </div>
        )}
        <div className={panel ? "sheet-layout with-aside" : "sheet-layout"}>
          <div className="doc-main">
            {form ? <form id={form.id} ref={form.ref} className="doc-sheet" onSubmit={form.onSubmit}>{inside}</form> : <div className="doc-sheet">{inside}</div>}
          </div>
          {panel && <Chatter id={recordId} asides={parts} />}
        </div>
      </div>
    </DynamicPage>
  );
}

/** A column of a child table: cell draws the row's field (an input when editable). In the row editor every column shows with its label. */
export type GridColumn<T> = {
  key: string; label: string; num?: boolean; required?: boolean;
  cell: (row: T, index: number) => ReactNode;
  /** Only in the row editor, not in the grid. */ editorOnly?: boolean;
};

/**
 * A child table in ERPNext's grid: a checkbox and the row number before each row, the fields, and a button opening the full row editor; under it
 * Add row, and Delete for the rows ticked. A footer value per column (a total) goes under its column.
 */
export function ChildTable<T>({ label, rows, columns, rowKey, onAdd, onRemove, onMove, readOnly, footer, empty }: {
  label: string; rows: T[]; columns: GridColumn<T>[]; rowKey?: (row: T, index: number) => string | number;
  onAdd?: () => void; onRemove?: (indices: number[]) => void; onMove?: (from: number, to: number) => void;
  readOnly?: boolean; footer?: Partial<Record<string, ReactNode>>; empty?: string;
}) {
  const { t } = useTranslation();
  const [picked, setPicked] = useState<Set<number>>(new Set());
  const [editing, setEditing] = useState<number | null>(null);
  useEffect(() => { setPicked(new Set()); }, [rows.length]);
  const shown = columns.filter((c) => !c.editorOnly);
  const editable = !readOnly;
  const all = rows.length > 0 && picked.size === rows.length;
  const toggle = (i: number) => setPicked((p) => { const n = new Set(p); if (n.has(i)) n.delete(i); else n.add(i); return n; });
  const lead = editable ? 2 : 1;
  const row = editing !== null ? rows[editing] : undefined;
  const move = (to: number) => { if (editing === null || !onMove || to < 0 || to >= rows.length) return; onMove(editing, to); setEditing(to); };

  return (
    <div className="child-table">
      <div className="table-scroll">
        <table className="table grid responsive" aria-label={label}>
          <thead>
            <tr>
              {editable && <th className="grid-check"><input type="checkbox" aria-label={t("erp.selectAll")} checked={all} disabled={!rows.length}
                onChange={() => setPicked(all ? new Set() : new Set(rows.map((_, i) => i)))} /></th>}
              <th className="grid-no">{t("erp.no")}</th>
              {shown.map((c) => <th key={c.key} className={c.num ? "num" : undefined}>{c.label}{c.required && editable && <span className="required" aria-hidden>*</span>}</th>)}
              {editable && <th className="grid-edit"><span className="sr-only">{t("erp.editRow")}</span></th>}
            </tr>
          </thead>
          <tbody>
            {rows.map((r, i) => (
              <tr key={rowKey?.(r, i) ?? i} className={picked.has(i) ? "picked" : undefined}>
                {editable && <td className="grid-check"><input type="checkbox" aria-label={t("erp.selectRow", { n: i + 1 })} checked={picked.has(i)} onChange={() => toggle(i)} /></td>}
                <td className="grid-no" data-label={t("erp.no")}>{i + 1}</td>
                {shown.map((c) => <td key={c.key} className={c.num ? "num" : undefined} data-label={c.label}>{c.cell(r, i)}</td>)}
                {editable && <td className="grid-edit"><button type="button" className="icon-button" aria-label={t("erp.editRowN", { n: i + 1 })} title={t("erp.editRow")}
                  onClick={() => setEditing(i)}><PencilLine className="icon" aria-hidden="true" focusable="false" /></button></td>}
              </tr>
            ))}
            {rows.length === 0 && <tr><td colSpan={lead + shown.length + (editable ? 1 : 0)} className="grid-empty">{empty ?? t("erp.noRows")}</td></tr>}
          </tbody>
          {footer && (
            <tfoot>
              <tr>
                <td colSpan={lead} />
                {shown.map((c) => <td key={c.key} className={c.num ? "num" : undefined} data-label={footer[c.key] !== undefined ? c.label : undefined}>{footer[c.key]}</td>)}
                {editable && <td />}
              </tr>
            </tfoot>
          )}
        </table>
      </div>
      {editable && (onAdd || onRemove) && (
        <div className="grid-buttons">
          {onRemove && picked.size > 0 && <button type="button" className="danger" onClick={() => { onRemove([...picked].sort((a, b) => a - b)); setPicked(new Set()); }}>
            {t("erp.deleteRows", { count: picked.size })}</button>}
          {onAdd && <button type="button" className="secondary" onClick={onAdd}>{t("erp.addRow")}</button>}
        </div>
      )}
      {editable && (
        <Dialog open={row !== undefined} live title={t("erp.editingRow", { n: (editing ?? 0) + 1, table: label })} onClose={() => setEditing(null)}
          footer={<>
            <button type="button" onClick={() => setEditing(null)}>{t("erp.done")}</button>
            {onMove && <>
              <button type="button" className="secondary" disabled={editing === 0} onClick={() => move((editing ?? 0) - 1)}><ArrowUp className="icon" aria-hidden="true" focusable="false" />{t("erp.moveUp")}</button>
              <button type="button" className="secondary" disabled={editing === rows.length - 1} onClick={() => move((editing ?? 0) + 1)}><ArrowDown className="icon" aria-hidden="true" focusable="false" />{t("erp.moveDown")}</button>
            </>}
            {onRemove && <button type="button" className="danger" onClick={() => { const i = editing!; setEditing(null); onRemove([i]); }}>{t("erp.deleteRow")}</button>}
          </>}>
          {row !== undefined && (
            <div className="grid-editor">
              {columns.map((c) => <div key={c.key} className="grid-editor-field"><span className="grid-editor-label">{c.label}{c.required && <span className="required" aria-hidden>*</span>}</span>
                <div className="grid-editor-value">{c.cell(row, editing!)}</div></div>)}
            </div>
          )}
        </Dialog>
      )}
    </div>
  );
}

/** The rows left once the ticked ones are deleted; with blank, an empty row stays when none is left (a form needs one line to type in). */
export function withoutRows<T>(rows: T[], gone: number[], blank?: () => T): T[] {
  const kept = rows.filter((_, i) => !gone.includes(i));
  return kept.length || !blank ? kept : [blank()];
}

/** The rows with one moved from one place to another (the row editor's Move up and Move down). */
export function movedRow<T>(rows: T[], from: number, to: number): T[] {
  const next = [...rows];
  const [row] = next.splice(from, 1);
  next.splice(to, 0, row!);
  return next;
}
