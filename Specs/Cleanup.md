# Cleanup

A quality pass over the core repository after the plugin work. Findings only — **no code has been
changed.** Delete this file once it is worked through.

Each item says what is wrong, why it matters, and what I would do. They are grouped by how much
judgement they need, not by area, so the uncontroversial ones can be cleared without a discussion.

---

## A. Dead code

### A1. `PluginInstaller.SearchAsync` and its `AvailablePlugin` record are dead

`PluginInstaller.cs:297` and `:343`. Discovery moved to `PluginCatalogReader` when catalogs
arrived; `GET /available` has resolved through the catalog since. Nothing in the API calls
`SearchAsync` any more.

The only caller left is a test — `PluginInstallerTests.ListsWhatTheFeedOffersAndExcludesTheSdk`.
That is worse than no coverage: the suite is green because a method nothing uses still behaves,
which reads as "search works" to anyone scanning it.

**Do:** delete `SearchAsync`, the `AvailablePlugin` record, and that test. Feed search was a
naming convention doing the work of a contract, and `Specs/PluginInstallation.md` argues at length
for why it was replaced — keeping the code contradicts the spec.

### A2. `ToDtoSource` is an identity function nobody calls

`PluginInstallController.cs:175` — `private static CatalogVersion ToDtoSource(CatalogVersion v) => v;`
Left behind while writing the real `ToDto`. Pure noise.

**Do:** delete.

### A3. `frontendPlugins` has no consumers

Exported from `plugin-registry.ts` and read by nothing outside that file. Every slot consumer uses
the derived collections (`pluginNavItems`, `cardActions`, …).

**Do:** keep it, but deliberately — it is the natural handle for "what is loaded" and the registry
builds it anyway. Worth a line in its comment saying it is exposed for plugins and diagnostics
rather than used internally, so the next reader does not assume it is load-bearing. If that
justification does not convince, delete it and have `registerPlugins` keep a private list.

---

## B. Tests that no longer run

### B1. Two test files were moved into the plugins repo and execute nowhere

`AgilePlanner.Plugins/tests/` holds `ProviderUrlParsingTests.cs` and `plugin-boundary.test.ts`.
That repository has **no test project and no Vitest config**, so neither has run since the move.

This is the worst item in the list, because it is invisible: core's suite went from 210 to 202 at
the time and nothing said why, and the plugins repo reports no failures because it runs no tests.

What was lost:
- **`ProviderUrlParsingTests`** — URL claiming for Gitea and Jenkins. The exact behaviour where a
  provider that matches too eagerly silently steals another's input.
- **`plugin-boundary.test.ts`** — the check that no plugin imports past `@agileplanner/plugin-sdk`.
  This one was specifically written to fail *on the commit that adds a bad import*, and it is the
  guard the whole SDK boundary rests on.

**Do:** add a test project and a Vitest setup to the plugins repo and wire both in. Until then the
boundary is unenforced, which is precisely the state the template repo exists to detect and cannot,
because the template is one plugin and this guard covers all five.

---

## C. Comments and documentation that are no longer true

These matter more than usual here, because this codebase deliberately explains *why*. A comment
that has quietly become false is worse than none — it is read and believed.

### C1. `PLUGINS.md` describes the old layout in at least three places

- Line 35 lists the plugin projects as if they were in this repository.
- Line 317 points at `AgilePlanner.Plugins.Mattermost/DockerFile`, a path that no longer exists here.
- Line 323 describes frontend plugins as `src/plugins/<name>/index.tsx` — a layout that was
  replaced twice over (first by `AgilePlanner.Plugins.*/web`, then by the separate repository) and
  has not existed for some time.

**Do:** rewrite it around the current shape — plugins live in `AgilePlanner.Plugins`, are built
against published SDK packages, and reach a deployment as NuGet packages installed into the plugins
volume. It is the document a plugin author is pointed at, so it being wrong is expensive.

### C2. `README.md:241` still lists the plugins as core projects

The project table has a row for `AgilePlanner.Plugins.Gitea`, `.Jenkins`, `.WikiJs`.

**Do:** replace with a line pointing at the plugins repository, and mention the SDK packages this
repo publishes.

### C3. Two specs claim nothing in them is implemented

- `Specs/PluginInstallation.md:6` — "Design only. Nothing here is implemented; the pieces it builds
  on are." Most of it now is: the catalog format and generator, the reader, compatibility, integrity
  verification, the browse page, uninstall, the restart button.
- `Specs/PluginPublishing.md:6` — "Design only. Nothing here is implemented yet." Both SDKs are
  packaged and published, the plugins moved, and the out-of-tree gate passed.

`Specs/FrontendPlugins.md` had the same line and was corrected; these two were missed.

**Do:** replace both with a status line naming what is done and what is not, as
`FrontendPlugins.md` now does. A stale status line makes a reader distrust the whole document.

### C4. `PluginInstallSection`'s header describes where it used to live

Its comment was updated when browsing moved to its own page, but the file still opens by
describing itself as a section. Worth a read-through now that `PluginBrowsePage` owns the search
and filtering and this owns the fetch and its states.

### C5. The SDK package description and two source comments point at `PLUGINS.md`

`AgilePlanner.PluginSdk.csproj`, `Program.cs:113`, `IResourceProvider.cs:12`. The file still
exists, so these are not broken — but they will send a reader to a document that describes the old
layout until C1 is done. Sequence C1 first.

---

## D. Duplication worth a look, but not obviously wrong

### D1. Capability chips are rendered in two components

`SystemSettingsPage.PluginCapabilities` (approve/revoke for an installed plugin) and
`PluginInstallSection.ConfirmInstall` (what a plugin will ask for, before installing).

They look similar and are not the same thing: one is interactive and reflects granted state, the
other is read-only and reflects a catalog's claim. Extracting a shared `CapabilityChips` would
remove maybe fifteen lines and couple two screens that should be free to diverge — the install
dialog may well grow a licence-style layout, and the approval UI will not.

**Do:** probably nothing. Recorded so the next person notices it deliberately rather than
"fixing" it.

### D2. NuGet service-index resolution exists twice

`PluginInstaller.ResolveResourceAsync` walks the v3 index for `PackageBaseAddress`;
`PluginCatalogReader` does its own JSON reading for catalogs. Genuinely different documents, and
the small shared shape is "parse JSON, find a field". Not duplication in any meaningful sense.

**Do:** nothing.

---

## E. Two things I could not check

Stated so the pass is not mistaken for exhaustive.

1. **Unused frontend exports beyond the registry.** ESLint reports 49 warnings, all pre-existing
   (`react-hooks/set-state-in-effect` and one unused disable directive) and none about dead
   exports. A tool like `knip` would answer this properly; I checked the plugin surface by hand
   and did not sweep the app.

2. **Whether the 49 lint warnings are worth clearing.** They predate this work and none are errors.
   Worth a separate decision rather than folding into this pass.

---

## Suggested order

1. **B1** — restore the two orphaned test files to a running suite. Everything else is tidying; this
   one is a live gap in what is enforced.
2. **A1, A2** — delete the dead code, and the test that was keeping A1 alive.
3. **C1**, then **C2, C3, C5** — documentation, with `PLUGINS.md` first since the others point at it.
4. **A3, C4** — judgement calls, quick either way.
5. **D1, D2** — recorded, no action proposed.
