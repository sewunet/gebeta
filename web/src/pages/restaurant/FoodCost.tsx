import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, put } from "../../lib/api";
import { useItems } from "../../lib/queries";
import { rightsOn, type DishCostDto, type FoodCostDto, type RecipeDto } from "../../lib/types";
import { Dialog, Fields, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { OutletPicker, birr, useDishName, useOutlet } from "./outlet";
import { costState, linesOf, newIngredient, type IngredientLine } from "./recipe";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";

const day = (offset: number) => new Date(Date.now() + 3 * 3600_000 + offset * 86_400_000).toISOString().slice(0, 10); // in Addis Ababa

/** What dishes cost to make against their price, and what an outlet used from its store against what it sold. */
export function FoodCost() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const dishName = useDishName();
  const { outlet, outlets, choose } = useOutlet();
  const [from, setFrom] = useState(day(-29));
  const [to, setTo] = useState(day(0));
  const [editing, setEditing] = useState<{ itemId: string; name: string } | "new" | null>(null);
  const [notice, setNotice] = useState(false);
  const dishes = useQuery({ queryKey: ["dish-costs", outlet?.id], queryFn: () => api<DishCostDto[]>(`/api/restaurant/outlets/${outlet!.id}/dish-costs`), enabled: !!outlet });
  const recipes = useQuery({ queryKey: ["recipes", company?.id], queryFn: () => api<RecipeDto[]>(`/api/restaurant/recipes?companyId=${company!.id}`), enabled: !!company });
  const period = useQuery({
    queryKey: ["food-cost", outlet?.id, from, to], queryFn: () => api<FoodCostDto>(`/api/restaurant/outlets/${outlet!.id}/food-cost?from=${from}&to=${to}`),
    enabled: !!outlet && !!from && !!to, retry: false,
  });
  const done = () => {
    setEditing(null); setNotice(true);
    void queryClient.invalidateQueries({ queryKey: ["dish-costs"] }); void queryClient.invalidateQueries({ queryKey: ["recipes"] });
  };
  const save = useMutation({ mutationFn: ({ itemId, body }: { itemId: string; body: object }) => put<RecipeDto>(`/api/restaurant/recipes/${itemId}`, { companyId: company!.id, ...body }), onSuccess: done });
  const remove = useMutation({ mutationFn: (itemId: string) => api(`/api/restaurant/recipes/${itemId}?companyId=${company!.id}`, { method: "DELETE" }), onSuccess: done });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (!outlet) return <p>{outlets.isPending ? t("common.loading") : t("rest.noOutlets")}</p>;
  const may = rightsOn(me, "restaurant.recipes");
  const edit = (what: typeof editing) => { save.reset(); remove.reset(); setNotice(false); setEditing(what); };
  const p = period.data;
  return (
    <>
      <ListReport title={t("nav.foodCost")} tableTitle={t("rest.dishCosts")} count={dishes.data?.length ?? 0}
        filters={<div className="rest-bar"><OutletPicker outlets={outlets.data} outlet={outlet} onChoose={choose} />
          <label>{t("periods.from")}<DateField value={from} max={to} onChange={(e) => setFrom(e.target.value)} /></label>
          <label>{t("periods.to")}<DateField value={to} min={from} onChange={(e) => setTo(e.target.value)} /></label></div>}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(false)}>{t("ui.saved")}</MessageStrip>}
          {[dishes, recipes, period].map((q, i) => q.isError && <MessageStrip key={i} tone="negative">{q.error.message}</MessageStrip>)}
          {!outlet.warehouseId && <MessageStrip tone="information">{t("rest.noStore")}</MessageStrip>}
          {!!p?.shortages.length && <MessageStrip tone="critical">{t("rest.shortages")} {p.shortages.map((s) => `${s.itemName} ${s.quantity} ${s.uom} (${s.lastReference})`).join(", ")}</MessageStrip>}
          {p && outlet.warehouseId && <Fields items={[
            { label: t("rest.netSales"), value: birr(p.sales) }, { label: t("rest.account.ingredients"), value: birr(p.ingredients) }, { label: t("rest.account.waste"), value: birr(p.waste) },
            { label: t("rest.foodCostPercent"), value: p.foodCostPercent == null ? "—" : `${p.foodCostPercent}%` },
          ]} />}
        </>}
        toolbar={may.edit && <button onClick={() => edit("new")}>{t("rest.newRecipe")}</button>}>
        {dishes.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("rest.dish")}</th><th>{t("rest.menu")}</th><th className="num">{t("rest.net")}</th><th className="num">{t("rest.cost")}</th><th className="num">{t("rest.foodCostPercent")}</th>
              <th>{t("fields.status")}</th></tr></thead>
            <tbody>{dishes.data.map((d) => {
              const state = costState(d);
              return (
                <tr key={`${d.menu ?? ""}${d.itemId}`}>
                  <td data-label={t("rest.dish")}>{dishName(d)}</td>
                  <td data-label={t("rest.menu")}>{d.menu ? `${d.menu} · ${d.section}` : "—"}</td>
                  <td data-label={t("rest.net")} className="num">{d.price == null ? "—" : birr(d.price)}</td>
                  <td data-label={t("rest.cost")} className="num">{d.cost == null ? "—" : birr(d.cost)}</td>
                  <td data-label={t("rest.foodCostPercent")} className="num">{d.foodCostPercent == null ? "—" : `${d.foodCostPercent}%`}</td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={state.tone}>{t(state.key)}</ObjectStatus>
                    {d.missingCosts.length > 0 && <small className="muted"> {d.missingCosts.join(", ")}</small>}
                    {(may.edit || d.hasRecipe) && !d.isBought && <> <button type="button" className="secondary" onClick={() => edit({ itemId: d.itemId, name: dishName(d) })}>{t("rest.recipe")}</button></>}</td>
                </tr>
              );
            })}</tbody>
          </table>
        ) : <div className="empty">{dishes.isPending ? t("common.loading") : t("rest.noMenuYet")}</div>}
      </ListReport>
      {editing && recipes.data && <RecipeEditor key={editing === "new" ? "new" : editing.itemId} name={editing === "new" ? t("rest.newRecipe") : editing.name} itemId={editing === "new" ? "" : editing.itemId}
        recipes={recipes.data} manage={may.edit} removable={may.delete} busy={save.isPending || remove.isPending} error={(save.error ?? remove.error)?.message} onClose={() => setEditing(null)}
        onSave={(itemId, body) => save.mutate({ itemId, body })} onRemove={(itemId) => remove.mutate(itemId)} />}
    </>
  );
}

