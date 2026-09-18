# Plugin publishing and repository split

> **Status:** Implemented - Building and publishing plugin packages.

> **Historical note.** Mattermost was removed from the product in August 2026. It is still named below;
> those mentions are history, not current state. The five bundled plugins are Gitea,
> Jenkins, Wiki.js, Planning poker and Triage.
> 
> The `deploy/` directory referenced below no longer exists. The compose bundle moved to
> the `AgilePlanner.Deployments` repository and Kubernetes is covered by
> `ChartDeployment.md`.

How plugins get built, versioned and distributed once they no longer live in this repository —
what gets published, where each file ends up, and what has to change before any of it can move.

Implemented. Both SDKs are packaged and published, AgilePlanner.Dtos ships whole, the plugins live
in their own repository, the companion images are published, and the out-of-tree gate passed
against a template plugin built from the published artifacts. What remains is a public feed rather
than the development one, which is a decision rather than work.

Companion documents: `Specs/FrontendPlugins.md` (how a frontend plugin is structured and loaded),
`Specs/PluginArchitecture.md` (the backend contract), `Specs/PluginDataAccess.md` (capabilities and
plugin-owned data).

## What gets published

Four kinds of artifact, and it is worth separating them because they have different audiences and
different release cadences.

| Artifact | What it is | Consumed by |
| --- | --- | --- |
| `AgilePlanner.PluginSdk` | NuGet package — the backend contract | Plugin authors, at build time |
| `@agileplanner/plugin-sdk` | npm package — the frontend contract and host runtime | Plugin authors, at build time |
| A built plugin | `<AssemblyName>.dll` + `web/plugin.js` + `plugin.json` | A deployment, dropped into the plugins volume |
| Companion images | The customised Gitea / Wiki.js / Jenkins / Mattermost images | `deploy/compose.<name>.yaml` and the AppHost |

The first two are the contract. The third is the plugin. The fourth is the surprise, and it is
covered under "what breaks" below, because those images are currently built out of the plugin
directories and nothing else in the split is as easy to overlook.

## Versioning

**One version number across both SDKs, released together.** A plugin author sees a single
contract; asking them to reconcile an npm `^2` with a NuGet `[3.1,4)` is a papercut we can decline
by construction. When either half changes shape, both majors move.

**Per-plugin versions, from day one.** Each plugin carries its own version and its own supported
SDK range, even while they all live in one repository. The monorepo will tempt "all plugins are
version 4" — that breaks the market model, where a plugin is published, updated and pinned
independently. Tag prefixes (`gitea-v1.2.0`) and a version in each `plugin.json` cost nothing now
and are unpleasant to retrofit.

### Compatibility gates on both tiers

The frontend gate is designed in `Specs/FrontendPlugins.md`: `plugin.json` declares `sdk`, the
loader checks it before importing, a mismatch is a skipped plugin and a console warning.

**The backend needs the same gate and does not have one.** `PluginLoadContext.Load` defers
`AgilePlanner.PluginSdk` to the host, so the host's copy always wins and a plugin built against a
newer SDK loads happily — then throws `MissingMethodException` mid-request, later, in someone
else's deployment. The plugin should record the SDK version it compiled against (assembly
metadata, or the same `plugin.json`) and `PluginLoader` should refuse a mismatch at startup with a
clear message. Small change; converts a mystifying runtime failure into a log line.

## Local first: publishing to a folder

Neither SDK goes to a public feed until four plugins have been built against it. A published
package is a versioning and deprecation commitment, and committing to a surface we have not
exercised is how you end up supporting a mistake forever.

Both ecosystems support a local feed well enough that nothing is lost by waiting.

**NuGet** — a folder is a valid package source:

```bash
dotnet pack AgilePlanner.PluginSdk -o ./local-feed
```

```xml
<!-- nuget.config in the plugin's repo -->
<configuration>
  <packageSources>
    <add key="agileplanner-local" value="../agileplanner/local-feed" />
  </packageSources>
</configuration>
```

**npm** — a packed tarball:

```bash
npm pack --pack-destination ../local-feed   # → agileplanner-plugin-sdk-2.0.0.tgz
```

```json
{ "dependencies": { "@agileplanner/plugin-sdk": "file:../local-feed/agileplanner-plugin-sdk-2.0.0.tgz" } }
```

A local npm registry (verdaccio) would add fidelity we do not need yet.

### The acceptance test

The claim to prove is *"a plugin can be built with no access to core's source or projects"*. The
test is one plugin, in a directory outside this repository, that reaches neither:

- csproj carries a `PackageReference` to `AgilePlanner.PluginSdk` with
  `ExcludeAssets="runtime"` — never a `ProjectReference`.
- `package.json` depends only on the packed SDK tarball.
- It builds, and both halves load into a running deployment through the plugins volume.

