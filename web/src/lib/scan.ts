/** Talks to Gebeta Scan, the small program on a PC with a scanner (src/Tools/Gebeta.Scanner). It listens on that PC only. */
const HELPER = "http://127.0.0.1:18622";

export type Scanner = { id: string; name: string; driver: string };
export type PageSource = "Auto" | "Glass" | "Feeder" | "BothSides";
export type ScanSettings = { scannerId: string; source: PageSource; dpi: number; colour: boolean };
/** A page as the scanner gave it: a JPEG and its resolution. */
export type Page = { key: string; jpeg: Uint8Array<ArrayBuffer>; dpi: number };
type Line = { jpeg?: string; dpi?: number; done?: boolean; error?: string };

/** A failure with a code the screen has words for (scan.errors.*). */
export class ScanError extends Error {
  constructor(public readonly code: string) { super(code); }
}

async function call(path: string, init?: RequestInit): Promise<Response> {
  let response: Response;
  try {
    // No targetAddressSpace: a browser that does not know the value refuses the call, and 127.0.0.1 says enough.
    response = await fetch(HELPER + path, init);
  } catch (e) {
    throw e instanceof DOMException && e.name === "AbortError" ? e : new ScanError("not_running");
  }
  if (!response.ok) throw new ScanError("failed");
  return response;
}

export const listScanners = async (): Promise<Scanner[]> => (await call("/scanners")).json() as Promise<Scanner[]>;

/** Scans, giving each page to `onPage` as it arrives. Throws a ScanError; the pages before it stay. */
export async function scanPages(settings: ScanSettings, onPage: (page: Page) => void, signal: AbortSignal): Promise<void> {
  const response = await call("/scan", { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(settings), signal });
  const reader = response.body!.pipeThrough(new TextDecoderStream()).getReader();
  let rest = "";
  for (;;) {
    const { done, value } = await reader.read();
    const lines = (rest + (value ?? "")).split("\n");
    rest = lines.pop()!;
    for (const text of lines.filter(Boolean)) {
      const line = JSON.parse(text) as Line;
      if (line.error) throw new ScanError(line.error);
      if (line.done) return;
      if (line.jpeg) onPage({ key: crypto.randomUUID?.() ?? String(Math.random()), jpeg: Uint8Array.from(atob(line.jpeg), (c) => c.charCodeAt(0)), dpi: line.dpi ?? 200 });
    }
    if (done) throw new ScanError("failed"); // the program stopped in the middle
  }
}

/** Width, height and number of colours of a JPEG, from its header. */
export function jpegSize(b: Uint8Array): { width: number; height: number; colours: number } {
  for (let i = 2; i + 9 < b.length && b[i] === 0xff;) {
    const marker = b[i + 1]!;
    if (marker >= 0xc0 && marker <= 0xcf && ![0xc4, 0xc8, 0xcc].includes(marker)) return { height: (b[i + 5]! << 8) | b[i + 6]!, width: (b[i + 7]! << 8) | b[i + 8]!, colours: b[i + 9]! };
    i += 2 + ((b[i + 2]! << 8) | b[i + 3]!);
  }
  throw new ScanError("failed");
}

/** One PDF of the pages, each at its real size. The JPEGs go in as they are, so nothing is lost and nothing leaves this PC to make it. */
export function toPdf(pages: Pick<Page, "jpeg" | "dpi">[]): Blob {
  const parts: (string | Uint8Array<ArrayBuffer>)[] = [];
  const offsets: number[] = [];
  let length = 0;
  const add = (part: string | Uint8Array<ArrayBuffer>) => { parts.push(part); length += part.length; }; // the text is plain ASCII: one byte a character
  const object = (id: number, head: string, body?: string | Uint8Array<ArrayBuffer>) => {
    offsets[id] = length;
    add(`${id} 0 obj\n${head}\n`);
    if (body !== undefined) { add("stream\n"); add(body); add("\nendstream\n"); }
    add("endobj\n");
  };
  add("%PDF-1.4\n");
  object(1, "<< /Type /Catalog /Pages 2 0 R >>");
  object(2, `<< /Type /Pages /Count ${pages.length} /Kids [${pages.map((_, i) => `${3 + i * 3} 0 R`).join(" ")}] >>`);
  pages.forEach(({ jpeg, dpi }, i) => {
    const id = 3 + i * 3;
    const { width, height, colours } = jpegSize(jpeg);
    const [w, h] = [width, height].map((n) => ((n * 72) / dpi).toFixed(2));
    const draw = `q ${w} 0 0 ${h} 0 0 cm /P Do Q`;
    object(id, `<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ${w} ${h}] /Resources << /XObject << /P ${id + 2} 0 R >> >> /Contents ${id + 1} 0 R >>`);
    object(id + 1, `<< /Length ${draw.length} >>`, draw);
    object(id + 2, `<< /Type /XObject /Subtype /Image /Width ${width} /Height ${height} /ColorSpace /${colours === 1 ? "DeviceGray" : "DeviceRGB"} /BitsPerComponent 8 /Filter /DCTDecode /Length ${jpeg.length} >>`, jpeg);
  });
  const start = length;
  add(`xref\n0 ${offsets.length}\n0000000000 65535 f \n${offsets.slice(1).map((o) => `${String(o).padStart(10, "0")} 00000 n \n`).join("")}trailer\n<< /Size ${offsets.length} /Root 1 0 R >>\nstartxref\n${start}\n%%EOF\n`);
  return new Blob(parts, { type: "application/pdf" });
}
