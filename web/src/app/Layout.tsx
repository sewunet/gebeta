import { useEffect, useRef, useState, type ReactNode } from "react";
import { readChoice, saveChoice, type ThemeChoice } from "../lib/theme";
import { Link, Outlet, useNavigate, useRouterState } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useAuth } from "../lib/auth";
import { useUnreadNotifications } from "../lib/queries";
import { can } from "../lib/types";
import { APPS, GROUPS, fitsCompany, type Group } from "./apps";
import { useSession } from "./context";
import { usePageWatch } from "./pageWatch";
import { favourites, remember, setFavourites, worthKeeping } from "../lib/visits";
import { Building2, Search, Star } from "lucide-react";
import { ConfirmHost, Dialog, ShellTrailContext, type ShellTrail } from "../ui/fiori";
import { CommandPalette } from "./CommandPalette";
import { manualPage } from "./help";
import { BellIcon, ChevronIcon, CloseIcon, GROUP_ICONS, HelpIcon, HomeIcon, MenuIcon } from "./icons";

const OPENED_KEY = "gebeta.menu.open";

/** The menu groups under a heading each, as the sidebar shows them; a group not named here goes under the last heading. */
const SECTIONS: { id: string; groups: readonly Group[] }[] = [
  { id: "overview", groups: ["me"] },
  { id: "operations", groups: ["documents", "restaurant", "selling", "buying", "stock", "manufacturing", "fleet", "sugar"] },
  { id: "finance", groups: ["savings", "accounting", "cash", "reports"] },
  { id: "people", groups: ["hr", "payroll"] },
  { id: "system", groups: ["settings"] },
];
const sectionOf = (g: Group) => (SECTIONS.find((s) => s.groups.includes(g)) ?? SECTIONS[SECTIONS.length - 1]!).id;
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
 * close. The list scrolls when it does not fit, and always shows the page you are on. The home page is the launchpad of tiles.
 */
