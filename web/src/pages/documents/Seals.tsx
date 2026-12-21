import { useEffect, useRef, useState, type FormEvent, type PointerEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, put } from "../../lib/api";
import { userManager } from "../../lib/auth";
import { Dialog, ListReport, MessageStrip, ObjectStatus, confirmAction } from "../../ui/fiori";
import type { Signature, Stamp } from "./model";
import { inkOf, passwordFresh, toCanvas } from "./seal";
import { FormRule } from "../../app/FormCheck";

/** A picture only the API may hand out, shown on the page. */
function SealPicture({ path, version, alt }: { path: string; version: string; alt: string }) {
  const [url, setUrl] = useState<string>();
  useEffect(() => {
    let [made, gone] = ["", false];
    void userManager.getUser().then((user) => fetch(path, { headers: { Authorization: `Bearer ${user?.access_token ?? ""}` } })).then(async (r) => {
      if (!r.ok || gone) return;
      made = URL.createObjectURL(await r.blob());
      if (gone) URL.revokeObjectURL(made); else setUrl(made);
    }).catch(() => undefined);
    return () => { gone = true; if (made) URL.revokeObjectURL(made); };
  }, [path, version]);
  return url ? <img className="seal-picture" src={url} alt={alt} /> : null;
}

/** Choosing a picture from a file: the paper around the ink goes, and what is left is shown before it is used. */
function ChoosePicture({ onPicture }: { onPicture: (picture: Blob | null) => void }) {
  const { t } = useTranslation();
  const [shown, setShown] = useState<string>();
  const [problem, setProblem] = useState(false);
  useEffect(() => () => { if (shown) URL.revokeObjectURL(shown); }, [shown]);
  const choose = async (file: File | undefined) => {
    if (!file) return;
    const picture = await toCanvas(file).then((c) => inkOf(c, true)).catch(() => null);
    setProblem(!picture);
    setShown(picture ? URL.createObjectURL(picture) : undefined);
    onPicture(picture);
  };
  return <>
    <label className="button secondary file-button">{t("letters.choosePicture")}
      <input type="file" hidden accept="image/png,image/jpeg" onChange={(e) => { void choose(e.target.files?.[0]); e.target.value = ""; }} /></label>
    <p className="muted small">{t("letters.pictureHint")}</p>
    {problem && <MessageStrip tone="negative">{t("letters.pictureEmpty")}</MessageStrip>}
    {shown && <img className="seal-picture" src={shown} alt={t("letters.preview")} />}
  </>;
}

/** Writing the signature with a finger, a pen or the mouse. */
function DrawSignature({ onPicture }: { onPicture: (picture: Blob | null) => void }) {
  const { t } = useTranslation();
  const canvas = useRef<HTMLCanvasElement>(null);
  const last = useRef<[number, number] | null>(null);
  const at = (e: PointerEvent<HTMLCanvasElement>): [number, number] => {
    const box = e.currentTarget.getBoundingClientRect();
    return [((e.clientX - box.left) * e.currentTarget.width) / box.width, ((e.clientY - box.top) * e.currentTarget.height) / box.height];
  };
  const draw = (e: PointerEvent<HTMLCanvasElement>) => {
    if (!last.current) return;
    const g = e.currentTarget.getContext("2d")!;
    const to = at(e);
    Object.assign(g, { lineWidth: 5, lineCap: "round", lineJoin: "round", strokeStyle: "#1b2f7a" });
    g.beginPath(); g.moveTo(...last.current); g.lineTo(...to); g.stroke();
    last.current = to;
  };
  const stop = () => { if (last.current) { last.current = null; void inkOf(canvas.current!, false).then(onPicture); } };
  const clear = () => { const c = canvas.current!; c.getContext("2d")!.clearRect(0, 0, c.width, c.height); onPicture(null); };
  return <>
    <canvas ref={canvas} className="sign-pad" width={900} height={300} aria-label={t("letters.drawHere")}
      onPointerDown={(e) => { e.currentTarget.setPointerCapture(e.pointerId); last.current = at(e); draw(e); }} onPointerMove={draw} onPointerUp={stop} onPointerCancel={stop} />
    <div className="sign-pad-foot"><span className="muted small">{t("letters.drawHere")}</span><button type="button" className="link-button" onClick={clear}>{t("letters.clear")}</button></div>
  </>;
}

