import { lazy, Suspense, useCallback, useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Download, ExternalLink, ZoomIn, ZoomOut } from "lucide-react";
import { fetchFile, save } from "../lib/api";
import { nextZoom, viewable } from "../lib/viewer";
import { Dialog, MessageStrip } from "../ui/fiori";

const PdfPages = lazy(() => import("../ui/PdfPages"));

/** Shows a PDF or a picture inside Gebeta, with zoom, download and a tab of its own for printing. Mounted only while open. */
export function FileViewer({ path, name, type, onClose }: { path: string; name: string; type: string; onClose: () => void }) {
  const { t } = useTranslation();
  const kind = viewable(type);
  const [zoom, setZoom] = useState(1);
  const [at, setAt] = useState<{ page: number; pages: number } | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  // The type is the one we know, never what the bytes or the answer claim: a page of HTML cannot pass for a PDF in the new tab.
  const file = useQuery({ queryKey: ["file", path], queryFn: async () => new Blob([await fetchFile(path)], { type: kind === "pdf" ? "application/pdf" : type }), staleTime: Infinity, gcTime: 0, retry: false });
  const [url, setUrl] = useState<string>();
  useEffect(() => {
    if (!file.data) return;
    const made = URL.createObjectURL(file.data);
    setUrl(made);
    return () => URL.revokeObjectURL(made);
  }, [file.data]);
  const onPage = useCallback((page: number, pages: number) => setAt((was) => (was?.page === page && was.pages === pages ? was : { page, pages })), []);
  const error = file.isError ? file.error.message : problem;

  return (
    <Dialog open wide title={name} onClose={onClose}
      footer={<>
        {url && <a className="button secondary" href={url} target="_blank" rel="noreferrer"><ExternalLink size={16} aria-hidden /> {t("viewer.newTab")}</a>}
        <button type="button" className="secondary" disabled={!file.data} onClick={() => save(file.data!, name)}><Download size={16} aria-hidden /> {t("viewer.download")}</button>
        <button type="button" onClick={onClose}>{t("common.close")}</button>
      </>}>
      <div className="viewer">
        <div className="viewer-bar">
          <span className="muted" aria-live="polite">{at && t("viewer.page", at)}</span>
          <button type="button" className="secondary" aria-label={t("viewer.zoomOut")} title={t("viewer.zoomOut")} disabled={nextZoom(zoom, -1) === zoom} onClick={() => setZoom((z) => nextZoom(z, -1))}><ZoomOut size={16} aria-hidden /></button>
          <button type="button" className="secondary" title={t("viewer.fit")} onClick={() => setZoom(1)}>{Math.round(zoom * 100)}%</button>
          <button type="button" className="secondary" aria-label={t("viewer.zoomIn")} title={t("viewer.zoomIn")} disabled={nextZoom(zoom, 1) === zoom} onClick={() => setZoom((z) => nextZoom(z, 1))}><ZoomIn size={16} aria-hidden /></button>
        </div>
        {error ? <MessageStrip tone="negative">{error}</MessageStrip>
          : !file.data || !url ? <p className="muted viewer-wait">{t("common.loading")}</p>
          : kind === "image" ? <div className="viewer-pages" tabIndex={0}><img src={url} alt={name} style={{ width: `${zoom * 100}%` }} onError={() => setProblem(t("viewer.failed"))} /></div>
          : <Suspense fallback={<p className="muted viewer-wait">{t("common.loading")}</p>}>
              <PdfPages file={file.data} zoom={zoom} onPage={onPage} onFail={(locked) => setProblem(t(locked ? "viewer.locked" : "viewer.failed"))} />
            </Suspense>}
      </div>
    </Dialog>
  );
}
