import { useState, type FormEvent } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { post, put } from "../../lib/api";
import { useItems } from "../../lib/queries";
import { can, rightsOn, type AddOnDto, type MenuDto, type MenuLineDto } from "../../lib/types";
import { Dialog, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { useMenus } from "./Outlets";
import { SearchSelect } from "../../ui/SearchSelect";

/** Menus of the company: choose one to write its sections and dishes, or to mark a dish sold out during service. */
export function Menus() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const menus = useMenus();
  const [chosen, setChosen] = useState<string | null>(null);
  const [naming, setNaming] = useState<MenuDto | "new" | null>(null);
  const [editing, setEditing] = useState(false);
  const [notice, setNotice] = useState(false);
  const refresh = () => { void queryClient.invalidateQueries({ queryKey: ["restaurant-menus"] }); void queryClient.invalidateQueries({ queryKey: ["offered-menu"] }); };
  const name = useMutation({
    mutationFn: (body: { name: string; isActive: boolean }) => naming === "new"
      ? post<MenuDto>("/api/restaurant/menus", { companyId: company!.id, name: body.name })
      : put<MenuDto>(`/api/restaurant/menus/${(naming as MenuDto).id}`, body),
    onSuccess: (m) => { setNaming(null); setChosen(m.id); refresh(); },
  });
  const contents = useMutation({
    mutationFn: ({ id, body }: { id: string; body: object }) => put<MenuDto>(`/api/restaurant/menus/${id}/contents`, body),
    onSuccess: () => { setEditing(false); setNotice(true); refresh(); },
  });
  const soldOut = useMutation({
    mutationFn: ({ id, line }: { id: string; line: MenuLineDto }) => put<MenuDto>(`/api/restaurant/menus/${id}/items/${line.itemId}/sold-out`, { soldOut: !line.isSoldOut }),
    onSuccess: refresh,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const menu = menus.data?.find((m) => m.id === chosen) ?? menus.data?.[0];
  const may = rightsOn(me, "restaurant.menus");
  const mark = can(me, "restaurant.menus.sold-out");
  const onName = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    name.mutate({ name: String(f.get("name")), isActive: naming === "new" || f.get("isActive") === "on" });
  };

  return (
    <>
      <ListReport title={t("nav.menus")} tableTitle={menu?.name ?? t("nav.menus")} count={menu?.lines.length ?? 0}
        filters={menus.data && menus.data.length > 0 && <div className="rest-bar">
          <label>{t("rest.menu")}<select value={menu?.id} onChange={(e) => setChosen(e.target.value)}>
            {menus.data.map((m) => <option key={m.id} value={m.id}>{m.name}{m.isActive ? "" : ` (${t("grades.inactive")})`}</option>)}</select></label></div>}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(false)}>{t("ui.saved")}</MessageStrip>}
          {menus.isError && <MessageStrip tone="negative">{menus.error.message}</MessageStrip>}
          {soldOut.isError && <MessageStrip tone="negative">{soldOut.error.message}</MessageStrip>}
          <MessageStrip tone="information">{t("rest.menusHint")}</MessageStrip>
        </>}
        toolbar={(may.create || may.edit) && <>
          {may.create && <button className="secondary" onClick={() => { name.reset(); setNaming("new"); }}>{t("rest.newMenu")}</button>}
          {may.edit && menu && <button className="secondary" onClick={() => { name.reset(); setNaming(menu); }}>{t("rest.renameMenu")}</button>}
          {may.edit && menu && <button onClick={() => { contents.reset(); setEditing(true); }}>{t("ui.edit")}</button>}
        </>}>
        {menu?.lines.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("rest.section")}</th><th>{t("rest.dish")}</th><th>{t("rest.amharicName")}</th><th className="num">{t("rest.price")}</th><th className="num">{t("rest.packaging")}</th><th>{t("rest.fasting")}</th>
              <th>{t("fields.status")}</th></tr></thead>
            <tbody>{menu.lines.map((l) => (
              <tr key={l.itemId}>
                <td data-label={t("rest.section")}>{l.section}</td><td data-label={t("rest.dish")}>{l.name}</td><td data-label={t("rest.amharicName")}>{l.amharicName ?? "—"}</td>
                <td data-label={t("rest.price")} className="num">{l.price.toFixed(2)}</td><td data-label={t("rest.packaging")} className="num">{l.packaging ? l.packaging.toFixed(2) : "—"}</td><td data-label={t("rest.fasting")}>{l.isFasting ? t("ui.yes") : "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={l.isSoldOut ? "negative" : "positive"}>{t(l.isSoldOut ? "rest.soldOut" : "rest.available")}</ObjectStatus>
                  {mark && <> <button type="button" className="secondary" disabled={soldOut.isPending} onClick={() => soldOut.mutate({ id: menu.id, line: l })}>
                    {t(l.isSoldOut ? "rest.markAvailable" : "rest.markSoldOut")}</button></>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{menus.isPending ? t("common.loading") : t(menu ? "rest.emptyMenu" : "rest.noMenus")}</div>}
      </ListReport>

      <Dialog open={!!naming} title={t(naming === "new" ? "rest.newMenu" : "rest.renameMenu")} onClose={() => setNaming(null)}
        footer={<><button type="submit" form="menu-name" disabled={name.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setNaming(null)}>{t("common.cancel")}</button></>}>
        <form id="menu-name" className="dialog-form" onSubmit={onName}>
          <label>{t("fields.name")}<input name="name" defaultValue={naming && naming !== "new" ? naming.name : ""} maxLength={100} required placeholder={t("rest.menuExample")} /></label>
          {naming && naming !== "new" && <label className="check"><input type="checkbox" name="isActive" defaultChecked={naming.isActive} /> {t("grades.active")}</label>}
          {name.isError && <MessageStrip tone="negative">{name.error.message}</MessageStrip>}
        </form>
      </Dialog>
      {editing && menu && <MenuEditor menu={menu} saving={contents.isPending} error={contents.error?.message} onClose={() => setEditing(false)}
        onSave={(body) => contents.mutate({ id: menu.id, body })} />}
    </>
  );
}

type Line = { key: string; itemId: string; name: string; amharicName: string; section: string; price: string; packaging: string; isFasting: boolean };
type AddOn = Omit<AddOnDto, "price" | "quantity"> & { key: string; price: string; quantity: string };
type Section = { key: string; name: string; amharicName?: string; addOns: AddOn[] };
const emptySection = (): Section => ({ key: crypto.randomUUID(), name: "", amharicName: "", addOns: [] });

function MenuEditor({ menu, saving, error, onClose, onSave }: { menu: MenuDto; saving: boolean; error?: string; onClose: () => void; onSave: (body: object) => void }) {
  const { t } = useTranslation();
  const items = useItems();
  const [sections, setSections] = useState<Section[]>(() => menu.sections.length
    ? menu.sections.map((s) => ({ ...s, key: crypto.randomUUID(), addOns: s.addOns.map((a) => ({ ...a, key: crypto.randomUUID(), price: String(a.price), quantity: String(a.quantity || 1) })) })) : [emptySection()]);
  const sectionKey = (name: string) => sections.find((s) => s.name === name)?.key ?? "";
  const [lines, setLines] = useState<Line[]>(() => menu.lines.map((l) => ({ ...l, key: l.itemId, amharicName: l.amharicName ?? "", price: String(l.price), packaging: l.packaging ? String(l.packaging) : "", section: sectionKey(l.section) })));
  const setSection = (key: string, patch: Partial<Section>) => setSections(sections.map((s) => (s.key === key ? { ...s, ...patch } : s)));
  const setAddOn = (s: Section, key: string, patch: Partial<AddOn>) => setSection(s.key, { addOns: s.addOns.map((a) => (a.key === key ? { ...a, ...patch } : a)) });
  const set = (key: string, patch: Partial<Line>) => setLines(lines.map((l) => (l.key === key ? { ...l, ...patch } : l)));
  const onSubmit = (e: FormEvent) => {
    e.preventDefault();
    onSave({
      sections: sections.map((s) => ({
        name: s.name, amharicName: s.amharicName || null, addOns: s.addOns.map((a) => ({ name: a.name, amharicName: a.amharicName || null, price: Number(a.price), itemId: a.itemId || null, quantity: a.itemId ? Number(a.quantity) : 0 })),
      })),
      lines: lines.map((l) => ({
        itemId: l.itemId, name: l.name, amharicName: l.amharicName || null, section: sections.find((s) => s.key === l.section)?.name ?? "", price: Number(l.price), packaging: Number(l.packaging || 0), isFasting: l.isFasting,
      })),
    });
  };
  return (
    <Dialog open wide title={menu.name} onClose={onClose}
      footer={<><button type="submit" form="menu-contents" disabled={saving}>{t("common.save")}</button><button className="secondary" onClick={onClose}>{t("common.cancel")}</button></>}>
      <form id="menu-contents" className="dialog-form rest-editor" onSubmit={onSubmit}>
        <h4>{t("rest.sections")}</h4>
        {sections.map((s) => (
          <div key={s.key} className="rest-bar">
            <label>{t("fields.name")}<input value={s.name} maxLength={60} required onChange={(e) => setSection(s.key, { name: e.target.value })} /></label>
            <label>{t("rest.amharicName")}<input value={s.amharicName ?? ""} maxLength={60} lang="am" onChange={(e) => setSection(s.key, { amharicName: e.target.value })} /></label>
            <button type="button" className="secondary" disabled={lines.some((l) => l.section === s.key)} onClick={() => setSections(sections.filter((x) => x.key !== s.key))}>{t("ui.remove")}</button>
            <button type="button" className="secondary" onClick={() => setSection(s.key, { addOns: [...s.addOns, { key: crypto.randomUUID(), name: "", amharicName: "", price: "0", quantity: "1" }] })}>+ {t("rest.addOn")}</button>
            {s.addOns.map((a) => (
              <div key={a.key} className="rest-bar rest-addon">
                <label>{t("rest.addOn")}<input value={a.name} maxLength={60} required placeholder={t("rest.addOnExample")} onChange={(e) => setAddOn(s, a.key, { name: e.target.value })} /></label>
                <label>{t("rest.amharicName")}<input value={a.amharicName ?? ""} maxLength={60} lang="am" onChange={(e) => setAddOn(s, a.key, { amharicName: e.target.value })} /></label>
                <label>{t("rest.price")}<input type="number" min="0" step="0.01" value={a.price} required onChange={(e) => setAddOn(s, a.key, { price: e.target.value })} /></label>
                <label>{t("rest.usesItem")}<SearchSelect value={a.itemId ?? ""} onChange={(e) => setAddOn(s, a.key, { itemId: e.target.value })}>
                  <option value="">—</option>{items.data?.filter((i) => i.isActive || i.id === a.itemId).map((i) => <option key={i.id} value={i.id}>{i.code} · {i.name}</option>)}</SearchSelect></label>
                {a.itemId && <label>{t("rest.quantity")}<input type="number" min="0.001" step="0.001" value={a.quantity} required onChange={(e) => setAddOn(s, a.key, { quantity: e.target.value })} /></label>}
                <button type="button" className="secondary" onClick={() => setSection(s.key, { addOns: s.addOns.filter((x) => x.key !== a.key) })}>{t("ui.remove")}</button>
              </div>
            ))}
          </div>
        ))}
        <div><button type="button" className="secondary" onClick={() => setSections([...sections, emptySection()])}>+ {t("rest.section")}</button></div>
        <h4>{t("rest.dishes")}</h4>
        <p className="muted small">{t("rest.fastingHint")} {t("rest.packagingHint")}</p>
        {lines.map((l) => (
          <div key={l.key} className="rest-bar">
            <label>{t("rest.item")}<SearchSelect value={l.itemId} required onChange={(e) => set(l.key, { itemId: e.target.value, name: items.data?.find((i) => i.id === e.target.value)?.name ?? l.name })}>
              <option value="">—</option>
              {items.data?.filter((i) => i.id === l.itemId || (i.isActive && !lines.some((x) => x.itemId === i.id))).map((i) => <option key={i.id} value={i.id}>{i.code} · {i.name}</option>)}</SearchSelect></label>
            <label>{t("rest.nameOnMenu")}<input value={l.name} maxLength={140} required onChange={(e) => set(l.key, { name: e.target.value })} /></label>
            <label>{t("rest.amharicName")}<input value={l.amharicName} maxLength={140} lang="am" onChange={(e) => set(l.key, { amharicName: e.target.value })} /></label>
            <label>{t("rest.section")}<select value={l.section} required onChange={(e) => set(l.key, { section: e.target.value })}>
              <option value="">—</option>{sections.map((s) => <option key={s.key} value={s.key}>{s.name || "—"}</option>)}</select></label>
            <label>{t("rest.price")}<input type="number" min="0.01" step="0.01" value={l.price} required onChange={(e) => set(l.key, { price: e.target.value })} /></label>
            <label>{t("rest.packaging")}<input type="number" min="0" step="0.01" value={l.packaging} placeholder="0" onChange={(e) => set(l.key, { packaging: e.target.value })} /></label>
            <label className="check"><input type="checkbox" checked={l.isFasting} onChange={(e) => set(l.key, { isFasting: e.target.checked })} /> {t("rest.fasting")}</label>
            <button type="button" className="secondary" onClick={() => setLines(lines.filter((x) => x.key !== l.key))}>{t("ui.remove")}</button>
          </div>
        ))}
        <div><button type="button" className="secondary"
          onClick={() => setLines([...lines, { key: crypto.randomUUID(), itemId: "", name: "", amharicName: "", section: lines.at(-1)?.section ?? sections[0]?.key ?? "", price: "", packaging: "", isFasting: false }])}>
          + {t("rest.dish")}</button></div>
        {error && <MessageStrip tone="negative">{error}</MessageStrip>}
      </form>
    </Dialog>
  );
}
