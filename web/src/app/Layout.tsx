import { useEffect, useRef, useState, type ReactNode } from "react";
import { Link, Outlet, useRouterState } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useAuth } from "../lib/auth";
import { useUnreadNotifications } from "../lib/queries";
import { can } from "../lib/types";
import { APPS, GROUPS, type Group } from "./apps";
import { useSession } from "./context";
import { Building2, ChevronRight, Search } from "lucide-react";
import { Dialog } from "../ui/fiori";
import { CommandPalette } from "./CommandPalette";
import { BellIcon, ChevronIcon, CloseIcon, CollapseIcon, ExpandIcon, GROUP_ICONS, HelpIcon, HomeIcon, MenuIcon } from "./icons";

const FOLDED_KEY = "gebeta.menu.folded";
const RAIL_KEY = "gebeta.menu.rail";
const DESKTOP = "(min-width: 1024px)";

/** Whether the screen is wide enough for the persistent sidebar (from 1024 px). */
function useDesktop() {
  const [desktop, setDesktop] = useState(() => typeof window !== "undefined" && window.matchMedia?.(DESKTOP).matches === true);
  useEffect(() => {
    const query = window.matchMedia?.(DESKTOP);
    if (!query) return;
    const change = () => setDesktop(query.matches);
    query.addEventListener("change", change);
    return () => query.removeEventListener("change", change);
  }, []);
  return desktop;
}

/** On desktop the sidebar is either expanded or a rail of icons; remembered in this browser. */
function useRail() {
  const [rail, setRail] = useState<boolean>(() => {
    try { return localStorage.getItem(RAIL_KEY) === "true"; } catch { return false; }
  });
  const set = (value: boolean) => {
    try { localStorage.setItem(RAIL_KEY, String(value)); } catch { /* storage unavailable */ }
    setRail(value);
  };
  return [rail, set] as const;
}

/** The menu groups the user folded, remembered in this browser (a convenience: everything works without it). */
function useFolded() {
  const [folded, setFolded] = useState<Group[]>(() => {
    try { return JSON.parse(localStorage.getItem(FOLDED_KEY) ?? "[]") as Group[]; } catch { return []; }
  });
  const toggle = (g: Group) => setFolded((f) => {
    const next = f.includes(g) ? f.filter((x) => x !== g) : [...f, g];
    try { localStorage.setItem(FOLDED_KEY, JSON.stringify(next)); } catch { /* storage unavailable */ }
    return next;
  });
  return [folded, toggle] as const;
}

/**
 * The application shell in the SAP Fiori Horizon style: a 52 px shell bar (menu, Gebeta, breadcrumb, the ⌘K search, the company, notifications, help, the
 * user menu) and a sidebar.
 * From 1024 px the sidebar is always there, beside a page that scrolls on its own: expanded (256 px) or collapsed to a rail of
 * icons (68 px) with tooltips. Below that it is an off-canvas drawer over a backdrop, with focus kept inside and Escape to
 * close. Settings and the collapse toggle are pinned at the bottom, outside the scrolling list. The home page is the launchpad of tiles.
 */
