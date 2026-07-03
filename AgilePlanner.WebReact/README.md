# AgilePlanner — React/Redux Web UI

A React SPA rewrite of the AgilePlanner front end, built to run **alongside** the Blazor
`AgilePlanner.Web` so the two can be compared. Talks to the same `AgilePlanner.ApiService`.

## Stack
- **Vite** + **React 18** + **TypeScript**
- **Redux Toolkit** + **RTK Query** (`src/store/api.ts`) for all server state/caching
- **MUI** (Material UI) components + theme (`src/theme.ts`)
- **keycloak-js** for OIDC (Authorization Code + PKCE) — `src/keycloak.ts`
- **react-router-dom** for routing

## Structure
- `src/store/api.ts` — typed RTK Query client covering every API endpoint; the base query
  attaches the Keycloak bearer token per request.
- `src/types.ts` — TypeScript mirrors of the `AgilePlanner.Dtos` contracts.
- `src/pages/` — `ProjectsPage`, `ProjectDetailPage`, `ProjectSettingsPage`, `BoardPage`.
- `src/components/` — `AppLayout`, reusable `CardEditorDialog` (description/assignee/sprint/comments).

## Running

### Via the Aspire AppHost (recommended) — containerized
The AppHost runs this app as the `webreact` **container** (`AddDockerfile` → `Dockerfile`,
served by nginx). It needs Docker/Podman (same as Keycloak/Postgres). No `npm install` needed
for this path — the image builds itself.

How config flows at runtime (Vite bakes env at build time, which can't see Aspire's dynamic
URLs, so we inject at container start instead):
- `docker/40-render-config.sh` writes `/config.js` (read by `src/config.ts`) and the nginx
  config from env vars when the container starts.
- nginx **reverse-proxies `/api` to the API**, so the browser uses a single origin → **no CORS**.
- `KEYCLOAK_URL` is browser-facing (`http://localhost:8080`) because the browser hits Keycloak
  directly for the OIDC redirect; using the same external URL as the Blazor app keeps token
  issuers consistent so the API accepts the tokens.
- The IdentityProvisioner creates the `agileplanner-spa` public Keycloak client automatically.

### Standalone (no container)
```bash
cp .env.example .env   # set full API + Keycloak URLs
npm install
npm run dev
```
In this mode the SPA calls the API cross-origin, relying on the API's `spa` CORS policy.

## Scripts
- `npm run dev` — dev server
- `npm run build` — typecheck + production build
- `npm run typecheck` — types only
