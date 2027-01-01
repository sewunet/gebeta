import { createContext, useContext, useEffect, useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { InMemoryWebStorage, UserManager, WebStorageStateStore, type User } from "oidc-client-ts";
import { institutionAsked, rememberedInstitution, returnPath, type SignInAnswer, type SignInInstitution } from "./institution";

/**
 * Sign-in with Keycloak using the authorization code flow with PKCE. Tokens are kept in memory only (docs/frontend.md); after a
 * reload the Keycloak session signs the user in again without asking for the password.
 *
 * One installation may serve several institutions, each with a realm of its own (docs/institutions.md). Before signing in, the app
 * asks the API (/api/sign-in) which realm fits: by the code in the address (?institution=), the one chosen before, or the web
 * address. When none fits it asks for the institution's code.
 */
const defaultAuthority = import.meta.env.VITE_OIDC_AUTHORITY ?? "http://localhost:8180/realms/gebeta";
const defaultClientId = import.meta.env.VITE_OIDC_CLIENT_ID ?? "gebeta-web";

function managerFor(authority: string, clientId: string) {
  return new UserManager({
    authority,
    client_id: clientId,
    redirect_uri: `${window.location.origin}/callback`,
    post_logout_redirect_uri: `${window.location.origin}/`,
    response_type: "code",
    scope: "openid profile email",
    userStore: new WebStorageStateStore({ store: new InMemoryWebStorage() }),
    automaticSilentRenew: true,
    redirectMethod: "replace", // signing in again after a reload leaves no page behind that the back button would get stuck on
  });
}

/** The realm in use: replaced, before anything signs in, when the institution has a realm of its own. */
export let userManager = managerFor(defaultAuthority, defaultClientId);

let institution: SignInInstitution | null = null;

/** What sign-in found: the user, the browser on its way to Keycloak, or a question for the user. */
export type SignInResult = { user: User } | { redirecting: true } | { choose: SignInAnswer; asked: string | null };

/** The API's answer, or null when it cannot be had (then the app's own realm, as with one institution). */
async function askServer(key: string | null): Promise<SignInAnswer | null> {
  const query = new URLSearchParams({ host: window.location.hostname });
  if (key) query.set("institution", key);
  try {
    const response = await fetch(`/api/sign-in?${query}`);
    return response.ok ? ((await response.json()) as SignInAnswer) : null;
  } catch {
    return null;
  }
}

let signingIn: Promise<SignInResult> | undefined;

/**
 * Signs in once per page load. The authorization code from Keycloak can be exchanged only once, so this must not run again when React
 * runs an effect twice (development StrictMode mounts, unmounts and mounts again); a second exchange fails with "Code not valid".
 */
export function signInOnce(): Promise<SignInResult> {
  signingIn ??= (async (): Promise<SignInResult> => {
    const onCallback = window.location.pathname === "/callback";
    const asked = onCallback ? null : institutionAsked(window.location.search);
    // Back from Keycloak: the realm that sent the code must take it, so this tab's own choice comes first.
    const key = asked ?? rememberedInstitution.get(onCallback);
    const answer = await askServer(key);

    if (answer?.multiple) {
      if (!answer.institution) {
        rememberedInstitution.clear();
        return { choose: answer, asked: asked ?? (onCallback ? null : key) };
      }

      institution = answer.institution;
      rememberedInstitution.set(institution.key);
      userManager = managerFor(institution.authority, institution.clientId ?? defaultClientId);
    }

    if (onCallback) {
      const signedIn = await userManager.signinRedirectCallback();
      const returnTo = typeof signedIn.state === "string" ? signedIn.state : "/";
      // Its state stays: the router counts pages in it, and without the count Back cannot be held while work is unsaved (app/UnsavedGuard).
      window.history.replaceState(window.history.state, "", returnTo);
      return { user: signedIn };
    }

    const existing = await userManager.getUser();
    if (existing && !existing.expired) {
      return { user: existing };
    }

    await userManager.signinRedirect({ state: returnPath(window.location.pathname, window.location.search, window.location.hash) });
    return { redirecting: true };
  })();
  return signingIn;
}

/** Signs out, forgets the institution and comes back to the question of which one. */
async function switchInstitution() {
  rememberedInstitution.clear();
  await userManager.signoutRedirect();
}

type AuthState = { user: User | null; institution: SignInInstitution | null; signOut: () => Promise<void>; switchInstitution: () => Promise<void> };

const AuthContext = createContext<AuthState>({ user: null, institution: null, signOut: async () => {}, switchInstitution: async () => {} });

export function AuthProvider({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  const [user, setUser] = useState<User | null>(null);
  const [choice, setChoice] = useState<{ answer: SignInAnswer; asked: string | null } | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    signInOnce().then(
      (result) => {
        if (cancelled) return;
        if ("user" in result) setUser(result.user);
        else if ("choose" in result) setChoice({ answer: result.choose, asked: result.asked });
      },
      (e: unknown) => { if (!cancelled) setError(e instanceof Error ? e.message : String(e)); },
    );

    // The manager is final once signInOnce has chosen the realm; events of the default one before that never fire.
    const onLoaded = (u: User) => setUser(u);
    void signInOnce().then(() => userManager.events.addUserLoaded(onLoaded), () => {});
    return () => {
      cancelled = true;
      userManager.events.removeUserLoaded(onLoaded);
    };
  }, []);

  if (error) {
    return (
      <div className="center-screen">
        <p>Sign-in failed: {error}</p>
        {/* A fresh sign-in, not the failed callback again: its code cannot be used twice. */}
        <button onClick={() => void userManager.signinRedirect({ state: "/" })}>Try again</button>
        {/* A realm that cannot be reached must not hold the user: back to the question of which institution. */}
        {institution && <button className="secondary" onClick={() => { rememberedInstitution.clear(); window.location.assign("/"); }}>{t("signIn.chooseOther")}</button>}
      </div>
    );
  }

  if (choice) {
    return <InstitutionChooser answer={choice.answer} asked={choice.asked} />;
  }

  if (!user) {
    return <div className="center-screen">Signing in…</div>;
  }

  return (
    <AuthContext.Provider value={{ user, institution, signOut: () => userManager.signoutRedirect(), switchInstitution }}>{children}</AuthContext.Provider>
  );
}

