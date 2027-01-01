import { StrictMode, Suspense, lazy } from "react";
import { createRoot } from "react-dom/client";
import i18n from "./i18n";
import "./app.css";
import { publicPageOf } from "./lib/publicAddress";
import { applyTheme, followSystem } from "./lib/theme";

applyTheme();
followSystem();

// Whoever scans the QR code on a table or on a letter has no account: their page comes before signing in, and none of the rest is loaded.
const code = publicPageOf(window.location.pathname, "t");
const letter = publicPageOf(window.location.pathname, "v");
const App = lazy(() => import("./app/App"));
const GuestPage = lazy(() => import("./pages/guest/GuestPage").then((m) => ({ default: m.GuestPage })));
const CheckPage = lazy(() => import("./pages/check/CheckPage").then((m) => ({ default: m.CheckPage })));
if (code || letter) void i18n.changeLanguage(localStorage.getItem("gebeta.guest.language") ?? (navigator.language.startsWith("en") ? "en" : "am"));

createRoot(document.getElementById("root")!).render(<StrictMode><Suspense fallback={null}>{code ? <GuestPage page={code} /> : letter ? <CheckPage page={letter} /> : <App />}</Suspense></StrictMode>);
