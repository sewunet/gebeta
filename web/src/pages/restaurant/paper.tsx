import { useRef, useState, type ReactNode } from "react";
import { flushSync } from "react-dom";

/** Prints on a roll of 80 mm paper: each `section` of the content is one slip. Put `sheet` on the page, outside what is marked no-print. */
export function usePaper() {
  const ref = useRef<HTMLDivElement>(null);
  const [content, setContent] = useState<ReactNode>(null);
  const print = (slips: ReactNode) => {
    flushSync(() => setContent(slips));
    // A roll has no page length: cut after the longest slip instead of feeding a whole sheet.
    const tallest = Math.max(...[...ref.current!.querySelectorAll("section")].map((s) => s.getBoundingClientRect().height));
    ref.current!.querySelector("style")!.textContent = `@page roll { size: 80mm ${Math.max(60, Math.ceil((tallest / 96) * 25.4) + 12)}mm; margin: 3mm; }`;
    window.print();
  };
  return { print, sheet: <div className="roll-print" aria-hidden="true" ref={ref}><style />{content}</div> };
}
