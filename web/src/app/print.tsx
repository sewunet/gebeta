import { useState, type CSSProperties, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link, useRouterState } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { api } from "../lib/api";
import { formatDate, formatMoney } from "../lib/ethiopian";
import { defaultFor, fill, FONT_STACKS, kindOf, PAPER, readDesign, STANDARD, type PrintDesignSettings, type PrintValues, type SavedDesign } from "../lib/printDesign";
import { rightsOn } from "../lib/types";
import { useSession } from "./context";

/**
 * The design a print page uses: the company's designs for this document (and for every document), the one the user picked, else the default,
 * else Gebeta's standard design. `kind` defaults to the document the page's address names.
 */
export function usePrintDesign(kind?: string) {
  const { company } = useSession();
  const path = useRouterState({ select: (r) => r.location.pathname });
  const documentKind = kind ?? kindOf(path);
  const designs = useQuery({
    queryKey: ["print-designs", company?.id, documentKind],
    queryFn: () => api<SavedDesign[]>(`/api/print-designs?companyId=${company!.id}${documentKind ? `&kind=${documentKind}` : ""}`),
    enabled: !!company, staleTime: 60_000, retry: false,
  });
  const [picked, setPicked] = useState<string | null>(null);
  const list = designs.data ?? [];
  const chosen = picked === "standard" ? undefined : list.find((d) => d.id === picked) ?? (picked ? undefined : defaultFor(list, documentKind));
  return { kind: documentKind, designs: list, chosenId: chosen?.id ?? "standard", choose: setPicked, settings: chosen ? readDesign(chosen.design) : STANDARD };
}

/** The bar above a print: back, the design to print with (when the company has any, or may make one), and Print. Hidden on paper. */
export function PrintBar({ back, design }: { back?: ReactNode; design: ReturnType<typeof usePrintDesign> }) {
  const { t } = useTranslation();
  const { me } = useSession();
  const may = rightsOn(me, "core.print-designs");
  return (
    <div className="no-print inline-fields print-bar">
      {back}
      {(design.designs.length > 0 || may.create) && (
        <label className="print-design-pick">{t("pd.design")}
          <select value={design.chosenId} onChange={(e) => design.choose(e.target.value)}>
            <option value="standard">{t("pd.standard")}</option>
            {design.designs.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
          </select>
        </label>
      )}
      {(may.create || may.edit) && (
        <Link to="/settings/print-designs" search={design.kind ? { kind: design.kind } : {}} className="link-button">{t("pd.edit")}</Link>
      )}
      <button onClick={() => window.print()}>{t("me.print")}</button>
    </div>
  );
}

/** A CSS string: quotes, backslashes and "<" escaped, new lines kept. */
function cssString(text: string) {
  return `"${text.replace(/\\/g, "\\\\").replace(/"/g, "\\\"").replace(/</g, "\\3c ").replace(/\r?\n/g, "\\A ")}"`;
}

/** The page rule of a design: paper, margins, and on every page the footer and the page number. */
export function pageCss(s: PrintDesignSettings, footer: string) {
  const [w, h] = PAPER[s.paper];
  const lines = footer ? footer.split("\n").length : 0;
  const bottom = s.margin + (lines || (s.pageNumbers ? 1 : 0)) * 4.2;
  const box = `font-size: 7.5pt; color: #5b6472; font-family: ${FONT_STACKS[s.font]};`;
  return `@page { size: ${s.landscape ? `${h}mm ${w}mm` : `${w}mm ${h}mm`}; margin: ${s.margin}mm ${s.margin}mm ${bottom}mm;`
    + (footer ? ` @bottom-center { content: ${cssString(footer)}; white-space: pre; text-align: center; vertical-align: top; ${box} }` : "")
    + (s.pageNumbers ? ` @bottom-right { content: counter(page) " / " counter(pages); vertical-align: top; ${box} }` : "")
    + " }";
}

/** The values a design's text may name, for one document. */
export function useCompanyValues(): PrintValues {
  const { company, me } = useSession();
  const { i18n } = useTranslation();
  return {
    "company.name": company?.name, "company.tin": company?.tin, "company.vat": company?.vatRegistrationNumber, "company.license": company?.tradeLicenseNumber,
    user: me.fullName ?? me.username, today: formatDate(new Date().toISOString().slice(0, 10), "Both", i18n.language === "am"),
  };
}

export function datePrinted(iso: string, s: PrintDesignSettings, amharic: boolean) {
  return formatDate(iso, s.dates === "both" ? "Both" : s.dates === "ethiopian" ? "Ethiopian" : "Gregorian", amharic);
}

/**
 * A sheet of paper in a design: the style, font, colours and paper size, the letterhead (logo, company name, tagline and details), the
 * watermark of a draft, and the footer and page numbers (on every printed page, from the page rule; under the sheet on screen).
 */
export function PrintSheet({ settings: s, values, watermark, className, children, lang }: {
  settings: PrintDesignSettings; values: PrintValues; watermark?: string | null; className?: string; children: ReactNode; lang?: string;
}) {
  const { company } = useSession();
  const [w, h] = PAPER[s.paper];
  const footer = fill(s.footer, values);
  const details = fill(s.details, values);
  const letterhead = s.parts.find((p) => p.kind === "letterhead")?.show !== false;
  const style = {
    "--p-primary": s.primary, "--p-secondary": s.secondary, "--p-font": FONT_STACKS[s.font], "--p-size": `${s.size}pt`,
    "--p-width": `${s.landscape ? h : w}mm`, "--p-margin": `${s.margin}mm`, "--p-logo": `${s.logoHeight}mm`,
  } as CSSProperties;
  return (
    <article className={`receipt voucher printed print-${s.style} ${className ?? ""}`} style={style} lang={lang}>
      <style>{pageCss(s, footer)}</style>
      {s.watermark && watermark && <div className="watermark" aria-hidden>{watermark}</div>}
      {letterhead && (
        <header className={`print-letterhead logo-${s.logoPosition}`}>
          {s.logo && <img className="print-logo" src={s.logo} alt={company?.name ?? ""} />}
          <div className="print-company">
            <strong>{values["company.name"]}</strong>
            {s.tagline && <div className="print-tagline">{fill(s.tagline, values)}</div>}
          </div>
          {details && <div className="print-details">{details}</div>}
        </header>
      )}
      {children}
      {(footer || s.pageNumbers) && (
        <div className="print-footer screen-only">
          <span>{footer}</span>
          {s.pageNumbers && <span className="print-page">1 / 1</span>}
        </div>
      )}
    </article>
  );
}

/** A money figure as the design prints it. */
export const money = (n: number) => formatMoney(n);
