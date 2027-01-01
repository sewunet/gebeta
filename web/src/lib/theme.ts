/**
 * Light or dark: the user's choice for this device (kept in the browser, like a screen setting), or the device's own
 * setting when they chose "system". index.html applies the same rule before the page draws, so it never flashes white.
 */
export type ThemeChoice = "light" | "dark" | "system";
export const THEME_KEY = "gebeta.theme";

export function readChoice(storage: Pick<Storage, "getItem"> = localStorage): ThemeChoice {
  const v = storage.getItem(THEME_KEY);
  return v === "light" || v === "dark" ? v : "system";
}

/** What the screen shows for a choice: "system" follows the device. */
export function resolveTheme(choice: ThemeChoice, systemDark: boolean): "light" | "dark" {
  return choice === "system" ? (systemDark ? "dark" : "light") : choice;
}

const darkQuery = () => window.matchMedia("(prefers-color-scheme: dark)");

export function applyTheme(choice: ThemeChoice = readChoice()) {
  const theme = resolveTheme(choice, darkQuery().matches);
  document.documentElement.dataset.theme = theme;
  document.documentElement.style.colorScheme = theme;
}

export function saveChoice(choice: ThemeChoice) {
  if (choice === "system") localStorage.removeItem(THEME_KEY); else localStorage.setItem(THEME_KEY, choice);
  applyTheme(choice);
}

/** Keeps "system" in step when the device switches between light and dark (an evening schedule, for one). */
export function followSystem(): () => void {
  const q = darkQuery();
  const changed = () => { if (readChoice() === "system") applyTheme("system"); };
  q.addEventListener("change", changed);
  return () => q.removeEventListener("change", changed);
}
