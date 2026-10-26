// In-app authentication using Keycloak's "direct grant" (Resource Owner Password Credentials).
// The app shows its own login form and exchanges credentials for tokens at Keycloak's token
// endpoint - reached same-origin through the nginx /auth proxy, so there is no redirect to
// Keycloak's hosted login page, no cross-origin call, and no dependency on a browser-reachable
// Keycloak URL.

import { config } from "./config";
import { i18n } from "./i18n";
import { readJsonPref, removePref, writeJsonPref } from "./storage";

interface Tokens {
  accessToken: string;
  refreshToken: string;
  expiresAt: number; // epoch ms
}

const STORAGE_KEY = "agileplanner.tokens";
let tokens: Tokens | null = loadTokens();
const listeners = new Set<() => void>();

function loadTokens(): Tokens | null {
  return readJsonPref<Tokens | null>(STORAGE_KEY, null);
}

function setTokens(next: Tokens | null) {
  tokens = next;
  // Storage may be unavailable; `tokens` above is already set, so the session still works for
  // this tab and only fails to survive a reload.
  if (next) writeJsonPref(STORAGE_KEY, next);
  else removePref(STORAGE_KEY);
  listeners.forEach((l) => l());
  // Renew the background-refresh timer for the new expiry (or cancel it when signed out).
  scheduleProactiveRefresh();
}

const realmBase = () => `${config.authUrl}/realms/${config.keycloakRealm}/protocol/openid-connect`;

function applyTokenResponse(data: Record<string, unknown>) {
  setTokens({
    accessToken: String(data.access_token),
    refreshToken: String(data.refresh_token),
    expiresAt: Date.now() + Number(data.expires_in ?? 60) * 1000,
  });
}

async function postToken(body: URLSearchParams): Promise<Record<string, unknown>> {
  const res = await fetch(`${realmBase()}/token`, {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body,
  });
  if (!res.ok) {
    let message = i18n.t("welcome.signIn.failedStatus", { status: res.status });
    try {
      const err = (await res.json()) as { error_description?: string; error?: string };
      message = err.error_description || err.error || message;
    } catch {
      /* non-JSON error body */
    }
    throw new Error(message);
  }
  return (await res.json()) as Record<string, unknown>;
}

export async function login(username: string, password: string): Promise<void> {
  applyTokenResponse(
    await postToken(
      new URLSearchParams({
        grant_type: "password",
        client_id: config.keycloakClientId,
        scope: "openid",
        username,
        password,
      }),
    ),
  );
}

// Renew the access token a minute before it expires, but never schedule a near-zero delay
// (which would spin). Keycloak's default access-token lifetime is 5 min, so this refreshes
// roughly every ~4 min while the app is open.
const REFRESH_LEAD_MS = 60_000;
const MIN_REFRESH_DELAY_MS = 5_000;

/** Delay until the next proactive refresh - a minute before expiry, floored so we never spin.
 *  Exported for unit tests. */
export function refreshDelayMs(expiresAt: number, now: number = Date.now()): number {
  return Math.max(expiresAt - now - REFRESH_LEAD_MS, MIN_REFRESH_DELAY_MS);
}

// One in-flight refresh shared by every caller. Without this, a burst of requests after the
// token expires - e.g. returning to an idle tab, where the whole page reloads its data - would
// each fire their own refresh: a needless storm, and a race against Keycloak refresh-token
// rotation that can invalidate the token and bounce you to the login screen.
let refreshInFlight: Promise<boolean> | null = null;

function refresh(): Promise<boolean> {
  if (!refreshInFlight) {
    refreshInFlight = doRefresh().finally(() => {
      refreshInFlight = null;
    });
  }
  return refreshInFlight;
}

async function doRefresh(): Promise<boolean> {
  if (!tokens?.refreshToken) return false;
  try {
    applyTokenResponse(
      await postToken(
        new URLSearchParams({
          grant_type: "refresh_token",
          client_id: config.keycloakClientId,
          refresh_token: tokens.refreshToken,
        }),
      ),
    );
    return true;
  } catch {
    // Deliberately do NOT sign out here - the caller decides. A transient failure during a
    // background refresh should retry, not end the session; only a request that genuinely
    // can't authenticate (getAccessToken, or the 401 retry) tears the session down.
    return false;
  }
}

