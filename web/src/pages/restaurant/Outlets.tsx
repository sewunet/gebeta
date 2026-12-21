import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { useItems } from "../../lib/queries";
import { SERVICE_TYPES, can, rightsOn, type AccountDto, type DiningTableDto, type MenuDto, type OfferedMenuDto, type OutletDto, type RoomDto, type ServiceType, type StationDto } from "../../lib/types";
import { Dialog, Fields, ListReport, MessageStrip, ObjectPage, ObjectStatus } from "../../ui/fiori";
import { GRID_COLUMNS, freePlace, nextTableName } from "./model";
import { DateField } from "../../app/DateField";

type Draft<T> = Omit<T, "id"> & { id?: string };

export function useMenus() {
  const { company } = useSession();
  return useQuery({ queryKey: ["restaurant-menus", company?.id], queryFn: () => api<MenuDto[]>(`/api/restaurant/menus?companyId=${company!.id}`), enabled: !!company });
}

function OutletForm({ id, outlet, onSave }: { id: string; outlet?: OutletDto; onSave: (body: object) => void }) {
  const { t } = useTranslation();
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    onSave({
      code: f.get("code"), name: f.get("name"), address: f.get("address") || null, phone: f.get("phone") || null, services: f.getAll("services"),
      dayStartsAt: `${String(f.get("dayStartsAt")).slice(0, 5)}:00`, serviceChargePercent: Number(f.get("serviceChargePercent")),
      pricesIncludeCharges: f.get("pricesIncludeCharges") === "true", fastingRule: f.get("fastingRule"), fiscalMachineNumber: f.get("fiscalMachineNumber") || null,
      isActive: outlet ? f.get("isActive") === "on" : true,
    });
  };
  return (
    <form id={id} className="dialog-form" onSubmit={onSubmit}>
      <label>{t("rest.code")}<input name="code" defaultValue={outlet?.code} maxLength={20} required placeholder="BOLE" /></label>
      <label>{t("fields.name")}<input name="name" defaultValue={outlet?.name} maxLength={140} required /></label>
      <label>{t("branches.address")}<input name="address" defaultValue={outlet?.address ?? ""} maxLength={300} placeholder={t("rest.addressExample")} /></label>
      <label>{t("branches.phone")}<input name="phone" type="tel" defaultValue={outlet?.phone ?? ""} maxLength={30} /></label>
      <fieldset className="check-list"><legend>{t("rest.services")}</legend>
        {SERVICE_TYPES.map((s) => <label key={s} className="check"><input type="checkbox" name="services" value={s}
          defaultChecked={outlet ? outlet.services.includes(s) : s !== "Delivery"} /> {t(`rest.service.${s}`)}</label>)}
      </fieldset>
      <label>{t("rest.serviceCharge")}<input name="serviceChargePercent" type="number" min={0} max={25} step="0.01" defaultValue={outlet?.serviceChargePercent ?? 0} required /></label>
      <label>{t("rest.prices")}<select name="pricesIncludeCharges" defaultValue={String(outlet?.pricesIncludeCharges ?? false)}>
        <option value="false">{t("rest.pricesPlus")}</option><option value="true">{t("rest.pricesInclusive")}</option></select></label>
      <label>{t("rest.fastingRule")}<select name="fastingRule" defaultValue={outlet?.fastingRule ?? "ShowFastingFirst"}>
        <option value="ShowFastingFirst">{t("rest.rule.ShowFastingFirst")}</option><option value="FastingOnly">{t("rest.rule.FastingOnly")}</option></select></label>
      <label>{t("rest.dayStarts")}<input name="dayStartsAt" type="time" defaultValue={outlet?.dayStartsAt.slice(0, 5) ?? "05:00"} required /></label>
      <p className="muted small">{t("rest.dayStartsHint")}</p>
      <label>{t("rest.fiscalMachine")}<input name="fiscalMachineNumber" defaultValue={outlet?.fiscalMachineNumber ?? ""} maxLength={40} /></label>
      {outlet && <label className="check"><input type="checkbox" name="isActive" defaultChecked={outlet.isActive} /> {t("grades.active")}</label>}
    </form>
  );
}