function RecipeEditor({ name, itemId, recipes, manage, removable, busy, error, onClose, onSave, onRemove }: { name: string; itemId: string; recipes: RecipeDto[]; manage: boolean; removable: boolean; busy: boolean; error?: string;
  onClose: () => void; onSave: (itemId: string, body: object) => void; onRemove: (itemId: string) => void }) {
  const { t } = useTranslation();
  const items = useItems();
  const [made, setMade] = useState(itemId);
  const recipe = recipes.find((r) => r.itemId === itemId);
  const [portions, setPortions] = useState(String(recipe?.yield ?? 1));
  const [lines, setLines] = useState<IngredientLine[]>(() => linesOf(recipe));
  const set = (key: string, patch: Partial<IngredientLine>) => setLines(lines.map((l) => (l.key === key ? { ...l, ...patch } : l)));
  const withRecipe = new Set(recipes.map((r) => r.itemId));
  const usable = items.data?.filter((i) => i.id !== made && ((i.isActive && (i.isStockItem || withRecipe.has(i.id))) || lines.some((l) => l.itemId === i.id)));
  const uom = (id: string) => items.data?.find((i) => i.id === id)?.uom;
  const onSubmit = (e: FormEvent) => {
    e.preventDefault();
    onSave(made, { yield: Number(portions), ingredients: lines.map((l) => ({ itemId: l.itemId, quantity: Number(l.quantity), takeawayOnly: l.takeawayOnly })) });
  };
  return (
    <Dialog open wide title={name} onClose={onClose}
      footer={<>{manage && <button type="submit" form="recipe" disabled={busy}>{t("common.save")}</button>}
        {removable && recipe && <button type="button" className="secondary" disabled={busy} onClick={() => onRemove(itemId)}>{t("rest.removeRecipe")}</button>}
        <button type="button" className="secondary" onClick={onClose}>{t(manage ? "common.cancel" : "common.close")}</button></>}>
      <form id="recipe" className="dialog-form rest-editor" onSubmit={onSubmit}>
        <fieldset disabled={!manage}>
          <p className="muted small">{t("rest.recipeHint")}</p>
          <div className="rest-bar">
            {!itemId && <label>{t("rest.madeItem")}<SearchSelect value={made} required onChange={(e) => setMade(e.target.value)}>
              <option value="">—</option>{items.data?.filter((i) => i.isActive && !withRecipe.has(i.id)).map((i) => <option key={i.id} value={i.id}>{i.code} · {i.name}</option>)}</SearchSelect></label>}
            <label>{t("rest.recipeMakes")}{uom(made) && ` (${uom(made)})`}<input type="number" min="0.001" step="0.001" value={portions} required onChange={(e) => setPortions(e.target.value)} /></label>
          </div>
          {lines.map((l) => (
            <div key={l.key} className="rest-bar">
              <label>{t("rest.ingredient")}<select value={l.itemId} required onChange={(e) => set(l.key, { itemId: e.target.value })}>
                <option value="">—</option>{usable?.map((i) => <option key={i.id} value={i.id}>{i.code} · {i.name}{withRecipe.has(i.id) ? ` (${t("rest.recipe")})` : ""}</option>)}</select></label>
              <label>{t("rest.quantity")}{uom(l.itemId) && ` (${uom(l.itemId)})`}<input type="number" min="0.0001" step="0.0001" value={l.quantity} required onChange={(e) => set(l.key, { quantity: e.target.value })} /></label>
              <label className="check"><input type="checkbox" checked={l.takeawayOnly} onChange={(e) => set(l.key, { takeawayOnly: e.target.checked })} /> {t("rest.takeawayOnly")}</label>
              {manage && <button type="button" className="secondary" disabled={lines.length === 1} onClick={() => setLines(lines.filter((x) => x.key !== l.key))}>{t("ui.remove")}</button>}
            </div>
          ))}
          {manage && <div><button type="button" className="secondary" onClick={() => setLines([...lines, newIngredient()])}>+ {t("rest.ingredient")}</button></div>}
        </fieldset>
        {error && <MessageStrip tone="negative">{error}</MessageStrip>}
      </form>
    </Dialog>
  );
}
