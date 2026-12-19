import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatMoney } from "../../lib/ethiopian";
import { useItems, useParties } from "../../lib/queries";
import { rightsOn, type PriceListDto } from "../../lib/types";
import { Dialog, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";

type Rule = { itemId: string; minQty: string; rate: string; from: string; to: string };

/** Price lists: the default list and others (agents, wholesale), prices by quantity and date, and the customers on each. */
export function PriceLists() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const items = useItems();
  const parties = useParties();
  const [dialog, setDialog] = useState<"new" | "edit" | "prices" | "customers" | null>(null);
  const [current, setCurrent] = useState<PriceListDto | null>(null);
  const [rules, setRules] = useState<Rule[]>([]);
  const may = rightsOn(me, "selling.prices");
  const customers = (parties.data ?? []).filter((p) => p.type !== "Supplier");
  const lists = useQuery({ queryKey: ["price-lists", company?.id], queryFn: () => api<PriceListDto[]>(`/api/selling/price-lists?companyId=${company!.id}`), enabled: !!company });
  const save = useMutation({ mutationFn: ({ path, body, method }: { path: string; body: unknown; method: "POST" | "PUT" }) => method === "POST" ? post(path, body) : put(path, body),
    onSuccess: () => { setDialog(null); void queryClient.invalidateQueries({ queryKey: ["price-lists"] }); } });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const open = (d: typeof dialog, l: PriceListDto | null) => {
    save.reset();
    setCurrent(l);
    if (d === "prices") setRules((l?.rules ?? []).map((r) => ({ itemId: r.itemId, minQty: String(r.minQty), rate: String(r.rate), from: r.from ?? "", to: r.to ?? "" })));
    setDialog(d);
  };
  const footer = (form: string) => <><button type="submit" form={form} disabled={save.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>;
  const error = save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>;
  const onList = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const body = { companyId: company.id, name: f.get("name"), isDefault: f.get("isDefault") === "on", isActive: f.get("isActive") !== null ? f.get("isActive") === "on" : true };
    save.mutate(dialog === "new" ? { path: "/api/selling/price-lists", body, method: "POST" } : { path: `/api/selling/price-lists/${current!.id}`, body, method: "PUT" });
  };
  const setRule = (i: number, patch: Partial<Rule>) => setRules(rules.map((r, j) => (j === i ? { ...r, ...patch } : r)));

  return (
    <>
      <ListReport title={t("nav.priceLists")} tableTitle={t("nav.priceLists")} count={lists.data?.length}
        messages={<p className="muted small">{t("prices.hint")}</p>}
        toolbar={may.create && <button onClick={() => open("new", null)}>{t("prices.new")}</button>}>
        {lists.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("prices.list")}</th><th className="num">{t("prices.prices")}</th><th className="num">{t("prices.customers")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{lists.data.map((l) => (
              <tr key={l.id}>
                <td data-label={t("prices.list")}><strong>{l.name}</strong>{l.isDefault && <span className="muted small"> · {t("prices.default")}</span>}</td>
                <td data-label={t("prices.prices")} className="num">{l.rules.length}</td>
                <td data-label={t("prices.customers")} className="num">{l.isDefault ? t("prices.everyoneElse") : l.customers.length}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={l.isActive ? "positive" : "neutral"}>{t(l.isActive ? "prices.active" : "prices.inactive")}</ObjectStatus></td>
                <td className="actions">
                  <button className="link-button" onClick={() => open("prices", l)}>{may.edit ? t("prices.editPrices") : t("prices.viewPrices")}</button>
                  {may.edit && <button className="link-button" onClick={() => open("customers", l)}>{t("prices.customers")}</button>}
                  {may.edit && <button className="link-button" onClick={() => open("edit", l)}>{t("ui.edit")}</button>}
                </td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{lists.isPending ? t("common.loading") : t("prices.none")}</div>}
      </ListReport>

      <Dialog open={dialog === "new" || dialog === "edit"} title={dialog === "new" ? t("prices.new") : current?.name ?? ""} onClose={() => setDialog(null)} footer={footer("pl-form")}>
        <form id="pl-form" className="dialog-form" onSubmit={onList} key={current?.id ?? "new"}>
          <label>{t("prices.list")}<span className="required" aria-hidden>*</span><input name="name" maxLength={100} required defaultValue={current?.name ?? ""} placeholder={t("prices.example")} /></label>
          <label className="check"><input type="checkbox" name="isDefault" defaultChecked={current?.isDefault ?? false} /> {t("prices.makeDefault")}</label>
          {dialog === "edit" && <label className="check"><input type="checkbox" name="isActive" defaultChecked={current?.isActive ?? true} /> {t("prices.active")}</label>}
          {error}
        </form>
      </Dialog>

      <Dialog open={dialog === "prices"} wide title={`${current?.name ?? ""} · ${t("prices.prices")}`} onClose={() => setDialog(null)} footer={may.edit ? footer("pl-prices") : undefined}>
        <form id="pl-prices" className="dialog-form" onSubmit={(e) => { e.preventDefault(); save.mutate({ path: `/api/selling/price-lists/${current!.id}/prices`, method: "PUT",
          body: rules.filter((r) => r.itemId && r.rate !== "").map((r) => ({ itemId: r.itemId, minQty: Number(r.minQty || 0), rate: Number(r.rate), from: r.from || null, to: r.to || null })) }); }}>
          <p className="muted small">{t("prices.rulesHint")}</p>
          <table className="table">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("prices.fromQty")}</th><th className="num">{t("prices.rate")}</th><th>{t("prices.validFrom")}</th><th>{t("prices.validTo")}</th><th /></tr></thead>
            <tbody>{rules.map((r, i) => (
              <tr key={i}>
                <td><SearchSelect value={r.itemId} onChange={(e) => setRule(i, { itemId: e.target.value })} disabled={!may.edit} aria-label={t("nav.items")}><option value="">—</option>
                  {items.data?.map((it) => <option key={it.id} value={it.id}>{it.code} · {it.name}</option>)}</SearchSelect></td>
                <td><input type="number" min={0} step="any" value={r.minQty} onChange={(e) => setRule(i, { minQty: e.target.value })} disabled={!may.edit} aria-label={t("prices.fromQty")} style={{ width: 90 }} /></td>
                <td><input type="number" min={0} step="0.01" value={r.rate} onChange={(e) => setRule(i, { rate: e.target.value })} disabled={!may.edit} aria-label={t("prices.rate")} style={{ width: 110 }} /></td>
                <td><DateField value={r.from} onChange={(e) => setRule(i, { from: e.target.value })} disabled={!may.edit} aria-label={t("prices.validFrom")} /></td>
                <td><DateField value={r.to} onChange={(e) => setRule(i, { to: e.target.value })} disabled={!may.edit} aria-label={t("prices.validTo")} /></td>
                <td>{may.edit && <button type="button" className="link-button" onClick={() => setRules(rules.filter((_, j) => j !== i))}>{t("ui.remove")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
          {may.edit && <div><button type="button" className="secondary" onClick={() => setRules([...rules, { itemId: "", minQty: "0", rate: "", from: "", to: "" }])}>{t("ui.add")}</button></div>}
          {!rules.length && <p className="muted">{t("prices.noPrices")}</p>}
          {rules.length > 0 && <p className="muted small">{t("prices.count", { count: rules.length, value: formatMoney(rules.reduce((a, r) => a + Number(r.rate || 0), 0) / rules.length) })}</p>}
          {error}
        </form>
      </Dialog>

      <Dialog open={dialog === "customers"} title={`${current?.name ?? ""} · ${t("prices.customers")}`} onClose={() => setDialog(null)} footer={footer("pl-customers")}>
        <form id="pl-customers" className="dialog-form" key={current?.id ?? ""} onSubmit={(e) => { e.preventDefault();
          save.mutate({ path: `/api/selling/price-lists/${current!.id}/customers`, method: "PUT", body: new FormData(e.currentTarget).getAll("customers") }); }}>
          <p className="muted small">{t(current?.isDefault ? "prices.defaultCustomers" : "prices.customersHint")}</p>
          <SearchSelect name="customers" multiple size={12} defaultValue={current?.customers ?? []} aria-label={t("prices.customers")}>
            {customers.map((c) => <option data-search={c.tin ?? undefined} key={c.id} value={c.id}>{c.name}</option>)}</SearchSelect>
          {error}
        </form>
      </Dialog>
    </>
  );
}