If either half needs one relative path back into this repo, the contract has a hole. That is the
signal that gates the split, and it is cheaper than coordinating repositories to find out.

### Publishing the SDK drags a second package with it

`AgilePlanner.PluginSdk` has a `ProjectReference` to `AgilePlanner.Dtos`, because `IResourceGraph`
speaks the shared wire DTOs. A NuGet package cannot depend on a project, so either:

1. **Publish `AgilePlanner.Dtos` too** — two packages, two versions to keep aligned, and core's
   whole DTO assembly becomes public surface whether or not plugins need all of it; or
2. **Move the DTOs the SDK's surface actually needs into the SDK**, leaving `AgilePlanner.Dtos`
   internal to core.

**Decided in Specs/DtoContractPackaging.md: (1), publish it whole.** `AgilePlanner.Dtos` is
already the contract between the web client and the API, so publishing it is honest about a role
it has rather than granting a new one — and a plugin genuinely wants the app's wire shape, not a
narrower copy of it (Planning Poker passes a whole `CardDto` through to its own frontend). The
cost, that every DTO change becomes a version event for plugins, is bounded by policy instead:
additive changes are safe, renames and removals need a major, and the load-time gate refuses skew
at startup.

Related, and now resolved: the SDK pinned `Microsoft.EntityFrameworkCore` and
`Npgsql.EntityFrameworkCore.PostgreSQL` so data-owning plugins could build their EF model, which as
a package would have made them declared dependencies of every plugin — including the three that own
no tables. Those helpers moved to **`AgilePlanner.PluginSdk.Data`**, so the contract package carries
no database dependency at all. Both are still host-deferred at runtime, and the version gate covers
the data stack as well as the SDK.

## Repositories to create

Three, and the third is the one that is easy to skip and shouldn't be.

| Repo | Holds | Why separate |
| --- | --- | --- |
| `agileplanner` (this one) | Core app, the SDKs (`PluginSdk`, `PluginSdk.Data`, and the frontend one), `deploy/`, the Helm chart | Owns the contract |
| `agileplanner-plugins` | All first-party plugins, one directory each | First-party plugins share a release cadence and track SDK changes in lockstep |
| `agileplanner-plugin-template` | One minimal plugin, both halves, built only against published artifacts | The only thing that will actually catch the contract leaking |

The SDKs stay in core: they are the contract, and core is what defines it. The plugins repo
consumes them as packages like any third party would — which is the point.

### Why the template repo matters

A monorepo of four plugins will drift into sharing *things* — a helper, a tsconfig path, a
`../shared/` import — and every one of those is something a genuine third-party plugin cannot do.
The monorepo keeps building and tells you nothing. The template repo is the canary: it is the
acceptance test above, it is what the market's "publish a plugin" documentation points at, and it
fails loudly the day core makes itself a required dependency.

Pair it with a lint rule in the plugins repo forbidding cross-plugin imports.

### Structure inside `agileplanner-plugins`

```
agileplanner-plugins/
  nuget.config                    points at the local feed, later the public one
  package.json                    workspace root for the web halves
  Directory.Build.props           shared TargetFramework, SDK package version
  .github/workflows/              per-plugin build, path-filtered
  gitea/
    AgilePlanner.Plugins.Gitea.csproj
    …backend…
    web/                          package.json, vite.config.ts, plugin.json, src/
    container/                    DockerFile, oidc-setup.sh
    tests/
  wikijs/  jenkins/  mattermost/  planningpoker/
```

One directory per plugin, each self-contained enough that lifting it into its own repository later
is a move rather than an extraction.

## Where the current code goes

### Backend — moves as-is

| Today | Becomes |
| --- | --- |
| `AgilePlanner.Plugins.Gitea/` | `agileplanner-plugins/gitea/` |
| `AgilePlanner.Plugins.WikiJs/` | `agileplanner-plugins/wikijs/` |
| `AgilePlanner.Plugins.Jenkins/` (incl. `Pipelines/`, `Migrations/`) | `agileplanner-plugins/jenkins/` |
| `AgilePlanner.Plugins.Mattermost/` | `agileplanner-plugins/mattermost/` |
| `AgilePlanner.Plugins.PlanningPoker/` (incl. `Migrations/`) | `agileplanner-plugins/planningpoker/` |

Per-plugin EF migrations move with their plugin — they already target plugin-owned schemas, so
nothing about the migration story changes.

### Container assets — move with their plugin

`DockerFile`, `oidc-setup.sh`, `setup.sh`, `bootstrap.sh`, `casc.yaml`, `plugins.txt`,
`Pipelines/` all live inside the plugin projects today and belong to the plugin. They move into
`<plugin>/container/`. See "what breaks" — this is the item with consequences.

