import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, put } from "../../lib/api";
import type { CashSettingsDto } from "../../lib/types";
import { Dialog, MessageStrip } from "../../ui/fiori";

/** The company's cash settings: petty cash requested by itself below a minimum, the target to top up to, and the default accounts. */
export function CashSettingsButton() {
  const { t } = useTranslation();
  const { company } = useSession();
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const settings = useQuery({ queryKey: ["cash-settings", company?.id], queryFn: () => api<CashSettingsDto>(`/api/cash/companies/${company!.id}/settings`), enabled: !!company && open });
  const save = useMutation({
    mutationFn: (body: object) => put<CashSettingsDto>(`/api/cash/companies/${company!.id}/settings`, body),
    onSuccess: (s) => { queryClient.setQueryData(["cash-settings", company?.id], s); setOpen(false); },
  });
  const s = settings.data;
  const onSave = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    save.mutate({ enableAutoRequest: f.get("enableAutoRequest") === "on", minimumBalance: Number(f.get("minimumBalance") || 0), targetBalance: Number(f.get("targetBalance") || 0),
      defaultCashAccountCode: f.get("defaultCashAccountCode") || null, defaultSourceAccountCode: f.get("defaultSourceAccountCode") || null });
  };
  return (
    <>
      <button className="secondary" onClick={() => setOpen(true)}>{t("cashSettings.button")}</button>
      <Dialog open={open} title={t("cashSettings.title")} onClose={() => setOpen(false)}
        footer={<><button type="submit" form="cash-settings-form" disabled={save.isPending || !s}>{t("common.save")}</button><button className="secondary" onClick={() => setOpen(false)}>{t("common.cancel")}</button></>}>
        {settings.isError && <MessageStrip tone="negative">{settings.error.message}</MessageStrip>}
        {s && (
          <form id="cash-settings-form" className="dialog-form" onSubmit={onSave} key={JSON.stringify(s)}>
            <label className="check"><input type="checkbox" name="enableAutoRequest" defaultChecked={s.enableAutoRequest} /> {t("cashSettings.autoRequest")}</label>
            <label>{t("cashSettings.minimum")}<input name="minimumBalance" type="number" min={0} step="0.01" defaultValue={s.minimumBalance} /></label>
            <label>{t("cashSettings.target")}<input name="targetBalance" type="number" min={0} step="0.01" defaultValue={s.targetBalance} /></label>
            <label>{t("cashSettings.cashAccount")}<input name="defaultCashAccountCode" className="mono" defaultValue={s.defaultCashAccountCode} /></label>
            <label>{t("cashSettings.sourceAccount")}<input name="defaultSourceAccountCode" className="mono" defaultValue={s.defaultSourceAccountCode} /></label>
            <p className="muted small">{t("cashSettings.hint")}</p>
            {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
          </form>
        )}
      </Dialog>
    </>
  );
}
