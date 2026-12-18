export type LetterCheck = {
  company: string; kind: "Letter" | "Memo"; number: string; date: string; isCancelled: boolean; confidential: boolean; to?: string | null; subject?: string | null; signer: string; signerTitle?: string | null;
  signedAt?: string | null; stampName?: string | null; sentOn?: string | null; sha256?: string | null;
};

/** The code in the address of a letter's QR code: /v/{code}. */
export const letterCodeOf = (path: string) => /^\/v\/([\w-]{22})\/?$/.exec(path)?.[1];

export const hex = (bytes: ArrayBuffer) => [...new Uint8Array(bytes)].map((b) => b.toString(16).padStart(2, "0")).join("");
