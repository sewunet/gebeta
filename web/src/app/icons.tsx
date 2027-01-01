import type { ComponentType, ReactNode } from "react";
import {
  Banknote, Bell, BookOpen, Boxes, Car, ChartColumn, ChevronDown, ChevronsLeft, ChevronsRight, CircleHelp, Factory, House, Mails, Menu, PiggyBank, Settings, ShoppingCart, Sprout, Truck,
  User, Users, UtensilsCrossed, Wallet, X, type LucideProps,
} from "lucide-react";
import type { Group } from "./apps";

/** A 20 px Lucide icon with the shell's stroke; decorative, so hidden from screen readers. */
const icon = (Glyph: ComponentType<LucideProps>) => () => <Glyph className="icon" size={20} strokeWidth={1.75} aria-hidden="true" focusable="false" />;

export const HomeIcon = icon(House);
export const BellIcon = icon(Bell);
export const MenuIcon = icon(Menu);
export const CollapseIcon = icon(ChevronsLeft);
export const ExpandIcon = icon(ChevronsRight);
export const ChevronIcon = icon(ChevronDown);
export const CloseIcon = icon(X);
export const HelpIcon = icon(CircleHelp);

/** One icon per menu group, shown alone in the collapsed rail. */
export const GROUP_ICONS: Record<Group, () => ReactNode> = {
  me: icon(User),
  documents: icon(Mails),
  restaurant: icon(UtensilsCrossed),
  selling: icon(ShoppingCart),
  buying: icon(Truck),
  stock: icon(Boxes),
  manufacturing: icon(Factory),
  fleet: icon(Car),
  sugar: icon(Sprout),
  savings: icon(PiggyBank),
  accounting: icon(BookOpen),
  cash: icon(Banknote),
  reports: icon(ChartColumn),
  hr: icon(Users),
  payroll: icon(Wallet),
  settings: icon(Settings),
};
