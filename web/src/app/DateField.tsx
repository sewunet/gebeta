import { useId, useLayoutEffect, useRef, useState, type InputHTMLAttributes, type KeyboardEvent } from "react";
import { CalendarDays, ChevronLeft, ChevronRight } from "lucide-react";
import { useTranslation } from "react-i18next";
import { MONTHS_AM, MONTHS_EN, formatDate, formatEthiopian, fromEthiopian, toEthiopian, todayIso } from "../lib/ethiopian";
import { daysInMonth, parseEthiopian } from "../lib/parseEthiopian";
import { useFormReset, usePopup } from "../ui/popup";
import { setControl } from "../ui/useListAddress";
import { useSession } from "./context";

const DAY = 86_400_000;
const plus = (iso: string, days: number) => new Date(Date.parse(iso) + days * DAY).toISOString().slice(0, 10);
const WEEK = { en: ["Mo", "Tu", "We", "Th", "Fr", "Sa", "Su"], am: ["ሰኞ", "ማክ", "ረቡ", "ሐሙ", "ዓር", "ቅዳ", "እሑ"] };

/**
 * A date, used exactly like <input type="date">. For people who chose the Ethiopian calendar (or both) it is typed and picked in that calendar; the date
 * input itself stays in the form, out of sight, and holds the Gregorian date as before, so a page sees no difference. For the others it is that input.
 */
