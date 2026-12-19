import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";

type Field = HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement;
const hostOf = (field: Element) => field.closest<HTMLElement>("[data-rule], label") ?? field.closest<HTMLElement>("td") ?? field.parentElement;
const nameOf = (field: Element) => {
  const label = field.closest("label");
  const own = Array.from(label?.childNodes ?? []).find((n) => (n.nodeType === Node.TEXT_NODE || (n as Element).tagName === "SPAN") && n.textContent?.trim() && !(n as Element).querySelector?.("input, select"));
  return (own?.textContent ?? field.getAttribute("aria-label") ?? field.parentElement?.querySelector("[aria-label]")?.getAttribute("aria-label") ?? "").trim();
};

/**
 * Says what a form still needs, on every page: pressing Save marks each field that is missing or wrong, names them in one message and goes to the first.
 * It takes the place of the browser's own bubbles, which show one field at a time in the browser's language. A form needs nothing for it but required,
 * min, max and pattern on its fields, and <FormRule> for what is not about one field. So a Save button need not be greyed out.
 */
export function FormCheck() {
  const { t, i18n } = useTranslation();
  const [message, setMessage] = useState<string | null>(null);
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    let batch: Field[] = [];
    const reason = (f: Field) => {
      const v = f.validity;
      if (v.valueMissing) return t("formCheck.missing");
      if (v.customError) return f.validationMessage;
      if (v.rangeUnderflow && f.getAttribute("type") !== "date") return t("formCheck.min", { min: f.getAttribute("min") });
      if (v.rangeOverflow && f.getAttribute("type") !== "date") return t("formCheck.max", { max: f.getAttribute("max") });
      return f.title || f.validationMessage || t("formCheck.wrong");
    };
    const report = () => {
      const fields = batch.filter((f) => f.isConnected);
      batch = [];
      if (!fields.length) return;
      for (const f of fields) { const host = hostOf(f); if (host) host.dataset.problem = reason(f); }
      const unique = (list: string[]) => [...new Set(list.filter(Boolean))];
      const rules = unique(fields.filter((f) => f.closest("[data-rule]")).map((f) => f.validationMessage));
      const names = unique(fields.filter((f) => !f.closest("[data-rule]")).map(nameOf));
      setMessage([names.length ? t("formCheck.fields", { fields: names.join(i18n.language === "am" ? "፣ " : ", ") }) : fields.length > rules.length ? t("formCheck.some") : "", ...rules].filter(Boolean).join(" "));
      const first = fields.find((f) => !f.closest("[data-rule]"));
      first?.focus();
      (hostOf(first ?? fields[0]!) ?? fields[0]!).scrollIntoView({ block: "center" });
    };
    const onInvalid = (e: Event) => {
      e.preventDefault();
      if (!batch.length) window.setTimeout(report);
      batch.push(e.target as Field);
    };
    const onFixed = (e: Event) => {
      const host = hostOf(e.target as Element);
      setMessage(null);
      // After the page has taken the change.
      if (host?.dataset.problem) window.setTimeout(() => { if (Array.from(host.querySelectorAll<Field>("input, select, textarea")).every((f) => f.validity.valid)) delete host.dataset.problem; });
    };
    document.addEventListener("invalid", onInvalid, true);
    document.addEventListener("input", onFixed, true);
    document.addEventListener("change", onFixed, true);
    return () => { document.removeEventListener("invalid", onInvalid, true); document.removeEventListener("input", onFixed, true); document.removeEventListener("change", onFixed, true); };
  }, [t, i18n.language]);
  useEffect(() => {
    if (!message) return;
    const timer = window.setTimeout(() => setMessage(null), 8_000);
    return () => window.clearTimeout(timer);
  }, [message]);
  useLayoutEffect(() => { if (message && box.current && !box.current.matches(":popover-open")) box.current.showPopover(); }); // over an open dialog too
  return message ? <div ref={box} popover="manual" className="form-message" role="alert" onClick={() => setMessage(null)}>{message}</div> : null;
}

/** Something a form needs that is not one field (a line with an amount, debit equal to credit): while ok is false the form does not go, and says why. */
export function FormRule({ ok, message }: { ok: boolean; message: string }) {
  const input = useRef<HTMLInputElement>(null);
  const host = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    input.current?.setCustomValidity(ok ? "" : message);
    if (ok && host.current) delete host.current.dataset.problem;
  }, [ok, message]);
  return <div ref={host} className="form-rule" data-rule><input ref={input} type="text" data-helper tabIndex={-1} aria-hidden="true" /></div>;
}