### Frontend — moves, and is larger than it looks

| Today | Becomes |
| --- | --- |
| `WebReact/src/plugins/gitea/` | `gitea/web/src/` |
| `WebReact/src/plugins/wikijs/` | `wikijs/web/src/` |
| `WebReact/src/plugins/jenkins/` | `jenkins/web/src/` |
| `WebReact/src/plugins/pipelines/` | `jenkins/web/src/` — the backend already merged Pipelines into the Jenkins plugin; the frontend still has them as two folders |
| `WebReact/src/plugins/planningpoker/` (incl. `PokerPage`, `PokerBacklog`) | `planningpoker/web/src/` |
| `WebReact/src/pipelines/jenkinsfile.ts` + test | `jenkins/web/src/` |
| `WebReact/src/components/PipelineEditor.tsx`, `PipelineStepsEditor.tsx` | `jenkins/web/src/` |
| `WebReact/src/pages/PipelinesPage.tsx`, `PipelineEditorPage.tsx` | `jenkins/web/src/` |
| Plugin endpoints in `WebReact/src/store/api.ts` (`poker/*`, `repos/*`, `wikijs/*`, `pipelines/*`) | Split into each plugin's `web/src/endpoints.ts`, injected via `api.injectEndpoints` |

**The pipelines UI is the big one.** Four core files — two components and two pages — belong to the
Jenkins plugin, not to core. It is also the best test of the `routes` slot that
`Specs/FrontendPlugins.md` adds, because it is two real pages rather than poker's one.

**Mattermost has no frontend at all** and will not gain one just to be configurable — which is
exactly why plugin settings are declared in the backend and rendered generically by core.

### Tests

| Today | Becomes |
| --- | --- |
| `Tests/ProviderUrlParsingTests.cs` | `agileplanner-plugins/<plugin>/tests/` — it tests plugin providers |
| `Tests/PluginAuthorizerTests.cs`, `PluginDataSurfaceTests.cs` | Stay in core, but stop referencing real plugins |

`AgilePlanner.Tests.csproj` currently `ProjectReference`s the Jenkins and Gitea plugins. Core's
tests must not depend on plugins that are about to leave. `Tests/PluginDataFakes.cs` already exists
and already contains fake plugin types — so this is repointing existing tests at fakes, not writing
new infrastructure.

## What breaks when they move

Everything outside the plugin directories that reaches into them. This is the readiness list.

| Coupling | Detail | Resolution |
| --- | --- | --- |
| `AgilePlanner.ApiService.csproj` | `ProjectReference` to all five plugins (`ReferenceOutputAssembly=false`, purely to force a build) | Delete. Plugins build separately and are dropped into `plugins/` |
| `AgilePlanner.slnx` | Lists all five | Remove |
| `Dockerfile` | COPYs each plugin csproj, publishes each via `ARG PLUGINS` | Drop the plugin stages. Core's image stops containing plugins; they arrive on the volume |
| `AgilePlanner.Tests.csproj` | References Jenkins + Gitea | Repoint at `PluginDataFakes` |
| `AppHost.cs` | `AddDockerfile("gitea", "../AgilePlanner.Plugins.Gitea", …)` ×4, plus `LoadScript` from three plugin folders | Consume **published companion images** by tag, as it already does for postgres and keycloak. A plugin developer overrides the tag to build locally |
| `deploy/compose.<name>.yaml` | `build.context: ../AgilePlanner.Plugins.<Name>` and bind-mounts `oidc-setup.sh` / `setup.sh` from there | Switch `build:` to `image:` on a published tag. The setup scripts get baked into those images instead of bind-mounted |
| `PLUGINS.md`, `README.md`, `Specs/*` | Reference plugin paths | Update; `PLUGINS.md` becomes the plugins repo's README as much as core's |
| Two core migrations | Mention plugin names in comments (`RemovePipelinesFromCoreModel`, `RemovePokerFromCoreModel`) | Historical, leave alone |

### The companion images are the real dependency

This is the item that makes the split more than a file move. `deploy/` and the AppHost both build
the customised Gitea, Wiki.js, Jenkins and Mattermost images **out of the plugin directories**, and
the deployment bind-mounts setup scripts from those same paths at runtime. Move the plugins and the
dev stack and the installer both break.

The resolution is the same one `Specs/Deployments.md` already has open as a question — **publish
images** — and this is what settles it. The plugins repo builds and publishes
`agileplanner-gitea`, `-wikijs`, `-jenkins`, `-mattermost`; core references tags. That also fixes
two existing warts: the setup scripts stop being bind-mounted from a relative host path, and the
deployment stops requiring a full source checkout to build four companion images.

Sequencing note: **publish the companion images before moving the plugins**, not after. Doing it in
that order means core's `deploy/` keeps working throughout, and the move becomes a deletion rather
than a migration.

