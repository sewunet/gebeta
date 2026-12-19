import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { RightsGrid } from "../app/RightsGrid";
import { useSession } from "../app/context";
import { historySection } from "../app/history";
import { api, post, put } from "../lib/api";
import { useRightsCatalogue, useRoles, useUsers } from "../lib/queries";
import { areasOf, pack, unpack, type Picked } from "../lib/rights";
import { rightsOn, type RoleDto } from "../lib/types";
import { EditFooter, ListReport, MessageStrip, More, ObjectPage, ObjectStatus } from "../ui/fiori";

/** The roles and what each allows. System roles come with Gebeta and are kept up to date on every release; a company makes its own beside them. */
export function Roles() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { me } = useSession();
  const roles = useRoles();
  const users = useUsers();
  const holders = (name: string) => users.data?.filter((u) => u.roles.includes(name)).length;
  const rows = roles.data ?? [];

  return (
    <ListReport title={t("nav.roles")} tableTitle={t("nav.roles")} count={rows.length}
      toolbar={rightsOn(me, "core.roles").create && <button onClick={() => void navigate({ to: "/roles/new" })}>{t("roles.new")}</button>}>
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.name")}</th><th>{t("roles.description")}</th><th className="num">{t("nav.users")}</th><th>{t("fields.type")}</th></tr></thead>
          <tbody>
            {rows.map((r) => (
              <tr key={r.id} className="navigable" onClick={() => void navigate({ to: "/roles/$id", params: { id: r.id } })}>
                <td data-label={t("fields.name")}><Link to="/roles/$id" params={{ id: r.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="strong-link">{r.name}</span></Link></td>
                <td data-label={t("roles.description")} className="small">{r.description ?? "—"}</td>
                <td data-label={t("nav.users")} className="num">{holders(r.name) ?? "—"}</td>
                <td data-label={t("fields.type")}>{r.isSystem ? <ObjectStatus tone="information">{t("roles.system")}</ObjectStatus> : t("roles.custom")}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : <div className="empty">{roles.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** Name, description and the grid of rights, for a new role and for changing one. */
function RoleForm({ id, start, catalogue, onSave }: { id: string; start: { name: string; description?: string; permissions: string[] }; catalogue: string[]; onSave: (body: object) => void }) {
  const { t } = useTranslation();
  const areas = useMemo(() => areasOf(catalogue), [catalogue]);
  const [picked, setPicked] = useState<Picked>(() => unpack(start.permissions, areas));
  const submit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    onSave({ name: f.get("name"), description: f.get("description") || null, permissions: pack(picked) });
  };
  return (
    <form id={id} onSubmit={submit}>
      <div className="form-columns">
        <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={80} defaultValue={start.name} /></label>
        <label>{t("roles.description")}<input name="description" maxLength={500} defaultValue={start.description ?? ""} /></label>
      </div>
      <p className="muted small">{t("roles.viewHint")} {t("roles.deleteHint")}</p>
      <RightsGrid areas={areas} picked={picked} onChange={setPicked} />
    </form>
  );
}

/** A new role, empty or starting from another. */
export function RoleCreate() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { from } = useSearch({ from: "/roles/new" });
  const roles = useRoles();
  const catalogue = useRightsCatalogue();
  const save = useMutation({
    mutationFn: (body: object) => post<RoleDto>("/api/core/roles", body),
    onSuccess: (r) => { void queryClient.invalidateQueries({ queryKey: ["roles"] }); void navigate({ to: "/roles/$id", params: { id: r.id }, replace: true }); },
  });
  const source = roles.data?.find((r) => r.id === from);
  return (
    <ObjectPage
      breadcrumb={<Link to="/roles">{t("nav.roles")}</Link>}
      title={t("roles.new")}
      footer={<EditFooter form="role-form" saving={save.isPending} error={save.error?.message} onCancel={() => void navigate({ to: "/roles" })} saveLabel={t("common.save")} cancelLabel={t("common.cancel")} />}
      sections={[{ id: "permissions", title: t("roles.permissions"), content: !roles.data || !catalogue.data ? (catalogue.isError ? <MessageStrip tone="negative">{catalogue.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>) : (
        <>
          <div data-unsaved="ignore">
            <label className="rights-start">{t("roles.startFrom")}<select data-helper value={from ?? ""} onChange={(e) => void navigate({ to: "/roles/new", search: e.target.value ? { from: e.target.value } : {}, replace: true })}>
              <option value="">{t("roles.nothing")}</option>
              {roles.data.map((r) => <option key={r.id} value={r.id}>{r.name}</option>)}
            </select></label>
          </div>
          <RoleForm key={from ?? ""} id="role-form" catalogue={catalogue.data} onSave={(body) => save.mutate(body)}
            start={source ? { name: t("roles.copyOf", { name: source.name }), description: source.description, permissions: source.permissions } : { name: "", permissions: ["core.companies.read"] }} />
        </>
      ) }]}
    />
  );
}

/** One role: what it allows and who holds it; a company's own role can be changed or deleted here, and any role copied. */
export function RoleDetail() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { me } = useSession();
  const { id } = useParams({ from: "/roles/$id" });
  const roles = useRoles();
  const users = useUsers();
  const catalogue = useRightsCatalogue();
  const [editing, setEditing] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const areas = useMemo(() => areasOf(catalogue.data ?? []), [catalogue.data]);
  const save = useMutation({
    mutationFn: (body: object) => put<RoleDto>(`/api/core/roles/${id}`, body),
    onSuccess: (r) => {
      queryClient.setQueryData<RoleDto[]>(["roles"], (all) => all?.map((x) => (x.id === r.id ? r : x)));
      for (const key of ["users", "history"]) void queryClient.invalidateQueries({ queryKey: [key] }); // users carry the role's name
      setEditing(false); setNotice(t("roles.saved", { name: r.name }));
    },
  });
  const remove = useMutation({
    mutationFn: () => api(`/api/core/roles/${id}`, { method: "DELETE" }),
    onSuccess: () => { void navigate({ to: "/roles", replace: true }); void queryClient.invalidateQueries({ queryKey: ["roles"] }); },
  });
  if (roles.isPending) return <p className="muted">{t("common.loading")}</p>;
  const r = roles.data?.find((x) => x.id === id);
  if (!r) return <MessageStrip tone="negative">{t("roles.notFound")}</MessageStrip>;
  const holders = users.data?.filter((u) => u.roles.includes(r.name)) ?? [];
  const may = rightsOn(me, "core.roles");
  const picked = unpack(r.permissions, areas);

  return (
    <ObjectPage
      breadcrumb={<Link to="/roles">{t("nav.roles")}</Link>}
      title={r.name}
      subtitle={r.description}
      status={r.isSystem ? <ObjectStatus tone="information">{t("roles.system")}</ObjectStatus> : undefined}
      kpis={[{ label: t("roles.permissions"), value: String(catalogue.data ? picked.rights.length : "—") }, { label: t("nav.users"), value: String(holders.length) }]}
      actions={!editing && <>
        {may.edit && !r.isSystem && <button disabled={!catalogue.data} onClick={() => { save.reset(); setNotice(null); setEditing(true); }}>{t("ui.edit")}</button>}
        {may.create && <Link to="/roles/new" search={{ from: r.id }} className="button secondary">{t("roles.copy")}</Link>}
        <More>{may.delete && !r.isSystem && <button className="secondary" disabled={remove.isPending || holders.length > 0} title={holders.length ? t("roles.inUse") : undefined}
          data-confirm={t("roles.confirmDelete", { name: r.name })} onClick={() => remove.mutate()}>{t("roles.delete")}</button>}</More>
      </>}
      footer={editing && <EditFooter form="role-form" saving={save.isPending} error={save.error?.message} onCancel={() => setEditing(false)} saveLabel={t("common.save")} cancelLabel={t("common.cancel")} />}
      messages={<>
        {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        {remove.isError && <MessageStrip tone="negative">{remove.error.message}</MessageStrip>}
        {r.isSystem && may.create && <MessageStrip tone="information">{t("roles.systemHint")}</MessageStrip>}
      </>}
      sections={[
        { id: "permissions", title: t("roles.permissions"), content: !catalogue.data ? (catalogue.isError ? <MessageStrip tone="negative">{catalogue.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>)
          : editing ? <RoleForm id="role-form" start={r} catalogue={catalogue.data} onSave={(body) => save.mutate(body)} />
          : <>{r.permissions.includes("*") && <p>{t("roles.fullAccess")}</p>}<RightsGrid key={r.permissions.join()} areas={areas} picked={picked} /></> },
        { id: "users", title: t("nav.users"), hidden: editing, content: holders.length ? (
          <ul className="plain-list">{holders.map((u) => <li key={u.id}><Link to="/users/$id" params={{ id: u.id }}>{u.fullName ?? u.username}</Link> <span className="muted small mono">{u.username}</span></li>)}</ul>
        ) : <p className="muted">{t("common.empty")}</p> },
        ...(editing || r.isSystem ? [] : historySection(t, me, r.id, "Role")),
      ]}
    />
  );
}
