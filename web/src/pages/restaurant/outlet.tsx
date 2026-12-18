import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import type { OutletDto } from "../../lib/types";

const KEY = "gebeta.outlet";

export const birr = (n: number) => n.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
export const clock = (at: string) => new Date(at).toLocaleTimeString("en-GB", { timeZone: "Africa/Addis_Ababa", hour: "2-digit", minute: "2-digit" });

/** The dish's name in the language of the screen. */
export function useDishName() {
  const { i18n } = useTranslation();
  return (d: { name: string; amharicName?: string | null }) => (i18n.language === "am" && d.amharicName ? d.amharicName : d.name);
}

/** The outlet this device works at: remembered, so a tablet opens on its own restaurant. */
export function useOutlet() {
  const { company } = useSession();
  const [chosen, setChosen] = useState(() => localStorage.getItem(KEY));
  const outlets = useQuery({ queryKey: ["outlets", company?.id], queryFn: () => api<OutletDto[]>(`/api/restaurant/outlets?companyId=${company!.id}`), enabled: !!company });
  const active = outlets.data?.filter((o) => o.isActive);
  return { outlets, outlet: active?.find((o) => o.id === chosen) ?? active?.[0], choose: (id: string) => { localStorage.setItem(KEY, id); setChosen(id); } };
}

export function OutletPicker({ outlets, outlet, onChoose }: { outlets?: OutletDto[]; outlet: OutletDto; onChoose: (id: string) => void }) {
  const { t } = useTranslation();
  const active = outlets?.filter((o) => o.isActive) ?? [];
  return active.length < 2 ? <span className="muted">{outlet.name}</span>
    : <label>{t("rest.outlet")}<select value={outlet.id} onChange={(e) => onChoose(e.target.value)}>{active.map((o) => <option key={o.id} value={o.id}>{o.name}</option>)}</select></label>;
}
