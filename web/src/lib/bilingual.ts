const ETHIOPIC = /[\u1200-\u137f]/;

/**
 * The reader's half of a message the server wrote in both languages: "New letter · አዲስ ደብዳቤ: IN-2019-00012" is "New letter: IN-2019-00012" in English.
 * The part after the colon (a number) belongs to both. A text in one language is returned as it is.
 */
export function inLanguage(text: string, am: boolean): string {
  const at = text.indexOf(" · ");
  if (at < 0) return text;
  const english = text.slice(0, at), rest = text.slice(at + 3), colon = rest.indexOf(": ");
  const amharic = colon < 0 ? rest : rest.slice(0, colon);
  if (ETHIOPIC.test(english) || !ETHIOPIC.test(amharic)) return text;
  return (am ? amharic : english) + (colon < 0 ? "" : rest.slice(colon));
}