/** One's own signature: only its owner sees it, and changing it takes their password. */
export function MySignature() {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const [changing, setChanging] = useState(() => new URLSearchParams(window.location.search).has("change"));
  const [way, setWay] = useState<"draw" | "file">("draw");
  const [picture, setPicture] = useState<Blob | null>(null);
  const mine = useQuery({ queryKey: ["my-signature"], queryFn: () => api<Signature>("/api/letters/signature") });
  const done = (s: Signature) => { queryClient.setQueryData(["my-signature"], s); setChanging(false); setPicture(null); };
  const save = useMutation({ mutationFn: () => { const form = new FormData(); form.append("file", picture!, "signature.png"); return api<Signature>("/api/letters/signature", { method: "POST", body: form }); }, onSuccess: done });
  const remove = useMutation({ mutationFn: () => api<Signature>("/api/letters/signature", { method: "DELETE" }), onSuccess: done });
  const start = async () => { if (await passwordFresh("/me/signature?change=1")) { save.reset(); setChanging(true); } };
  const s = mine.data;
  return (
    <ListReport title={t("nav.mySignature")} tableTitle={t("nav.mySignature")} messages={<>
      <MessageStrip tone="information">{t("letters.signatureExplain")}</MessageStrip>
      {[mine, save, remove].map((q, i) => q.isError && <MessageStrip key={i} tone="negative">{q.error.message}</MessageStrip>)}</>}>
      <div className="seal-card">
        {mine.isPending && <p className="muted">{t("common.loading")}</p>}
        {s && !changing && <>
          {s.exists ? <><SealPicture path="/api/letters/signature/picture" version={s.since!} alt={t("nav.mySignature")} />
            <p className="muted small">{t("letters.since", { date: new Date(s.since!).toLocaleDateString(i18n.language === "am" ? "am-ET" : "en-GB", { dateStyle: "long" }) })}</p></>
            : <p>{t("letters.noSignature")}</p>}
          <div className="inline-fields"><button onClick={() => void start()}>{t(s.exists ? "letters.changeSignature" : "letters.addSignature")}</button>
            {s.exists && <button className="secondary" disabled={remove.isPending}
              onClick={() => void confirmAction(`${t("letters.removeSignature")} ${t("letters.removeSignatureAsk")}`, t("ui.remove")).then((yes) => { if (yes) remove.mutate(); })}>{t("ui.remove")}</button>}</div>
        </>}
        {changing && <>
          <div className="inline-fields" role="radiogroup" aria-label={t("letters.signatureWay")}>
            {(["draw", "file"] as const).map((w) => <label key={w} className="check"><input type="radio" name="way" checked={way === w} onChange={() => { setWay(w); setPicture(null); }} /> {t(`letters.way.${w}`)}</label>)}</div>
          {way === "draw" ? <DrawSignature onPicture={setPicture} /> : <ChoosePicture onPicture={setPicture} />}
          <div className="inline-fields"><button disabled={!picture || save.isPending} onClick={() => save.mutate()}>{t("common.save")}</button>
            <button className="secondary" onClick={() => { setChanging(false); setPicture(null); }}>{t("common.cancel")}</button></div>
        </>}
      </div>
    </ListReport>
  );
}

/** The company's stamps: a picture stays as it was added, because letters bear it; only the name changes, and whether it is still used. */
export function Stamps() {
  const { t } = useTranslation();
  const { company } = useSession();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState<Stamp | "new" | null>(() => (new URLSearchParams(window.location.search).has("add") ? "new" : null));
  const [picture, setPicture] = useState<Blob | null>(null);
  const list = useQuery({ queryKey: ["stamps", company?.id], queryFn: () => api<Stamp[]>(`/api/letters/stamps?companyId=${company!.id}`), enabled: !!company });
  const save = useMutation({
    mutationFn: (f: FormData) => {
      if (editing !== "new") return put<Stamp>(`/api/letters/stamps/${editing!.id}`, { name: f.get("name"), isActive: f.get("isActive") === "on" });
      const form = new FormData();
      form.append("companyId", company!.id);
      form.append("name", String(f.get("name")));
      form.append("file", picture!, "stamp.png");
      return api<Stamp>("/api/letters/stamps", { method: "POST", body: form });
    },
    onSuccess: () => { setEditing(null); setPicture(null); void queryClient.invalidateQueries({ queryKey: ["stamps"] }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const rows = list.data ?? [];
  const add = async () => { if (await passwordFresh("/letters/stamps?add=1")) { save.reset(); setPicture(null); setEditing("new"); } };
  return (
    <>
      <ListReport title={t("nav.stamps")} tableTitle={t("nav.stamps")} count={rows.length} toolbar={<button onClick={() => void add()}>{t("letters.addStamp")}</button>}
        messages={<><MessageStrip tone="information">{t("letters.stampsExplain")}</MessageStrip>{list.isError && <MessageStrip tone="negative">{list.error.message}</MessageStrip>}</>}>
        {rows.length ? <table className="table responsive">
          <thead><tr><th>{t("letters.picture")}</th><th>{t("fields.name")}</th><th className="num">{t("letters.uses")}</th><th>{t("letters.lastLetter")}</th><th>{t("fields.status")}</th><th /></tr></thead>
          <tbody>{rows.map((s) => <tr key={s.id}>
            <td data-label={t("letters.picture")}><SealPicture path={`/api/letters/stamps/${s.id}/picture`} version={s.id} alt={s.name} /></td>
            <td data-label={t("fields.name")}>{s.name}</td>
            <td data-label={t("letters.uses")} className="num">{s.uses}</td>
            <td data-label={t("letters.lastLetter")} className="mono">{s.lastLetter ?? "—"}</td>
            <td data-label={t("fields.status")}><ObjectStatus tone={s.isActive ? "positive" : "neutral"}>{t(s.isActive ? "status.Active" : "status.Inactive")}</ObjectStatus></td>
            <td className="num"><button className="link-button" onClick={() => { save.reset(); setEditing(s); }}>{t("ui.edit")}</button></td>
          </tr>)}</tbody>
        </table> : <div className="empty">{list.isPending ? t("common.loading") : t("letters.noStamps")}</div>}
      </ListReport>
      <Dialog open={!!editing} title={editing && editing !== "new" ? editing.name : t("letters.addStamp")} onClose={() => setEditing(null)}
        footer={<><button type="submit" form="stamp-form" disabled={save.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></>}>
        {editing && <form id="stamp-form" key={editing === "new" ? "new" : editing.id} className="dialog-form" onSubmit={(e: FormEvent<HTMLFormElement>) => { e.preventDefault(); save.mutate(new FormData(e.currentTarget)); }}>
          <FormRule ok={editing !== "new" || !!picture} message={t("formCheck.picture")} />
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={100} autoFocus defaultValue={editing === "new" ? "" : editing.name} /></label>
          {editing === "new" ? <ChoosePicture onPicture={setPicture} /> : <label className="check"><input type="checkbox" name="isActive" defaultChecked={editing.isActive} /> {t("status.Active")}</label>}
        </form>}
      </Dialog>
    </>
  );
}
