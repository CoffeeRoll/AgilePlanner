# Code standards

> **Status:** Reference - The rules this repository is held to. Read first.

How this codebase is put together, so that a change lands where the next person will look for it.

This is a working reference, not aspiration: everything below describes what the code does today.
Where the code is inconsistent, that is called out rather than smoothed over, because a standard
that quietly disagrees with the code trains people to ignore it.

Scope is both repositories:

- **`AgilePlanner`** (core) - the API, the web app, the DTOs, the plugin SDK and host.
- **`AgilePlanner.Plugins`** - the first-party plugins, built against the published SDK exactly as
  a third party's would be.

---

## The bar

**Code must be maintainable by a person who has no prior knowledge of how this repository was
built.** Not a person who was in the room, not a person who can ask, and not the person who wrote
it three months ago. Someone new, reading it cold.

That is the standard every rule below is derived from, and it is the tie-breaker whenever two
approaches are otherwise reasonable. It has a cost, and the cost is accepted deliberately: **a
feature may take longer to implement in order to leave the codebase organized and sensible.** That
trade is not a judgement call to be re-litigated per feature. Shipping something faster by putting
it in the wrong place, giving it a name only its author understands, or threading it through an
existing type because that was the shortest edit, is not shipping faster. It is borrowing against
everyone who reads the file next.

In practice this means:

- **If it needs explaining, explain it in the code**, not in a commit message, a chat thread, or a
  spec someone has to know exists. Non-obvious decisions get a comment saying why.
- **Prefer the boring structure that matches its neighbours** over a clever one that saves lines. A
  reader who has understood one service should have understood all of them.
- **Name things for what they are to a caller**, not for how they happen to be implemented.
- **If the right place for something does not exist yet, create it.** A new directory or project is
  cheaper than the wrong thing in a familiar file.
- **Leaving a thing where it does not belong is a decision**, and it needs to be a stated one. The
  cost of finding it later is paid by someone who does not know it is there.

---

## 1. Where new code goes

### 1.1 Backend layering

The API is four layers, and a request moves down through them:

| Layer | Project / directory | Owns | Never does |
|---|---|---|---|
| Controllers | `AgilePlanner.ApiService/Controllers` | HTTP shape, auth attributes, status codes | Business rules, EF queries |
| Services | `AgilePlanner.ApiService/Services` | Business rules, orchestration, enrichment | Raw SQL, HTTP concerns |
| Repositories | `AgilePlanner.ApiService/Repositories` | EF queries, persistence | Business rules, DTOs |
| Data | `AgilePlanner.DataAccess.PlannerContext` | `ApplicationDbContext`, entities, migrations | Anything above it |

Two rules carry most of the weight:

**Entities do not cross the API boundary; DTOs do.** `AgilePlanner.Dtos` has no reference to the
entities project, and no repository returns a DTO. That separation is currently clean in both
directions and is worth keeping clean, because it is the thing that lets the storage model change
without renegotiating the wire contract.

**Controllers call services, not the DbContext.** 21 of the 23 controllers do. The exceptions are
`SystemController` and `PluginInstallController`, both of which read system settings directly. If
either grows past a simple read, extract a service rather than following the precedent.

New code goes in the lowest layer that can own it. A new endpoint is usually a controller action
plus a service method; it needs a repository only if it introduces a new query shape.

`AgilePlanner.ApiService/Resources` is the plugin host: the load context, catalog, installer,
settings store, capability grants, and the resource-provider registry. It is infrastructure, not a
fifth layer, and application features do not belong in it.

### 1.2 Where a feature does *not* go

**Plugin functionality goes in `AgilePlanner.Plugins`, not core.** Core owns the contract; the
plugins repository owns the implementations. If a feature needs something core does not expose, the
change is to the SDK surface, and that is a deliberate contract decision rather than an
import. `PLUGINS.md` is the reference for the extension points.

