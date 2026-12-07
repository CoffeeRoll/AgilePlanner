# Frontend plugins

> **Status:** Implemented - Phases 1-4 and 2b; phase 5 (install without touching the volume) is not built.

> **Historical note.** Mattermost was removed from the product in August 2026. It is still named below;
> those mentions are history, not current state. The five bundled plugins are Gitea,
> Jenkins, Wiki.js, Planning poker and Triage.

How a plugin's UI comes to live with its backend, ship as its own artifact, and load into a
core build that knew nothing about it.

Phases 1–4 and 2b are implemented; phase 5 (installing a plugin without touching the volume by
hand) is not. Sections describing what was built have been corrected where reality differed from
the design — the notes under each phase in "Sequencing" are the record of what it taught us.

## Goal

Three things, in order, each useful on its own:

1. **A plugin is one thing.** Its backend and frontend code sit together, so a plugin is a
   directory rather than a directory plus an unrelated folder in the web app.
2. **A plugin can live in its own repository.** This repo holds the core; plugins are built
   against a published contract.
3. **A plugin can be installed into a running deployment**, eventually from a market in the
   admin UI, without rebuilding or re-releasing the core.

(3) is what forces the architecture. Everything else would be satisfied by a tidier build.

## Where we are

The backend already does this. Plugins are separate projects, published to
`plugins/<AssemblyName>/`, each loaded into its own `AssemblyLoadContext` and registered in
`PluginCatalog`. Adding one is dropping a directory — the core does not reference it.

The frontend does not. `AgilePlanner.WebReact/src/plugins/<name>/index.tsx` is discovered by
`import.meta.glob("./*/index.tsx", { eager: true })`, which is a **build-time** Vite feature.
"No core edits" is true only for a build that already contains the plugin's source.

### What is actually coupled

Worth listing, because it is the work:

| Coupling | Detail |
| --- | --- |
| Plugin → core internals | `../../store/api`, `../../types`, `../../labels`, `../../permissions`, `../../features`, `../../apiError` |
| Plugin → core components | `UserAvatar`, `MarkdownView`, `CardTypeChip`, `CardEditorDialog` |
| Plugin endpoints in core | `store/api.ts` (970 lines) defines `poker/*`, `repos/*`, `wikijs/*`, `pipelines/*` |
| Plugin-only core module | `src/pipelines/jenkinsfile.ts` exists solely for the Jenkins/pipelines plugins |
| Route hardcoded in core | `App.tsx` does `lazy(() => import("./plugins/planningpoker/PokerPage"))` and declares `/projects/:projectId/poker` |
| Core → plugin registry | `AppLayout`, `CardEditorDialog`, `PipelineEditor`, `PipelineStepsEditor`, `ReferencesPanel`, `RequirementEditor` |

Two of those deserve emphasis.

**The route slot does not exist.** `navItems` lets a plugin contribute a *menu entry*, but the
page it points at is imported by `App.tsx`. Poker is only half-extracted.

**There is a cycle.** `plugins/planningpoker/PokerPage.tsx` imports core's `CardEditorDialog`,
and `CardEditorDialog` imports the plugin registry to render `cardActions`. Harmless inside one
bundle; fatal to a naive "publish the SDK as an npm library" plan, because the plugin would
statically link a copy of a core component that itself loads plugins. This is the single
strongest argument for the SDK being a **host-provided runtime** rather than a compile-time
dependency — see below.

## Target layout

Plugin frontend code moves next to its backend:

```
AgilePlanner.Plugins.Gitea/
  AgilePlanner.Plugins.Gitea.csproj
  GiteaResourceProvider.cs
  ReposController.cs
  web/
    package.json          name: @agileplanner/plugin-gitea
    vite.config.ts        library mode, externals per the sharing rules
    plugin.json           manifest (source of truth, copied to dist)
    src/index.tsx         default-exports a FrontendPlugin
    src/endpoints.ts      its own RTK Query endpoints
```

`AgilePlanner.WebReact/src/plugins/` disappears. `src/pipelines/jenkinsfile.ts` moves into the
Jenkins plugin, and the plugin endpoints move out of `store/api.ts` into the plugin that owns
them.

The core web app keeps only the loader, the slot render points, and the SDK it publishes.

## The SDK is a runtime, not a library

A plugin imports one thing:

```ts
import { type FrontendPlugin, api, cardRef, MarkdownView, useAppSelector } from "@agileplanner/plugin-sdk";
```

