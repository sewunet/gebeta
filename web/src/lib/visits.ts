/** The screens and records someone opened last, newest first, and the screens they marked as favourites. Kept in this browser, for each user and company apart. */
export type Visit = { path: string; /** What the page calls itself; none for a screen of the menu, which has its own name in each language. */ title?: string };

export const RECENT = 8;

/** Pages worth coming back to: not the home page, the inbox, a form for something new, or a page to print. */
export const worthKeeping = (path: string) => path !== "/" && path !== "/inbox" && !/\/(new|edit|print|voucher|statement)(\/|$)/.test(path);

/** The list with this page first, once. */
export const withVisit = (list: Visit[], visit: Visit): Visit[] => [visit, ...list.filter((v) => v.path !== visit.path)].slice(0, RECENT);

const read = <T,>(key: string): T[] => {
  try { const v: unknown = JSON.parse(localStorage.getItem(key) ?? "[]"); return Array.isArray(v) ? (v as T[]) : []; } catch { return []; }
};
const write = (key: string, value: unknown) => {
  try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* private window: not remembered */ }
};
const recentKey = (user: string, company: string) => `gebeta.recent.${user}.${company}`;
const favouritesKey = (user: string) => `gebeta.favourites.${user}`;

export const recentVisits = (user: string, company: string) => read<Visit>(recentKey(user, company)).filter((v) => typeof v?.path === "string");
export const remember = (user: string, company: string, visit: Visit) => write(recentKey(user, company), withVisit(recentVisits(user, company), visit));
export const favourites = (user: string) => read<string>(favouritesKey(user)).filter((v) => typeof v === "string");
export const setFavourites = (user: string, ids: string[]) => write(favouritesKey(user), ids);
