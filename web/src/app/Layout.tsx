import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { Link, Outlet, useNavigate, useRouterState } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useAuth } from "../lib/auth";
import { useUnreadNotifications } from "../lib/queries";
import { can } from "../lib/types";
import { APPS, GROUPS, fitsCompany, type Group } from "./apps";
import { useSession } from "./context";
import { Building2, ChevronRight, Search } from "lucide-react";
import { ConfirmHost, Dialog } from "../ui/fiori";
import { CommandPalette } from "./CommandPalette";
import { BellIcon, ChevronIcon, CloseIcon, GROUP_ICONS, HelpIcon, HomeIcon, MenuIcon } from "./icons";

const OPENED_KEY = "gebeta.menu.open";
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

/**
 * The one menu group that is open (an accordion), so the whole menu fits the screen without scrolling. It follows the page you open; remembered in this
 * browser (a convenience: everything works without it).
 */
function useOpenGroup() {
  const [open, setOpen] = useState<Group | null>(() => {
    try { return (localStorage.getItem(OPENED_KEY) as Group | null) || null; } catch { return null; }
  });
  const set = (g: Group | null) => {
    try { if (g) localStorage.setItem(OPENED_KEY, g); else localStorage.removeItem(OPENED_KEY); } catch { /* storage unavailable */ }
    setOpen(g);
  };
  return [open, set] as const;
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
  const [openGroupId, setOpenGroupId] = useOpenGroup();
  const [filter, setFilter] = useState("");
  const path = useRouterState({ select: (s) => s.location.pathname });
  const navigate = useNavigate();
  const navigateTo = (to: string) => navigate({ to });
  const userRef = useRef<HTMLDivElement>(null);
  const asideRef = useRef<HTMLElement>(null);
  const navRef = useRef<HTMLElement>(null);
  const flyoutRef = useRef<HTMLDivElement>(null);
  // When the open group's screens do not fit under the groups, they show in a panel beside the sidebar instead (desktop): the sidebar never scrolls.
  const [flyout, setFlyout] = useState(false);
  const [flyoutShown, setFlyoutShown] = useState(false);
  const [viewportHeight, setViewportHeight] = useState(() => window.innerHeight);
  const menuButton = useRef<HTMLButtonElement>(null);
  const installed = (m?: string) => !m || modules.some((x) => x.id === m);
  const apps = APPS.filter((a) => installed(a.module) && can(me, a.permission) && fitsCompany(a, company));
  const current = apps.filter((a) => path.startsWith(a.path)).sort((a, b) => b.path.length - a.path.length)[0];
  const initials = (me.fullName ?? me.username).split(/\s+/).map((w) => w[0]).slice(0, 2).join("").toUpperCase();
  const collapsed = desktop && rail; // labels hidden, icons only
  const open = desktop || drawer; // the sidebar is on screen

  useEffect(() => { setDrawer(false); setUserMenu(false); setFilter(""); setFlyoutShown(false); }, [path]);
  useEffect(() => {
    const onResize = () => setViewportHeight(window.innerHeight);
    window.addEventListener("resize", onResize);
    return () => window.removeEventListener("resize", onResize);
  }, []);
  // The panel closes on a click outside it and the sidebar, or Escape.
  useEffect(() => {
    if (!flyoutShown) return;
    const onDown = (e: MouseEvent) => {
      const target = e.target as Node;
      if (!flyoutRef.current?.contains(target) && !asideRef.current?.contains(target)) setFlyoutShown(false);
    };
    const onKey = (e: KeyboardEvent) => { if (e.key === "Escape") setFlyoutShown(false); };
    document.addEventListener("mousedown", onDown);
    document.addEventListener("keydown", onKey);
    return () => { document.removeEventListener("mousedown", onDown); document.removeEventListener("keydown", onKey); };
  }, [flyoutShown]);
  // The group of the page you open becomes the open one.
  const currentGroup = current?.group;
  useEffect(() => { if (currentGroup) setOpenGroupId(currentGroup); }, [currentGroup]); // eslint-disable-line react-hooks/exhaustive-deps
  // The page you are on stays in view in a long menu.
  useEffect(() => {
    const frame = requestAnimationFrame(() => asideRef.current?.querySelector('[aria-current="page"]')?.scrollIntoView({ block: "nearest" }));
    return () => cancelAnimationFrame(frame);
  }, [path, rail]);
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
  const toggleGroup = (g: Group) => {
    if (flyout && desktop) {
      setFlyoutShown(openGroupId === g ? !flyoutShown : true);
      setOpenGroupId(g);
      return;
    }
    setOpenGroupId(openGroupId === g ? null : g);
    setFlyoutShown(true); // if it turns out not to fit, it opens beside the sidebar
  };
  const openGroup = (g: Group) => {
    setOpenGroupId(g);
    setRail(false);
  };
  const needle = filter.trim().toLocaleLowerCase();
  const matches = (a: (typeof apps)[number]) => !needle || t(a.title).toLocaleLowerCase().includes(needle) || t(`nav.${a.group}`).toLocaleLowerCase().includes(needle);
  // While filtering every group with a match is open; otherwise the ones opened, and the group of the page you are on.
  const groupOpen = (g: Group) => !!needle || openGroupId === g;
  const link = (to: string, label: string, icon?: ReactNode, exact = false) => (
    <Link key={to} to={to} className="nav-link" activeOptions={{ exact }} activeProps={{ "aria-current": "page" }} data-tip={collapsed ? label : undefined}
      aria-label={collapsed ? label : undefined}>
      {icon}<span className="nav-label">{label}</span>
    </Link>
  );
  // Settings is the last group of the one list (no pinned block that would take the height).
  const groups = GROUPS.map((g) => ({ g, items: apps.filter((a) => a.group === g && matches(a)) })).filter((x) => x.items.length > 0);
  const firstMatch = groups.flatMap((x) => x.items)[0];
  const openItems = groups.find((x) => x.g === openGroupId)?.items ?? [];
  const asPanel = flyout && desktop && !collapsed && !needle;

  // Inline, does the open group overflow? In a panel, would it now fit (window taller, a smaller group)? Rows are about 31 px.
  useLayoutEffect(() => {
    const nav = navRef.current;
    if (!nav || !desktop || collapsed || needle || !openGroupId) { if (flyout) setFlyout(false); return; }
    if (!flyout && nav.scrollHeight > nav.clientHeight + 1) setFlyout(true);
    else if (flyout) {
      const last = nav.lastElementChild?.getBoundingClientRect().bottom ?? 0;
      const used = last - nav.getBoundingClientRect().top + 8; // what the groups take now, with the bottom padding
      if (openItems.length * 31 <= nav.clientHeight - used) setFlyout(false);
    }
  });
  void viewportHeight; // re-measures on resize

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
              {/* The company switcher is hidden in the narrow top bar; on a phone it is here, with the inbox. */}
              <label className="popover-row phone-only">{t("common.company")}
                <select value={company?.id ?? ""} onChange={(e) => { setCompanyId(e.target.value); setUserMenu(false); }}>
                  {companies.map((c) => <option key={c.id} value={c.id}>{c.abbreviation ? `${c.abbreviation} · ${c.name}` : c.name}</option>)}
                </select>
              </label>
              <Link to="/inbox" className="popover-row phone-only" onClick={() => setUserMenu(false)}>{t("inbox.title")}{unread > 0 && <span className="bell-dot" aria-hidden />}</Link>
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
      <ConfirmHost />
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

        {!collapsed && (
          <div className="sidebar-filter">
            <Search size={15} aria-hidden className="icon" />
            <input type="search" value={filter} onChange={(e) => setFilter(e.target.value)} placeholder={t("shell.findScreen")} aria-label={t("shell.findScreen")}
              onKeyDown={(e) => {
                if (e.key === "Escape" && filter) { e.stopPropagation(); setFilter(""); }
                if (e.key === "Enter" && firstMatch) { e.preventDefault(); void navigateTo(firstMatch.path); }
              }} />
          </div>
        )}
        <nav ref={navRef} className="sidebar-nav" aria-label={t("shell.mainNav")}>
          {!needle && link("/", t("nav.home"), <HomeIcon />, true)}
          {needle && !firstMatch && <p className="nav-empty">{t("shell.noScreen", { query: filter.trim() })}</p>}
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
                <button type="button" className={`nav-group ${active ? "active" : ""}`} aria-expanded={isOpen} aria-controls={`nav-${g}`} onClick={() => toggleGroup(g)}>
                  <span className="nav-group-label"><GroupIcon />{t(`nav.${g}`)}</span>
                  <span className="nav-group-end">{!isOpen && <span className="nav-count">{items.length}</span>}<span className="chevron"><ChevronIcon /></span></span>
                </button>
                {isOpen && !(asPanel && g === openGroupId) && <div className="nav-items" id={`nav-${g}`}>{items.map((a) => link(a.path, t(a.title)))}</div>}
              </div>
            );
          })}
        </nav>

      </aside>
      {asPanel && flyoutShown && openGroupId && (
        <div ref={flyoutRef} className="nav-flyout" id={`nav-${openGroupId}`} role="region" aria-label={t(`nav.${openGroupId}`)}>
          <div className="nav-flyout-title">{t(`nav.${openGroupId}`)}</div>
          <div className="nav-items">{openItems.map((a) => link(a.path, t(a.title)))}</div>
        </div>
      )}

      <main id="main" className="content" tabIndex={-1}>
        <Outlet />
      </main>
    </div>
  );
}
