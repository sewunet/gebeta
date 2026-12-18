import { describe, expect, it } from "vitest";
import { nextZoom, viewable } from "./viewer";

describe("the file viewer", () => {
  it("shows PDFs and pictures and nothing that could run", () => {
    expect(["application/pdf", "image/png", "image/jpeg", "image/webp"].map(viewable)).toEqual(["pdf", "image", "image", "image"]);
    expect(["text/html", "image/svg+xml", "text/csv", "application/pdf; x", ""].map(viewable)).toEqual([null, null, null, null, null]);
  });
  it("zooms in steps and stops at both ends", () => {
    expect([nextZoom(1, 1), nextZoom(1, -1), nextZoom(3, 1), nextZoom(0.5, -1)]).toEqual([1.25, 0.75, 3, 0.5]);
  });
});