export function Layout() {
  const { t } = useTranslation();
  const { signOut } = useAuth();
  const { me, modules, companies, company, setCompanyId, savePreferences } = useSession();
  const unread = useUnreadNotifications().data?.count ?? 0;
  const desktop = useDesktop();
  const [rail, setRail] = useRail();
  const [drawer, setDrawer] = useState(false);
  const [userMenu, setUserMenu] = useState(false);
  const [searching, setSearching] = useState(false);
  const [help, setHelp] = useState(false);
  const isMac = typeof navigator !== "undefined" && /Mac|iPhone|iPad/.test(navigator.platform);
  const [folded, toggleGroup] = useFolded();
  const path = useRouterState({ select: (s) => s.location.pathname });
  const userRef = useRef<HTMLDivElement>(null);
  const asideRef = useRef<HTMLElement>(null);
  const menuButton = useRef<HTMLButtonElement>(null);
  const installed = (m?: string) => !m || modules.some((x) => x.id === m);
  const apps = APPS.filter((a) => installed(a.module) && can(me, a.permission));
  const current = apps.filter((a) => path.startsWith(a.path)).sort((a, b) => b.path.length - a.path.length)[0];
  const initials = (me.fullName ?? me.username).split(/\s+/).map((w) => w[0]).slice(0, 2).join("").toUpperCase();
  const collapsed = desktop && rail; // labels hidden, icons only
  const open = desktop || drawer; // the sidebar is on screen

  useEffect(() => { setDrawer(false); setUserMenu(false); }, [path]);
  useEffect(() => {
    const close = (e: MouseEvent) => { if (userRef.current && !userRef.current.contains(e.target as Node)) setUserMenu(false); };
    document.addEventListener("mousedown", close);
    return () => document.removeEventListener("mousedown", close);
  }, []);

  // ⌘K / Ctrl+K opens the search from anywhere.
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === "k") { e.preventDefault(); setSearching(true); }
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, []);

  // Escape closes the user menu, then the drawer (focus goes back to the menu button).
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key !== "Escape") return;
      if (userMenu) { setUserMenu(false); return; }
      if (drawer) { setDrawer(false); menuButton.current?.focus(); }
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [userMenu, drawer]);

  // The open drawer keeps keyboard focus inside it.
  useEffect(() => {
    if (!drawer || desktop) return;
    const aside = asideRef.current;
    const focusable = () => Array.from(aside?.querySelectorAll<HTMLElement>("a[href], button:not([disabled]), select") ?? []);
    focusable()[0]?.focus();
    const trap = (e: KeyboardEvent) => {
      if (e.key !== "Tab") return;
      const items = focusable();
      if (items.length === 0) return;
      const first = items[0]!, last = items[items.length - 1]!;
      if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
      else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
    };
    document.addEventListener("keydown", trap);
    return () => document.removeEventListener("keydown", trap);
  }, [drawer, desktop]);

  const toggleMenu = () => (desktop ? setRail(!rail) : setDrawer((d) => !d));
  // In the rail, a group's icon opens the sidebar on that group.
  const openGroup = (g: Group) => {
    if (folded.includes(g)) toggleGroup(g);
    setRail(false);
  };
  const groupOpen = (g: Group) => !folded.includes(g) || current?.group === g; // the group of the page you are on always shows
  const link = (to: string, label: string, icon?: ReactNode, exact = false) => (
    <Link key={to} to={to} className="nav-link" activeOptions={{ exact }} activeProps={{ "aria-current": "page" }} data-tip={collapsed ? label : undefined}
      aria-label={collapsed ? label : undefined}>
      {icon}<span className="nav-label">{label}</span>
    </Link>
  );
  const groups = GROUPS.filter((g) => g !== "settings").map((g) => ({ g, items: apps.filter((a) => a.group === g) })).filter((x) => x.items.length > 0);
  const settings = apps.filter((a) => a.group === "settings");

  return (
    <div className={`shell ${desktop ? (collapsed ? "with-rail" : "with-sidebar") : ""}`}>
      <a href="#main" className="skip-link">{t("shell.skip")}</a>
      <header className="shell-bar">
        <button ref={menuButton} className="shell-icon" aria-label={desktop ? t(collapsed ? "shell.expand" : "shell.collapse") : t("shell.menu")}
          aria-expanded={desktop ? !collapsed : drawer} aria-controls="sidebar" onClick={toggleMenu}><MenuIcon /></button>
        <Link to="/" className="shell-brand" aria-label={t("app.name")}>
          <span className="brand-badge"><img src="/gebeta-mark.svg" alt="" width={20} height={20} /></span>
          <span className="brand-title">{t("app.name")}</span>
        </Link>
        <nav className="crumbs" aria-label={t("shell.breadcrumb")}>
          <ChevronRight className="icon" aria-hidden />
          {current ? <>
            <Link to="/">{t("nav.home")}</Link>
            <ChevronRight className="icon" aria-hidden /><span>{t(`nav.${current.group}`)}</span>
            <ChevronRight className="icon" aria-hidden /><span aria-current="page">{t(current.title)}</span>
          </> : <span aria-current="page">{t("nav.home")}</span>}
        </nav>
        <button type="button" className="shell-search" onClick={() => setSearching(true)} aria-label={t("search.title")} aria-keyshortcuts="Control+K Meta+K">
          <Search size={16} aria-hidden /><span>{t("search.prompt")}</span><kbd>{isMac ? "⌘K" : "Ctrl K"}</kbd>
        </button>
        <label className="org-pill" title={t("common.company")}>
          <Building2 className="icon" aria-hidden />
          <select aria-label={t("common.company")} value={company?.id ?? ""} onChange={(e) => setCompanyId(e.target.value)}>
            {companies.map((c) => <option key={c.id} value={c.id}>{c.abbreviation ? `${c.abbreviation} · ${c.name}` : c.name}</option>)}
          </select>
        </label>
        <Link to="/inbox" className="shell-icon shell-bell" aria-label={unread > 0 ? t("inbox.bellUnread", { count: unread }) : t("inbox.title")}>
          <BellIcon />
          {unread > 0 && <span className="bell-dot" aria-hidden />}
        </Link>
        <button type="button" className="shell-icon" aria-label={t("shell.help")} onClick={() => setHelp(true)}><HelpIcon /></button>
        <div className="shell-user" ref={userRef}>
          <button className="avatar" aria-label={me.fullName ?? me.username} aria-haspopup="menu" aria-expanded={userMenu} onClick={() => setUserMenu((u) => !u)}>{initials}</button>
          {userMenu && (
            <div className="popover" role="menu">
              <div className="popover-head"><strong>{me.fullName ?? me.username}</strong><span className="muted small">{me.username}</span></div>
              <label className="popover-row">{t("common.language")}
                <div className="segmented">
                  <button className={me.language === "en" ? "on" : ""} onClick={() => savePreferences({ language: "en" })}>English</button>
                  <button className={me.language === "am" ? "on" : ""} onClick={() => savePreferences({ language: "am" })}>አማርኛ</button>
                </div>
              </label>
              <label className="popover-row">{t("common.calendar")}
                <select value={me.calendar} onChange={(e) => savePreferences({ calendar: e.target.value as typeof me.calendar })}>
                  {(["Ethiopian", "Gregorian", "Both"] as const).map((c) => <option key={c} value={c}>{t(`calendar.${c}`)}</option>)}
                </select>
              </label>
              <button className="secondary" onClick={() => void signOut()}>{t("common.signOut")}</button>
            </div>
          )}
        </div>
      </header>
      <CommandPalette open={searching} onClose={() => setSearching(false)} apps={apps} />
      <Dialog open={help} title={t("shell.help")} onClose={() => setHelp(false)}>
        <ul className="plain-list help-list">
          <li><kbd>{isMac ? "⌘K" : "Ctrl K"}</kbd> {t("help.search")}</li>
          <li><kbd>Esc</kbd> {t("help.escape")}</li>
          <li><kbd>Tab</kbd> {t("help.skip")}</li>
        </ul>
        <p className="muted small">{t("help.calendar")}</p>
      </Dialog>

      {drawer && !desktop && <div className="nav-scrim" onClick={() => setDrawer(false)} aria-hidden />}
      <aside id="sidebar" ref={asideRef} className={`sidebar ${collapsed ? "rail" : ""} ${!desktop ? (drawer ? "drawer open" : "drawer") : ""}`}
        aria-hidden={!open} inert={!open} {...(!desktop && drawer ? { role: "dialog", "aria-modal": true, "aria-label": t("shell.menu") } : {})}>
        {!desktop && (
          <div className="sidebar-top">
            <button className="sidebar-close" aria-label={t("common.close")} onClick={() => { setDrawer(false); menuButton.current?.focus(); }}><CloseIcon /></button>
          </div>
        )}

        <nav className="sidebar-nav" aria-label={t("shell.mainNav")}>
          {link("/", t("nav.home"), <HomeIcon />, true)}
          {groups.map(({ g, items }) => {
            const GroupIcon = GROUP_ICONS[g];
            const active = current?.group === g;
            if (collapsed) {
              return (
                <button key={g} type="button" className={`nav-link nav-rail-group ${active ? "active" : ""}`} data-tip={t(`nav.${g}`)} aria-label={t(`nav.${g}`)}
                  aria-current={active ? "true" : undefined} onClick={() => openGroup(g)}>
                  <GroupIcon />
                </button>
              );
            }
            const isOpen = groupOpen(g);
            return (
              <div key={g} className="nav-section">
                <button type="button" className="nav-group" aria-expanded={isOpen} aria-controls={`nav-${g}`} onClick={() => toggleGroup(g)}>
                  <span>{t(`nav.${g}`)}</span><span className="chevron"><ChevronIcon /></span>
                </button>
                {isOpen && <div className="nav-items" id={`nav-${g}`}>{items.map((a) => link(a.path, t(a.title)))}</div>}
              </div>
            );
          })}
        </nav>

        <div className="sidebar-bottom">
          {settings.length > 0 && (collapsed
            ? (
              <button type="button" className={`nav-link nav-rail-group ${current?.group === "settings" ? "active" : ""}`} data-tip={t("nav.settings")}
                aria-label={t("nav.settings")} onClick={() => openGroup("settings")}>
                <GROUP_ICONS.settings />
              </button>
            )
            : (
              <div className="nav-section">
                <button type="button" className="nav-group" aria-expanded={groupOpen("settings")} aria-controls="nav-settings" onClick={() => toggleGroup("settings")}>
                  <span className="nav-group-label"><GROUP_ICONS.settings />{t("nav.settings")}</span><span className="chevron"><ChevronIcon /></span>
                </button>
                {groupOpen("settings") && <div className="nav-items" id="nav-settings">{settings.map((a) => link(a.path, t(a.title)))}</div>}
              </div>
            ))}
          {desktop && (
            <button type="button" className="nav-link collapse-toggle" onClick={() => setRail(!collapsed)} aria-label={t(collapsed ? "shell.expand" : "shell.collapse")}
              data-tip={collapsed ? t("shell.expand") : undefined}>
              {collapsed ? <ExpandIcon /> : <CollapseIcon />}<span className="nav-label">{t("shell.collapse")}</span>
            </button>
          )}
        </div>
      </aside>

      <main id="main" className="content" tabIndex={-1}>
        <Outlet />
      </main>
    </div>
  );
}
