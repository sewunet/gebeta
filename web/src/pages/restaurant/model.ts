import type { DiningTableDto, RoomDto } from "../../lib/types";

export const GRID_COLUMNS = 12;

/** The first free place on the plan, row by row, so a new table never lands on another. */
export function freePlace(tables: Pick<DiningTableDto, "x" | "y">[]): { x: number; y: number } {
  const taken = new Set(tables.map((t) => `${t.x},${t.y}`));
  for (let y = 0; ; y++) for (let x = 0; x < GRID_COLUMNS; x++) if (!taken.has(`${x},${y}`)) return { x, y };
}

/** The next table number in the outlet: one above the highest name that is a number. */
export function nextTableName(rooms: Pick<RoomDto, "tables">[]): string {
  const numbers = rooms.flatMap((r) => r.tables).map((t) => Number(t.name)).filter((n) => Number.isInteger(n) && n > 0);
  return String(Math.max(0, ...numbers) + 1);
}
