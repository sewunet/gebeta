/**
 * The pages open to anyone with a code: a table's QR code (/t/) and a letter's (/v/). With several institutions on one installation the
 * address also names the institution, before the code (/t/alpha/{code}), so the card or letter opens its own institution's data
 * (docs/institutions.md). Cards printed with one institution have no such part and keep working there.
 */
export type PublicPage = { code: string; institution?: string };

export function publicPageOf(path: string, page: "t" | "v"): PublicPage | undefined {
  const match = new RegExp(`^/${page}/(?:([a-z][a-z0-9]{0,29})/)?([\\w-]{22})/?$`).exec(path);
  return match ? { code: match[2]!, institution: match[1] } : undefined;
}

/** The address printed in the QR code. */
export const publicAddress = (site: string, page: "t" | "v", code: string, institution?: string | null) =>
  `${site.replace(/\/+$/, "")}/${page}/${institution ? `${institution}/` : ""}${code}`;

/** An API path of a public page, naming its institution when the address did. */
export function publicApi(path: string, institution?: string): string {
  if (!institution) return path;
  return `${path}${path.includes("?") ? "&" : "?"}institution=${encodeURIComponent(institution)}`;
}
