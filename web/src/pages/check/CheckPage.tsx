import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { formatDate } from "../../lib/ethiopian";
import { hex, type LetterCheck } from "./check";
import { publicApi, type PublicPage } from "../../lib/publicAddress";

/** What whoever holds a letter sees after scanning its QR code: the letter as the company has it, to compare with the paper. No account. */
export function CheckPage({ page }: { page: PublicPage }) {
  const { code } = page;
  const { t, i18n } = useTranslation();
  const amharic = i18n.language === "am";
  const [letter, setLetter] = useState<LetterCheck>();
  const [gone, setGone] = useState<"unknown" | "offline">();
  const [file, setFile] = useState<"same" | "different">();
  const load = useCallback(async () => {
    setGone(undefined);
    try {
      const response = await fetch(publicApi(`/api/public/letters/${code}`, page.institution));
      if (response.ok) setLetter((await response.json()) as LetterCheck); else setGone(response.status === 404 ? "unknown" : "offline");
    } catch { setGone("offline"); }
  }, [code, page.institution]);
  useEffect(() => { void load(); }, [load]);
  useEffect(() => { document.documentElement.lang = i18n.language; document.title = t("check.title"); }, [i18n.language, t]);
  const language = () => { const to = amharic ? "en" : "am"; localStorage.setItem("gebeta.guest.language", to); void i18n.changeLanguage(to); };
  const compare = async (chosen: File | undefined) => { if (chosen) setFile(hex(await crypto.subtle.digest("SHA-256", await chosen.arrayBuffer())) === letter!.sha256 ? "same" : "different"); };
  const date = (iso: string) => formatDate(iso, "Both", amharic);
  const l = letter;
  const rows: [string, string | null | undefined][] = l ? [
    ["check.company", l.company], ["letters.ref", l.number], ["letters.date", date(l.date)], ["letters.addressee", l.to], ["letters.subject", l.subject],
    ["letters.signer", [l.signer, l.signerTitle].filter(Boolean).join(", ")], ["check.signed", l.signedAt ? date(l.signedAt.slice(0, 10)) : t("check.onPaper")], ["letters.stamp", l.stampName],
    ["check.sent", l.sentOn ? date(l.sentOn) : t("check.notSent")]] : [];
  return (
    <main className="check-page">
      <header><strong>{t("check.title")}</strong><button type="button" className="link-button" onClick={language}>{amharic ? "English" : "አማርኛ"}</button></header>
      {!l && !gone && <p className="muted">{t("common.loading")}</p>}
      {gone && <section className="check-answer bad" role="alert"><h1>{t(`check.${gone}`)}</h1><p>{t(`check.${gone}Hint`)}</p>
        {gone === "offline" && <button type="button" onClick={() => void load()}>{t("check.again")}</button>}</section>}
      {l && <>
        <section className={`check-answer ${l.isCancelled ? "bad" : "good"}`} role="status"><h1>{t(l.isCancelled ? "check.cancelled" : "check.genuine")}</h1><p>{t(l.isCancelled ? "check.cancelledHint" : "check.genuineHint")}</p></section>
        <dl>{rows.filter(([, value]) => value).map(([label, value]) => <div key={label}><dt>{t(label)}</dt><dd>{value}</dd></div>)}</dl>
        {l.confidential && <p className="muted">{t("check.confidential")}</p>}
        {/* Browsers compute fingerprints only on https pages (and on the computer itself). */}
        {l.sha256 && window.isSecureContext && <section>
          <h2>{t("check.file")}</h2><p className="muted small">{t("check.fileHint")}</p>
          <label className="button secondary file-button">{t("check.choose")}<input type="file" hidden accept="application/pdf" onChange={(e) => { void compare(e.target.files?.[0]); e.target.value = ""; }} /></label>
          {file && <p className={`check-answer ${file === "same" ? "good" : "bad"}`} role="status">{t(`check.${file}`)}</p>}
        </section>}
      </>}
    </main>
  );
}
