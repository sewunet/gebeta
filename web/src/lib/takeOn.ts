import { parseAmount, parseCsv, parseDate } from "./csv";

/** What a take-on file can hold: loans out, savings balances, or shares held, on the day the books move over from the old system. */
export type TakeOnKind = "loans" | "savings" | "shares";

/** The columns of each file, the first ones required. Headings are matched without case, spaces or dashes ("Member No" = member_no). */
export const TAKE_ON_COLUMNS: Record<TakeOnKind, { required: string[]; optional: string[] }> = {
  loans: { required: ["member", "product", "disbursed_on", "principal", "term_months"], optional: ["repaid", "old_number", "annual_rate", "frequency", "first_repayment_on", "purpose"] },
  savings: { required: ["member", "product", "opened_on", "balance"], optional: ["reference"] },
  shares: { required: ["member", "shares"], optional: ["reference"] },
};

const ALIASES: Record<string, string> = {
  member_no: "member", member_number: "member", member_id: "member", product_code: "product", disbursed: "disbursed_on", paid_out_on: "disbursed_on",
  amount: "principal", loan_amount: "principal", term: "term_months", months: "term_months", repaid_so_far: "repaid", principal_repaid: "repaid",
  old_loan_number: "old_number", loan_number: "old_number", rate: "annual_rate", interest_rate: "annual_rate", opened: "opened_on", savings: "balance",
  number_of_shares: "shares",
};

export type TakeOnLookups = {
  members: { id: string; number: string }[];
  loanProducts: { id: string; code: string }[];
  savingsProducts: { id: string; code: string }[];
};

export type TakeOnRow = { line: number; member: string; body: Record<string, unknown> | null; error: string | null; amount: number };

const key = (heading: string) => {
  const k = heading.trim().toLowerCase().replace(/[\s-]+/g, "_");
  return ALIASES[k] ?? k;
};

/**
 * Reads a take-on file into the request bodies the API takes, one a row, with the reason a row cannot be taken. A loan's repaid amount becomes
 * one repayment on the take-on date (the old system's history in one line); a savings balance becomes one deposit on that date.
 */
export function readTakeOn(kind: TakeOnKind, text: string, takenOnOn: string, lookups: TakeOnLookups): { rows: TakeOnRow[]; missing: string[] } {
  const [head, ...lines] = parseCsv(text);
  if (!head) return { rows: [], missing: TAKE_ON_COLUMNS[kind].required };
  const columns = head.map(key);
  const missing = TAKE_ON_COLUMNS[kind].required.filter((c) => !columns.includes(c));
  if (missing.length) return { rows: [], missing };
  const members = new Map(lookups.members.map((m) => [m.number.trim().toLowerCase(), m.id]));
  const products = new Map((kind === "loans" ? lookups.loanProducts : lookups.savingsProducts).map((p) => [p.code.trim().toLowerCase(), p.id]));

  const rows = lines.map((cells, i): TakeOnRow => {
    const get = (c: string) => (cells[columns.indexOf(c)] ?? "").trim();
    const line = i + 2;
    const member = get("member");
    const fail = (error: string): TakeOnRow => ({ line, member, body: null, error, amount: 0 });
    const memberId = members.get(member.toLowerCase());
    if (!memberId) return fail("member");
    if (kind === "shares") {
      const shares = Number(get("shares"));
      if (!Number.isInteger(shares) || shares <= 0) return fail("shares");
      return { line, member, error: null, amount: shares, body: { memberId, date: takenOnOn, shares, reference: get("reference") || null } };
    }
    const productId = products.get(get("product").toLowerCase());
    if (!productId) return fail("product");
    if (kind === "savings") {
      const openedOn = parseDate(get("opened_on"));
      const balance = parseAmount(get("balance"));
      if (!openedOn || openedOn > takenOnOn) return fail("opened_on");
      if (!(balance >= 0)) return fail("balance");
      return {
        line, member, error: null, amount: balance,
        body: { memberId, productId, openedOn, takenOnOn, history: balance > 0 ? [{ date: takenOnOn, kind: "Deposit", amount: balance, reference: get("reference") || null }] : [] },
      };
    }
    const disbursedOn = parseDate(get("disbursed_on"));
    const principal = parseAmount(get("principal"));
    const termMonths = Number(get("term_months"));
    const repaid = get("repaid") ? parseAmount(get("repaid")) : 0;
    const rate = get("annual_rate") ? parseAmount(get("annual_rate").replace("%", "")) : null;
    const frequency = get("frequency") ? get("frequency").charAt(0).toUpperCase() + get("frequency").slice(1).toLowerCase() : null;
    const first = get("first_repayment_on") ? parseDate(get("first_repayment_on")) : null;
    if (!disbursedOn || disbursedOn > takenOnOn) return fail("disbursed_on");
    if (!(principal > 0)) return fail("principal");
    if (!Number.isInteger(termMonths) || termMonths <= 0) return fail("term_months");
    if (!(repaid >= 0)) return fail("repaid");
    if (rate !== null && !(rate >= 0)) return fail("annual_rate");
    if (frequency && !["Monthly", "Fortnightly", "Weekly"].includes(frequency)) return fail("frequency");
    if (get("first_repayment_on") && !first) return fail("first_repayment_on");
    return {
      line, member, error: null, amount: principal,
      body: {
        memberId, productId, disbursedOn, principal, termMonths, annualRate: rate !== null ? rate / 100 : null, frequency, firstRepaymentOn: first, takenOnOn,
        oldNumber: get("old_number") || null, purpose: get("purpose") || null, loanOfficerId: null,
        history: repaid > 0 ? [{ date: takenOnOn, amount: repaid, reference: get("old_number") || null }] : [],
      },
    };
  });
  return { rows, missing: [] };
}