/** Forces a refresh regardless of the local expiry clock - used to recover from a 401 (the
 *  server rejected the token, e.g. clock skew or an early expiry) before dropping the session. */
export function forceRefresh(): Promise<boolean> {
  return refresh();
}

/** Returns a valid access token, refreshing if it is close to expiry, or null if signed out. */
export async function getAccessToken(): Promise<string | null> {
  if (!tokens) return null;
  if (Date.now() < tokens.expiresAt - 30_000) return tokens.accessToken;
  if (await refresh()) return tokens!.accessToken;
  // A request needs a token and the refresh failed: the session is unusable, so sign out.
  clearSession();
  return null;
}

// ---- Proactive background refresh ------------------------------------------------------------
// Keeps the session alive while the app is open, even with no user activity. Each refresh renews
// the access token AND resets Keycloak's SSO idle timer, so an idle tab does not lapse after a
// single access-token lifetime. (Reactive refresh alone fires only when a request is made, so
// leaving the app idle for a few minutes would let the token expire and drop the user to the
// login page.)

let refreshTimer: ReturnType<typeof setTimeout> | null = null;

function scheduleProactiveRefresh() {
  if (refreshTimer !== null) {
    clearTimeout(refreshTimer);
    refreshTimer = null;
  }
  if (!tokens || typeof setTimeout === "undefined") return;
  refreshTimer = setTimeout(runProactiveRefresh, refreshDelayMs(tokens.expiresAt));
}

async function runProactiveRefresh() {
  refreshTimer = null;
  if (!tokens) return;
  // On success, applyTokenResponse -> setTokens already scheduled the next tick. On a transient
  // failure keep the session and try again shortly - a genuinely dead session is caught the next
  // time a real request calls getAccessToken.
  if (!(await refresh()) && tokens && refreshTimer === null) {
    refreshTimer = setTimeout(runProactiveRefresh, 30_000);
  }
}

/** On app start: ensure any stored session is still valid (refreshes if needed). */
export async function ensureSession(): Promise<boolean> {
  return (await getAccessToken()) != null;
}

export function isAuthenticated(): boolean {
  return tokens != null;
}

export function clearSession(): void {
  setTokens(null);
}

export async function logout(): Promise<void> {
  const refreshToken = tokens?.refreshToken;
  setTokens(null);
  if (refreshToken) {
    try {
      await fetch(`${realmBase()}/logout`, {
        method: "POST",
        headers: { "Content-Type": "application/x-www-form-urlencoded" },
        body: new URLSearchParams({ client_id: config.keycloakClientId, refresh_token: refreshToken }),
      });
    } catch {
      /* best-effort revoke */
    }
  }
}

export function currentUsername(): string | undefined {
  if (!tokens) return undefined;
  try {
    const payload = JSON.parse(atob(tokens.accessToken.split(".")[1])) as {
      preferred_username?: string;
      name?: string;
    };
    return payload.preferred_username ?? payload.name;
  } catch {
    return undefined;
  }
}

export function onAuthChange(cb: () => void): () => void {
  listeners.add(cb);
  return () => listeners.delete(cb);
}

// Resume the refresh cycle for a session restored from storage on load.
scheduleProactiveRefresh();

// Top up when the tab becomes visible again: background tabs throttle timers, so a tab left in
// the background for a few minutes may have missed a scheduled refresh. This is the direct fix
// for "I left for 5 minutes and got signed out" - on return we refresh immediately if the token
// is near/after expiry, otherwise just reschedule from the real remaining time.
if (typeof document !== "undefined") {
  document.addEventListener("visibilitychange", () => {
    if (document.visibilityState !== "visible" || !tokens) return;
    if (Date.now() > tokens.expiresAt - REFRESH_LEAD_MS) void refresh();
    else scheduleProactiveRefresh();
  });
}
