import qrcode from "qrcode-generator";

/** A QR code as a drawing: sharp at any size and on paper. */
export function Qr({ text }: { text: string }) {
  const qr = qrcode(0, "M");
  qr.addData(text);
  qr.make();
  const n = qr.getModuleCount();
  const dark = Array.from({ length: n * n }, (_, i) => [i % n, Math.floor(i / n)] as const).filter(([x, y]) => qr.isDark(y, x)).map(([x, y]) => `M${x + 4} ${y + 4}h1v1h-1z`).join("");
  return <svg viewBox={`0 0 ${n + 8} ${n + 8}`} role="img" aria-label={text} shapeRendering="crispEdges"><rect width="100%" height="100%" fill="#fff" /><path d={dark} fill="#000" /></svg>;
}