`AgilePlanner.Plugins/Directory.Build.props` is for shared *settings*, never shared *code*. A helper
there would be something a genuine third-party plugin cannot have, which defeats the purpose of
building the first-party five the same way anyone else builds one. Cross-plugin imports are the
thing to watch for, and `tests/plugin-boundary.test.ts` fails the build when a plugin frontend
imports past the SDK.

### 1.3 Frontend

Under `AgilePlanner.WebReact/src`:

| Directory | Holds |
|---|---|
| `pages/` | Route-level components |
| `components/` | Everything reusable below a page |
| `hooks/` | Shared React hooks |
| `store/` | `api.ts` (RTK Query endpoints) and `store.ts` |
| `plugin-sdk/` | The contract plugins compile against, plus the build and host halves |
| *(top level)* | Pure helpers, each next to its own test |

Plugin endpoints are injected by the plugin, not added to core's `store/api.ts`. Core's api.ts
describes core's API.

### 1.4 Tests

| Kind | Location | Naming |
|---|---|---|
| Backend | `AgilePlanner.Tests/` | `<Subject>Tests.cs` |
| Frontend | Beside the file under test | `<name>.test.ts` |
| Plugins repo, .NET | `AgilePlanner.Plugins/tests/` | `<Subject>Tests.cs` |
| Plugins repo, TS | `AgilePlanner.Plugins/tests/` | `<name>.test.ts` |

A test lives with the thing it tests. This is not bookkeeping: `SystemAdminClaimTests` sat inside a
file about provider URL parsing, travelled to the plugins repository when that file moved, and took
a test of core's admin gate with it.

**A guard must be shown to fail.** Any test that scans directories, walks imports, or asserts a
property of the build can pass by finding nothing. Before trusting one, break the thing it protects
on purpose and watch it go red. `plugin-boundary.test.ts` spent the period after the repository
split matching directory names that no longer existed: green, and checking nothing.

---

## 2. Converting between types: always AutoMapper

**Every conversion from one type to another goes through an AutoMapper profile.** No hand-written
`ToDto` methods, no mapping constructors, no per-controller projection helpers, including for a
one-off conversion used in exactly one place.

The reason is findability. A private `ToDto` on a controller is invisible to anyone who does not
already know it is there; a profile is where the reader is already looking, so the answer to "how
does this type become that one" is always the same lookup.

**This rule is core's, not the plugins repository's.** A plugin ships as a package that a third
party installs into an assembly load context, so every dependency it carries becomes part of what
their deployment loads. Taking a mapping library into that, to convert one DTO, is a poor trade -
and this repository exists so that first-party plugins are built the way anyone else's would be
(1.2), which means not obliging plugin authors to adopt our mapper.

The findability argument also does not transfer: it is about a large application with conversions
scattered across many services, not a plugin with one. `AgilePlanner.Plugins.Jenkins` therefore
keeps a hand-written `ToDto`, deliberately. If a plugin ever grows enough conversions that they are
hard to find, that is the signal to revisit - for that plugin, not for all of them.

### 2.1 The package is named `MagicMapper`

```xml
<PackageReference Include="MagicMapper" Version="14.0.1" />
```

The namespace is still `AutoMapper`, the base class is still `Profile`, and registration is still
`AddAutoMapper`. Adding the package actually called `AutoMapper` from NuGet is the wrong dependency.
Only `AgilePlanner.Profiles` and `AgilePlanner.ApiService` reference it.

### 2.2 Where a profile goes

- **`AgilePlanner.Profiles`** - the default. Domain entity to DTO: `CardProfile`, `ProjectProfile`,
  `UserProfile`, and so on. One profile per subject, named `<Subject>Profile`.
- **`AgilePlanner.ApiService/Profiles`** - only when the source type belongs to the API rather than
  the domain. `PluginCatalogProfile` maps `PluginCatalogReader.CatalogVersion`, a type that would
  drag an API concern into the shared profiles assembly.

Both assemblies are registered, and a new profile in either is picked up automatically:

```csharp
builder.Services.AddAutoMapper(typeof(CardProfile).Assembly, typeof(Program).Assembly);
```

