// In-app authentication using Keycloak's "direct grant" (Resource Owner Password Credentials).
// The app shows its own login form and exchanges credentials for tokens at Keycloak's token
// endpoint — reached same-origin through the nginx /auth proxy, so there is no redirect to
// Keycloak's hosted login page, no cross-origin call, and no dependency on a browser-reachable
// Keycloak URL.

import { config } from "./config";

interface Tokens {
  accessToken: string;
  refreshToken: string;
  expiresAt: number; // epoch ms
}

const STORAGE_KEY = "agileplanner.tokens";
let tokens: Tokens | null = loadTokens();
const listeners = new Set<() => void>();

function loadTokens(): Tokens | null {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    return raw ? (JSON.parse(raw) as Tokens) : null;
  } catch {
    return null;
  }
}

function setTokens(next: Tokens | null) {
  tokens = next;
  try {
    if (next) localStorage.setItem(STORAGE_KEY, JSON.stringify(next));
    else localStorage.removeItem(STORAGE_KEY);
  } catch {
    /* storage unavailable — keep in memory only */
  }
  listeners.forEach((l) => l());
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
    let message = `Authentication failed (${res.status})`;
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

async function refresh(): Promise<boolean> {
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
    setTokens(null);
    return false;
  }
}

/** Returns a valid access token, refreshing if it is close to expiry, or null if signed out. */
export async function getAccessToken(): Promise<string | null> {
  if (!tokens) return null;
  if (Date.now() < tokens.expiresAt - 30_000) return tokens.accessToken;
  return (await refresh()) ? tokens!.accessToken : null;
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
