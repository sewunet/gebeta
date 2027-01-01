/** The largest range typed at once, so a slip of the finger does not make a million numbers. */
export const MAX_RANGE = 1000;

/**
 * Serial numbers as typed: one per line or separated by commas, and "AP-001..AP-050" for a run whose last digits count up (the zeros kept).
 * Each number once, compared without regard to case; the order typed kept. Returns the numbers and what could not be read.
 */
export function parseSerials(text: string): { numbers: string[]; wrong: string[] } {
  const numbers: string[] = [];
  const seen = new Set<string>();
  const wrong: string[] = [];
  const add = (n: string) => { const k = n.toUpperCase(); if (!seen.has(k)) { seen.add(k); numbers.push(n); } };
  for (const part of text.split(/[\n,;]+/).map((p) => p.trim()).filter(Boolean)) {
    const range = /^(.*?)(\d+)\s*\.\.\s*(.*?)(\d+)$/.exec(part);
    if (!range) { if (part.length <= 60) add(part); else wrong.push(part); continue; }
    const [, prefix, first, prefix2, last] = range as unknown as [string, string, string, string, string];
    const a = Number(first), b = Number(last);
    if ((prefix2 && prefix2 !== prefix) || b < a || b - a >= MAX_RANGE) { wrong.push(part); continue; }
    for (let k = a; k <= b; k++) add(prefix + String(k).padStart(first.length, "0"));
  }
  return { numbers, wrong };
}

/** A short list for a table cell: the first few, then how many more. */
export function shortSerials(numbers: string[] | null | undefined, shown = 4): string {
  if (!numbers?.length) return "";
  return numbers.length <= shown ? numbers.join(", ") : `${numbers.slice(0, shown).join(", ")} +${numbers.length - shown}`;
}
