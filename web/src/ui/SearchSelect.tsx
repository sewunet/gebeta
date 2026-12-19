import { useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type SelectHTMLAttributes } from "react";
import { ChevronDown, Plus } from "lucide-react";
import { useTranslation } from "react-i18next";
import { matching, type Choice } from "../lib/match";
import { setControl } from "./useListAddress";
import { useFormReset, usePopup } from "./popup";

const SHOWN = 60;

/**
 * A select to type in, for long lists (customers, items, employees, accounts). Used exactly like <select>, with the same <option>s, name, value and
 * onChange: the select itself stays in the form, out of sight, and holds the value; what is typed only finds an option. data-search on an option holds
 * other words it is found by (a TIN). With create, the list ends in a way to add what is not there yet.
 */
export function SearchSelect({ create, className, style, children, onChange, "aria-label": label, disabled, autoFocus, ...rest }: SelectHTMLAttributes<HTMLSelectElement> & {
  create?: { label: string; onCreate: (typed: string) => void };
}) {
  const { t } = useTranslation();
  const id = useId();
  const select = useRef<HTMLSelectElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const list = useRef<HTMLDivElement>(null);
  const [chosen, setChosen] = useState("");
  const [typed, setTyped] = useState<string | null>(null); // null: not typing, the field shows what is chosen
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(0);
  const sync = () => setChosen((select.current?.selectedOptions[0]?.text ?? "").replace(/^—$/, ""));
  useLayoutEffect(sync); // the page may have set another value, or the options arrived
  useFormReset(select, sync);
  usePopup(open, input, list, "field");

  const all: Choice[] = open ? Array.from(select.current?.options ?? []).filter((o) => !o.disabled && !(o.value === "" && o.text === "—"))
    .map((o) => ({ value: o.value, text: o.text, search: o.dataset.search })) : [];
  const found = matching(all, typed ?? "");
  const shown = found.slice(0, SHOWN);
  const last = shown.length - 1 + (create ? 1 : 0);

  const show = () => {
    if (disabled || open) return;
    const at = Array.from(select.current?.options ?? []).filter((o) => !o.disabled && !(o.value === "" && o.text === "—")).findIndex((o) => o.selected);
    setActive(Math.max(0, Math.min(at, SHOWN - 1)));
    setOpen(true);
  };
  const close = () => { setOpen(false); setTyped(null); };
  const choose = (value: string) => { if (select.current) setControl(select.current, value); sync(); close(); };
  const pick = (i: number) => {
    if (i < shown.length) choose(shown[i]!.value);
    else if (create) { const words = typed ?? ""; close(); create.onCreate(words.trim()); }
  };
  const leave = () => {
    if (typed !== null) {
      const empty = Array.from(select.current?.options ?? []).find((o) => o.value === "" && !o.disabled);
      if (typed.trim() === "" && empty) choose("");
      else if (typed.trim() && found.length === 1) choose(found[0]!.value);
    }
    close();
  };
  const onKey = (e: KeyboardEvent) => {
    if (e.key === "ArrowDown" || e.key === "ArrowUp") {
      e.preventDefault();
      if (!open) { show(); return; }
      setActive((a) => (e.key === "ArrowDown" ? (a >= last ? 0 : a + 1) : a <= 0 ? last : a - 1));
    } else if (e.key === "Enter" && open) {
      e.preventDefault(); // chooses; it does not send the form
      if (last >= 0) pick(Math.min(active, last));
    } else if (e.key === "Tab" && open && typed?.trim() && shown.length) {
      choose(shown[Math.min(active, shown.length - 1)]!.value);
    } else if (e.key === "Escape" && open) {
      e.preventDefault(); // closes the list, not the dialog around it
      e.stopPropagation();
      close();
    }
  };
  useLayoutEffect(() => { if (open) list.current?.querySelector('[aria-selected="true"]')?.scrollIntoView({ block: "nearest" }); }, [open, active]);

  return (
    <span className={`combo ${className ?? ""}`} style={style}>
      <input ref={input} type="text" data-helper role="combobox" aria-expanded={open} aria-controls={id} aria-autocomplete="list" autoComplete="off" spellCheck={false}
        aria-activedescendant={open && last >= 0 ? `${id}-${Math.min(active, last)}` : undefined} aria-label={label} aria-required={rest.required} disabled={disabled} autoFocus={autoFocus}
        placeholder={t("pick.search")} value={typed ?? chosen} title={chosen || undefined}
        onFocus={(e) => e.target.select()} onClick={show} onBlur={leave} onKeyDown={onKey}
        onChange={(e) => { setTyped(e.target.value); setActive(0); setOpen(true); }} />
      <ChevronDown className="icon" aria-hidden="true" focusable="false" />
      <select {...rest} ref={select} disabled={disabled} tabIndex={-1} aria-hidden="true" onFocus={() => input.current?.focus()} onChange={(e) => { onChange?.(e); sync(); }}>{children}</select>
      {open && (
        <div ref={list} popover="manual" className="combo-list" id={id} role="listbox" aria-label={label ?? t("pick.choices")} onMouseDown={(e) => e.preventDefault()} onClick={(e) => e.preventDefault()}>
          {shown.map((c, i) => (
            <div key={c.value} id={`${id}-${i}`} role="option" aria-selected={i === active} className="combo-option" onMouseMove={() => setActive(i)} onClick={() => pick(i)}>
              {c.text}{c.search && !c.text.includes(c.search) && <span className="muted small"> {c.search}</span>}
            </div>
          ))}
          {found.length === 0 && <div className="combo-note">{t("pick.none")}</div>}
          {found.length > SHOWN && <div className="combo-note">{t("pick.more", { count: found.length - SHOWN })}</div>}
          {create && (
            <div id={`${id}-${shown.length}`} role="option" aria-selected={active >= shown.length} className="combo-option combo-create" onMouseMove={() => setActive(shown.length)} onClick={() => pick(shown.length)}>
              <Plus className="icon" aria-hidden="true" focusable="false" />{create.label}
            </div>
          )}
        </div>
      )}
    </span>
  );
}
