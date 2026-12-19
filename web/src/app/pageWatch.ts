import { useEffect, useRef } from "react";

/** The page's own name: its heading without the view menu, or the shorter name the page gives for the browser tab (data-tab). */
export function pageTitle(main: HTMLElement): string {
  const h1 = main.querySelector<HTMLElement>("h1");
  if (!h1) return "";
  if (h1.dataset.tab) return h1.dataset.tab;
  const copy = h1.cloneNode(true) as HTMLElement;
  for (const extra of Array.from(copy.querySelectorAll(".view-menu, button"))) extra.remove();
  return (copy.textContent ?? "").replace(/\s+/g, " ").trim();
}

/** A row that opens something gets a place in the Tab order, unless it has a link of its own for that. */
function openable(main: HTMLElement) {
  for (const row of Array.from(main.querySelectorAll<HTMLTableRowElement>("tr.navigable:not([tabindex], [data-keys])"))) {
    if (row.querySelector("a.row-link")) continue;
    row.tabIndex = 0;
    row.dataset.keys = "";
  }
}

/** On a phone each line of a document being written is a card: its fields take their names from the column headings. */
function nameFields(main: HTMLElement) {
  for (const table of Array.from(main.querySelectorAll<HTMLTableElement>("table.edit-table"))) {
    const names = Array.from(table.tHead?.rows[0]?.cells ?? []).map((c) => (c.textContent ?? "").trim());
    for (const body of Array.from(table.tBodies)) for (const row of Array.from(body.rows)) {
      if (row.cells.length !== names.length) continue;
      Array.from(row.cells).forEach((c, i) => { if ((c.dataset.label ?? "") !== names[i]) c.dataset.label = names[i]; });
    }
  }
}

/** What the shell does for every page as it draws itself: rows that open by keyboard, names for the fields of document lines, and the page's title. */
export function usePageWatch(onTitle: (title: string) => void) {
  const tell = useRef(onTitle);
  tell.current = onTitle;
  useEffect(() => {
    const main = document.getElementById("main");
    if (!main) return;
    let frame = 0;
    const look = () => { frame = 0; openable(main); nameFields(main); tell.current(pageTitle(main)); };
    const observer = new MutationObserver(() => { frame ||= requestAnimationFrame(look); });
    observer.observe(main, { childList: true, subtree: true, characterData: true });
    look();
    const onKey = (e: KeyboardEvent) => {
      const row = e.target as HTMLElement;
      if (e.key !== "Enter" || !(row instanceof HTMLTableRowElement) || row.dataset.keys === undefined) return;
      e.preventDefault();
      row.click();
    };
    main.addEventListener("keydown", onKey);
    return () => { cancelAnimationFrame(frame); observer.disconnect(); main.removeEventListener("keydown", onKey); };
  }, []);
}
