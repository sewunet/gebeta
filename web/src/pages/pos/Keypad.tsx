import { Delete } from "lucide-react";
import { useTranslation } from "react-i18next";
import { press } from "./pos";

/** Numbers to tap, so that no keyboard covers half the tablet. */
export function Keypad({ value, onChange, disabled }: { value: string; onChange: (v: string) => void; disabled?: boolean }) {
  const { t } = useTranslation();
  return <div className="keypad">{["1", "2", "3", "4", "5", "6", "7", "8", "9", ".", "0", "back"].map((k) => (
    <button key={k} type="button" disabled={disabled} aria-label={k === "back" ? t("pos.erase") : undefined} onClick={() => onChange(press(value, k))}>{k === "back" ? <Delete size={24} aria-hidden="true" /> : k}</button>))}</div>;
}

/** A row of one more and one less around a number. */
export function Stepper({ value, onChange, min = 1, max = 1000, label, disabled }: { value: number; onChange: (v: number) => void; min?: number; max?: number; label: string; disabled?: boolean }) {
  const { t } = useTranslation();
  const set = (by: number) => onChange(Math.min(max, Math.max(min, Math.round((value + by) * 1000) / 1000)));
  return <span className="stepper"><button type="button" disabled={disabled || value <= min} aria-label={`${t("rest.less")}: ${label}`} onClick={() => set(-1)}>−</button><b aria-live="polite">{value}</b>
    <button type="button" disabled={disabled || value >= max} aria-label={`${t("rest.more")}: ${label}`} onClick={() => set(1)}>+</button></span>;
}