/** The company's restaurants, cafés and bars. */
export function Outlets() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [creating, setCreating] = useState(false);
  const outlets = useQuery({ queryKey: ["outlets", company?.id], queryFn: () => api<OutletDto[]>(`/api/restaurant/outlets?companyId=${company!.id}`), enabled: !!company });
  const create = useMutation({
    mutationFn: (outlet: object) => post<OutletDto>("/api/restaurant/outlets", { companyId: company!.id, outlet }),
    onSuccess: () => { setCreating(false); void queryClient.invalidateQueries({ queryKey: ["outlets"] }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  return (
    <>
      <ListReport title={t("nav.outlets")} tableTitle={t("nav.outlets")} count={outlets.data?.length ?? 0}
        messages={<>{outlets.isError && <MessageStrip tone="negative">{outlets.error.message}</MessageStrip>}<MessageStrip tone="information">{t("rest.outletsHint")}</MessageStrip></>}
        toolbar={can(me, "restaurant.setup.create") && <button onClick={() => { create.reset(); setCreating(true); }}>{t("rest.newOutlet")}</button>}>
        {outlets.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("rest.code")}</th><th>{t("fields.name")}</th><th>{t("rest.services")}</th><th className="num">{t("rest.tables")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{outlets.data.map((o) => (
              <tr key={o.id}>
                <td data-label={t("rest.code")}><Link to="/restaurant/outlets/$id" params={{ id: o.id }}>{o.code}</Link></td>
                <td data-label={t("fields.name")}>{o.name}</td>
                <td data-label={t("rest.services")}>{o.services.map((s) => t(`rest.service.${s}`)).join(", ")}</td>
                <td data-label={t("rest.tables")} className="num">{o.rooms.reduce((n, r) => n + r.tables.length, 0)}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={o.isActive ? "positive" : "neutral"}>{t(o.isActive ? "grades.active" : "grades.inactive")}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{outlets.isPending ? t("common.loading") : t("rest.noOutlets")}</div>}
      </ListReport>
      <Dialog open={creating} title={t("rest.newOutlet")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="outlet" disabled={create.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <OutletForm id="outlet" onSave={create.mutate} />
        {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
      </Dialog>
    </>
  );
}

/** One outlet: how it charges, its floor plan, its stations and the menus it uses. */
export function OutletDetail() {
  const { t } = useTranslation();
  const { id } = useParams({ strict: false }) as { id: string };
  const { me } = useSession();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState(false);
  const [notice, setNotice] = useState(false);
  const outlet = useQuery({ queryKey: ["outlet", id], queryFn: () => api<OutletDto>(`/api/restaurant/outlets/${id}`) });
  const save = useMutation({
    mutationFn: ({ part, body }: { part: "" | "/floor" | "/stations" | "/menus" | "/accounts" | "/store" | "/guest-ordering"; body: object }) => put<OutletDto>(`/api/restaurant/outlets/${id}${part}`, body),
    onSuccess: (o) => {
      queryClient.setQueryData(["outlet", id], o);
      void queryClient.invalidateQueries({ queryKey: ["outlets"] });
      void queryClient.invalidateQueries({ queryKey: ["offered-menu", id] });
      setEditing(false);
      setNotice(true);
    },
    onMutate: () => setNotice(false),
  });
  if (outlet.isError) return <MessageStrip tone="negative">{outlet.error.message}</MessageStrip>;
  if (!outlet.data) return <p>{t("common.loading")}</p>;
  const o = outlet.data;
  const may = rightsOn(me, "restaurant.setup");
  return (
    <>
      <ObjectPage title={o.name} subtitle={o.code} breadcrumb={<Link to="/restaurant/outlets">{t("nav.outlets")}</Link>}
        status={<ObjectStatus tone={o.isActive ? "positive" : "neutral"}>{t(o.isActive ? "grades.active" : "grades.inactive")}</ObjectStatus>}
        actions={may.edit && <button onClick={() => { save.reset(); setEditing(true); }}>{t("ui.edit")}</button>}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(false)}>{t("ui.saved")}</MessageStrip>}
          {save.isError && !editing && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </>}
        sections={[
          { id: "general", title: t("ui.general"), content: <Fields items={[
            { label: t("rest.services"), value: o.services.map((s) => t(`rest.service.${s}`)).join(", ") },
            { label: t("rest.serviceCharge"), value: `${o.serviceChargePercent}%` },
            { label: t("rest.tax"), value: t(`rest.taxName.${o.taxName}`, { percent: o.taxPercent }) },
            { label: t("rest.prices"), value: t(o.pricesIncludeCharges ? "rest.pricesInclusive" : "rest.pricesPlus") },
            { label: t("rest.fastingRule"), value: t(`rest.rule.${o.fastingRule}`) },
            { label: t("rest.dayStarts"), value: o.dayStartsAt.slice(0, 5) },
            { label: t("rest.fiscalMachine"), value: o.fiscalMachineNumber ?? "—" },
            { label: t("branches.address"), value: o.address ?? "—" },
            { label: t("branches.phone"), value: o.phone ?? "—" },
          ]} /> },
          { id: "offer", title: t("rest.offered"), content: <Offered outlet={o} /> },
          { id: "menus", title: t("rest.menusUsed"), content: <MenuChoice key={JSON.stringify([o.menuId, o.serviceMenus, o.rooms, o.services])} outlet={o} manage={may.edit} saving={save.isPending} onSave={(body) => save.mutate({ part: "/menus", body })} /> },
          { id: "floor", title: t("rest.floor"), hidden: !o.services.includes("DineIn"),
            content: <Floor key={JSON.stringify(o.rooms)} outlet={o} manage={may.edit} saving={save.isPending} onSave={(rooms) => save.mutate({ part: "/floor", body: { rooms } })} /> },
          { id: "stations", title: t("rest.stations"),
            content: <Stations key={JSON.stringify(o.stations)} outlet={o} manage={may.edit} saving={save.isPending} onSave={(stations) => save.mutate({ part: "/stations", body: { stations } })} /> },
          { id: "qr", title: t("rest.guestOrdering"), hidden: !o.services.includes("DineIn"), content: <>
            <p className="muted small">{t("rest.guestOrderingHint")}</p>
            <div className="rest-bar"><ObjectStatus tone={o.guestOrdering ? "positive" : "neutral"}>{t(o.guestOrdering ? "rest.orderingOn" : "rest.orderingOff")}</ObjectStatus>
              {may.edit && <button type="button" className="secondary" disabled={save.isPending} onClick={() => save.mutate({ part: "/guest-ordering", body: { enabled: !o.guestOrdering } })}>{t(o.guestOrdering ? "rest.turnOff" : "rest.turnOn")}</button>}
              {may.edit && o.guestOrdering && <Link to="/restaurant/outlets/$id/cards" params={{ id: o.id }}>{t("rest.tableCards")}</Link>}</div></> },
          { id: "store", title: t("rest.store"),
            content: <Store key={o.warehouseId ?? ""} outlet={o} manage={may.edit} saving={save.isPending} onSave={(body) => save.mutate({ part: "/store", body })} /> },
          { id: "accounts", title: t("rest.accounts"),
            content: <Accounts key={JSON.stringify(o.accounts)} outlet={o} manage={may.edit} saving={save.isPending} onSave={(body) => save.mutate({ part: "/accounts", body })} /> },
        ]} />
      <Dialog open={editing} title={o.name} onClose={() => setEditing(false)}
        footer={<><button type="submit" form="outlet-edit" disabled={save.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setEditing(false)}>{t("common.cancel")}</button></>}>
        <OutletForm id="outlet-edit" outlet={o} onSave={(body) => save.mutate({ part: "", body })} />
        {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
      </Dialog>
    </>
  );
}

/** The warehouse in Stock the outlet's ingredients come from. */
function Store({ outlet, manage, saving, onSave }: { outlet: OutletDto; manage: boolean; saving: boolean; onSave: (body: object) => void }) {
  const { t } = useTranslation();
  const [chosen, setChosen] = useState(outlet.warehouseId ?? "");
  const stores = useQuery({ queryKey: ["restaurant-stores", outlet.companyId], queryFn: () => api<{ id: string; code: string; name: string }[]>(`/api/restaurant/stores?companyId=${outlet.companyId}`) });
  return (
    <form className="dialog-form" onSubmit={(e) => { e.preventDefault(); onSave({ warehouseId: chosen || null }); }}>
      <p className="muted small">{t("rest.storeHint")}</p>
      {stores.isError && <MessageStrip tone="negative">{stores.error.message}</MessageStrip>}
      {stores.data?.length === 0 ? <p className="muted">{t("rest.noStores")}</p> : (
        <label>{t("rest.store")}<select value={chosen} disabled={!manage} onChange={(e) => setChosen(e.target.value)}>
          <option value="">{t("rest.notTracked")}</option>{stores.data?.map((s) => <option key={s.id} value={s.id}>{s.code} · {s.name}</option>)}</select></label>)}
      {manage && !!stores.data?.length && <div><button type="submit" disabled={saving || chosen === (outlet.warehouseId ?? "")}>{t("common.save")}</button></div>}
    </form>
  );
}

const ACCOUNTS = ["sales", "serviceCharge", "cash", "telebirr", "cbeBirr", "card", "bank", "shortage", "surplus", "ingredients", "waste"] as const;

/** Where the outlet's sales go in the books when a shift closes. */
function Accounts({ outlet, manage, saving, onSave }: { outlet: OutletDto; manage: boolean; saving: boolean; onSave: (accounts: object) => void }) {
  const { t } = useTranslation();
  const { me } = useSession();
  const chart = useQuery({
    queryKey: ["accounts", outlet.companyId], queryFn: () => api<AccountDto[]>(`/api/accounting/accounts?companyId=${outlet.companyId}`),
    enabled: can(me, "accounting.accounts.read"), retry: false,
  });
  const name = (code: string) => chart.data?.find((a) => a.code === code)?.name;
  return (
    <form className="dialog-form" onSubmit={(e) => { e.preventDefault(); onSave(Object.fromEntries(new FormData(e.currentTarget))); }}>
      <p className="muted small">{t("rest.accountsHint")}</p>
      {ACCOUNTS.map((a) => (
        <label key={a}>{t(`rest.account.${a}`)}<input name={a} defaultValue={outlet.accounts[a]} list="outlet-accounts" maxLength={20} required disabled={!manage} />
          {name(outlet.accounts[a]) && <small className="muted">{name(outlet.accounts[a])}</small>}</label>
      ))}
      <datalist id="outlet-accounts">{chart.data?.filter((a) => !a.isGroup).map((a) => <option key={a.code} value={a.code}>{a.name}</option>)}</datalist>
      {manage && <button type="submit" disabled={saving}>{t("common.save")}</button>}
    </form>
  );
}

/** The menu as a guest gets it on a day, with what each dish costs them. */
function Offered({ outlet }: { outlet: OutletDto }) {
  const { t, i18n } = useTranslation();
  const [service, setService] = useState<ServiceType>(outlet.services[0]!);
  const [roomId, setRoomId] = useState("");
  const [date, setDate] = useState("");
  const chosen = outlet.services.includes(service) ? service : outlet.services[0]!;
  const room = chosen === "DineIn" && outlet.rooms.some((r) => r.id === roomId) ? roomId : "";
  const hasMenu = !!(outlet.menuId || outlet.serviceMenus.length || outlet.rooms.some((r) => r.menuId));
  const menu = useQuery({
    queryKey: ["offered-menu", outlet.id, chosen, room, date],
    queryFn: () => api<OfferedMenuDto>(`/api/restaurant/outlets/${outlet.id}/menu?service=${chosen}${room && `&roomId=${room}`}${date && `&date=${date}`}`),
    enabled: hasMenu, retry: false,
  });
  if (!hasMenu) return <p className="muted">{t("rest.noMenuYet")}</p>;
  const amharic = i18n.language.startsWith("am");
  const m = menu.data;
  return (
    <>
      <div className="rest-bar">
        <label>{t("rest.services")}<select value={chosen} onChange={(e) => setService(e.target.value as ServiceType)}>
          {outlet.services.map((s) => <option key={s} value={s}>{t(`rest.service.${s}`)}</option>)}</select></label>
        {chosen === "DineIn" && outlet.rooms.length > 0 && <label>{t("rest.room")}<select value={room} onChange={(e) => setRoomId(e.target.value)}>
          <option value="">{t("ui.all")}</option>{outlet.rooms.map((r) => <option key={r.id} value={r.id}>{r.name}</option>)}</select></label>}
        <label>{t("attendance.date")}<DateField value={date || m?.date || ""} onChange={(e) => setDate(e.target.value)} /></label>
      </div>
      {menu.isError && <MessageStrip tone="negative">{menu.error.message}</MessageStrip>}
      {m?.fast && <MessageStrip tone="information">{t("rest.fastToday", { fast: amharic ? m.fast.amharicName : m.fast.name })}</MessageStrip>}
      {m && (m.dishes.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("rest.dish")}</th><th>{t("rest.section")}</th><th>{t("rest.station")}</th><th className="num">{t("rest.net")}</th>
            <th className="num">{t("rest.charge")}</th><th className="num">{t("rest.tax")}</th><th className="num">{t("rest.guestPays")}</th></tr></thead>
          <tbody>{m.dishes.map((d) => {
            const section = m.sections.find((s) => s.name === d.section);
            return (
              <tr key={d.itemId}>
                <td data-label={t("rest.dish")}>{amharic && d.amharicName ? d.amharicName : d.name}
                  {d.isFasting && <span className="chip small">{t("rest.fasting")}</span>}{d.isSoldOut && <> <ObjectStatus tone="negative">{t("rest.soldOut")}</ObjectStatus></>}</td>
                <td data-label={t("rest.section")}>{amharic && section?.amharicName ? section.amharicName : d.section}</td>
                <td data-label={t("rest.station")}>{d.station}</td>
                <td data-label={t("rest.net")} className="num">{d.net.toFixed(2)}</td><td data-label={t("rest.charge")} className="num">{d.serviceCharge.toFixed(2)}</td>
                <td data-label={t("rest.tax")} className="num">{d.tax.toFixed(2)}</td><td data-label={t("rest.guestPays")} className="num"><strong>{d.guestPays.toFixed(2)}</strong></td>
              </tr>
            );
          })}</tbody>
        </table>
      ) : <div className="empty">{t("rest.nothingOffered")}</div>)}
    </>
  );
}

function MenuChoice({ outlet, manage, saving, onSave }: { outlet: OutletDto; manage: boolean; saving: boolean; onSave: (body: object) => void }) {
  const { t } = useTranslation();
  const menus = useMenus();
  const options = menus.data?.filter((m) => m.isActive).map((m) => <option key={m.id} value={m.id}>{m.name}</option>);
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    onSave({
      menuId: f.get("menu") || null,
      serviceMenus: outlet.services.filter((s) => f.get(s)).map((service) => ({ service, menuId: f.get(service) })),
      roomMenus: outlet.rooms.filter((r) => f.get(r.id)).map((r) => ({ roomId: r.id, menuId: f.get(r.id) })),
    });
  };
  if (!menus.data) return <p>{t("common.loading")}</p>;
  const usual = <option value="">{t("rest.usualMenu")}</option>;
  return (
    <form className="dialog-form rest-narrow" onSubmit={onSubmit}>
      {menus.data.length === 0 && <MessageStrip tone="information">{t("rest.noMenus")} <Link to="/restaurant/menus">{t("nav.menus")}</Link></MessageStrip>}
      <fieldset className="rest-plain" disabled={!manage}>
        <label>{t("rest.usualMenuLabel")}<select name="menu" defaultValue={outlet.menuId ?? ""}><option value="">—</option>{options}</select></label>
        {outlet.services.map((s) => <label key={s}>{t(`rest.service.${s}`)}<select name={s} defaultValue={outlet.serviceMenus.find((m) => m.service === s)?.menuId ?? ""}>{usual}{options}</select></label>)}
        {outlet.rooms.map((r) => <label key={r.id}>{t("rest.room")}: {r.name}<select name={r.id} defaultValue={r.menuId ?? ""}>{usual}{options}</select></label>)}
      </fieldset>
      {manage && <div><button type="submit" disabled={saving}>{t("common.save")}</button></div>}
    </form>
  );
}

type TableDraft = Draft<DiningTableDto> & { key: string };
type RoomDraft = { id?: string; key: string; name: string; menuId?: string; tables: TableDraft[] };

/** The floor plan: choose a table, then click a free place to move it there (works with a finger as with a mouse, and from the keyboard). */
function Floor({ outlet, manage, saving, onSave }: { outlet: OutletDto; manage: boolean; saving: boolean; onSave: (rooms: object[]) => void }) {
  const { t } = useTranslation();
  const [rooms, setRooms] = useState<RoomDraft[]>(() => outlet.rooms.map((r: RoomDto) => ({ ...r, key: r.id, tables: r.tables.map((x) => ({ ...x, key: x.id })) })));
  const [roomKey, setRoomKey] = useState<string | undefined>(rooms[0]?.key);
  const [tableKey, setTableKey] = useState<string | null>(null);
  const [dirty, setDirty] = useState(false);
  const room = rooms.find((r) => r.key === roomKey) ?? rooms[0];
  const table = room?.tables.find((x) => x.key === tableKey);
  const change = (next: RoomDraft[]) => { setRooms(next); setDirty(true); };
  const setRoom = (patch: Partial<RoomDraft>) => change(rooms.map((r) => (r.key === room!.key ? { ...r, ...patch } : r)));
  const setTable = (patch: Partial<TableDraft>) => setRoom({ tables: room!.tables.map((x) => (x.key === tableKey ? { ...x, ...patch } : x)) });
  const addRoom = () => {
    const key = crypto.randomUUID();
    change([...rooms, { key, name: `${t("rest.room")} ${rooms.length + 1}`, tables: [] }]);
    setRoomKey(key);
    setTableKey(null);
  };
  const addTable = () => {
    const key = crypto.randomUUID();
    setRoom({ tables: [...room!.tables, { key, name: nextTableName(rooms as RoomDto[]), seats: 4, shape: "Square", ...freePlace(room!.tables) }] });
    setTableKey(key);
  };
  const rows = Math.max(5, ...(room?.tables.map((x) => x.y + 2) ?? []));
  const columns = Math.max(GRID_COLUMNS, ...(room?.tables.map((x) => x.x + 1) ?? []));
  return (
    <>
      <div className="rest-bar" role="group" aria-label={t("rest.rooms")}>
        {rooms.map((r) => <button key={r.key} type="button" className={r.key === room?.key ? "" : "secondary"} aria-pressed={r.key === room?.key}
          onClick={() => { setRoomKey(r.key); setTableKey(null); }}>{r.name || "—"}</button>)}
        {manage && <button type="button" className="secondary" onClick={addRoom}>+ {t("rest.room")}</button>}
      </div>
      {room ? (
        <>
          {manage && <div className="rest-bar">
            <label>{t("rest.roomName")}<input value={room.name} maxLength={60} onChange={(e) => setRoom({ name: e.target.value })} /></label>
            <button type="button" className="secondary" onClick={addTable}>+ {t("rest.table")}</button>
            <button type="button" className="secondary" onClick={() => { change(rooms.filter((r) => r.key !== room.key)); setTableKey(null); }}>{t("rest.removeRoom")}</button>
          </div>}
          <div className="rest-scroll"><div className="rest-floor" style={{ gridTemplateColumns: `repeat(${columns}, 64px)`, gridTemplateRows: `repeat(${rows}, 64px)` }}>
            {table && manage && Array.from({ length: rows * columns }, (_, i) => ({ x: i % columns, y: Math.floor(i / columns) }))
              .filter((p) => !room.tables.some((x) => x.x === p.x && x.y === p.y))
              .map((p) => <button key={`${p.x},${p.y}`} type="button" className="rest-place" style={{ gridColumn: p.x + 1, gridRow: p.y + 1 }}
                aria-label={t("rest.moveHere", { column: p.x + 1, row: p.y + 1 })} onClick={() => setTable(p)} />)}
            {room.tables.map((x) => <button key={x.key} type="button" className={`rest-table ${x.shape.toLowerCase()}`} aria-pressed={x.key === tableKey}
              style={{ gridColumn: x.x + 1, gridRow: x.y + 1 }} onClick={() => setTableKey(x.key === tableKey ? null : x.key)}>
              <strong>{x.name || "—"}</strong><span>{t("rest.seatsShort", { count: x.seats })}</span></button>)}
          </div></div>
          {manage && (table ? <div className="rest-bar">
            <label>{t("rest.table")}<input value={table.name} maxLength={20} onChange={(e) => setTable({ name: e.target.value })} /></label>
            <label>{t("rest.seats")}<input type="number" min={1} max={100} value={table.seats} onChange={(e) => setTable({ seats: Number(e.target.value) })} /></label>
            <label>{t("rest.shape")}<select value={table.shape} onChange={(e) => setTable({ shape: e.target.value as DiningTableDto["shape"] })}>
              {(["Square", "Rectangle", "Round"] as const).map((s) => <option key={s} value={s}>{t(`rest.shapes.${s}`)}</option>)}</select></label>
            <button type="button" className="secondary" onClick={() => { setRoom({ tables: room.tables.filter((x) => x.key !== tableKey) }); setTableKey(null); }}>{t("ui.remove")}</button>
          </div> : <p className="muted small">{t("rest.floorHint")}</p>)}
        </>
      ) : <p className="muted">{t("rest.noRooms")}</p>}
      {manage && <button type="button" disabled={saving || !dirty}
        onClick={() => onSave(rooms.map((r) => ({ id: r.id, name: r.name, menuId: r.menuId, tables: r.tables.map(({ key: _, ...x }) => x) })))}>{t("common.save")}</button>}
    </>
  );
}

/** Kitchen, bar, coffee…: which item groups each one prepares. */
function Stations({ outlet, manage, saving, onSave }: { outlet: OutletDto; manage: boolean; saving: boolean; onSave: (stations: object[]) => void }) {
  const { t } = useTranslation();
  const items = useItems();
  const [stations, setStations] = useState<(Draft<StationDto> & { key: string })[]>(() => outlet.stations.map((s) => ({ ...s, key: s.id })));
  const [dirty, setDirty] = useState(false);
  const change = (next: typeof stations) => { setStations(next); setDirty(true); };
  const set = (key: string, patch: Partial<StationDto>) => change(stations.map((s) => (s.key === key ? { ...s, ...patch } : s)));
  const groups = [...new Set([...(items.data ?? []).flatMap((i) => (i.group ? [i.group] : [])), ...stations.flatMap((s) => s.itemGroups)])].sort();
  return (
    <>
      <p className="muted small">{t("rest.stationsHint")}</p>
      <datalist id="station-names">{(["kitchen", "bar", "coffee", "juice", "butchery", "bakery"] as const).map((s) => <option key={s} value={t(`rest.stationNames.${s}`)} />)}</datalist>
      <fieldset className="rest-plain rest-stations" disabled={!manage}>
        {stations.map((s) => (
          <fieldset key={s.key} className="check-list">
            <legend>{s.name || "—"}</legend>
            <label>{t("fields.name")}<input value={s.name} list="station-names" maxLength={60} onChange={(e) => set(s.key, { name: e.target.value })} /></label>
            <label className="check"><input type="radio" name="default-station" checked={s.isDefault}
              onChange={() => change(stations.map((x) => ({ ...x, isDefault: x.key === s.key })))} /> {t("rest.defaultStation")}</label>
            {groups.map((g) => {
              const owner = stations.find((x) => x.itemGroups.some((y) => y.toLowerCase() === g.toLowerCase()));
              return <label key={g} className="check"><input type="checkbox" checked={owner?.key === s.key} disabled={!!owner && owner.key !== s.key}
                onChange={(e) => set(s.key, { itemGroups: e.target.checked ? [...s.itemGroups, g] : s.itemGroups.filter((y) => y.toLowerCase() !== g.toLowerCase()) })} /> {g}</label>;
            })}
            {manage && !s.isDefault && <button type="button" className="secondary" onClick={() => change(stations.filter((x) => x.key !== s.key))}>{t("ui.remove")}</button>}
          </fieldset>
        ))}
      </fieldset>
      {manage && <div className="rest-bar">
        <button type="button" className="secondary" onClick={() => change([...stations, { key: crypto.randomUUID(), name: "", isDefault: false, itemGroups: [] }])}>+ {t("rest.station")}</button>
        <button type="button" disabled={saving || !dirty} onClick={() => onSave(stations.map(({ key: _, ...s }) => s))}>{t("common.save")}</button>
      </div>}
    </>
  );
}
