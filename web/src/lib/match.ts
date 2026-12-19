/**
 * Amharic has several letters for one sound (ሀ ሐ ኀ, ሰ ሠ, አ ዐ, ጸ ፀ), and names are written with any of them: they count as the same letter in a search.
 */
const SAME: [from: number, to: number][] = [[0x1210, 0x1200], [0x1280, 0x1200], [0x1220, 0x1230], [0x12d0, 0x12a0], [0x1340, 0x1338]];

export function fold(text: string): string {
  return Array.from(text.normalize("NFC").toLocaleLowerCase(), (letter) => {
    let code = letter.codePointAt(0)!;
    for (const [from, to] of SAME) if (code >= from && code < from + 7) code = to + (code - from);
    if (code === 0x1203) code = 0x1200; // ሃ as ሀ
    if (code === 0x12a3) code = 0x12a0; // ኣ as አ
    return String.fromCodePoint(code);
  }).join("").replace(/\s+/g, " ").trim();
}

export type Choice = { value: string; text: string; search?: string };

/** The choices holding every word typed, anywhere in their text or their other words (a TIN); those that start with it come first. */
export function matching<T extends Choice>(choices: T[], typed: string): T[] {
  const needle = fold(typed);
  if (!needle) return choices;
  const words = needle.split(" ");
  const rank = (hay: string) => (hay.startsWith(needle) ? 0 : hay.includes(` ${needle}`) ? 1 : 2);
  return choices.map((c) => ({ c, hay: fold(`${c.text} ${c.search ?? ""}`) })).filter((x) => words.every((w) => x.hay.includes(w)))
    .map((x, i) => ({ ...x, i, rank: rank(x.hay) })).sort((a, b) => a.rank - b.rank || a.i - b.i).map((x) => x.c);
}
