import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { listScanners, scanPages, ScanError, toPdf, type Page, type Scanner, type ScanSettings } from "../lib/scan";
import { Dialog, MessageStrip } from "../ui/fiori";

const MOST = 10 * 1024 * 1024; // what an attachment may be
const REMEMBERED = "gebeta.scan";
const before = (): Partial<ScanSettings> => { try { return JSON.parse(localStorage.getItem(REMEMBERED) ?? "{}") as Partial<ScanSettings>; } catch { return {}; } };

function Thumbnail({ page, alt }: { page: Page; alt: string }) {
  const [url, setUrl] = useState<string>();
  useEffect(() => { const made = URL.createObjectURL(new Blob([page.jpeg], { type: "image/jpeg" })); setUrl(made); return () => URL.revokeObjectURL(made); }, [page]);
  return url ? <a href={url} target="_blank" rel="noreferrer"><img src={url} alt={alt} /></a> : null;
}

/** Scans paper with the scanner of this PC, page by page, and gives the pages as one PDF. Mounted only while open. */
export function ScanDialog({ name, onPdf, onClose, saving, error }: { name: string; onPdf: (file: File) => void; onClose: () => void; saving: boolean; error?: string }) {
  const { t } = useTranslation();
  const [scanners, setScanners] = useState<Scanner[]>();
  const [problem, setProblem] = useState<string>();
  const [pages, setPages] = useState<Page[]>([]);
  const [scanning, setScanning] = useState(false);
  const stop = useRef<AbortController>(null);
  const last = useRef(before());
  const look = useCallback(() => {
    setProblem(undefined); setScanners(undefined);
    listScanners().then(setScanners, (e: unknown) => setProblem(e instanceof ScanError ? e.code : "failed"));
  }, []);
  useEffect(() => { look(); return () => stop.current?.abort(); }, [look]);
  const scan = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const settings = { scannerId: String(f.get("scannerId")), source: f.get("source"), dpi: Number(f.get("dpi")), colour: f.get("colour") === "colour" } as ScanSettings;
    localStorage.setItem(REMEMBERED, JSON.stringify(settings));
    stop.current = new AbortController();
    setProblem(undefined); setScanning(true);
    try { await scanPages(settings, (page) => setPages((all) => [...all, page]), stop.current.signal); }
    catch (x) { if (!stop.current.signal.aborted) setProblem(x instanceof ScanError ? x.code : "failed"); }
    finally { setScanning(false); }
  };
  const move = (i: number, by: number) => setPages((all) => { const next = [...all]; [next[i], next[i + by]] = [next[i + by]!, next[i]!]; return next; });
  const size = pages.reduce((sum, p) => sum + p.jpeg.length, 0);
  const tooBig = size > MOST - 64 * 1024;
  const kept = last.current;
  return (
    <Dialog open wide title={t("scan.title")} onClose={onClose} footer={<>
      <button type="button" disabled={!pages.length || scanning || saving || tooBig} onClick={() => onPdf(new File([toPdf(pages)], `${name}.pdf`, { type: "application/pdf" }))}>{saving ? t("common.loading") : t("scan.attach", { count: pages.length })}</button>
      <button type="button" className="secondary" onClick={onClose}>{t("common.cancel")}</button></>}>
      {error && <MessageStrip tone="negative">{error}</MessageStrip>}
      {problem === "not_running" ? <MessageStrip tone="critical">{t("scan.errors.not_running")}</MessageStrip> : problem && <MessageStrip tone="negative">{t(`scan.errors.${problem}`)}</MessageStrip>}
      {tooBig && <MessageStrip tone="negative">{t("scan.tooBig")}</MessageStrip>}
      {!scanners && !problem && <p className="muted">{t("scan.looking")}</p>}
      {scanners?.length === 0 && <MessageStrip tone="critical">{t("scan.noScanner")}</MessageStrip>}
      {!scanning && (scanners?.length === 0 || (!scanners && problem)) && <button type="button" className="secondary" onClick={look}>{t("scan.lookAgain")}</button>}
      {!!scanners?.length && <form className="scan-form" onSubmit={(e) => void scan(e)}>
        <label>{t("scan.scanner")}<select name="scannerId" defaultValue={scanners.some((s) => s.id === kept.scannerId) ? kept.scannerId : scanners[0]!.id}>{scanners.map((s) => <option key={s.id} value={s.id}>{s.name} ({s.driver})</option>)}</select></label>
        <label>{t("scan.source")}<select name="source" defaultValue={kept.source ?? "Auto"}>{(["Auto", "Glass", "Feeder", "BothSides"] as const).map((s) => <option key={s} value={s}>{t(`scan.sources.${s}`)}</option>)}</select></label>
        <label>{t("scan.colour")}<select name="colour" defaultValue={kept.colour === false ? "grey" : "colour"}><option value="colour">{t("scan.inColour")}</option><option value="grey">{t("scan.inGrey")}</option></select></label>
        <label>{t("scan.quality")}<select name="dpi" defaultValue={kept.dpi ?? 200}>{[150, 200, 300, 400].map((d) => <option key={d} value={d}>{d} dpi</option>)}</select></label>
        {scanning ? <button type="button" className="secondary" onClick={() => stop.current?.abort()}>{t("scan.stop")}</button> : <button type="submit">{t(pages.length ? "scan.more" : "scan.scan")}</button>}
      </form>}
      {scanning && <p className="muted" role="status">{t("scan.scanning")}</p>}
      {pages.length > 0 && <ol className="scan-pages">{pages.map((p, i) => <li key={p.key}>
        <Thumbnail page={p} alt={t("scan.page", { number: i + 1 })} />
        <div><span>{i + 1}</span>
          <button type="button" className="link-button" disabled={i === 0} aria-label={t("scan.earlier", { number: i + 1 })} onClick={() => move(i, -1)}>←</button>
          <button type="button" className="link-button" disabled={i === pages.length - 1} aria-label={t("scan.later", { number: i + 1 })} onClick={() => move(i, 1)}>→</button>
          <button type="button" className="link-button" aria-label={t("scan.removePage", { number: i + 1 })} onClick={() => setPages((all) => all.filter((x) => x.key !== p.key))}>{t("ui.remove")}</button></div></li>)}</ol>}
    </Dialog>
  );
}
