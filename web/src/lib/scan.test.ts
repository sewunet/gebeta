import { afterEach, describe, expect, it, vi } from "vitest";
import { jpegSize, scanPages, toPdf, type Page } from "./scan";

const jpeg = (width: number, height: number, colours = 3) => new Uint8Array([0xff, 0xd8, 0xff, 0xe0, 0, 4, 1, 1, 0xff, 0xc0, 0, 11, 8, height >> 8, height & 255, width >> 8, width & 255, colours, 1, 0x11, 0]);
const settings = { scannerId: "x", source: "Auto", dpi: 200, colour: true } as const;
const answer = (...chunks: string[]) => vi.stubGlobal("fetch", async () => new Response(new ReadableStream({ start(c) { for (const x of chunks) c.enqueue(new TextEncoder().encode(x)); c.close(); } })));

describe("scanning", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("takes pages as they come, however the lines are cut, until the end", async () => {
    answer('{"jpeg":"AQ', 'I=","dpi":300}\n{"jpeg":"Aw=="}', '\n{"done":true}\n');
    const pages: Page[] = [];
    await scanPages(settings, (p) => pages.push(p), new AbortController().signal);
    expect(pages.map((p) => [[...p.jpeg], p.dpi])).toEqual([[[1, 2], 300], [[3], 200]]);
  });

  it("keeps the pages before a problem, and notices when the program stops or is not there", async () => {
    const pages: Page[] = [];
    const scan = () => scanPages(settings, (p) => pages.push(p), new AbortController().signal);
    answer('{"jpeg":"Aw=="}\n{"error":"paper_jam"}\n');
    await expect(scan()).rejects.toMatchObject({ code: "paper_jam" });
    expect(pages).toHaveLength(1);
    answer('{"jpeg":"Aw=="}\n');
    await expect(scan()).rejects.toMatchObject({ code: "failed" });
    vi.stubGlobal("fetch", () => Promise.reject(new TypeError("Failed to fetch")));
    await expect(scan()).rejects.toMatchObject({ code: "not_running" });
  });

  it("makes a PDF whose pages have their real size and whose index is right", async () => {
    expect(jpegSize(jpeg(1654, 2339, 1))).toEqual({ width: 1654, height: 2339, colours: 1 });
    const bytes = new Uint8Array(await toPdf([{ jpeg: jpeg(1654, 2339), dpi: 200 }, { jpeg: jpeg(800, 400, 1), dpi: 100 }]).arrayBuffer());
    const text = String.fromCharCode(...bytes);
    expect(text).toContain("/Count 2");
    expect(text).toContain("/MediaBox [0 0 595.44 842.04]");
    expect(text).toContain("/DeviceGray");
    const start = Number(/startxref\n(\d+)/.exec(text)![1]);
    expect(text.slice(start, start + 4)).toBe("xref");
    const index = [...text.slice(start).matchAll(/(\d{10}) 00000 n/g)].map((m) => Number(m[1]));
    expect(index).toHaveLength(8);
    index.forEach((at, i) => expect(text.slice(at).startsWith(`${i + 1} 0 obj`)).toBe(true));
  });
});