*This advice was not followed, and it cost exactly what it said it would.* The plugins moved first,
`deploy/compose.*.yaml` was repointed at `../../AgilePlanner.Plugins/<name>` as a stopgap, and an
upgrade run from a machine with only the core repository checked out failed with
`path "/home/user/AgilePlanner.Plugins/wikijs" not found`. The fix was the step that should have
come first: publish the images, and reference them by tag.

A second dependency was hiding behind the first — the companion **setup scripts** were bind-mounted
from the plugins repository too, so publishing images alone would not have been enough. They now
live in `deploy/companions/`, beside the compose fragments that run them, because they are
deployment glue rather than part of a plugin.

Longer term there is a question worth deferring: a companion's compose fragment
(`deploy/compose.gitea.yaml`) is arguably part of the plugin's deployment contract and could ship
*with* the plugin, which is what a market would need. For now it stays in core as deployment glue
that `install.sh` owns.

## Readiness checklist

Ordered so each step leaves the repo working and none of it requires the split to have happened.

1. **Phases 1–3 of `Specs/FrontendPlugins.md`.** Extract the frontend SDK, add the `routes` slot,
   move plugin endpoints and the pipelines UI out of core, relocate each plugin's web folder into
   its project. Core stops importing any plugin file.
2. ~~**Decide the `AgilePlanner.Dtos` question.**~~ Decided: publish it whole
   (Specs/DtoContractPackaging.md). What remains open there is whether to split the SDK's EF Core
   helpers into their own package, so the three plugins that own no tables stop restoring EF for
   nothing. Cheapest before anything is published.
3. **Add the backend SDK version gate** to `PluginLoader`.
4. **Repoint core's tests at `PluginDataFakes`** and move `ProviderUrlParsingTests` alongside its
   plugins.
5. **Publish the companion images** and switch `deploy/` and the AppHost to tags.
6. ~~**Pack both SDKs to a local feed** and build the template plugin out of tree against them.
   This is the gate: it either passes or it names the remaining hole.~~ **Done for the backend,
   and it passed.** `./pack-local-feed.ps1` packs the three packages; the template plugin in
   `AgilePlanner.Plugin.Template` builds against them with no path back into this repository, and
   was verified loading into a running deployment through the plugins volume — probed ahead of the
   five plugins built into the image.

   It found no contract holes. What it did surface was two `required` members that a newcomer
   trips on, both correctly required rather than defaulted: `IResourceProvider.Priority` and
   `ResourceDescriptor.Provider`. The template documents both.

   **The frontend half now passes too.** `@agileplanner/plugin-sdk` is a real package built from
   core's own SDK source (`packages/plugin-sdk`, `npm run pack:sdk`), and the template's `web/`
   builds against the packed tarball with no path back into this repository. Every bare import it
   emits — `react`, `react/jsx-runtime`, `@mui/material`, both emotion packages, the SDK — was
   checked against the host's generated import map.

   That half found its own defect, and one only an out-of-tree install could: the SDK declared a
   peer on `react` alone, so npm resolved react-dom 19 through MUI against a host serving 18 and
   refused to install with a conflict no plugin author could act on. Peers now mirror
   `SHARED_MODULES` exactly, so a wrong major is reported at install time.

   Two notes on the package's shape, both deliberate. Its `.` entry ships a JavaScript **stub that
   throws** — the SDK is a host-provided runtime, and shipping an implementation would put a second
   `api` slice, wired to no store, one bundler mistake away. And its declarations ship as a tree
   rather than one rolled-up file: `rollupTypes` needs api-extractor and would not produce an entry
   for this graph, while narrowing the emit produced declarations whose references dangled. The
   tree is types-only, and the `exports` map is what prevents deep imports.
7. **Create the repos and move**, plugins and template together.
8. **Publish the SDKs publicly** — last, once four plugins and a template have shaped the surface.

Steps 1–5 are all useful on their own even if the split never happens, which is the property to
preserve: nothing here is a bet.

## Open questions

1. **Where do the companion images get published?** GHCR alongside the core images is the obvious
   answer, and it is the same decision `Specs/Deployments.md` is waiting on.
2. **Does the plugins repo build one CI matrix or five pipelines?** Path-filtered matrix is
   simplest; five pipelines is closer to what the eventual per-plugin repos would look like, if
   that is where this is heading.
3. **How does a plugin declare which core versions it supports?** The SDK major is a proxy for it
   and may be enough. If not, `plugin.json` needs a separate `coreVersion` range, and something has
   to enforce it.
4. **Is `PLUGINS.md` core's or the plugins repo's?** It is currently both the contract reference
   and the first-party plugin catalogue. Those want to separate: the contract belongs with the SDK,
   the catalogue with the plugins.