### 2.3 What the profile does and does not own

The profile owns the *shape*: flattening, renaming, nested members, and members the destination
does not have a source for. `PluginCatalogProfile` flattens a capability manifest into four
DTO members; that is exactly the kind of shape work belonging in a profile.

The profile does not own *enrichment*. Values that require a second query or a service call
(`CardDto.AssignedUserName`, `CommentCount`) are ignored in the map and filled by the service. A
profile that reaches for a database is a profile that surprises people.

### 2.4 Every profile is tested

`ProfileConfigurationTests` asserts `AssertConfigurationIsValid()` over every profile in both
assemblies, so a new profile is covered without being named. That is the cheap half: it catches
an unmapped destination member at test time instead of at the first request that touches it.
A new profile adds a case of its own for any member with real shape work behind it.

### 2.5 The rule is checked

`HandWrittenConversionTests` reads the compiled API for every DTO constructed outside a profile
and fails on one it has not been told about. A DTO that is not a conversion (a result
assembled from several queries, a request built to call a service, a node of the search
filter) is added to that test's list, under the reason that covers it. Adding to the list is
the decision that a profile does not fit, so it is made where a reviewer will see it.

---

## 3. Dependency versions

### 3.1 There is no central package management

Versions live in each `.csproj`. There is no `Directory.Packages.props` in core, and no Renovate or
Dependabot in either repository. Updates are manual and deliberate.

That puts the burden on the person making the change: **a package used by more than one project is
updated in every project at once.** Families move together too, because a partial bump inside one
is how a build starts failing for reasons unrelated to the change that caused it:

| Family | Version | Projects |
|---|---|---|
| `Aspire.Hosting.*` | `13.6.5` | AppHost, Tests, IntegrationTests |
| Aspire client integrations (`Aspire.Npgsql.*`, `Aspire.Keycloak.Authentication`) | `13.4.6` | ApiService, ApiMigrationService, DataAccess, IdentityProvisioner |
| `Microsoft.EntityFrameworkCore.*` | `10.0.13` | DataAccess, PluginSdk.Data, Tests |
| `Npgsql.EntityFrameworkCore.PostgreSQL` | `10.0.3` | PluginSdk.Data, and DataAccess through the Aspire client integration |
| `OpenTelemetry.*` | `1.17.0` | ServiceDefaults |
| `MagicMapper` | `14.0.1` | Profiles, ApiService |

**Aspire is two families, and they move separately.** The hosting packages run the development
stack: the AppHost, and the tests that start it. Nothing deployed references them, so they can
take a fix the day it is published. The client integrations are tied to EF Core: 13.6.5 of
`Aspire.Npgsql.EntityFrameworkCore.PostgreSQL` requires EF Core 10.0.14, and EF Core's version is
one the plugins repository must match exactly (3.2). They move with EF Core, in a change that
spans both repositories.

**The API references no hosting package.** `Aspire.Hosting.*` in a deployed project ships the
orchestrator, gRPC and a Kubernetes client in the image for nothing.

Everything targets `net10.0`. After any version change, build the full solution and run the tests
before committing: `dotnet build` then `dotnet test --project AgilePlanner.Tests`.

**The SDK is pinned in `global.json`** to the .NET 10 SDK, any feature band (`10.0.100` with
`rollForward: latestFeature`). Without it the newest SDK installed wins, and a preview of the next
major version builds this repository with rules it was not written for. The same file names the
test runner (`Microsoft.Testing.Platform`), which is where the released SDK reads it from;
without that line `dotnet test` cannot run these projects at all.

### 3.2 The plugins repository pins to what the host runs

`AgilePlanner.Plugins/Directory.Build.props` holds one copy of each shared version:

| Property | Meaning |
|---|---|
| `AgilePlannerSdkVersion` | The SDK contract every first-party plugin builds against |
| `EfCoreVersion`, `NpgsqlEfVersion` | Must equal core's, exactly |
| `PluginVersion` | The version every plugin package publishes at |
| `PluginLicense` | Shown by the installer before an administrator confirms |

