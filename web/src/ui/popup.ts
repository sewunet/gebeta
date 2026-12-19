import { useEffect, useLayoutEffect, type RefObject } from "react";

/**
 * Shows an element with popover="manual" under its field (over it when there is no room): in the browser's top layer, so neither a dialog nor a
 * scrolling table cuts it off. It follows the field when the page scrolls.
 */
export function usePopup(open: boolean, field: RefObject<HTMLElement | null>, popup: RefObject<HTMLElement | null>, width: "field" | "own") {
  useLayoutEffect(() => {
    const box = popup.current;
    if (!open || !box || !field.current) return;
    const place = () => {
      const at = field.current?.getBoundingClientRect();
      if (!at) return;
      if (width === "field") box.style.width = `${Math.min(Math.max(at.width, 280), window.innerWidth - 16)}px`;
      const below = window.innerHeight - at.bottom, above = at.top;
      const up = below < Math.min(box.scrollHeight, 320) + 12 && above > below;
      box.style.maxHeight = `${Math.max(140, Math.min(360, (up ? above : below) - 12))}px`;
      box.style.left = `${Math.max(8, Math.min(at.left, window.innerWidth - box.offsetWidth - 8))}px`;
      box.style.top = up ? "auto" : `${at.bottom + 4}px`;
      box.style.bottom = up ? `${window.innerHeight - at.top + 4}px` : "auto";
    };
    if (!box.matches(":popover-open")) box.showPopover();
    place();
    window.addEventListener("scroll", place, true);
    window.addEventListener("resize", place);
    return () => { window.removeEventListener("scroll", place, true); window.removeEventListener("resize", place); };
  });
}

/** Runs after the form around the field was emptied (form.reset()), which React does not report. */
export function useFormReset(field: RefObject<HTMLInputElement | HTMLSelectElement | null>, then: () => void) {
  useEffect(() => {
    const onReset = (e: Event) => { if (field.current && e.target === field.current.form) window.setTimeout(then); };
    document.addEventListener("reset", onReset);
    return () => document.removeEventListener("reset", onReset);
  });
}
