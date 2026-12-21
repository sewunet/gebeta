import { useTranslation } from "react-i18next";
import type { ItemDto } from "../lib/types";
import { tidy, written, type Written } from "../lib/units";

/** The unit of a line being typed: a choice when the item has more than one, else only the name of its stock unit. Shows what the quantity comes to in stock. */
export function UnitChoice({ item, value, qty, onChange }: { item: ItemDto | undefined; value: string; qty: string; onChange: (unit: string) => void }) {
  const { t } = useTranslation();
  if (!item) return null;
  if (!item.units?.length) return <span className="muted small unit-name">{item.uom}</span>;
  const unit = item.units.find((u) => u.name === value);
  return (
    <span className="unit-choice">
      <select aria-label={t("stock.uom")} value={value} onChange={(e) => onChange(e.target.value)}>
        <option value="">{item.uom}</option>
        {item.units.map((u) => <option key={u.name} value={u.name}>{u.name}</option>)}
      </select>
      {unit && Number(qty) > 0 && <span className="muted small nowrap">= {tidy(Number(qty) * unit.size).toLocaleString("en-US")} {item.uom}</span>}
    </span>
  );
}

/** A quantity as it was written, with the stock quantity under it when another unit was used. */
export function Qty({ line }: { line: Written & { uom?: string; qty: number } }) {
  const w = written(line);
  return <>{w.qty} {w.uom}{w.stock && <div className="muted small nowrap">{w.stock}</div>}</>;
}
