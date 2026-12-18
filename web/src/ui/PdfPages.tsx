import { useEffect, useRef, useState, type RefObject } from "react";
import { useTranslation } from "react-i18next";
import { getDocument, PDFWorker, type PDFDocumentProxy, type RenderTask } from "pdfjs-dist/legacy/build/pdf.mjs";
import PdfjsWorker from "pdfjs-dist/legacy/build/pdf.worker.min.mjs?worker";

const ASSETS = `${window.location.origin}/pdfjs/`;
const MOST_PIXELS = 16_000_000; // what phones allow one canvas
const WIDEST = 900; // a page is not stretched over a wide screen

/**
 * The pages of a PDF, drawn by pdf.js (loaded only when a PDF is opened) as pictures: scripts, links and forms in the file do nothing, so one sent by a stranger
 * can be looked at. Pages are drawn when they come near and let go when they are far, so a long scan does not fill a phone's memory.
 */
export default function PdfPages({ file, zoom, onPage, onFail }: { file: Blob; zoom: number; onPage: (page: number, pages: number) => void; onFail: (locked: boolean) => void }) {
  const [pdf, setPdf] = useState<PDFDocumentProxy | null>(null);
  const [room, setRoom] = useState(0);
  const box = useRef<HTMLDivElement>(null);
  const tell = useRef({ onPage, onFail });
  tell.current = { onPage, onFail };

  useEffect(() => {
    let gone = false;
    const port = new PdfjsWorker();
    const worker = PDFWorker.create({ port });
    void (async () => {
      try {
        const data = new Uint8Array(await file.arrayBuffer());
        if (gone) return;
        const opened = await getDocument({ data, worker, cMapUrl: `${ASSETS}cmaps/`, standardFontDataUrl: `${ASSETS}standard_fonts/`, wasmUrl: `${ASSETS}wasm/`, iccUrl: `${ASSETS}iccs/`,
          enableXfa: false, maxImageSize: 100_000_000 }).promise;
        if (gone) return;
        setPdf(opened);
        tell.current.onPage(1, opened.numPages);
      } catch (e) {
        if (!gone) tell.current.onFail((e as Error)?.name === "PasswordException");
      }
    })();
    return () => { gone = true; setPdf(null); worker.destroy(); port.terminate(); };
  }, [file]);

  useEffect(() => {
    const element = box.current!;
    const measure = () => setRoom(Math.min(WIDEST, element.clientWidth - 24));
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  /** The page at the middle of the window. */
  const onScroll = () => {
    const element = box.current!;
    const middle = element.getBoundingClientRect().top + element.clientHeight / 2;
    const pages = [...element.querySelectorAll(".pdf-page")];
    const at = pages.findIndex((p) => p.getBoundingClientRect().bottom >= middle);
    if (pages.length) tell.current.onPage((at < 0 ? pages.length - 1 : at) + 1, pages.length);
  };

  return (
    <div ref={box} className="viewer-pages" tabIndex={0} onScroll={onScroll}>
      {pdf && room > 0 && Array.from({ length: pdf.numPages }, (_, i) => <PdfPage key={i} pdf={pdf} number={i + 1} width={room * zoom} box={box} />)}
    </div>
  );
}

function PdfPage({ pdf, number, width, box }: { pdf: PDFDocumentProxy; number: number; width: number; box: RefObject<HTMLDivElement | null> }) {
  const { t } = useTranslation();
  const place = useRef<HTMLDivElement>(null);
  const canvas = useRef<HTMLCanvasElement>(null);
  const [near, setNear] = useState(number === 1);
  const [shape, setShape] = useState(Math.SQRT2); // height to width: A4 until the page is known
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    const observer = new IntersectionObserver(([entry]) => setNear(entry!.isIntersecting), { root: box.current, rootMargin: "800px" });
    observer.observe(place.current!);
    return () => observer.disconnect();
  }, [box]);

  useEffect(() => {
    const paper = canvas.current!;
    if (!near) { paper.width = paper.height = 0; return; }
    let gone = false;
    let task: RenderTask | undefined;
    void (async () => {
      try {
        const page = await pdf.getPage(number);
        if (gone) return;
        const natural = page.getViewport({ scale: 1 });
        setShape(natural.height / natural.width);
        const sharp = Math.min(window.devicePixelRatio || 1, 2) * (width / natural.width);
        const viewport = page.getViewport({ scale: Math.min(sharp, Math.sqrt(MOST_PIXELS / (natural.width * natural.height))) });
        paper.width = Math.floor(viewport.width);
        paper.height = Math.floor(viewport.height);
        task = page.render({ canvas: paper, viewport });
        await task.promise;
        if (!gone) setFailed(false);
      } catch {
        if (!gone) setFailed(true);
      }
    })();
    return () => { gone = true; task?.cancel(); };
  }, [pdf, number, near, width]);

  return (
    <div ref={place} className="pdf-page" style={{ width, height: width * shape }}>
      <canvas ref={canvas} role="img" aria-label={t("viewer.pageLabel", { page: number })} />
      {failed && <p className="muted">{t("viewer.pageFailed", { page: number })}</p>}
    </div>
  );
}