The EF pins are the dangerous ones. Data-owning plugins compile against EF so `dotnet ef` can build
their model, but at runtime the host's copies win. A version here that disagrees with core is skew
that compiles cleanly and fails somewhere else entirely. **Change core's EF version and you change
this file in the same breath.**

### 3.3 Publishing a plugin means bumping `PluginVersion`

A registry treats a published version as immutable and answers `409` to a re-push. "Fix it and
republish 1.0.0" is not a thing that works, so any change to a plugin, however small, bumps
`PluginVersion` before it is packed. One property feeds both MSBuild and
`scripts/pack-plugins.mjs`, because a packed version disagreeing with the built one produces a
package nobody can find.

The SDK version moves in lockstep across all first-party plugins. The host refuses a plugin built
against a contract version it does not provide, so a single plugin on its own SDK version is a
plugin that stops loading.

### 3.4 npm

Both repositories are npm workspaces: core over `packages/*` and `AgilePlanner.WebReact`, the
plugins repository over `*/web`. They declare dependencies in different places, and this is not an
inconsistency to fix: core's root `package.json` is scripts only, with the app's dependencies in
`AgilePlanner.WebReact/package.json`, while the plugins repository declares the shared frontend
stack at its root so that each plugin's own `package.json` carries only what is genuinely its own.

**React and MUI must match core's versions** (currently `react ^19`, `@mui/material ^9`). At
runtime a plugin does not bundle its own; it receives the host's copies through the import map. A
plugin built against a different major would resolve to the host's anyway, which is a mismatch that
type-checks locally and breaks in the browser.

Because of that, **moving React or MUI is a breaking change to the published SDK**, not a routine
bump. It means a major version of `@agileplanner/plugin-sdk` with its `peerDependencies` restated,
every first-party plugin rebuilt and republished at a new `PluginVersion`, and the catalog
regenerated. The frontend majors and the SDK major travel in one change or the contract lies.

**TypeScript is pinned to 6.x, not the latest.** `typescript-eslint` requires
`typescript >=4.8.4 <6.1.0`, and no stable release supports 7 yet, so TypeScript 7 makes the
dependency tree unresolvable and takes linting with it. This is the one place where "up to date"
loses to "resolvable"; revisit when typescript-eslint ships support.

That conflict was invisible for a while because an incremental `npm install` does not re-resolve a
lockfile it can still satisfy. It appeared the moment something forced a clean install. **After any
major dependency change, delete `node_modules` and the lockfile and install from scratch**, or the
tree that is committed is not the tree a new clone gets.

### 3.5 The Node floor

**Both repositories declare `engines: { node: "^20.19.0 || >=22.12.0" }`**, which is Vite 8's own
requirement. The machine this is developed on runs 22.12.0, so the floor is met rather than
aspirational.

It is worth knowing what being below it used to cost, because the symptom never named the cause.
npm silently skips an optional dependency whose `engines` do not match the running Node, and
rolldown - which Vite and Vitest are built on - ships its native binary as one. So on an older Node
the binding was quietly not installed, and the failure arrived much later as `Cannot find native
binding`, advising a `node_modules` delete that could not help, because the next install skipped it
again. Both repositories carried a `scripts/ensure-native-bindings.mjs` postinstall hook to force it
back in, and `AgilePlanner.WebReact` pinned the Windows binding as an optional dependency, which was
the same workaround wearing a different hat: a platform-specific package hard-coded into a
cross-platform manifest.

All three are gone. Above the floor the binding installs on its own, which was verified by removing
the workarounds first and then installing from scratch, rather than by assuming.

**Keep `engines` accurate rather than aspirational.** It is advisory unless `engine-strict` is set,
so its whole value is being true: a floor nobody meets is noise, and a floor that is met is a
statement a new machine can act on.

---

## 4. Source files

### 4.1 Namespaces and folders

