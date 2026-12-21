import { useEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { Building2, FileText, Mail, LayoutGrid, Package, Search, X } from "lucide-react";
import { api } from "../lib/api";
import { useItems, useParties } from "../lib/queries";
import { can } from "../lib/types";
import type { AppEntry } from "./apps";
import { useSession } from "./context";
import { recordPath } from "./recordPages";

type Result = { key: string; section: string; label: string; hint?: string; icon: ReactNode; go: () => void };
type FoundLetter = { id: string; kind: "Incoming" | "Letter" | "Memo"; number?: string | null; party: string; subject: string };
type FoundDocument = { type: string; id: string; number: string; date?: string; status?: string };

/** Looks like a document number (SINV-2019-00012, PO-2019-00003): letters, a dash, and digits. */
const looksLikeNumber = (q: string) => /^[A-Za-z]{1,6}-[\w-]*\d/.test(q.trim());

/**
 * The shell's search (⌘K / Ctrl+K): screens by name (the way a transaction code opens one), a document by its number (any module that knows it, for a
 * user who may read it), letters by number, sender, addressee or words in them, items by code or name, and customers and suppliers by name or TIN. Arrow keys move, Enter opens, Escape closes.
 */
export function CommandPalette({ open, onClose, apps }: { open: boolean; onClose: () => void; apps: AppEntry[] }) {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [query, setQuery] = useState("");
  const [active, setActive] = useState(0);
  const input = useRef<HTMLInputElement>(null);
  const items = useItems();
  const parties = useParties();
  const q = query.trim().toLowerCase();
  const number = looksLikeNumber(query) ? query.trim().toUpperCase() : "";
  const found = useQuery({
    queryKey: ["find-document", company?.id, number],
    queryFn: () => api<FoundDocument>(`/api/documents/find?companyId=${company!.id}&number=${encodeURIComponent(number)}`),
    enabled: open && !!company && number.length >= 4,
    retry: false,
  });

  // Letters are looked for on the server, once the typing pauses.
  const [settled, setSettled] = useState("");
  useEffect(() => {
    const timer = setTimeout(() => setSettled(query.trim()), 250);
    return () => clearTimeout(timer);
  }, [query]);
  const searchesLetters = open && !!company && can(me, "documents.letters.work") && query.trim().length >= 2;
  const letters = useQuery({
    queryKey: ["find-letters", company?.id, settled],
    queryFn: () => api<FoundLetter[]>(`/api/letters/find?companyId=${company!.id}&text=${encodeURIComponent(settled)}`),
    enabled: searchesLetters && settled.length >= 2,
    retry: false,
  });
  const searching = (!!number && found.isFetching) || (searchesLetters && (settled !== query.trim() || letters.isFetching));

  useEffect(() => {
    if (open) { setQuery(""); setActive(0); setTimeout(() => input.current?.focus(), 0); }
  }, [open]);

  const results = useMemo<Result[]>(() => {
    const go = (to: string) => () => { onClose(); void navigate({ to }); };
    const list: Result[] = [];
    if (found.data) {
      const path = recordPath(found.data.type, found.data.id);
      if (path) list.push({ key: `doc-${found.data.id}`, section: t("search.documents"), label: found.data.number, hint: found.data.status, icon: <FileText className="icon" size={18} aria-hidden />, go: go(path) });
    }
    const screens = apps.filter((a) => !q || t(a.title).toLowerCase().includes(q) || t(`nav.${a.group}`).toLowerCase().includes(q)).slice(0, q ? 8 : 6);
    list.push(...screens.map((a) => ({ key: `app-${a.id}`, section: t("search.screens"), label: t(a.title), hint: t(`nav.${a.group}`), icon: <LayoutGrid className="icon" size={18} aria-hidden />, go: go(a.path) })));
    if (q.length >= 2) {
      if (searchesLetters && settled === query.trim()) {
        list.push(...(letters.data ?? []).slice(0, 8).map((l) => ({ key: `letter-${l.id}`, section: t("search.letters"), label: `${l.number ?? t("letters.noNumber")} · ${l.subject}`, hint: l.party,
          icon: <Mail className="icon" size={18} aria-hidden />, go: go(`/letters/${l.kind === "Incoming" ? "incoming" : "outgoing"}/${l.id}`) })));
      }
      if (can(me, "core.items.read")) {
        list.push(...(items.data ?? []).filter((i) => i.code.toLowerCase().includes(q) || i.name.toLowerCase().includes(q)).slice(0, 5)
          .map((i) => ({ key: `item-${i.id}`, section: t("search.items"), label: `${i.code} · ${i.name}`, hint: i.uom, icon: <Package className="icon" size={18} aria-hidden />, go: go(`/items/${i.id}`) })));
      }
      if (can(me, "core.parties.read")) {
        list.push(...(parties.data ?? []).filter((p) => p.name.toLowerCase().includes(q) || (p.tin ?? "").includes(q)).slice(0, 5)
          .map((p) => ({ key: `party-${p.id}`, section: t("search.parties"), label: p.name, hint: p.tin ? `TIN ${p.tin}` : t(`inv.partyType.${p.type}`),
            icon: <Building2 className="icon" size={18} aria-hidden />, go: go(`/accounting/parties/${p.id}`) })));
      }
    }
    return list;
  }, [apps, q, query, settled, searchesLetters, letters.data, found.data, items.data, parties.data, me, t, navigate, onClose]);

  useEffect(() => { setActive(0); }, [query]);
  if (!open) return null;

  const onKey = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === "ArrowDown") { e.preventDefault(); setActive((a) => Math.min(a + 1, results.length - 1)); }
    else if (e.key === "ArrowUp") { e.preventDefault(); setActive((a) => Math.max(a - 1, 0)); }
    else if (e.key === "Enter") { e.preventDefault(); results[active]?.go(); }
    else if (e.key === "Escape") { e.preventDefault(); onClose(); }
  };
  let lastSection = "";

  return (
    <div className="palette-backdrop" onMouseDown={(e) => { if (e.target === e.currentTarget) onClose(); }}>
      <div className="palette" role="dialog" aria-modal="true" aria-label={t("search.title")}>
        <div className="palette-input">
          <Search size={18} aria-hidden />
          <input ref={input} value={query} onChange={(e) => setQuery(e.target.value)} onKeyDown={onKey} placeholder={t("search.placeholder")}
            role="combobox" aria-expanded="true" aria-controls="palette-results" aria-activedescendant={results[active] ? `palette-${results[active].key}` : undefined}
            aria-autocomplete="list" />
          <button type="button" className="palette-close" onClick={onClose} aria-label={t("common.close")} title={t("common.close")}>
            <kbd>Esc</kbd><X size={18} aria-hidden />
          </button>
        </div>
        <ul className="palette-list" id="palette-results" role="listbox">
          {results.map((r, i) => {
            const header = r.section !== lastSection ? <li key={`h-${r.section}`} className="palette-section" role="presentation">{r.section}</li> : null;
            lastSection = r.section;
            return [header,
              <li key={r.key} id={`palette-${r.key}`} role="option" aria-selected={i === active} className="palette-item"
                onMouseEnter={() => setActive(i)} onMouseDown={(e) => { e.preventDefault(); r.go(); }}>
                {r.icon}<span>{r.label}</span>{r.hint && <span className="hint">{r.hint}</span>}
              </li>];
          })}
          {results.length === 0 && <li className="palette-empty">{searching ? t("common.loading") : t("search.nothing")}</li>}
        </ul>
        <div className="palette-foot"><span><kbd>↑</kbd> <kbd>↓</kbd> {t("search.move")}</span><span><kbd>↵</kbd> {t("search.open")}</span><span>{t("search.numberHint")}</span></div>
      </div>
    </div>
  );
}
