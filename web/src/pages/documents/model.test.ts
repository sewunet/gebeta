import { describe, expect, it } from "vitest";
import { addressee, choiceOf, letterOf, paragraphs, recipientName, stepsOf, toRecipient } from "./model";

describe("letters", () => {
  it("sends to a department or to a person, by the choice made", () => {
    expect(toRecipient("d:1")).toEqual({ departmentId: "1" });
    expect(toRecipient("u:2")).toEqual({ userId: "2" });
    expect(toRecipient("")).toBeNull();
    expect(toRecipient("d:")).toBeNull();
  });

  it("names the person once someone has the letter, the department until then", () => {
    expect(recipientName({ departmentName: "Finance" })).toBe("Finance");
    expect(recipientName({ departmentName: null, userName: "Almaz" })).toBe("Almaz");
    expect(recipientName(null)).toBeNull();
  });

  it("finds a recipient's choice in the list again", () => {
    for (const choice of ["d:1", "u:2"]) expect(choiceOf(toRecipient(choice)!)).toBe(choice);
  });

  it("names who a letter or a memo goes to", () => {
    expect(addressee({ kind: "Letter", toName: "Ministry", to: [] })).toBe("Ministry");
    expect(addressee({ kind: "Memo", to: [{ departmentName: "Finance" }, { userName: "Almaz" }] })).toBe("Finance, Almaz");
  });

  it("starts a paragraph at an empty line and keeps single line ends inside it", () => {
    expect(paragraphs("Dear Sir,\n\n\nFirst line\nsecond line\n \nYours\n")).toEqual(["Dear Sir,", "First line\nsecond line", "Yours"]);
  });

  it("offers the step that moves the letter on before the others", () => {
    const none = { correct: false, submit: false, takeBack: false, approve: false, sign: false, sendBack: false, number: false, finalise: false, dispatch: false, deliver: false, cancel: false };
    expect(stepsOf({ ...none, sendBack: true, approve: true })).toEqual(["approve", "send-back"]);
    expect(stepsOf({ ...none, cancel: true, number: true, sendBack: true })).toEqual(["number", "send-back", "cancel"]);
  });

  it("leaves empty fields out of the letter", () => {
    const f = new FormData();
    for (const [k, v] of Object.entries({ senderName: " Ministry ", subject: "Audit", senderReference: " ", receivedOn: "2026-12-18", channel: "Hand", urgency: "Normal", enclosures: "" })) f.set(k, v);
    expect(letterOf(f)).toMatchObject({ senderName: "Ministry", senderReference: null, letterDate: null, replyBy: null, enclosures: 0, confidential: false });
    f.set("confidential", "on");
    expect(letterOf(f).confidential).toBe(true);
  });
});