export function DateField({ className, style, "aria-label": label, onChange, ...rest }: Omit<InputHTMLAttributes<HTMLInputElement>, "type">) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const am = i18n.language === "am";
  const ethiopian = me.calendar !== "Gregorian";
  const id = useId();
  const native = useRef<HTMLInputElement>(null);
  const text = useRef<HTMLInputElement>(null);
  const box = useRef<HTMLDivElement>(null);
  const [iso, setIso] = useState("");
  const [typed, setTyped] = useState<string | null>(null);
  const [open, setOpen] = useState(false);
  const [day, setDay] = useState(todayIso()); // the day the calendar is at
  const sync = () => setIso(native.current?.value ?? "");
  useLayoutEffect(sync);
  useFormReset(native, () => { setTyped(null); text.current?.setCustomValidity(""); sync(); });
  usePopup(open, text, box, "own");

  if (!ethiopian) return <input type="date" className={className} style={style} aria-label={label} onChange={onChange} {...rest} />;

  const min = rest.min ? String(rest.min) : "", max = rest.max ? String(rest.max) : "";
  const allowed = (d: string) => (!min || d >= min) && (!max || d <= max);
  const locked = !!rest.disabled || !!rest.readOnly;
  const set = (value: string) => { if (native.current) setControl(native.current, value); setTyped(null); text.current?.setCustomValidity(""); sync(); };
  const show = () => { if (!locked && !open) { setDay(iso || (allowed(todayIso()) ? todayIso() : min || max || todayIso())); setOpen(true); } };
  const readTyped = () => {
    if (typed === null) return;
    if (!typed.trim()) { set(""); return; }
    const parsed = parseEthiopian(typed, todayIso());
    if (parsed) set(parsed);
    else text.current?.setCustomValidity(t("dates.notADate"));
  };
  const focusDay = () => window.setTimeout(() => box.current?.querySelector<HTMLElement>('[tabindex="0"].date-day')?.focus());
  const go = (d: string) => { setDay(d); focusDay(); };
  const pick = (d: string) => { set(d); setOpen(false); text.current?.focus(); };

  const e = toEthiopian(day);
  const month = (by: number) => {
    const at = e.year * 13 + (e.month - 1) + by;
    const y = Math.floor(at / 13), m = (at % 13) + 1;
    setDay(fromEthiopian(y, m, Math.min(e.day, daysInMonth(y, m))));
  };
  const to = (y: number, m: number) => setDay(fromEthiopian(y, m, Math.min(e.day, daysInMonth(y, m))));
  const first = fromEthiopian(e.year, e.month, 1);
  const blank = (new Date(`${first}T00:00:00Z`).getUTCDay() + 6) % 7;
  const onText = (k: KeyboardEvent) => {
    if (k.key === "ArrowDown") { k.preventDefault(); show(); focusDay(); }
    if (k.key === "Escape" && open) { k.preventDefault(); k.stopPropagation(); setOpen(false); }
    if (k.key === "Enter" || k.key === "Tab") { readTyped(); setOpen(false); }
  };
  const onBox = (k: KeyboardEvent) => {
    if (k.key === "Escape") { k.preventDefault(); k.stopPropagation(); setOpen(false); text.current?.focus(); return; }
    if (!(k.target as HTMLElement).classList.contains("date-day")) return;
    const by = ({ ArrowLeft: -1, ArrowRight: 1, ArrowUp: -7, ArrowDown: 7, PageUp: -30, PageDown: 30 } as Record<string, number>)[k.key];
    if (by) { k.preventDefault(); go(plus(day, by)); }
  };

  return (
    <span className={`date-field ${className ?? ""}`} style={style} onBlur={(b) => { if (!b.currentTarget.contains(b.relatedTarget as Node | null)) { readTyped(); setOpen(false); } }}>
      <input ref={text} type="text" data-helper autoComplete="off" inputMode="text" aria-label={label} aria-haspopup="dialog" aria-expanded={open} aria-controls={id} aria-required={rest.required}
        disabled={rest.disabled} readOnly={rest.readOnly} autoFocus={rest.autoFocus} placeholder={t("dates.placeholder")} title={iso ? formatDate(iso, "Gregorian", am) : undefined}
        value={typed ?? (iso ? formatEthiopian(iso, am) : "")} onFocus={(f) => f.target.select()} onClick={show} onKeyDown={onText}
        onChange={(c) => { setTyped(c.target.value); c.target.setCustomValidity(""); const d = parseEthiopian(c.target.value, todayIso()); if (d) setDay(d); }} />
      <CalendarDays className="icon" aria-hidden="true" focusable="false" />
      <input type="date" {...rest} autoFocus={false} ref={native} tabIndex={-1} aria-hidden="true" onFocus={() => text.current?.focus()} onChange={(c) => { onChange?.(c); sync(); }} />
      {open && (
        <div ref={box} popover="manual" className="date-popup" id={id} role="dialog" aria-label={t("dates.choose")} onKeyDown={onBox} onClick={(c) => { if (!(c.target as HTMLElement).closest("select")) c.preventDefault(); /* or the label around it would open it again */ }}>
          <div className="date-head">
            <button type="button" className="secondary icon-button" aria-label={t("dates.previous")} onClick={() => month(-1)}><ChevronLeft className="icon" aria-hidden="true" /></button>
            <select data-helper aria-label={t("common.month")} value={e.month} onChange={(c) => to(e.year, Number(c.target.value))}>
              {(am ? MONTHS_AM : MONTHS_EN).map((m, i) => <option key={m} value={i + 1}>{m}</option>)}</select>
            <select data-helper aria-label={t("dates.year")} value={e.year} onChange={(c) => to(Number(c.target.value), e.month)}>
              {Array.from({ length: 121 }, (_, i) => toEthiopian(todayIso()).year + 20 - i).concat(e.year).filter((y, i, a) => a.indexOf(y) === i).map((y) => <option key={y} value={y}>{y}</option>)}</select>
            <button type="button" className="secondary icon-button" aria-label={t("dates.next")} onClick={() => month(1)}><ChevronRight className="icon" aria-hidden="true" /></button>
          </div>
          <div className="date-grid">
            {WEEK[am ? "am" : "en"].map((w) => <span key={w} className="date-week">{w}</span>)}
            {Array.from({ length: blank }, (_, i) => <span key={`b${i}`} />)}
            {Array.from({ length: daysInMonth(e.year, e.month) }, (_, i) => plus(first, i)).map((d, i) => (
              <button type="button" key={d} className={`date-day ${d === iso ? "chosen" : ""} ${d === todayIso() ? "today" : ""}`} tabIndex={d === day ? 0 : -1} disabled={!allowed(d)}
                aria-label={`${formatEthiopian(d, am)} (${formatDate(d, "Gregorian", am)})`} aria-pressed={d === iso} onClick={() => pick(d)}>{i + 1}</button>
            ))}
          </div>
          <div className="date-foot">
            <span className="muted small">{formatDate(day, "Gregorian", am)}</span>
            {!rest.required && iso && <button type="button" className="link-button" onClick={() => pick("")}>{t("dates.clear")}</button>}
            {allowed(todayIso()) && <button type="button" className="link-button" onClick={() => pick(todayIso())}>{t("dates.today")}</button>}
          </div>
        </div>
      )}
    </span>
  );
}
