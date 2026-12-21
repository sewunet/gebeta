import { useEffect, useRef } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useBlocker } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { confirmAction } from "../ui/fiori";

/** A form still on screen: not one whose edit was cancelled, or whose dialog was closed. */
const live = (form: HTMLFormElement) => form.isConnected && (form.closest("dialog")?.open ?? true);

/**
 * Asks before typed work is lost, on every page: leaving a form that was changed and not saved, by a link, Back, or closing the tab. It watches the
 * page's forms, so a form needs nothing of its own. Saving (the form sent, or a button in its footer) lets the page go on, unless the save failed.
 * Filters and forms marked data-unsaved="ignore" (a calculator) are not work to lose.
 */
export function UnsavedGuard() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const changed = useRef(new Set<HTMLFormElement>());
  const saving = useRef<HTMLFormElement[]>([]); // the forms that save was for: a customer added from an invoice does not save the invoice
  const savingSince = useRef(0); // when the viewer pressed save; 0: not since the last change

  const saves = () => (savingSince.current ? queryClient.getMutationCache().getAll().filter((m) => m.state.submittedAt >= savingSince.current) : []);
  const unsaved = () => {
    for (const form of changed.current) if (!live(form)) changed.current.delete(form);
    if (changed.current.size === 0) return false;
    if ([...changed.current].some((form) => !saving.current.includes(form))) return true;
    const last = saves().sort((a, b) => b.state.submittedAt - a.state.submittedAt)[0];
    return !last || last.state.status === "error";
  };

  useEffect(() => {
    const onChange = (e: Event) => {
      const field = e.target as HTMLElement;
      const form = field.closest?.("form");
      if (!form || form.dataset.unsaved === "ignore" || field.closest(".page-header") || field.matches('[type="search"], [data-helper]')) return;
      changed.current.add(form);
      if (!saves().some((m) => m.state.status === "pending")) savingSince.current = 0;
    };
    const onSave = (e: Event) => {
      const footer = e.type === "click" && (e.target as HTMLElement).closest?.(".footer-bar button, dialog:not([role=alertdialog]) footer button");
      if (e.type !== "submit" && !footer) return;
      const dialog = (e.target as HTMLElement).closest?.("dialog");
      saving.current = e.type === "submit" ? [e.target as HTMLFormElement] : Array.from((dialog ?? document).querySelectorAll("form")).filter((form) => dialog || !form.closest("dialog"));
      savingSince.current = Date.now();
    };
    document.addEventListener("input", onChange, true);
    document.addEventListener("change", onChange, true);
    document.addEventListener("submit", onSave, true);
    document.addEventListener("click", onSave, true);
    const stop = queryClient.getMutationCache().subscribe((event) => {
      if (event.type === "updated" && event.action.type === "success" && savingSince.current && event.mutation.state.submittedAt >= savingSince.current) for (const form of saving.current) changed.current.delete(form);
    });
    return () => {
      document.removeEventListener("input", onChange, true); document.removeEventListener("change", onChange, true);
      document.removeEventListener("submit", onSave, true); document.removeEventListener("click", onSave, true);
      stop();
    };
  }, [queryClient]); // eslint-disable-line react-hooks/exhaustive-deps

  useBlocker({
    enableBeforeUnload: unsaved,
    shouldBlockFn: async ({ current, next }) => {
      if (current.pathname === next.pathname || !unsaved()) return false;
      const leave = await confirmAction(t("ui.leaveUnsaved"), t("ui.leave"), t("ui.stay"));
      if (leave) changed.current.clear();
      return !leave;
    },
  });
  return null;
}
