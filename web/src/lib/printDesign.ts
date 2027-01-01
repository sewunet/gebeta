/**
 * The print engine's design: how a document looks on paper. Saved in Core (/api/print-designs) as a JSON object; anything missing falls back to
 * {@link STANDARD}, so an old design keeps working when a setting is added. A design holds settings and plain text only: text may name fields such
 * as {party.name}, which are filled in as text, never as markup.
 */

export type PrintStyle = "light" | "boxed" | "bold" | "striped";
export type PrintFont = "sans" | "serif" | "narrow";
export type PartKind = "letterhead" | "title" | "party" | "fields" | "lines" | "words" | "notes" | "text" | "signatures";

/** One part of the page, in the order the design lists them. A text part is the designer's own: a heading and text with fields. */
export type PrintPart = { id: string; kind: PartKind; show: boolean; heading?: string; text?: string };

export type PrintDesignSettings = {
  style: PrintStyle;
  font: PrintFont;
  /** Point size of the body text. */
  size: number;
  primary: string;
  secondary: string;
  paper: "A4" | "A5" | "Letter";
  landscape: boolean;
  /** Page margin in millimetres. */
  margin: number;
  /** A data URL (PNG, JPG, SVG or WebP), small enough to keep in the design. */
  logo?: string;
  logoPosition: "left" | "center" | "right";
  /** Logo height in millimetres. */
  logoHeight: number;
  tagline: string;
  /** The company block of the letterhead, one line each: address, phone, e-mail, TIN... with fields. */
  details: string;
  footer: string;
  pageNumbers: boolean;
  titleAlign: "left" | "center";
  dates: "both" | "ethiopian" | "gregorian";
  /** Print the Amharic title under the English one, where the document has one. */
  amharicTitle: boolean;
  /** Signature boxes, one per line; empty keeps the document's own. */
  signatures: string;
  watermark: boolean;
  parts: PrintPart[];
};

export const PART_KINDS: PartKind[] = ["letterhead", "title", "party", "fields", "lines", "words", "notes", "text", "signatures"];

export const STANDARD: PrintDesignSettings = {
  style: "light",
  font: "sans",
  size: 10,
  primary: "#1d4f91",
  secondary: "#e8eef7",
  paper: "A4",
  landscape: false,
  margin: 14,
  logoPosition: "left",
  logoHeight: 16,
  tagline: "",
  details: "TIN {company.tin}\nVAT reg. no. {company.vat}",
  footer: "",
  pageNumbers: true,
  titleAlign: "left",
  dates: "both",
  amharicTitle: true,
  signatures: "",
  watermark: true,
  parts: [
    { id: "letterhead", kind: "letterhead", show: true },
    { id: "title", kind: "title", show: true },
    { id: "party", kind: "party", show: true },
    { id: "fields", kind: "fields", show: true },
    { id: "lines", kind: "lines", show: true },
    { id: "words", kind: "words", show: true },
    { id: "notes", kind: "notes", show: true },
    { id: "signatures", kind: "signatures", show: true },
  ],
};

const HEX = /^#[0-9a-f]{6}$/i;
const LOGO = /^data:image\/(png|jpeg|svg\+xml|webp);base64,[a-z0-9+/=]+$/i;

function pick<T extends string>(value: unknown, allowed: readonly T[], fallback: T): T {
  return allowed.includes(value as T) ? (value as T) : fallback;
}

function num(value: unknown, min: number, max: number, fallback: number): number {
  return typeof value === "number" && Number.isFinite(value) ? Math.min(max, Math.max(min, value)) : fallback;
}

function text(value: unknown, fallback: string, max = 2000): string {
  return typeof value === "string" ? value.slice(0, max) : fallback;
}

/** A saved design as the engine uses it: every setting checked, anything missing or out of range from the standard design. */
export function readDesign(json: string | object | null | undefined): PrintDesignSettings {
  let raw: Record<string, unknown> = {};
  try {
    raw = (typeof json === "string" ? JSON.parse(json || "{}") : json ?? {}) as Record<string, unknown>;
  } catch {
    raw = {};
  }
  if (typeof raw !== "object" || raw === null || Array.isArray(raw)) raw = {};
  const parts = Array.isArray(raw.parts)
    ? (raw.parts as unknown[]).flatMap((p): PrintPart[] => {
      if (typeof p !== "object" || p === null) return [];
      const r = p as Record<string, unknown>;
      const kind = pick(r.kind, PART_KINDS, "text");
      if (!PART_KINDS.includes(r.kind as PartKind)) return [];
      return [{ id: text(r.id, kind, 40) || kind, kind, show: r.show !== false, heading: typeof r.heading === "string" ? r.heading.slice(0, 120) : undefined,
        text: typeof r.text === "string" ? r.text.slice(0, 4000) : undefined }];
    })
    : STANDARD.parts;
  // A part the design leaves out (one added to Gebeta later) is added, hidden, so it can be switched on.
  const missing = STANDARD.parts.filter((s) => !parts.some((p) => p.kind === s.kind)).map((s) => ({ ...s, show: false }));
  return {
    style: pick(raw.style, ["light", "boxed", "bold", "striped"] as const, STANDARD.style),
    font: pick(raw.font, ["sans", "serif", "narrow"] as const, STANDARD.font),
    size: num(raw.size, 8, 14, STANDARD.size),
    primary: typeof raw.primary === "string" && HEX.test(raw.primary) ? raw.primary : STANDARD.primary,
    secondary: typeof raw.secondary === "string" && HEX.test(raw.secondary) ? raw.secondary : STANDARD.secondary,
    paper: pick(raw.paper, ["A4", "A5", "Letter"] as const, STANDARD.paper),
    landscape: raw.landscape === true,
    margin: num(raw.margin, 5, 30, STANDARD.margin),
    logo: typeof raw.logo === "string" && LOGO.test(raw.logo) ? raw.logo : undefined,
    logoPosition: pick(raw.logoPosition, ["left", "center", "right"] as const, STANDARD.logoPosition),
    logoHeight: num(raw.logoHeight, 8, 40, STANDARD.logoHeight),
    tagline: text(raw.tagline, STANDARD.tagline, 200),
    details: text(raw.details, STANDARD.details),
    footer: text(raw.footer, STANDARD.footer),
    pageNumbers: raw.pageNumbers !== false,
    titleAlign: pick(raw.titleAlign, ["left", "center"] as const, STANDARD.titleAlign),
    dates: pick(raw.dates, ["both", "ethiopian", "gregorian"] as const, STANDARD.dates),
    amharicTitle: raw.amharicTitle !== false,
    signatures: text(raw.signatures, STANDARD.signatures, 600),
    watermark: raw.watermark !== false,
    parts: [...parts, ...missing],
  };
}

