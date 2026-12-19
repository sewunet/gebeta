import { type FormEvent } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { post } from "../lib/api";
import { formData } from "../lib/hooks";
import { can, TRANSACTION_TYPES, type PartyDto } from "../lib/types";
import { Dialog, MessageStrip } from "../ui/fiori";
import { useSession } from "./context";

/** Adds a customer or supplier: on their own page, and from the field of a document that needs one (put it beside the document's form, not in it). */
export function NewParty({ open, onClose, onSaved, type = "Customer", name }: {
  open: boolean; onClose: () => void; onSaved: (party: PartyDto) => void; type?: PartyDto["type"]; name?: string;
}) {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const create = useMutation({
    mutationFn: (body: Record<string, string>) =>
      post<PartyDto>("/api/core/parties", {
        companyId: company!.id, name: body.name, type: body.type,
        tin: body.tin || null, vatRegistrationNumber: body.vatRegistrationNumber || null, phone: body.phone || null, transactionType: body.transactionType || null,
        creditLimit: body.creditLimit ? Number(body.creditLimit) : null,
      }),
    onSuccess: (p) => {
      queryClient.setQueryData<PartyDto[]>(["parties", company!.id], (was) => (was ? [...was, p] : was)); // there at once for the field that asked for it
      void queryClient.invalidateQueries({ queryKey: ["parties"] });
      onSaved(p);
    },
  });
  const onSubmit = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); create.mutate(formData(e.currentTarget)); };
  const close = () => { create.reset(); onClose(); };
  return (
    <Dialog open={open} title={t(type === "Supplier" ? "inv.newSupplier" : type === "Customer" && name !== undefined ? "inv.newCustomer" : "inv.newParty")} onClose={close}
      footer={<><button type="submit" form="party-form" disabled={create.isPending}>{t("common.save")}</button><button className="secondary" onClick={close}>{t("common.cancel")}</button></>}>
      {open && <form id="party-form" className="dialog-form" onSubmit={onSubmit}>
        <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required defaultValue={name} autoFocus /></label>
        <label>{t("fields.type")}
          <select name="type" defaultValue={type}>
            {(["Customer", "Supplier", "Both"] as const).map((k) => <option key={k} value={k}>{t(`inv.partyType.${k}`)}</option>)}
          </select>
        </label>
        <label>{t("fields.tin")}<input name="tin" inputMode="numeric" pattern="\d{10}" title={t("inv.tinHint")} /></label>
        <label>{t("inv.vatNumber")}<input name="vatRegistrationNumber" /></label>
        <label>{t("party.transactionType")}
          <select name="transactionType" defaultValue="">
            <option value="">{t("party.transactionTypeAuto")}</option>
            {TRANSACTION_TYPES.map((k) => <option key={k} value={k}>{t(`party.tt.${k}`)}</option>)}
          </select>
        </label>
        <label>{t("inv.phone")}<input name="phone" type="tel" /></label>
        {can(me, "core.parties.credit-control") && (
          <label>{t("credit.limit")}<input name="creditLimit" type="number" min="0" step="0.01" placeholder={t("credit.noLimit")} /></label>
        )}
        {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
      </form>}
    </Dialog>
  );
}