export function Layout() {
  const { t, i18n } = useTranslation();
  const { signOut, institution, switchInstitution } = useAuth();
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
  const [theme, setTheme] = useState<ThemeChoice>(readChoice);
  const path = useRouterState({ select: (s) => s.location.pathname });
  const arrived = useRouterState({ select: (s) => s.resolvedLocation?.pathname === s.location.pathname });
  const navigate = useNavigate();
  const navigateTo = (to: string) => navigate({ to });
  const userRef = useRef<HTMLDivElement>(null);
  const asideRef = useRef<HTMLElement>(null);
  const navRef = useRef<HTMLElement>(null);
  const menuButton = useRef<HTMLButtonElement>(null);
  const installed = (m?: string) => !m || modules.some((x) => x.id === m);
  const apps = APPS.filter((a) => installed(a.module) && can(me, a.permission) && fitsCompany(a, company));
  const current = apps.filter((a) => path.startsWith(a.path)).sort((a, b) => b.path.length - a.path.length)[0];
  const initials = (me.fullName ?? me.username).split(/\s+/).map((w) => w[0]).slice(0, 2).join("").toUpperCase();
  const collapsed = desktop && rail; // labels hidden, icons only
  const open = desktop || drawer; // the sidebar is on screen

  useEffect(() => { setDrawer(false); setUserMenu(false); setFilter(""); }, [path]);
  // After a page change, focus goes to the new page (for keyboard and screen-reader users), unless the page put it in a field.
  const firstPath = useRef(path);
  useEffect(() => {
    if (!arrived || path === firstPath.current) return;
    firstPath.current = "";
    const frame = requestAnimationFrame(() => {
      const main = document.getElementById("main");
      if (main && !main.contains(document.activeElement)) main.focus({ preventScroll: true });
    });
    return () => cancelAnimationFrame(frame);
  }, [path, arrived]);
  // The group of the page you open becomes the open one.
  const currentGroup = current?.group;
  useEffect(() => { if (currentGroup) setOpenGroupId(currentGroup); }, [currentGroup]); // eslint-disable-line react-hooks/exhaustive-deps
  // A long menu scrolls: the page you are on stays in view, or the group just opened.
  useEffect(() => {
    const frame = requestAnimationFrame(() => {
      const nav = navRef.current;
      (nav?.querySelector('[aria-current="page"]') ?? nav?.querySelector('[aria-expanded="true"]')?.parentElement)?.scrollIntoView({ block: "nearest" });
    });
    return () => cancelAnimationFrame(frame);
  }, [path, rail, openGroupId]);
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

  // The browser tab says which page it is, and the page joins the recent ones once its title has settled.
  const [title, setTitle] = useState("");
  const companyId = company?.id;
  const isScreen = current?.path === path;
  usePageWatch(setTitle);
  useEffect(() => {
    const name = isScreen && current ? t(current.title) : title;
    document.title = path !== "/" && name ? `${name} · ${t("app.name")}` : t("app.name");
    if (!arrived || !companyId || !worthKeeping(path) || (!isScreen && !title)) return;
    const timer = setTimeout(() => remember(me.username, companyId, isScreen ? { path } : { path, title }), 800);
    return () => clearTimeout(timer);
  }, [title, path, arrived, isScreen, current, companyId, me.username, t]);

  const [starred, setStarred] = useState(() => favourites(me.username));
  useEffect(() => setStarred(favourites(me.username)), [path, me.username]); // the home page can change them too
  const toggleStar = (id: string) => {
    const next = starred.includes(id) ? starred.filter((x) => x !== id) : [...starred, id];
    setFavourites(me.username, next);
    setStarred(next);
  };

  const toggleMenu = () => (desktop ? setRail(!rail) : setDrawer((d) => !d));
  // In the rail, a group's icon opens the sidebar on that group.
  const toggleGroup = (g: Group) => setOpenGroupId(openGroupId === g ? null : g);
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
  const renderGroup = (g: Group, items: typeof apps) => {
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
          <span className="nav-group-end"><span className="chevron"><ChevronIcon /></span></span>
        </button>
        {isOpen && <div className="nav-items" id={`nav-${g}`}>{items.map((a) => link(a.path, t(a.title)))}</div>}
      </div>
    );
  };

  // Where the page is: shown by the page under its title (ui/fiori DynamicPage).
  const starOn = !!current && starred.includes(current.id);
  const trail: ShellTrail | null = current ? {
    label: t("shell.breadcrumb"),
    home: <Link to="/">{t("nav.home")}</Link>,
    group: t(`nav.${current.group}`),
    screen: isScreen ? <span aria-current="page">{t(current.title)}</span> : <Link to={current.path}>{t(current.title)}</Link>,
    extra: isScreen ? <button type="button" className={`star ${starOn ? "on" : ""}`} aria-pressed={starOn} onClick={() => toggleStar(current.id)}
      aria-label={t("home.favourite")} title={t(starOn ? "home.unstar" : "home.favourite")}><Star size={15} aria-hidden /></button> : undefined,
  } : null;

  return (
    <div className={`shell ${desktop ? (collapsed ? "with-rail" : "with-sidebar") : ""}`}>
      <a href="#main" className="skip-link">{t("shell.skip")}</a>
      <header className="shell-bar">
        <button ref={menuButton} className="shell-icon" aria-label={desktop ? t(collapsed ? "shell.expand" : "shell.collapse") : t("shell.menu")}
          aria-expanded={desktop ? !collapsed : drawer} aria-controls="sidebar" onClick={toggleMenu}><MenuIcon /></button>
        {!desktop && (
          <Link to="/" className="shell-brand" aria-label={t("app.name")}>
            <span className="brand-badge"><img src="/gebeta-mark.svg" alt="" width={20} height={20} /></span>
            <span className="brand-title">{t("app.name")}</span>
          </Link>
        )}
        <button type="button" className="shell-search" onClick={() => setSearching(true)} aria-label={t("search.title")} aria-keyshortcuts="Control+K Meta+K">
          <Search size={16} aria-hidden /><span>{t("search.prompt")}</span><kbd>{isMac ? "⌘K" : "Ctrl K"}</kbd>
        </button>
        <span className="shell-spacer" />
        <label className="org-pill" title={t("common.company")}>
          <Building2 className="icon" aria-hidden />
          <select aria-label={t("common.company")} value={company?.id ?? ""} onChange={(e) => setCompanyId(e.target.value)}>
            {companies.map((c) => <option key={c.id} value={c.id}>{c.abbreviation ? `${c.abbreviation} · ${c.name}` : c.name}</option>)}
          </select>
        </label>
        <Link to="/inbox" className="shell-icon shell-bell" aria-label={unread > 0 ? t("inbox.bellUnread", { count: unread }) : t("inbox.title")}>
          <BellIcon />
          {unread > 0 && <span className="bell-count" aria-hidden>{unread > 99 ? "99+" : unread}</span>}
        </Link>
        <button type="button" className="shell-icon" aria-label={t("shell.help")} onClick={() => setHelp(true)}><HelpIcon /></button>
        <div className="shell-user" ref={userRef}>
          <button className="user-chip" aria-label={me.fullName ?? me.username} aria-haspopup="menu" aria-expanded={userMenu} onClick={() => setUserMenu((u) => !u)}>
            <span className="avatar" aria-hidden>{initials}</span>
            <span className="user-chip-text" aria-hidden>
              <strong>{me.fullName ?? me.username}</strong>
              <small>{me.roles[0] ?? company?.name ?? me.username}</small>
            </span>
            <ChevronIcon />
          </button>
          {userMenu && (
            <div className="popover" role="menu">
              <div className="popover-head"><strong>{me.fullName ?? me.username}</strong><span className="muted small">{me.username}</span>{institution && <span className="muted small">{institution.name}</span>}</div>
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
              <label className="popover-row">{t("theme.title")}
                <div className="segmented" role="group" aria-label={t("theme.title")}>
                  {(["light", "dark", "system"] as const).map((c) => (
                    <button key={c} type="button" className={theme === c ? "on" : ""} aria-pressed={theme === c} onClick={() => { saveChoice(c); setTheme(c); }}>{t(`theme.${c}`)}</button>
                  ))}
                </div>
              </label>
              <label className="popover-row">{t("common.calendar")}
                <select value={me.calendar} onChange={(e) => savePreferences({ calendar: e.target.value as typeof me.calendar })}>
                  {(["Ethiopian", "Gregorian", "Both"] as const).map((c) => <option key={c} value={c}>{t(`calendar.${c}`)}</option>)}
                </select>
              </label>
              {institution && <button className="secondary" onClick={() => void switchInstitution()}>{t("signIn.switch")}</button>}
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
        <p className="help-manual">
          {current && <a href={manualPage(i18n.language, current.group)} target="_blank" rel="noopener">{t("help.manualHere", { screen: t(current.title) })}</a>}
          <a href={manualPage(i18n.language)} target="_blank" rel="noopener">{t("help.manual")}</a>
        </p>
      </Dialog>

      {drawer && !desktop && <div className="nav-scrim" onClick={() => setDrawer(false)} aria-hidden />}
      <aside id="sidebar" ref={asideRef} className={`sidebar ${collapsed ? "rail" : ""} ${!desktop ? (drawer ? "drawer open" : "drawer") : ""}`}
        aria-hidden={!open} inert={!open} {...(!desktop && drawer ? { role: "dialog", "aria-modal": true, "aria-label": t("shell.menu") } : {})}>
        <div className="sidebar-brand">
          <Link to="/" className="sidebar-brand-link" aria-label={t("app.name")} data-tip={collapsed ? t("app.name") : undefined}>
            <span className="brand-badge"><img src="/gebeta-mark.svg" alt="" width={22} height={22} /></span>
            {!collapsed && <span className="sidebar-brand-text"><strong>{t("app.name")}</strong>{company && <small title={company.name}>{company.name}</small>}</span>}
          </Link>
          {!desktop && <button className="sidebar-close" aria-label={t("common.close")} onClick={() => { setDrawer(false); menuButton.current?.focus(); }}><CloseIcon /></button>}
        </div>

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
          {needle && !firstMatch && <p className="nav-empty">{t("shell.noScreen", { query: filter.trim() })}</p>}
          {SECTIONS.map((section) => {
            const inSection = groups.filter((x) => sectionOf(x.g) === section.id);
            const withHome = section.id === "overview" && !needle;
            if (inSection.length === 0 && !withHome) return null;
            return (
              <div key={section.id} className="nav-block">
                {collapsed ? <hr className="nav-rule" /> : <p className="nav-heading">{t(`shell.section.${section.id}`)}</p>}
                {withHome && link("/", t("nav.home"), <HomeIcon />, true)}
                {inSection.map(({ g, items }) => renderGroup(g, items))}
              </div>
            );
          })}
        </nav>

      </aside>
      <main id="main" className="content" tabIndex={-1}>
        <ShellTrailContext.Provider value={trail}><Outlet /></ShellTrailContext.Provider>
      </main>
    </div>
  );
}