At **build** time that resolves to a package of types and thin re-export stubs — enough for
TypeScript and for the bundler to know the names exist. At **run** time it resolves, via the
import map, to a module the **host** serves. So there is exactly one `api` slice, one store, one
React, and `CardEditorDialog` is the host's instance with the host's plugin registry already
attached. The cycle above stops being a cycle because the plugin never links a copy of anything.

The SDK's surface, derived from what plugins actually use today:

- **Types** — `FrontendPlugin`, the slot context types, and the DTOs from `src/types.ts`.
- **Data** — the `api` slice itself, so a plugin calls `api.injectEndpoints({...})` and gets its
  own typed hooks. Plus the core hooks plugins legitimately share (`useGetResourceProvidersQuery`,
  `useGetMeQuery`).
- **Store** — `useAppDispatch` / `useAppSelector`.
- **Utilities** — `cardRef` and friends from `labels`, `permissions`, `features`, `apiError`.
- **Components** — `UserAvatar`, `MarkdownView`, `CardTypeChip`, `CardEditorDialog`.
- **Phones**: `useIsPhone`, `ResponsiveDialog` and `hideOnPhone`; see [Phones](#phones).

Versioned independently of the app, semver, and stated in each plugin's manifest. The host
refuses to load a plugin whose required major does not match — better a missing plugin with a
clear log line than a plugin calling a function that changed shape.

## Phones

Mobile support is a property of the whole product, not only of core's pages
([MobileLayout.md](MobileLayout.md), open question 6). A plugin page follows the rules core's
pages follow, through two SDK exports (contract 3.7.0):

- **`useIsPhone()`** is core's own phone question: a viewport below the `sm` breakpoint, 600px,
  or a phone on its side, a touch screen under 500px tall (MobileLayout D1). A plugin asks this
  rather than its own media query or an `xs`/`sm` style, so its screens switch on the same
  screens as everything around them.
- **`ResponsiveDialog`** takes the place of MUI's `Dialog`. It fills the screen on a phone, padded
  for the notch and the home indicator, and is the plain dialog everywhere else (D4). A dialog
  sized `xs`, a confirmation or a one-field prompt, stays a floating card on a phone.

What a plugin page is expected to do with them:

- **Change nothing on a desktop** (D11). Every phone layout sits behind `useIsPhone()`, so the
  `false` branch is the page as it was.
- **Show a list as cards on a phone** (D3). A page that offers a table and cards shows the cards
  there, hides the toggle, and leaves the stored choice alone for the desktop.
- **Never scroll the page sideways.** A wide table, graph or editor scrolls inside its own box.
- **Put no action behind hover or right-click alone.** A phone has neither.

Touch targets need nothing from a plugin: the host's theme gives every icon button 44px on a
phone (D7), and a plugin renders with the host's MUI.

**A plugin, or one of its pages, can stay off phones** (contract 3.7.0), as core's timelines,
dependency page, settings and archive do (MobileLayout D12). Planning and admin work that needs
a desk's screen is better left out than offered cramped.

- **`hideOnPhone: true` on the `FrontendPlugin`** leaves out everything it contributes below
  `sm`: its menu items, its pages, which show the host's "needs a bigger screen" note in their
  place, and its slot contributions, card and requirement actions and requirement view.
- **`hideOnPhone: true` on one `navItems` entry and on its `routes` entry** leaves out that one
  page and keeps the rest of the plugin.
- **A component that should vanish on its own** asks `useIsPhone()` and renders nothing.

A browser's "desktop site" makes the viewport wide enough to bring all of it back.

## Build output

Each plugin's `web/` builds with Vite in library mode to a single ESM file plus its manifest:

```
web/dist/
  plugin-<contenthash>.js
  plugin.json
```

`plugin.json`:

```json
{
  "id": "gitea",
  "name": "Gitea",
  "version": "1.4.0",
  "sdk": "^2",
  "entry": "plugin-a1b2c3d4.js",
  "integrity": "sha384-…",
  "backendPlugin": "Gitea"
}
```

- `id` is the provider key the UI already uses for chip colours and slot matching.
- `backendPlugin` ties the bundle to `IAgilePlannerPlugin.Name`, which is what the existing
  system-wide enable switch and `Project.DisabledPlugins` key on. Without it the two halves of a
  plugin could disagree about whether they are on.
- `integrity` is a subresource-integrity hash the loader can verify. Content-hashed `entry`
  means a new version is a new URL, which matters for caching (below).

## Loading at runtime

On startup, after auth, the app:

1. `GET /api/v1/plugins/frontend` → the manifests of enabled plugins with frontend bundles.
   Server-side filtered, so a disabled plugin is not merely hidden but never fetched.
2. For each, checks `sdk` against the host's SDK major and skips with a console warning on a
   mismatch.
3. `await import(/* @vite-ignore */ manifestUrl)` for each entry, in parallel.
4. Registers each default export into the same in-memory registry the glob populates today, so
   every existing slot consumer keeps working unchanged.
5. Renders. A plugin that throws on import is logged and skipped; it must not take the app down.

Shared modules resolve through an **import map** in `index.html`:

```html
<script type="importmap">
{ "imports": {
    "react": "/shared/react.js",
    "react-dom": "/shared/react-dom.js",
    "react/jsx-runtime": "/shared/react-jsx-runtime.js",
    "react-router-dom": "/shared/react-router-dom.js",
    "react-redux": "/shared/react-redux.js",
    "@mui/material": "/shared/mui-material.js",
    "@emotion/react": "/shared/emotion-react.js",
    "@emotion/styled": "/shared/emotion-styled.js",
    "@agileplanner/plugin-sdk": "/shared/agileplanner-plugin-sdk.js"
} }
</script>
```

The map is generated, and the filenames are derived from the specifier (`@` dropped, `/` to `-`)
rather than chosen, so adding a shared module is one entry in `SHARED_MODULES` and nothing else.

Those are extra Rollup entries in the core build, emitted with **stable, unhashed filenames**
(Vite allows per-entry `entryFileNames`). Stable because index.html carries the map and is
precached: a stale map naming `/shared/react-a1b2c3.js` would point at a file the new release no
longer has.

They are entries pointing at the package *itself*, not at a module that re-exports it — see the
CommonJS note in phase 4 below for why the obvious `export * from "react"` does not work.

Cache-busting for shared modules therefore rides on the app's own release, not on filenames:
serve `/shared/*` with a short max-age and revalidation, and the content-hashed plugin bundles
with a long one.

### Sharing rules

The line is not "big things" — it is **identity**:

> Share a module if two copies would break: anything carrying React context, or that must be a
> singleton. Bundle everything else.

| Shared | Why |
| --- | --- |
| `react`, `react-dom`, `react/jsx-runtime` | Hooks and context require one instance |
| `react-redux` | Store context |
| `react-router-dom` | Router context |
| `@mui/material` | Theme context; two copies would ignore the app's theme |
| `@emotion/react`, `@emotion/styled` | MUI's style engine and its cache |
| `@agileplanner/plugin-sdk` | The whole point: one `api`, one store, host components |

| Bundled | Why |
| --- | --- |
| `@mui/icons-material/<Icon>` | Leaf SVG components, no context. Deep subpath imports would otherwise need an import-map entry per icon — this is why they are excluded rather than shared. Current plugins import 15 of them |
| Anything else a plugin wants | Its own problem, at its own size cost |

A rule falls out of this: **`@mui/material` must be imported from the package root.** Today's
plugins already do. Worth stating in the plugin guide, because a deep `@mui/material/Button`
import would silently get its own copy.

### The alternative, and why not

A `window.__AGP_SHARED__` registry with a build-time shim would avoid import maps entirely and
work on anything. Import maps are the standard, are supported in every browser we target, and
keep plugin source looking like ordinary ESM. The window registry stays in reserve as a fallback
if the import map proves awkward in dev.

## Distribution and the volume

Reuse the backend's directory. A plugin is one install unit:

```
/app/api/plugins/AgilePlanner.Plugins.Gitea/
  AgilePlanner.Plugins.Gitea.dll
  …
  web/
    plugin.json
    plugin-a1b2c3d4.js
```

The API already owns and scans this directory, so it serves the bundles too:
`GET /api/v1/plugins/{id}/web/{file}`, gated on the plugin being enabled, long cache on the
hashed name. `Dockerfile` gains a node build stage per plugin that has a `web/`, dropping the
output into that plugin's folder alongside its DLL.

**Mount `/app/api/plugins` as a volume** and installing a plugin becomes writing a directory
into it. The SPA image stays immutable and needs no volume — a good property, since it means the
web tier remains a pure static artifact.

The alternative — mounting the same volume into the web container and letting nginx serve
`/plugins/` — avoids putting static files through the API, at the cost of two mounts and a
stateful web container. Not recommended, but noted.

### The asymmetry that shapes the market

**Backend plugins load at process start.** `PluginCatalog` is populated once during
`Program.cs`. A frontend bundle can appear without a restart; a DLL cannot. So installing a
full-stack plugin means restarting the API, and the market UI has to say so honestly
("Installed — restart required to activate"). Frontend-only plugins could activate on the next
page load.

Making backend plugins hot-loadable is a much larger piece of work (unload semantics, in-flight
requests, EF model rebuild for per-plugin schemas) and is explicitly out of scope here.

## New slots required

Two, both needed before poker can leave core:

**Routes.** `FrontendPlugin` gains:

```ts
routes?: Array<{
  /** Project-relative, matching the navItems convention: "/poker". */
  path: string;
  Component: ComponentType;
}>;
```

Core renders these inside the project layout, under `Suspense`, replacing the hardcoded poker
route. A plugin then owns its menu entry *and* its page.

**Endpoints.** Plugins call `api.injectEndpoints` in their own module. This works today with
RTK Query and needs no core change — only the discipline of moving `poker/*`, `repos/*`,
`wikijs/*` and `pipelines/*` out of `store/api.ts`. Two notes: injected endpoints must use
distinct names, and cache tags they invalidate must already exist in the core `tagTypes` list
(or the SDK must expose a way to add tags, which is worth deciding when we get there).

## Gating

Unchanged in shape, which is the point:

- **System-wide off** → the manifest is not returned, so the bundle never loads.
- **Per-project off** → the bundle is loaded but its slots hide themselves, exactly as today
  via `Project.DisabledPlugins` and the project-scoped providers list.

The existing `GET api/v1/system/plugins` already reports enabled state and capability grants per
plugin; it grows a "has frontend" flag rather than gaining a parallel mechanism.

## Plugin settings

Every plugin needs configuration, and today all of it is deployment configuration: providers
bind `IOptions<GiteaOptions>` from `ResourceProviders:Gitea:*`, which is environment variables
resolved once at startup. That is fine for a stack an operator assembles by hand and wrong for
anything installed from a market — you cannot set an environment variable from the admin UI, and
a plugin nobody deployed on purpose has nowhere for its values to come from.

So plugins get first-class settings, at two scopes:

- **System** — one value for the instance. A Gitea base URL, a service credential.
- **Project** — per project. A default organisation, a Jenkins credential id, which repo this
  project's branches go in.

### Declared, not coded

The plugin **declares a schema** and core renders the form. This matters more than it looks: a
market-installed plugin cannot ship core a settings page, and several plugins (Mattermost today)
have no frontend at all yet still need configuring. A declaration also gives us validation,
secret handling and audit redaction in one place instead of per plugin.

Declared in the backend, next to the capability manifest that already works this way:

```csharp
public PluginSettingsSchema Settings => new()
{
    Fields =
    [
        new("baseUrl",  "Base URL",  FieldKind.Url,    Scope.System,  Required: true,
            Help: "Where users reach Gitea. Also matched against pasted links."),
        new("username", "Username",  FieldKind.Text,   Scope.System),
        new("password", "Password",  FieldKind.Secret, Scope.System),
        new("defaultOrg", "Default organisation", FieldKind.Text, Scope.Project),
    ],
};
```

`FieldKind` stays deliberately small — `Text`, `Secret`, `Url`, `Number`, `Bool`, `Select` — and
grows only when something real needs it. A plugin that genuinely needs a richer editor
contributes a `SettingsPanel` component through a frontend slot, which overrides the generic form
for that scope. The declarative path is the default; the component is the escape hatch.

### Storage

A dedicated table rather than more keys in `SystemSetting`:

```
PluginSetting(Id, PluginName, ProjectId?, Key, Value, IsSecret, UpdatedAt, UpdatedByName)
  unique (PluginName, ProjectId, Key)      -- ProjectId null = system scope
```

`SystemSetting` keeps what it already does — `plugin:<Name>:enabled` and capability grants — and
does not grow a project dimension it has no column for.

### Precedence over deployment configuration

Existing installs configure through environment variables and must keep working untouched. So:

> **Deployment configuration is the default. A stored setting overrides it.**

The UI shows an unset field as *"inherited from deployment configuration"* with the effective
value, and a **Reset** that deletes the row and returns to inheriting. Both mechanisms stay
meaningful: an operator can still set a baseline in `.env`, and an admin can override it without
editing files or restarting. The alternative — environment wins — makes the UI a lie, because you
would change a value and watch nothing happen.

Nothing has to migrate. Today's `ResourceProviders__Gitea__BaseUrl` keeps being the value until
someone overrides it in the UI.

### Secrets

- **Never returned.** A GET reports `{ "key": "password", "hasValue": true, "value": null }`. The
  form shows a filled placeholder; submitting without touching the field leaves it alone.
- **Encrypted at rest** via ASP.NET Data Protection.
- **Redacted in the audit trail** — `AuditWriter.IsSensitive()` already exists and already has
  tests; secret fields route through it.

One deployment prerequisite falls out, and it is a real one. The API currently logs:

```
Storing keys in a directory '/home/app/.aspnet/DataProtection-Keys' that may not be persisted
outside of the container. Protected data will be unavailable when container is destroyed.
```

Harmless today because nothing durable is protected. The moment secrets are encrypted with that
keyring, **an upgrade that replaces the container loses every stored secret.** Persisting the
keyring — a volume, or the database — becomes a prerequisite of this feature, not a nicety.

### Reading settings

This is where it gets interesting, because `IOptions<T>` cannot do it. `IOptions` binds once at
startup; a setting changed in the UI has to take effect on the next request, without a restart —
that is the entire point of having settings rather than environment variables.

So the SDK gains a per-request accessor:

```csharp
public interface IPluginSettings
{
    Task<string?> GetAsync(string key, long? projectId = null, CancellationToken ct = default);
    Task<T> BindAsync<T>(long? projectId = null, CancellationToken ct = default) where T : new();
}
```

Resolution order per key: project row → system row → deployment configuration → schema default.
Scoped to the **calling plugin** by the same `PluginIdentity` machinery `IPluginData` already
uses, so one plugin cannot read another's credentials. Cached in memory per (plugin, project) and
invalidated on write.

Migrating the four existing providers off `IOptions<T>` onto this is part of the work, and is
what lets their base URLs and credentials become editable at all.

### The contract shape this argues for

A frontend plugin needs its own settings too — to build a link, to hide a slot until configured.
That requires the SDK to know *which* plugin is asking. With a plain object export the best we
can do is make the plugin repeat its id (`usePluginSettings("gitea")`), which is workable but
means every scoped API carries an id the host already knows.

The cleaner shape is a **factory**:

```ts
export default (host: PluginHost): FrontendPlugin => ({ … });
```

The host constructs each plugin with a handle already scoped to it — its settings, its logger,
its endpoint namespace — and the plugin never names itself twice. It also gives us somewhere to
put future per-plugin services without another breaking change.

**Recommendation: make this change in phase 2**, while the contract is already moving. Doing it
later means changing every plugin's entry point twice, and doing it never means every scoped API
we ever add takes an id parameter.

### Surface

```
GET    api/v1/system/plugins/{name}/settings                 schema + effective values (secrets masked)
PUT    api/v1/system/plugins/{name}/settings                 system scope       [system admin]
DELETE api/v1/system/plugins/{name}/settings/{key}           reset to inherited [system admin]
GET    api/v1/projects/{id}/plugins/{name}/settings          project scope
PUT    api/v1/projects/{id}/plugins/{name}/settings                              [project admin]
```

Rendered in the two places those map to: **System settings → Plugins → (plugin)**, which already
has a tab per plugin for enable/disable and capability grants, and **Project settings → Plugins**,
which already lists per-project toggles. Settings join what is there rather than adding a new
page.

## Service worker and CSP

Both bit us in the deployment work; both apply here.

- The PWA precaches the shell and falls back to `index.html` for navigations. Plugin bundles are
  **not** navigations, so the fallback is irrelevant — but they must not be precached, and they
  must not be served stale. Content-hashed filenames plus a `NetworkFirst` (or `NetworkOnly`)
  runtime rule for `/api/v1/plugins/*`. A plugin installed after the worker cached the shell
  must be visible on the next load, not the one after.
- If a `script-src` CSP is ever added, `/api/v1/plugins/*` and `/shared/*` must be allowed.
  Right now no CSP is set, so nothing breaks — this is a note for when one is.

## Security posture

`PLUGINS.md` currently calls runtime-loaded remote bundles "a deliberate non-goal for now
(security + complexity)". This spec reverses that, and it should be reversed with the reason
stated rather than quietly:

**A frontend plugin is code running in the user's session with full access to it** — the DOM, the
store, the bearer token. There is no browser-level sandbox that keeps a plugin useful and also
contained; an iframe would cut it off from the theme, the router and the store, which is most of
what a plugin is for. So the trust model is not "sandbox the plugin", it is:

- Only system admins install.
- Bundles are served **same-origin** by the API, never fetched from a third-party host, so no
  external script gets to run and CSP stays meaningful.
- `integrity` in the manifest, verified on load, so a tampered file fails closed.
- The market, when it exists, needs **signing and a publisher identity**. That is the point at
  which "an admin chose to install this" stops being sufficient.

This is the same trust level as the backend plugins, which already run in-process with database
access. It is not a new category of risk — but it is worth being explicit that "install a plugin"
means "run this author's code", on both tiers.

## Development workflow

The temptation is to keep the build-time glob for `npm run dev` and use runtime loading only in
production. **Recommended against.** This session's deployment work produced three bugs that
existed only in the real topology and were invisible to the approximation — a service worker that
does not register without a real certificate, forwarded headers that only matter behind a real
proxy. A dev path that resolves plugins differently from production is the same trap.

Instead: one code path, with the loader pointed at a local source. A core Vite dev plugin
discovers `../AgilePlanner.Plugins.*/web/`, serves each plugin's built bundle under the same
`/api/v1/plugins/…` shape (dev middleware, no API needed), and a watch task rebuilds a plugin on
change. Costs full HMR inside plugin code — a plugin edit means a rebuild and a page reload.

That is a real DX regression for plugin authors and the main argument for the dual path. If it
proves too slow, the escape hatch is a `--linked-plugins` dev flag that aliases the SDK to core
source and imports plugin entries directly, used deliberately and never in CI.

## Distribution and repository split

Both SDKs need publishing before a plugin can live in its own repository — the backend one as a
NuGet package, on the same version number, and with a load-time version gate it does not currently
have. Where each of today's plugin files ends up, which repositories to create, and the full list
of things that break when they move (the companion container images being the awkward one) are in
**`Specs/PluginPublishing.md`**.

The short version, because it constrains the phasing below: nothing is published to a public feed
until four plugins and a template have been built against it, separability is proven first with a
`dotnet pack` folder feed and an `npm pack` tarball consumed out of tree, and the split happens at
phase 4 rather than before.

## Phasing

Each phase ships and leaves the app working.

**1 — Extract the SDK, change nothing else.** Create `@agileplanner/plugin-sdk` inside the repo
re-exporting the surface listed above. Repoint the existing plugins at it. Still build-time glob,
still in `src/plugins/`. Proves the surface is complete and sufficient.

**2 — Add the missing slots, and settle the contract.** `routes`; move plugin endpoints and
`jenkinsfile.ts` out of core into their plugins; delete the hardcoded poker route; switch the
plugin entry point to the `PluginHost` factory. Core no longer imports any plugin file. Still
build-time discovery. The contract shape is settled here because every later phase builds on it.

**2b — Settings.** The `PluginSetting` table, the declared schema, the generic form in both
settings pages, `IPluginSettings`, and the providers migrated off `IOptions<T>`. Independent
of the loading work and shippable on its own — it makes today's plugins configurable without
editing `.env`, which is worth having whether or not anything is ever installed at runtime.
Carries one prerequisite: **persist the Data Protection keyring** before storing any secret.
*Done.* Gitea, Jenkins and Wiki.js declare schemas and read through `IPluginSettings`; Mattermost
stays on deployment configuration, because it implements the older `IAgilePlannerPlugin` and so
has no host-issued identity to scope settings by.

One thing the design did not anticipate: `IResourceProvider.PublicBaseUrl` and `CanResolve` are
**synchronous**, and settings are read from the database. Rather than make every provider async,
the SDK gained `PrepareAsync` with a default no-op — the host awaits it before touching those
members, providers still on bound `IOptions` are unaffected, and a provider that is never prepared
falls back to deployment configuration rather than to nothing.

**3 — Move the code.** Relocate each plugin's web folder into its plugin project, with its own
`package.json` and library build. Core builds them through npm workspaces and still bundles the
output at build time. The layout goal is met; distribution has not changed.

**4 — Load at runtime.** Import map, `/shared/*` entries, manifest endpoint, dynamic import,
Dockerfile per-plugin web build, plugins volume. This is where a plugin stops needing a core
rebuild, and where an out-of-repo plugin first becomes possible. *Done, in four steps: 4a the
standalone plugin builds, 4b the host's shared modules, 4c the manifest endpoint and loader, 4d
the container and volume.*

Four things this stage settled that the design above did not anticipate, all of which built
cleanly and failed only in a browser:

- **A shared module must be an entry with its signature preserved.** Vite drops entry signatures
  for app builds, which left `/shared/mui-material.js` exporting nothing at all.
- **A CommonJS package cannot be its own shared entry.** React's interop exports only `default`,
  with named imports compiled into property reads — fine inside the app, fatal across the boundary
  where a plugin's `import { useState } from "react"` is a real ESM named import. The React
  packages get a generated shim; every shared entry is checked against Node's own view of the
  package at build time.
- **A library build does not substitute `process.env.NODE_ENV`.** `prop-types` reached the browser
  intact and every plugin died on import with `process is not defined`.
- **`integrity` cannot be enforced by the loader.** Dynamic `import()` has no SRI option, and a
  verified blob URL would break the entry's relative imports of its own chunks. It is carried as
  the plugin's identity — for signed releases and the market — not as a runtime check. The import
  map's `integrity` section is the way to close this later.

The lesson generalises: every one of these is invisible to a build and to a static check, because
each is a disagreement between two builds that never meet. `npm run verify:plugins` compares the
built plugins against the built host — every bare specifier in the import map, every imported name
actually exported — which is the only place they do.

**5 — Install at runtime.** Upload or fetch into the volume, restart prompt for the backend half.
*The mechanism is done*: plugins ship as NuGet packages carrying their publish output and web
bundle under `plugin/`, `PluginInstaller` unpacks one into the plugins directory, and both
endpoints are system-admin only.

What remains is discovery and the UI, which have their own spec — **Specs/PluginInstallation.md**.
The short version of why: searching the feed is a naming convention doing the work of a contract,
and it cannot tell an administrator what a plugin will be able to do before they install it.

The value arrives in stages: 1–2 pay off immediately in decoupling, 3 gives the layout the goal
asks for, and 4 is the one that unlocks separate repos.

## Decisions taken

- **Neither SDK is published yet.** Workspace-linked and project-referenced through phase 3;
  separability proven at phase 4 by a packed npm tarball and a `dotnet pack` folder feed, built out
  of tree. Public feeds are a later, deliberate step.
- **`AgilePlanner.PluginSdk` becomes a NuGet package**, versioned in step with the frontend SDK,
  and the loader gains a version gate so skew fails at load rather than mid-request.
- **Repository layout: core, first-party plugins, and a template plugin** — the last in its own
  repo, because it is the only thing that will actually catch the contract leaking.
- **Split at phase 4, not before.**
- **Installing a plugin may require an API restart.** Backend plugins load once at startup and
  hot-loading them is out of scope. The design must not *foreclose* it: nothing here assumes a
  restart, the manifest endpoint is read at page load rather than baked into the build, and the
  frontend half is already restart-free. When hot backend loading arrives, the market UX changes
  and nothing else does.
- **Plugins get declared settings, at system and project scope**, designed above and shippable as
  its own phase.
- **The plugin entry point becomes a factory** taking a scoped `PluginHost`, settled in phase 2.

## Open questions

1. **SDK compatibility policy.** Refuse on major mismatch only, or a declared range with a
   supported window? A strict major gate is simplest and means every core release with a breaking
   SDK change orphans every plugin until rebuilt. Cheap to defer — nothing depends on it until
   there is a second SDK major.
2. **Who serves the bundles** — API (recommended) or nginx with a second volume mount?
3. **Cache tags.** Should plugins be able to register their own RTK Query `tagTypes`, or only
   invalidate core ones? Affects how independently a plugin can manage its own cache.
4. **Settings validation depth.** The schema gives types and required-ness. Does a plugin also get
   to validate server-side — "can I reach this Gitea with these credentials?" — as a **Test
   connection** action on the form? Very useful, and the natural next request after the form
   exists; it needs a declared verb on the schema and an endpoint convention.
5. **Do project settings need per-plugin defaults from system scope?** A Gitea default org set
   system-wide that projects inherit and may override is a three-level chain rather than two. The
   resolution order above already allows it, but the UI has to explain it, and it may be more than
   anyone needs.