**A type's folder and namespace match, and both name the subject the type is about.** Getting into
the right project (section 1) is half the decision; the other half is landing in the right namespace
inside it.

**Use an existing namespace when the type is another instance of what that namespace already means.**
A new user-account DTO joins `AgilePlanner.Dtos.Account`, because that is what the namespace is for.

**Create a new one when you are adding the second type of a genuinely different subject.** The test
is whether you can say what a namespace holds in a single phrase with no "and" in it. "User account
types" is a namespace. "User account types and plugin installation and capability grants" is three
namespaces sharing a folder.

The second type is the trigger deliberately. A namespace created for one speculative type is
overhead; a namespace created on the second is a pattern being recognised at the moment it appears.

#### The example this rule exists for

`AgilePlanner.Dtos.Account` was created to hold user account types. By the time it was noticed it
held 16, of which 11 were about plugins:

| Subject | Types | Now in |
|---|---|---|
| User accounts | `UserDto`, `CreateUserDto`, `UpdateUserDto`, `UpdateProfileDto`, `SetUserPermissionsDto` | `Dtos.Account` |
| Plugin catalog and install | `AvailablePluginDto`, `AvailablePluginsDto`, `PluginVersionDto`, `PluginCatalogSourceDto` | `Dtos.Plugins` |
| Plugin settings | `PluginSettingsDto`, `PluginSettingFieldDto`, `SetPluginSettingsDto` | `Dtos.Plugins` |
| Plugin state and capability grants | `PluginStateDto`, `SetPluginEnabledDto`, `SetPluginGrantsDto` | `Dtos.Plugins` |
| Plugin frontends | `FrontendPluginDto` | `Dtos.Plugins` |

The subject the namespace was named for had become the minority of what it contained. No single
commit did this: each plugin DTO was individually defensible, because "it is administrative, and
administration is in Account" is a reason, and `Account` was the closest existing folder with room
in it. That is how every misfiled namespace happens, which is why the rule is about the second type
rather than about anyone's judgement in the moment.

The tell was visible in the imports before anyone read the folder. Five files imported
`AgilePlanner.Dtos.Account` while referencing no account type at all, only plugin ones. **A file
importing a namespace whose name has nothing to do with what it takes from it is the symptom of
this**, and it is worth noticing, because the compiler never will.

`Dtos.Planner` looks like the same story at a larger scale, and an attempt was made to unpick it:
the reference graph to `Dtos.Resources`, test plans to `Dtos.TestManagement`. **It was reverted, and
the reason is the important part of this section.**

`AgilePlanner.Dtos` ships as a package and is deferred to the host by the plugin load context, so
its namespaces are part of the published plugin contract. Moving `ResourceRefDto` and
`ResourceLinkDto` out of `Dtos.Planner` did not rename a folder; it broke every plugin already
compiled against them. All three resource-provider plugins failed to load with
`TypeLoadException`, while the three that do not touch those types loaded fine - a failure that
appears only at runtime, in an assembly load context, long after a green build.

So: **a namespace in a published contract assembly is not an organisational detail.** Moving one is
a breaking change that belongs with a major version and a rebuild of every consumer, exactly as
3.4 says of React and MUI. The same rule was already written down one section away and was not
applied here, because a namespace felt like tidying rather than a contract change.

Splitting `Dtos.Planner` may still be worth doing. It has to ride with an SDK major, not arrive on
its own.

**Do not file a type by proximity.** "Nearest existing folder", "where the related controller
already imports from", and "somewhere administrative" are not subjects. If nothing in the project
names the subject you are adding, that is the signal to create the namespace, not to round to the
nearest one.

Name namespaces for the subject rather than the shape: `Plugins`, `Account`, `Planner`, not
`Models`, `Types`, `Helpers`, or `Common`. A namespace whose contents you have to explain is
misnamed, and a namespace called `Common` cannot be misfiled into because it means nothing.

Moving a type between namespaces in the same project is cheap and worth doing on sight: for DTOs it
changes `using` lines only. The JSON on the wire is unaffected, because serialization never sees the
namespace.

