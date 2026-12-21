/** Rights are named area.resource.action ("core.items.edit"). These turn a role's list of them into the grid people read, and back. */

export type RightsRow = { resource: string; read: boolean; create: boolean; edit: boolean; /** Documents are cancelled, other records deleted. */ remove?: "delete" | "cancel"; others: string[] };
export type RightsArea = { area: string; rows: RightsRow[]; rights: string[] };

const COLUMNS = ["read", "create", "edit", "delete", "cancel"];
const split = (right: string) => { const at = right.lastIndexOf("."); return [right.slice(0, at), right.slice(at + 1)] as const; };

export const covers = (granted: string, right: string) => granted === "*" || granted === right || (granted.endsWith(".*") && right.startsWith(granted.slice(0, -1)));

/** Every right that exists here, by area and kind of record, in the order the modules give them. */
export function areasOf(catalogue: string[]): RightsArea[] {
  const areas = new Map<string, Map<string, string[]>>();
  for (const right of catalogue) {
    const [resource, action] = split(right), area = resource.split(".")[0]!;
    if (!areas.has(area)) areas.set(area, new Map());
    const rows = areas.get(area)!;
    rows.set(resource, [...(rows.get(resource) ?? []), action]);
  }
  return [...areas].map(([area, rows]) => ({
    area,
    rights: [...rows].flatMap(([resource, actions]) => actions.map((a) => `${resource}.${a}`)),
    rows: [...rows].map(([resource, actions]) => ({
      resource, read: actions.includes("read"), create: actions.includes("create"), edit: actions.includes("edit"),
      remove: actions.includes("delete") ? "delete" as const : actions.includes("cancel") ? "cancel" as const : undefined,
      others: actions.filter((a) => !COLUMNS.includes(a)),
    })),
  }));
}

/** What is ticked: whole areas (which grow with later versions), single rights, and rights of a module that is not installed now, which are kept. */
export type Picked = { whole: string[]; rights: string[]; unknown: string[] };

export function unpack(permissions: string[], areas: RightsArea[]): Picked {
  const whole = areas.filter((a) => permissions.some((p) => p === "*" || p === `${a.area}.*`)).map((a) => a.area);
  const all = areas.flatMap((a) => a.rights);
  return {
    whole,
    rights: all.filter((r) => permissions.some((p) => covers(p, r))),
    unknown: permissions.filter((p) => p !== "*" && !all.some((r) => covers(p, r))),
  };
}

export const pack = (picked: Picked) => [...picked.whole.map((a) => `${a}.*`), ...picked.rights.filter((r) => !picked.whole.includes(r.split(".")[0]!)), ...picked.unknown];

/** Ticks or clears one right. Anything else on a record needs View with it, so View comes along, and clearing View clears the record. */
export function toggle(picked: Picked, right: string, on: boolean, areas: RightsArea[]): Picked {
  const [resource, action] = split(right), all = new Set(areas.flatMap((a) => a.rights)), next = new Set(picked.rights);
  if (on) {
    next.add(right);
    if (all.has(`${resource}.read`)) next.add(`${resource}.read`);
  } else if (action === "read") {
    for (const r of picked.rights) if (split(r)[0] === resource) next.delete(r);
  } else next.delete(right);
  return { ...picked, rights: [...next] };
}

/** Ticks or clears everything in an area. Clearing leaves nothing of it. */
export function toggleArea(picked: Picked, area: RightsArea, on: boolean): Picked {
  const others = picked.rights.filter((r) => !area.rights.includes(r));
  return { ...picked, whole: on ? [...picked.whole.filter((a) => a !== area.area), area.area] : picked.whole.filter((a) => a !== area.area), rights: on ? [...others, ...area.rights] : others };
}
