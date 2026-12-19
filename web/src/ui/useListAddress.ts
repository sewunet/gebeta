import { useEffect, useRef, type RefObject } from "react";
import { LIST_PARAM, decodeList, encodeList, fits, type ListAddress } from "../lib/listAddress";

type Control = HTMLInputElement | HTMLSelectElement;

export const readListAddress = (): ListAddress | null => {
  const text = typeof window === "undefined" ? null : new URLSearchParams(window.location.search).get(LIST_PARAM);
  return text ? decodeList(text) : null;
};

/** Sets a control the page renders (a React-controlled input or select) as if the user had changed it. */
export function setControl(control: Control, value: string) {
  if (control instanceof HTMLInputElement && control.type === "checkbox") {
    if ((value === "1" || value === "0") && control.checked !== (value === "1")) control.click();
    return;
  }
  if (control.value === value) return;
  const proto = control instanceof HTMLSelectElement ? HTMLSelectElement.prototype : HTMLInputElement.prototype;
  Object.getOwnPropertyDescriptor(proto, "value")?.set?.call(control, value);
  control.dispatchEvent(new Event(control instanceof HTMLSelectElement ? "change" : "input", { bubbles: true }));
}

/** The filters in a page header, in their order. Not a form's own fields: those are entered, not filtered by; nor the typing part of a field (data-helper). */
const controlsOf = (head: HTMLElement | null) =>
  Array.from(head?.querySelectorAll<Control>(".page-header-content select, .page-header-content input:not([type=radio], [type=file])") ?? []).filter((c) => !c.closest("form") && !("helper" in c.dataset));
const valueOf = (c: Control) => (c instanceof HTMLInputElement && c.type === "checkbox" ? (c.checked ? "1" : "0") : c.value);
/** The page's tabs, unless the page keeps them in the address itself (data-address="own"). */
const tabsOf = (head: HTMLElement | null) => Array.from(head?.querySelectorAll<HTMLButtonElement>('.segmented[role="tablist"]:not([data-address="own"]) > button') ?? []);
const tabOf = (head: HTMLElement | null) => tabsOf(head).findIndex((b) => b.classList.contains("on"));
const accepts = (c: Control, value: string) =>
  c instanceof HTMLSelectElement ? Array.from(c.options).some((o) => o.value === value && !o.disabled) : fits(c.type, value);

/** The parts a list report adds: its search, sorting, page and view. */
export type ListExtras = { value: Omit<ListAddress, "filters" | "tab">; restore: (a: ListAddress) => void };

/**
 * Keeps a page's filters in its address (lib/listAddress) and brings them back from it: on opening the page, and when Back changes the address under it.
 * The address is written only after the viewer changed something, in place of the current one, so Back still leaves the page. A filter whose choices are
 * still loading gets its value when they arrive.
 */
export function useListAddress(head: RefObject<HTMLElement | null>, extras?: ListExtras) {
  const path = useRef(typeof window === "undefined" ? "" : window.location.pathname);
  const seen = useRef<string | null | undefined>(undefined); // the list in the address, as this page last read or wrote it
  const standard = useRef<{ filters: Record<number, string>; tab: number }>({ filters: {}, tab: -1 });
  const pending = useRef<Record<number, string>>({});
  const touched = useRef(false);
  const restoring = useRef(false);
  const openedWith = useRef(extras && JSON.stringify(extras.value));

  useEffect(() => {
    const element = head.current;
    if (!element) return;
    const onChange = (e: Event) => {
      if (restoring.current || !controlsOf(element).includes(e.target as Control)) return;
      touched.current = true;
      pending.current = {}; // the viewer took over
    };
    const onClick = (e: Event) => { if (!restoring.current && tabsOf(element).some((b) => b.contains(e.target as Node))) touched.current = true; };
    element.addEventListener("input", onChange, true);
    element.addEventListener("change", onChange, true);
    element.addEventListener("click", onClick, true);
    return () => { element.removeEventListener("input", onChange, true); element.removeEventListener("change", onChange, true); element.removeEventListener("click", onClick, true); };
  }, [head]);

  useEffect(() => {
    if (window.location.pathname !== path.current) return; // already leaving: the address is the next page's
    const address = new URL(window.location.href);
    const now = address.searchParams.get(LIST_PARAM);
    const controls = controlsOf(head.current);
    const act = (change: () => void) => { restoring.current = true; try { change(); } finally { restoring.current = false; } };
    const first = seen.current === undefined;

    if (!touched.current) {
      // The page's own first values, until the viewer changes one (some arrive with the data).
      controls.forEach((c, i) => { if (first || (pending.current[i] === undefined && !(now && decodeList(now).filters[i] !== undefined))) standard.current.filters[i] = valueOf(c); });
      if (first) standard.current.tab = tabOf(head.current);
    }
    if (now !== seen.current) {
      seen.current = now;
      if (now) {
        const a = decodeList(now);
        // On Back, filters the address does not mention go to the page's own values.
        pending.current = first ? a.filters : { ...standard.current.filters, ...a.filters };
        const tab = a.tab ?? (first ? undefined : standard.current.tab);
        if (tab !== undefined && tab !== tabOf(head.current)) act(() => tabsOf(head.current)[tab]?.click());
        if (!first) extras?.restore(a);
      }
    }
    for (const [place, value] of Object.entries(pending.current)) {
      const control = controlsOf(head.current)[Number(place)];
      if (!control || !accepts(control, value)) continue;
      delete pending.current[Number(place)];
      act(() => setControl(control, value));
    }
  });

  // After the page has drawn the change: writes it into the address.
  useEffect(() => {
    if (window.location.pathname !== path.current) return;
    if (extras && JSON.stringify(extras.value) !== openedWith.current) touched.current = true;
    if (!touched.current) return;
    const filters = { ...pending.current };
    controlsOf(head.current).forEach((c, i) => { if (filters[i] === undefined && valueOf(c) !== standard.current.filters[i]) filters[i] = valueOf(c); });
    const tab = tabOf(head.current);
    const next = encodeList({ ...extras?.value, filters, ...(tab >= 0 && tab !== standard.current.tab ? { tab } : {}) });
    const address = new URL(window.location.href);
    if (next === address.searchParams.get(LIST_PARAM)) return;
    if (next === null) address.searchParams.delete(LIST_PARAM); else address.searchParams.set(LIST_PARAM, next);
    seen.current = next;
    try { window.history.replaceState(window.history.state, "", address); } catch { /* too many changes in a short time (Safari): the next one writes it */ }
  });
}
