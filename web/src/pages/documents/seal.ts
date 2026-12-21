import { userManager } from "../../lib/auth";

/** Keycloak's "when did this person last type their password", from the access token; 0 when it does not say. */
export function passwordTypedAt(accessToken: string | undefined): number {
  try {
    const part = accessToken!.split(".")[1]!.replace(/-/g, "+").replace(/_/g, "/");
    return ((JSON.parse(atob(part)) as { auth_time?: number }).auth_time ?? 0) * 1000;
  } catch { return 0; }
}

/** The API wants the password typed within 5 minutes; a minute is kept for the work itself. */
export const isFresh = (typedAt: number, now: number) => now - typedAt < 4 * 60_000;

/** Goes on when the password was typed just now; otherwise asks for it and comes back to `returnTo`, and answers false. */
export async function passwordFresh(returnTo: string): Promise<boolean> {
  const user = await userManager.getUser();
  if (isFresh(passwordTypedAt(user?.access_token), Date.now())) return true;
  await userManager.signinRedirect({ state: returnTo, prompt: "login", max_age: 0 });
  return false;
}

/** Makes the white of the paper transparent and keeps the ink, so that a stamp does not cover what it is put over. Changes the pixels (RGBA) in place. */
export function clearPaper(pixels: Uint8ClampedArray) {
  for (let i = 0; i < pixels.length; i += 4) {
    const ink = 255 - Math.min(pixels[i]!, pixels[i + 1]!, pixels[i + 2]!); // coloured ink is dark in at least one colour
    const keep = Math.min(1, Math.max(0, (ink - 40) / 60)); // paper in a photo is grey rather than white
    pixels[i + 3] = Math.round(pixels[i + 3]! * keep);
  }
}

/** The part of a picture that has ink, or null when there is none. */
export function inkBox(pixels: Uint8ClampedArray, width: number, height: number) {
  let [left, top, right, bottom] = [width, height, -1, -1];
  for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) if (pixels[(y * width + x) * 4 + 3]! > 30) {
    left = Math.min(left, x); right = Math.max(right, x); top = Math.min(top, y); bottom = Math.max(bottom, y);
  }
  return right < 0 ? null : { left, top, width: right - left + 1, height: bottom - top + 1 };
}

const LARGEST = 900;

/** A chosen picture on a canvas, at most 900 pixels a side. */
export async function toCanvas(file: Blob): Promise<HTMLCanvasElement> {
  const picture = await createImageBitmap(file);
  const scale = Math.min(1, LARGEST / Math.max(picture.width, picture.height));
  const canvas = document.createElement("canvas");
  canvas.width = Math.max(1, Math.round(picture.width * scale));
  canvas.height = Math.max(1, Math.round(picture.height * scale));
  canvas.getContext("2d")!.drawImage(picture, 0, 0, canvas.width, canvas.height);
  return canvas;
}

/** Only the ink of a canvas, cut to size, as a PNG; null when nothing is on it. */
export async function inkOf(canvas: HTMLCanvasElement, paper: boolean): Promise<Blob | null> {
  const data = canvas.getContext("2d")!.getImageData(0, 0, canvas.width, canvas.height);
  if (paper) clearPaper(data.data);
  const box = inkBox(data.data, canvas.width, canvas.height);
  if (!box) return null;
  const out = document.createElement("canvas");
  out.width = Math.max(20, box.width);
  out.height = Math.max(20, box.height);
  out.getContext("2d")!.putImageData(data, -box.left, -box.top, box.left, box.top, box.width, box.height);
  return new Promise((resolve) => out.toBlob(resolve, "image/png"));
}
