// Runtime configuration. In the container, /config.js (generated at startup from env vars)
// sets window.__APP_CONFIG__. In standalone `npm run dev`, that object is empty and we fall
// back to Vite's build-time VITE_* env.
//
// apiUrl="" is same origin: the container's nginx reverse-proxies /api -> API.
// authUrl is the browser-facing Keycloak base URL (the SPA's login posts directly to it).

interface RuntimeConfig {
  apiUrl?: string;
  authUrl?: string;
  keycloakRealm?: string;
  keycloakClientId?: string;
}

const rc = (window as unknown as { __APP_CONFIG__?: RuntimeConfig }).__APP_CONFIG__ ?? {};

const strip = (s: string) => s.replace(/\/$/, "");

export const config = {
  apiUrl: strip(rc.apiUrl ?? import.meta.env.VITE_API_URL ?? ""),
  authUrl: strip(rc.authUrl ?? import.meta.env.VITE_AUTH_URL ?? "https://localhost:8080"),
  keycloakRealm: rc.keycloakRealm ?? import.meta.env.VITE_KEYCLOAK_REALM ?? "agileplanner",
  keycloakClientId: rc.keycloakClientId ?? import.meta.env.VITE_KEYCLOAK_CLIENT_ID ?? "agileplanner-spa",
};
