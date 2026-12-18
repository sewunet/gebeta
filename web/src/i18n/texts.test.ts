import { describe, expect, it } from "vitest";
import am from "./am.json";
import en from "./en.json";

const keys = (o: object, at = ""): string[] => Object.entries(o).flatMap(([k, v]) => (v && typeof v === "object" && !Array.isArray(v) ? keys(v as object, `${at}${k}.`) : [`${at}${k}`]));
const sources = import.meta.glob<string>("../**/*.{ts,tsx}", { query: "?raw", import: "default", eager: true });

/** Two screens once shared a section name, and the later one silently took the texts of the earlier: its users saw "mr.raise" on a button. */
describe("texts", () => {
  const known = keys(en);
  // "a.b.c" and what it stands under: "a.", "a.b."
  const exact = new Set(known.flatMap((k) => [k, k.replace(/_(one|other)$/, "")]));
  const groups = new Set(known.flatMap((k) => k.split(".").slice(0, -1).map((_, i, parts) => `${parts.slice(0, i + 1).join(".")}.`)));
  it("are the same in English and Amharic", () => expect(keys(am).sort()).toEqual([...known].sort()));
  it("exist for every key a screen asks for", () => {
    const missing = Object.entries(sources).filter(([file]) => !file.includes(".test.")).flatMap(([file, code]) => [
      ...[...code.matchAll(/\bt\(\s*(?:[^"`()]*\? )?"([\w.]+)"(?: : "([\w.]+)")?/g)].flatMap((m) => [m[1], m[2]]).filter((k): k is string => !!k && k.includes("."))
        .filter((k) => !exact.has(k) && !groups.has(`${k}.`)),
      ...[...code.matchAll(/\bt\(\s*`([\w.]+\.)\$\{/g)].map((m) => m[1]!).filter((k) => !groups.has(k)),
    ].map((k) => `${file}: ${k}`));
    expect(missing).toEqual([]);
  });
});
