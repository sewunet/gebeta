/**
 * What a list or report remembers in the page address (?list=…), so Back, a reload and a copied link bring it back: the filters that differ from the
 * page's own first values (by their place in the filter bar, so a link works in either language), the tab, the search, the sorting, the page and the view.
 */
export type ListAddress = { filters: Record<number, string>; tab?: number; query?: string; sort?: { column: number; descending: boolean }; page?: number; view?: string };

export const LIST_PARAM = "list";

const whole = (text: string | null) => (text && /^\d{1,4}$/.test(text) ? Number(text) : undefined);

/** As one short text; null when there is nothing to remember. */
export function encodeList(a: ListAddress): string | null {
  const p = new URLSearchParams();
  for (const [place, value] of Object.entries(a.filters)) p.set(`f${place}`, value);
  if (a.tab !== undefined) p.set("tab", String(a.tab));
  if (a.query?.trim()) p.set("q", a.query);
  if (a.sort) p.set("sort", `${a.sort.column}${a.sort.descending ? "d" : "a"}`);
  if (a.page) p.set("page", String(a.page + 1));
  if (a.view !== undefined) p.set("view", a.view);
  return p.size ? p.toString() : null;
}

/** What encodeList wrote; anything it would not have written is left out (people can edit an address). */
export function decodeList(text: string): ListAddress {
  const p = new URLSearchParams(text);
  const a: ListAddress = { filters: {} };
  for (const [key, value] of p) if (/^f\d{1,2}$/.test(key)) a.filters[Number(key.slice(1))] = value;
  const tab = whole(p.get("tab")), page = whole(p.get("page")), sort = /^(\d{1,3})([ad])$/.exec(p.get("sort") ?? "");
  if (tab !== undefined) a.tab = tab;
  if (p.get("q")) a.query = p.get("q")!;
  if (sort) a.sort = { column: Number(sort[1]), descending: sort[2] === "d" };
  if (page && page > 1) a.page = page - 1;
  if (p.has("view")) a.view = p.get("view")!;
  return a;
}

/** Whether a field of this type can take the value; a date field given anything else would empty itself and break the page's query. */
export function fits(type: string, value: string): boolean {
  if (type === "date") return /^\d{4}-\d{2}-\d{2}$/.test(value) && !Number.isNaN(Date.parse(value));
  if (type === "month") return /^\d{4}-(0[1-9]|1[0-2])$/.test(value);
  if (type === "number") return value.trim() !== "" && Number.isFinite(Number(value));
  if (type === "checkbox") return value === "1" || value === "0";
  return true;
}