/** Asks which institution to sign in to: its code, or one of the names when the installation lists them (SignIn:ListInstitutions). */
function InstitutionChooser({ answer, asked }: { answer: SignInAnswer; asked: string | null }) {
  const { t } = useTranslation();
  const [code, setCode] = useState(asked ?? "");
  // A full page load: signing in starts again with the code in the address, as from a link (?institution=alpha).
  const go = (key: string) => window.location.assign(`/?institution=${encodeURIComponent(key.trim())}`);
  return (
    <div className="center-screen">
      <form className="card institution-chooser" onSubmit={(e) => { e.preventDefault(); if (code.trim()) go(code); }}>
        <h1>{t("signIn.chooseTitle")}</h1>
        {answer.unknown && asked && <p className="error" role="alert">{t("signIn.unknown", { code: asked })}</p>}
        {answer.choices && answer.choices.length > 0 && (
          <ul className="plain-list institution-list">
            {answer.choices.map((c) => <li key={c.key}><button type="button" className="secondary" onClick={() => go(c.key)}>{c.name}</button></li>)}
          </ul>
        )}
        <label>{t("signIn.code")}
          <input value={code} onChange={(e) => setCode(e.target.value)} autoFocus autoComplete="organization" autoCapitalize="none" spellCheck={false} required />
        </label>
        <p className="muted small">{t("signIn.codeHint")}</p>
        <button type="submit">{t("signIn.continue")}</button>
      </form>
    </div>
  );
}

export const useAuth = () => useContext(AuthContext);