/** The values a design's text may name, as {name}. */
export type PrintValues = Record<string, string | undefined>;

/** The fields a designer may write, in the order the designer lists them. */
export const FIELD_NAMES = ["company.name", "company.tin", "company.vat", "company.license", "doc.title", "doc.number", "doc.date", "doc.status", "doc.total",
  "party.name", "party.tin", "user", "today"] as const;

/**
 * Fills the {fields} of a design's text. A name the document does not have becomes empty, and so does a line left with nothing but its label
 * ("VAT reg. no. " for a company without one). The result is text: it is never read as markup.
 */
export function fill(template: string, values: PrintValues): string {
  const lower: PrintValues = {};
  for (const [k, v] of Object.entries(values)) lower[k.toLowerCase()] = v;
  return template.split("\n").flatMap((line) => {
    let named = 0;
    let found = 0;
    const out = line.replace(/\{([^{}]{1,60})\}/g, (_, name: string) => {
      named++;
      const v = lower[name.trim().toLowerCase()];
      if (v) found++;
      return v ?? "";
    });
    return named > 0 && found === 0 ? [] : [out.trimEnd()];
  }).join("\n");
}

/**
 * The documents Gebeta prints, named as the print pages are. The key is what a design's "document" holds; the label is an i18n key.
 * Letters are not here: they print on the letterhead the documentation office keeps.
 */
export const PRINT_KINDS = ["payment", "journal", "purchase-voucher", "cash", "quotation", "sales-order", "customer-advance", "rfq", "purchase-order",
  "transport-order", "material-request", "stock-entry", "gate-pass", "payment-run", "claim", "advance", "separation", "discipline", "guarantee", "asset-loan",
  "job-change", "vacancy", "training-commitment", "withholding-receipt", "statement", "payslip"] as const;
export type PrintKind = (typeof PRINT_KINDS)[number];

/** The document a print page shows, from its address. */
export function kindOf(path: string): PrintKind | "" {
  const print = /^\/print\/([a-z-]+)/.exec(path);
  const named = print?.[1];
  if (named && (PRINT_KINDS as readonly string[]).includes(named)) return named as PrintKind;
  if (/^\/accounting\/payments\/[^/]+\/voucher/.test(path)) return "payment";
  if (/^\/accounting\/journals\/[^/]+\/voucher/.test(path)) return "journal";
  if (/^\/accounting\/invoices\/[^/]+\/voucher/.test(path)) return "purchase-voucher";
  if (/^\/accounting\/invoices\/[^/]+\/receipt/.test(path)) return "withholding-receipt";
  if (/^\/cash\/cashiers\/[^/]+\/voucher/.test(path)) return "cash";
  if (/^\/sugar\/payment-runs\/[^/]+\/(voucher|print)/.test(path)) return "payment-run";
  if (/^\/sugar\/gate-passes\/[^/]+\/(voucher|print)/.test(path)) return "gate-pass";
  if (/statement/.test(path)) return "statement";
  if (/payslip/.test(path)) return "payslip";
  return "";
}

export type SavedDesign = { id: string; companyId: string; name: string; documentKind: string; isDefault: boolean; design: string; modifiedAt?: string; modifiedBy?: string };

/** The design a document prints with unless the user picks another: the default for the document, else the default for every document. */
export function defaultFor(designs: SavedDesign[], kind: string): SavedDesign | undefined {
  return designs.find((d) => d.isDefault && d.documentKind === kind && kind !== "") ?? designs.find((d) => d.isDefault && d.documentKind === "");
}

export const FONT_STACKS: Record<PrintFont, string> = {
  sans: `"Inter", "Segoe UI", "Noto Sans Ethiopic", "Nyala", system-ui, sans-serif`,
  serif: `"Georgia", "Times New Roman", "Noto Serif Ethiopic", "Nyala", serif`,
  narrow: `"Arial Narrow", "Roboto Condensed", "Noto Sans Ethiopic", "Nyala", sans-serif`,
};

/** Paper sizes in millimetres, portrait. */
export const PAPER: Record<PrintDesignSettings["paper"], [number, number]> = { A4: [210, 297], A5: [148, 210], Letter: [216, 279] };
