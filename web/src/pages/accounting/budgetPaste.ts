import type { CostCenterDto } from "../../lib/types";

export type PastedBudgetLine = { accountCode: string; costCenterId: string | null; months?: number[]; annual?: number };

const amount = (text: string) => {
  const cleaned = text.trim().replace(/,/g, "");
  return /^\d+(\.\d{1,2})?$/.test(cleaned) ? Number(cleaned) : NaN;
};

/**
 * Budget rows pasted from a spreadsheet, one per line, columns separated by tabs: the account code, optionally a cost centre code, then either the
 * annual amount (split evenly into 12 months) or 12 monthly amounts from the fiscal year's first month (Hamle). Amounts may use thousands commas.
 * A heading row and lines that cannot be read come back as problems, never guessed.
 */
export function parseBudgetPaste(text: string, costCenters: CostCenterDto[]): { lines: PastedBudgetLine[]; problems: string[] } {
  const byCode = new Map(costCenters.map((c) => [c.code.toUpperCase(), c.id]));
  const lines: PastedBudgetLine[] = [];
  const problems: string[] = [];
  for (const raw of text.split(/\r?\n/)) {
    if (!raw.trim()) continue;
    const cells = raw.split("\t").map((c) => c.trim()).filter((c, i, all) => c !== "" || i < all.length - 1);
    const [account = "", ...rest] = cells;
    let centre: string | null = null;
    let figures = rest;
    if (rest.length > 0 && Number.isNaN(amount(rest[0]!))) {
      const id = byCode.get(rest[0]!.toUpperCase());
      if (!id) { problems.push(raw.trim()); continue; }
      centre = id;
      figures = rest.slice(1);
    }

    const values = figures.map(amount);
    if (!/^\w[\w-]*$/.test(account) || (values.length !== 1 && values.length !== 12) || values.some((v) => Number.isNaN(v))) {
      problems.push(raw.trim());
      continue;
    }

    lines.push(values.length === 1 ? { accountCode: account, costCenterId: centre, annual: values[0]! } : { accountCode: account, costCenterId: centre, months: values });
  }

  return { lines, problems };
}
