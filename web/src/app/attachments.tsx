import { useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { TFunction } from "i18next";
import { useTranslation } from "react-i18next";
import { api, download } from "../lib/api";
import { todayIso } from "../lib/ethiopian";
import { can, type MeDto } from "../lib/types";
import type { Section } from "../ui/fiori";
import { viewable } from "../lib/viewer";
import { useSession } from "./context";
import { FileViewer } from "./FileViewer";
import { ScanDialog } from "./ScanDialog";

type AttachmentDto = { id: string; fileName: string; contentType: string; size: number; uploadedAt: string; uploadedBy?: string };

const size = (bytes: number) => (bytes < 1024 * 1024 ? `${Math.max(1, Math.round(bytes / 1024))} KB` : `${(bytes / 1024 / 1024).toFixed(1)} MB`);

/** The files attached to a record (a supplier's invoice scan, a court order, a contract): look at a PDF or picture, download the rest, add (PDF, images, Office, CSV; 10 MB) and remove.
 * `readOnly`: this user may only open them, whatever their role allows elsewhere. */
export function Attachments({ id, readOnly }: { id: string; readOnly?: boolean }) {
  const { t, i18n } = useTranslation();
  const { company, me } = useSession();
  const queryClient = useQueryClient();
  const input = useRef<HTMLInputElement>(null);
  const [viewing, setViewing] = useState<AttachmentDto | null>(null);
  const [scanning, setScanning] = useState(false);
  const key = ["attachments", company?.id, id];
  const files = useQuery({ queryKey: key, queryFn: () => api<AttachmentDto[]>(`/api/attachments?companyId=${company!.id}&entityId=${id}`), enabled: !!company });
  const refresh = () => { void queryClient.invalidateQueries({ queryKey: key }); void queryClient.invalidateQueries({ queryKey: ["history", id] }); };
  const add = useMutation({
    mutationFn: (file: File) => {
      const form = new FormData();
      form.append("companyId", company!.id);
      form.append("entityId", id);
      form.append("file", file);
      return api<AttachmentDto>("/api/attachments", { method: "POST", body: form });
    },
    onSettled: () => { if (input.current) input.current.value = ""; },
    onSuccess: () => { setScanning(false); refresh(); },
  });
  const remove = useMutation({ mutationFn: (fileId: string) => api<AttachmentDto>(`/api/attachments/${fileId}`, { method: "DELETE" }), onSuccess: refresh });
  const mayAdd = !readOnly && can(me, "core.attachments.create");
  const mayRemove = !readOnly && can(me, "core.attachments.delete");
  if (files.isPending) return <p className="muted">{t("common.loading")}</p>;
  if (files.isError) return <p className="error">{files.error.message}</p>;
  const when = (iso: string) => new Date(iso).toLocaleDateString(i18n.language === "am" ? "am-ET" : "en-GB", { dateStyle: "medium" });

  return (
    <>
      {files.data.length > 0 ? (
        <table className="table responsive">
          <thead><tr><th>{t("attachments.file")}</th><th className="num">{t("attachments.size")}</th><th>{t("attachments.added")}</th>{mayRemove && <th />}</tr></thead>
          <tbody>
            {files.data.map((f) => (
              <tr key={f.id}>
                <td data-label={t("attachments.file")}><button type="button" className="link-button" onClick={() => { if (viewable(f.contentType)) setViewing(f); else void download(`/api/attachments/${f.id}/content`, f.fileName); }}>{f.fileName}</button></td>
                <td data-label={t("attachments.size")} className="num">{size(f.size)}</td>
                <td data-label={t("attachments.added")} className="small">{when(f.uploadedAt)}{f.uploadedBy && ` · ${f.uploadedBy}`}</td>
                {mayRemove && <td className="num"><button type="button" className="link-button" disabled={remove.isPending}
                  onClick={() => { if (window.confirm(t("attachments.confirmRemove", { name: f.fileName }))) remove.mutate(f.id); }}>{t("ui.remove")}</button></td>}
              </tr>
            ))}
          </tbody>
        </table>
      ) : <div className="empty">{t("attachments.none")}</div>}
      {mayAdd && (
        <div className="inline-form">
          <label className="button secondary file-button">{add.isPending ? t("common.loading") : t("attachments.add")}
            <input ref={input} type="file" hidden accept=".pdf,.png,.jpg,.jpeg,.webp,.xlsx,.docx,.csv,.txt" disabled={add.isPending}
              onChange={(e) => { const file = e.target.files?.[0]; if (file) add.mutate(file); }} />
          </label>
          <button type="button" className="secondary scan-button" onClick={() => { add.reset(); setScanning(true); }}>{t("scan.open")}</button>
          <span className="muted small">{t("attachments.hint")}</span>
        </div>
      )}
      {viewing && <FileViewer path={`/api/attachments/${viewing.id}/content`} name={viewing.fileName} type={viewing.contentType} onClose={() => setViewing(null)} />}
      {scanning && <ScanDialog name={`${t("scan.fileName")}-${todayIso()}-${(files.data.length + 1)}`} saving={add.isPending} error={add.error?.message} onClose={() => setScanning(false)} onPdf={(file) => add.mutate(file)} />}
      {((add.isError && !scanning) || remove.isError) && <p className="error">{(add.error ?? remove.error)?.message}</p>}
    </>
  );
}

/** The Attachments section for an object page, when the user may see attachments; spread it before the History section. */
export function attachmentsSection(t: TFunction, me: MeDto, id: string | undefined): Section[] {
  return id && can(me, "core.attachments.read") ? [{ id: "attachments", title: t("attachments.title"), content: <Attachments id={id} />, recordId: id, aside: true }] : [];
}
