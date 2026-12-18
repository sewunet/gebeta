import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import qrcode from "qrcode-generator";
import { api, post } from "../../lib/api";
import type { OutletDto, TableCodeDto } from "../../lib/types";
import { MessageStrip, confirmAction } from "../../ui/fiori";

function Qr({ text }: { text: string }) {
  const qr = qrcode(0, "M");
  qr.addData(text);
  qr.make();
  const n = qr.getModuleCount();
  const dark = Array.from({ length: n * n }, (_, i) => [i % n, Math.floor(i / n)] as const).filter(([x, y]) => qr.isDark(y, x)).map(([x, y]) => `M${x + 4} ${y + 4}h1v1h-1z`).join("");
  return <svg viewBox={`0 0 ${n + 8} ${n + 8}`} role="img" aria-label={text} shapeRendering="crispEdges"><rect width="100%" height="100%" fill="#fff" /><path d={dark} fill="#000" /></svg>;
}

/** Cards to print and put on the tables, in Amharic and English. */
export function TableCards() {
  const { t, i18n } = useTranslation();
  const { id } = useParams({ strict: false }) as { id: string };
  const queryClient = useQueryClient();
  const outlet = useQuery({ queryKey: ["outlet", id], queryFn: () => api<OutletDto>(`/api/restaurant/outlets/${id}`) });
  const codes = useQuery({ queryKey: ["table-codes", id], queryFn: () => post<TableCodeDto[]>(`/api/restaurant/outlets/${id}/table-codes`) });
  const renew = useMutation({ mutationFn: (tableId: string) => post<TableCodeDto[]>(`/api/restaurant/outlets/${id}/table-codes?renew=${tableId}`), onSuccess: (c) => queryClient.setQueryData(["table-codes", id], c) });
  const both = (key: string) => [i18n.getFixedT("am")(key), i18n.getFixedT("en")(key)] as const;
  const scan = both("guest.scan");
  const table = both("rest.table");
  return (
    <div className="order-page">
      <div className="no-print">
        <div className="rest-bar order-head"><Link to="/restaurant/outlets/$id" params={{ id }}>← {outlet.data?.name}</Link><h2>{t("rest.tableCards")}</h2><button type="button" disabled={!codes.data?.length} onClick={() => window.print()}>{t("rest.print")}</button></div>
        <MessageStrip tone="information">{t("rest.cardsAddress", { address: window.location.origin })}</MessageStrip>
        {["localhost", "127.0.0.1"].includes(window.location.hostname) && <MessageStrip tone="critical">{t("rest.cardsLocal")}</MessageStrip>}
        {[outlet, codes, renew].map((q, i) => q.isError && <MessageStrip key={i} tone="negative">{q.error.message}</MessageStrip>)}
        {codes.data?.length === 0 && <p className="muted">{t("rest.noRooms")}</p>}
      </div>
      <div className="table-cards">{codes.data?.map((c) => (
        <article key={c.tableId}><h3>{outlet.data?.name}</h3><Qr text={`${window.location.origin}/t/${c.code}`} /><p>{scan[0]}<br />{scan[1]}</p><strong>{table[0]} · {table[1]} {c.table}</strong>
          <button type="button" className="secondary no-print" disabled={renew.isPending} onClick={() => void confirmAction(t("rest.renewHint", { table: c.table }), t("rest.renewCode")).then((yes) => { if (yes) renew.mutate(c.tableId); })}>{t("rest.renewCode")}</button></article>))}</div>
    </div>
  );
}