### 4.2 One type per file

**Prefer one type per file, named for the type it holds.** `CardService` is in `CardService.cs`.
Someone looking for a type should find it by its name, without grepping and without knowing which
grab-bag file it was convenient to add it to at the time.

The test is **behaviour**. A type with logic - a service, controller, repository, profile, store,
loader - gets its own file, always. Data-only types with no behaviour may share one file when they
form a single family, and the file is named for the family: `TestPlanDtos.cs`,
`ProgramDtos.cs`, `ResourceDtos.cs`. A request record used by exactly one controller can stay with
that controller.

47 of 374 C# files currently declare more than one type. Many are the acceptable family case above.
Some are not, and are worth splitting when next touched:

| File | Types | Why it is not the family case |
|---|---|---|
| `Resources/PluginDataService.cs` | 11 | Services, factories, and a budget, not one family |
| `Resources/PluginAuthorizer.cs` | 5 | Interfaces and adapters alongside the authorizer |
| `Resources/PluginHostAdapters.cs` | 5 | Five unrelated adapters, one per host capability |

This is a direction of travel, not a description of the code as it stands. Do not open a sweeping
split as its own change; do it to the file you are already in.

### 4.3 Characters in source files

**Source files are ASCII.** Code, identifiers, and comments use plain ASCII characters and nothing
else. This covers em-dashes, en-dashes, curly quotes, ellipsis characters, arrows, middots,
box-drawing, and mathematical symbols.

| Instead of | Write |
|---|---|
| `—` `–` | `-` |
| `…` | `...` |
| `→` | `->` |
| `“ ” ‘ ’` | `" "` `' '` |
| `≥` `≤` | `>=` `<=` |
| `§C` | `section C` |
| `∩` | `and` / `intersected with` |
| `─ └ ·` in comment diagrams | ASCII art, or prose |

They are invisible in review, they break on a terminal or an editor with the wrong encoding, they
are not typeable on a normal keyboard, and they turn a grep for a phrase into a guess about which
dash was used.

**When a character is functionally required, write it as an escape sequence.** Some values genuinely
have to be non-ASCII, and an escape keeps the source ASCII while making the intent explicit, which a
literal does not. `"\uffff"` reads as a deliberate sort sentinel; the raw character renders as an
empty box in most editors and looks like corruption someone should clean up. `archiveBrowse.ts` and
`workItemBrowse.ts` use it to sort unassigned items last, and `csv.ts` writes a `"\ufeff"`
byte-order mark so Excel reads the export as UTF-8. All three are escapes for this reason.

Two things are explicitly **not** violations:

- **The UTF-8 byte order mark.** Most `.cs` files here start with one. It is an encoding artifact
  written by the tooling, not a character anybody typed, and stripping it across the solution would
  be a large diff with no reader-facing benefit.
- **User-facing display strings**, where a character is doing real typographic work that ASCII
  cannot: the `·` separating a key from a title in resource providers, the `…` marking a truncated
  URL. These are deliberate and few. Everything a developer reads, rather than a user, is ASCII.

### 4.4 Language in user-visible text

**en-US.** Every string a user reads is written in American English: UI labels and prose, server
messages that reach a browser, notification and email bodies, and a plugin manifest's `name` and
`summary`. Comments and identifiers follow the same spelling, which costs nothing because they
already do.

Not en-GB, because the identifiers, DTO fields and public SDK surface are already en-US
(`color`, `BackgroundColor`, `ProviderChipColor`), as is every dependency's API. A product whose
label says "Colour" while its own API says `color` makes translators and plugin authors reconcile
two dialects for no benefit.

This is a defect when it slips, not a preference. A form reading **Colour** shipped past review,
alongside the prose beneath it and two server messages, all written in one sitting. Review does not
catch it, so `AgilePlanner.WebReact/src/uiLanguage.test.ts` does: it matches a list of British
forms against string literals and JSX text, and names the file, the line and the en-US spelling to
use. It deliberately ignores comments, identifiers and `console` calls - `let cancelled = false` is
idiomatic, a button reading "Cancelled" is not.

