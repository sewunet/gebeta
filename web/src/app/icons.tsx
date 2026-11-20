import type { ReactNode } from "react";
import type { Group } from "./apps";

/** A 20 px line icon (24-unit grid, 1.75 stroke, current colour); decorative, so hidden from screen readers. */
function Icon({ children }: { children: ReactNode }) {
  return (
    <svg className="icon" width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.75" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" focusable="false">
      {children}
    </svg>
  );
}

export const HomeIcon = () => <Icon><path d="M3 11.5 12 4l9 7.5" /><path d="M5.5 10v10h13V10" /><path d="M10 20v-5h4v5" /></Icon>;
export const BellIcon = () => <Icon><path d="M6 16V11a6 6 0 0 1 12 0v5l1.5 2h-15Z" /><path d="M10 20a2 2 0 0 0 4 0" /></Icon>;
export const MenuIcon = () => <Icon><path d="M4 7h16M4 12h16M4 17h16" /></Icon>;
export const CollapseIcon = () => <Icon><path d="M11 6 5 12l6 6" /><path d="M19 6l-6 6 6 6" /></Icon>;
export const ExpandIcon = () => <Icon><path d="M13 6l6 6-6 6" /><path d="M5 6l6 6-6 6" /></Icon>;
export const ChevronIcon = () => <Icon><path d="m6 9 6 6 6-6" /></Icon>;
export const CloseIcon = () => <Icon><path d="M6 6l12 12M18 6 6 18" /></Icon>;

/** One icon per menu group, shown alone in the collapsed rail. */
export const GROUP_ICONS: Record<Group, () => ReactNode> = {
  me: () => <Icon><circle cx="12" cy="8" r="3.5" /><path d="M5 20a7 7 0 0 1 14 0" /></Icon>,
  selling: () => <Icon><path d="M3 4h2l2.2 10.5h10.6L20 7H6.2" /><circle cx="9" cy="19" r="1.4" /><circle cx="17" cy="19" r="1.4" /></Icon>,
  buying: () => <Icon><path d="M3 6h11v10H3Z" /><path d="M14 9h4l3 3v4h-7" /><circle cx="7" cy="18" r="1.6" /><circle cx="17" cy="18" r="1.6" /></Icon>,
  stock: () => <Icon><path d="M12 3 20 7v10l-8 4-8-4V7Z" /><path d="M4 7l8 4 8-4M12 11v10" /></Icon>,
  manufacturing: () => <Icon><path d="M3 20V10l5 3V10l5 3V6h3l1 14Z" /><path d="M3 20h18" /></Icon>,
  accounting: () => <Icon><path d="M5 4h11a3 3 0 0 1 3 3v13H8a3 3 0 0 1-3-3Z" /><path d="M5 17a3 3 0 0 1 3-3h11M9 8h6" /></Icon>,
  cash: () => <Icon><rect x="3" y="6" width="18" height="12" rx="2" /><circle cx="12" cy="12" r="2.5" /><path d="M6.5 9.5v5M17.5 9.5v5" /></Icon>,
  reports: () => <Icon><path d="M4 20V4M4 20h16" /><path d="M8 16v-4M12 16V8M16 16v-6" /></Icon>,
  hr: () => <Icon><circle cx="9" cy="8.5" r="3" /><path d="M3.5 19a5.5 5.5 0 0 1 11 0" /><circle cx="17" cy="9.5" r="2.4" /><path d="M16 14.2a4.5 4.5 0 0 1 5 4.8" /></Icon>,
  payroll: () => <Icon><path d="M4 7h14a2 2 0 0 1 2 2v9H6a2 2 0 0 1-2-2Z" /><path d="M4 7l11-3 1 3" /><path d="M16 13h2" /></Icon>,
  settings: () => <Icon><circle cx="12" cy="12" r="3" /><path d="M12 2.5v2.2M12 19.3v2.2M4.6 4.6l1.6 1.6M17.8 17.8l1.6 1.6M2.5 12h2.2M19.3 12h2.2M4.6 19.4l1.6-1.6M17.8 6.2l1.6-1.6" /></Icon>,
};
