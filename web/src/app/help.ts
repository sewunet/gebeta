/**
 * The user manual is built from website/manual into public/manual (npm run manual; dev and build do it first) and served with the app. Its pages have the
 * names of the menu groups, so a screen's page is its group's; the manual is in English and Amharic, and any other language gets the English one.
 */
export const manualPage = (language: string | undefined, group?: string) =>
  `/manual/${language?.startsWith("am") ? "am" : "en"}/${group ?? "index"}.html`;