The server side is **not** guarded by a test. Every C# string literal would include log and
operator messages, which are out of scope, and a check that noisy gets switched off. Server
messages that reach a user are covered by the rule and by review.

Not covered: user-authored content. Banner text, card titles, comments and project names are data,
and the product never rewrites what somebody typed.

**New text goes in the catalog from the start.** Write it in
`AgilePlanner.WebReact/src/i18n/locales/en-US/<feature>.json` and render it with `t`, never as a
literal in a component. `src/i18n/untranslated.test.ts` fails on literal text in any file that is
not on its `WAITING` list of files still to be moved, so a new component is held to this from its
first line. A literal that has to stay, such as a product name, is marked `i18n-exempt:` with the
reason.

See `Specs/Internationalization.md` for what localizing any of this would take.

### 4.5 Dates follow the app's locale

**Format a date with `formatDate` from `AgilePlanner.WebReact/src/format.ts`**, never with
`toLocaleDateString()` or `toLocaleString()`. Called without a locale, those use the BROWSER's, so a
reader whose browser was en-GB saw `16/10/2026` beside en-US text, on every page. `formatDate`
passes the app's locale and offers a small set of named formats. If none fits, add one there rather
than passing options at the call site, so that how a kind of date reads stays one edit.

`src/localeFormatting.test.ts` fails on any other call, with the file and line. It also rejects
`Intl` formatters and `n.toLocaleString()`, because numbers follow the browser in exactly the same
way. A number that needs formatting gets a helper in `format.ts` too.

## 5. Comments and documentation

Comments explain **why**, not what. The code already says what it does.

**A comment that is no longer true is worse than no comment**, because it is believed. When a change
moves, renames, or repurposes something, the comments and docs describing it are part of that
change, not a follow-up. The recent pass found `PLUGINS.md` and `README.md` still describing plugins
as directories in core months after they moved, and two specs still opening with "Design only.
Nothing here is implemented" after being implemented.

Documentation that ships to someone outside this repository needs to make sense from where they are
standing. The SDK's package description pointed plugin authors at `PLUGINS.md`, a file that is not
beside a package consumer.

### 5.1 XML doc comments put block tags on their own lines

`<summary>` and `<remarks>` open and close on lines of their own:

```csharp
/// <summary>
/// The version of the plugin currently LOADED, or null when nothing is loaded for this package.
/// </summary>
```

not:

```csharp
/// <summary>The version of the plugin currently LOADED, or null when nothing is loaded
/// for this package.</summary>
```

The reason is editing, not taste. A one-line summary that grows past the margin gets wrapped, and
the closing tag ends up dangling on the end of a sentence where it is easy to miss and easy to
delete. Opening and closing on their own lines means the prose can be rewrapped without anyone
thinking about the tags, and a diff that changes the wording does not also move a tag.

It also makes the block greppable: `grep -n "<summary>"` finds every one, instead of every one that
happens to have been written short.

**`<param>` and `<returns>` stay inline.** They are short by nature and every C# codebase writes
them that way; expanding them would be three lines to say what one says. If a `<returns>` grows into
real prose, give it the same treatment as a summary.

**Public members get a summary when it earns its place.** A summary that restates the signature
(`/// <summary>Gets the name.</summary>` above `string Name { get; }`) is noise, and the rule in this
section still applies: say **why**, or what a caller cannot see. Non-obvious lifetimes, ownership,
failure behaviour, units, and what null means are worth writing. The signature is not.

The ASCII rule in 4.3 covers source files, not Markdown. Existing specs and READMEs use typographic
characters throughout, and rewriting them would be churn against no reader. New prose should prefer
ASCII anyway, for the same grep reason.

---

## 6. Following this

Read this file before adding a project, a profile, or a dependency. When the code and this document
disagree, one of them is wrong, and deciding which is the work; leaving both in place is not an
option. Amend it in the same commit that changes the practice.
