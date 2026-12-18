import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { api, post } from "../../lib/api";
import type { GuestRequestDto, OutletDto } from "../../lib/types";
import { MessageStrip } from "../../ui/fiori";
import { minutesSince } from "./order";
import { birr, useDishName } from "./outlet";

export const useGuestRequests = (outlet: OutletDto | undefined, enabled: boolean) => useQuery({
  queryKey: ["guest-requests", outlet?.id], queryFn: () => api<GuestRequestDto[]>(`/api/restaurant/outlets/${outlet!.id}/guest-requests`), enabled: enabled && !!outlet?.guestOrdering, refetchInterval: 8_000,
});

/** What guests asked with the QR code of their table; an order goes to the kitchen when the waiter accepts it. */
export function GuestRequests({ outlet, now }: { outlet: OutletDto; now: number }) {
  const { t } = useTranslation();
  const nameOf = useDishName();
  const queryClient = useQueryClient();
  const key = ["guest-requests", outlet.id];
  const requests = useGuestRequests(outlet, true);
  const answer = useMutation({
    mutationFn: ({ id, reason }: { id: string; reason?: string }) => post<boolean>(`/api/restaurant/guest-requests/${id}/${reason ? "refuse" : "accept"}`, reason ? { reason } : undefined),
    onSettled: () => { void queryClient.invalidateQueries({ queryKey: key }); void queryClient.invalidateQueries({ queryKey: ["restaurant-orders", outlet.id] }); },
  });
  if (!outlet.guestOrdering || (!requests.data?.length && !answer.isError)) return null;
  return (
    <section><h3>{t("rest.guestRequests")}</h3>
      {answer.isError && <MessageStrip tone="negative" onClose={() => answer.reset()}>{answer.error.message}</MessageStrip>}
      <ul className="guest-requests">{requests.data?.map((r) => (
        <li key={r.id}>
          <div><strong>{t("rest.table")} {r.table} · {t(`guest.kind.${r.kind}`)}</strong> <small className="muted">{t("rest.minutes", { count: minutesSince(r.at, now) })}{r.kind === "Order" && ` · ${t("rest.guestCount", { count: r.guests })} · ${birr(r.total)}`}</small>
            {r.dishes.map((d, i) => <div key={i}><b>{d.quantity} ×</b> {nameOf(d)} <small className="muted">{[...d.addOns.map((a) => `+ ${nameOf(a)}`), d.note].filter(Boolean).join(", ")}</small></div>)}</div>
          <div className="rest-bar"><button type="button" disabled={answer.isPending} onClick={() => answer.mutate({ id: r.id })}>{t(r.kind === "Order" ? "rest.acceptRequest" : "rest.done")}</button>
            {r.kind === "Order" && <form className="rest-bar" onSubmit={(e) => { e.preventDefault(); answer.mutate({ id: r.id, reason: String(new FormData(e.currentTarget).get("reason")) }); }}>
              <input name="reason" maxLength={200} required aria-label={t("rest.reason")} placeholder={t("rest.refuseExample")} /><button type="submit" className="secondary" disabled={answer.isPending}>{t("rest.refuseRequest")}</button></form>}</div>
        </li>))}</ul></section>
  );
}
