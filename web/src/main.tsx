import { StrictMode, Suspense, lazy } from "react";
import { createRoot } from "react-dom/client";
import i18n from "./i18n";
import "./app.css";
import { codeOf } from "./pages/guest/guest";
import { letterCodeOf } from "./pages/check/check";

// Whoever scans the QR code on a table or on a letter has no account: their page comes before signing in, and none of the rest is loaded.
const code = codeOf(window.location.pathname);
const letter = letterCodeOf(window.location.pathname);
const App = lazy(() => import("./app/App"));
const GuestPage = lazy(() => import("./pages/guest/GuestPage").then((m) => ({ default: m.GuestPage })));
const CheckPage = lazy(() => import("./pages/check/CheckPage").then((m) => ({ default: m.CheckPage })));
if (code || letter) void i18n.changeLanguage(localStorage.getItem("gebeta.guest.language") ?? (navigator.language.startsWith("en") ? "en" : "am"));

createRoot(document.getElementById("root")!).render(<StrictMode><Suspense fallback={null}>{code ? <GuestPage code={code} /> : letter ? <CheckPage code={letter} /> : <App />}</Suspense></StrictMode>);
