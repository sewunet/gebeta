/** What /api/sign-in answers (docs/institutions.md). */
export type SignInInstitution = { key: string; name: string; authority: string; clientId?: string | null };
export type SignInAnswer = {
  multiple: boolean;
  institution?: SignInInstitution | null;
  choices?: { key: string; name: string }[] | null;
  unknown?: boolean;
};

const PARAM = "institution";
const STORAGE_KEY = "gebeta.institution";

/** The institution's code in the address (?institution=alpha), as a link given to its staff carries it. */
export function institutionAsked(search: string): string | null {
  const value = new URLSearchParams(search).get(PARAM)?.trim().toLowerCase();
  return value ? value : null;
}

/** Where to come back to after signing in: the page asked for, without the code that only chose the realm. */
export function returnPath(pathname: string, search: string, hash = ""): string {
  const query = new URLSearchParams(search);
  query.delete(PARAM);
  const rest = query.toString();
  // The #fragment says which tab of a record was open; it comes back too.
  return `${rest ? `${pathname}?${rest}` : pathname}${hash.startsWith("#") && hash.length > 1 ? hash : ""}`;
}

/**
 * The institution chosen before: only its code, never a token. This tab's own choice is kept apart from the browser's, so two tabs
 * signing in to two institutions each take their own code back from Keycloak.
 */
export const rememberedInstitution = {
  get(thisTabFirst: boolean): string | null {
    const tab = safe(() => sessionStorage.getItem(STORAGE_KEY));
    const browser = safe(() => localStorage.getItem(STORAGE_KEY));
    return thisTabFirst ? tab ?? browser : browser ?? tab;
  },
  set(key: string) {
    safe(() => sessionStorage.setItem(STORAGE_KEY, key));
    safe(() => localStorage.setItem(STORAGE_KEY, key));
  },
  clear() {
    safe(() => sessionStorage.removeItem(STORAGE_KEY));
    safe(() => localStorage.removeItem(STORAGE_KEY));
  },
};

/** Storage can be refused (private windows, blocked cookies): then nothing is remembered and the code is asked again. */
function safe<T>(read: () => T): T | null {
  try {
    return read() ?? null;
  } catch {
    return null;
  }
}
