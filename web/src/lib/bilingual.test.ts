import { describe, expect, it } from "vitest";
import { inLanguage } from "./bilingual";

describe("a message in both languages", () => {
  const both = "New letter · አዲስ ደብዳቤ: IN-2019-00012";
  it("shows the reader's half with the number", () => {
    expect(inLanguage(both, false)).toBe("New letter: IN-2019-00012");
    expect(inLanguage(both, true)).toBe("አዲስ ደብዳቤ: IN-2019-00012");
    expect(inLanguage("Confidential · ሚስጥራዊ", true)).toBe("ሚስጥራዊ");
  });
  it("leaves a message in one language alone", () => {
    for (const text of ["SINV-2019-00001: Abay Trading, 9 days overdue", "Cement · 50 kg: below 20", "ሲሚንቶ · 50 kg"]) expect(inLanguage(text, true)).toBe(text);
  });
});
