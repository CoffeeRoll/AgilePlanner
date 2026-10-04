# Packaging the contracts a plugin compiles against

> **Status:** Implemented - How the contract assemblies are packaged and versioned.

> **Historical note.** Mattermost was removed from the product in August 2026. It is still named below;
> those mentions are history, not current state. The five bundled plugins are Gitea,
> Jenkins, Wiki.js, Planning poker and Triage.

**Status:** both questions are settled. `AgilePlanner.Dtos` ships whole; the SDK is split into a
contract package and a data package. Implemented.
**Relates to:** Specs/PluginPublishing.md, which owns the publishing sequence.

## The forcing constraint

`AgilePlanner.PluginSdk` has a `ProjectReference` to `AgilePlanner.Dtos`, because the plugin data
surface speaks the app's wire types: `IPluginData`'s work-item reads return `CardDto`, its graph
speaks `ResourceLinkDto`. **A NuGet package cannot reference a project.** The moment the SDK ships as a
package, whatever it references has to ship as a package too.

## Decision: publish `AgilePlanner.Dtos` whole

Two packages, versioned together. Nothing is carved out of `AgilePlanner.Dtos` and no plugin-only
copy of a wire type is introduced.

The reasoning is that **`AgilePlanner.Dtos` is already a public contract** — it is what the web
client and the API agree on, and the frontend's TypeScript types are generated from it. Publishing
it is being honest about a role it already has, not granting it a new one.

### What settled it

An earlier draft of this spec recommended the opposite: extract the ten types reachable from the
SDK's surface into their own project, leaving `AgilePlanner.Dtos` internal. Two things ruled it out.

**A plugin genuinely wants the app's full wire shape.** `AgilePlanner.Plugins.PlanningPoker`
declares:

```csharp
/// <summary>The task being pointed — full details so every participant sees what
/// they're estimating.</summary>
public CardDto? CurrentCard { get; set; }
```

It passes core's whole card through to its own frontend, which renders it with the app's own
components. A narrower, purpose-built plugin-side card would give that plugin *less* than it needs
and force a second fetch. The plugin does not want a special contract type; it wants `CardDto`.

**Extracting would have split the audience, not the contract.** Those files would then serve the
web contract — which changes whenever the UI needs a field — and the plugin contract, which has to
hold still for third parties. That is the same coupling problem at 10 types instead of 87, with a
project boundary bought and nothing gained.

### What we are accepting, and how it is bounded

Every change to `AgilePlanner.Dtos` becomes a version event for plugins. That is a real cost and
the reason the earlier draft hesitated. It is bounded by policy rather than by structure:

> **Additive changes are safe. Renames and removals need a major.**

A new property on a DTO does not break a consumer that deserializes it, so the ordinary case —
the UI needing another field — costs nothing. What breaks a plugin is a type or member
disappearing or changing shape, and that is exactly what a major version is for.

Enforcement already exists as of the load-time gate in `PluginContractVersions`:
`AgilePlanner.Dtos` is in its `Gated` set, so a plugin built against a version this host does not
provide is refused at startup with a line naming both versions, rather than throwing
`MissingMethodException` mid-request in someone else's deployment.

### Prerequisite, now done

`AgilePlanner.Dtos` carried an unused `Microsoft.CodeAnalysis` 5.3.0 reference. Published as-is it
would have become a *declared dependency* of the package, so every plugin's restore pulled Roslyn
to use none of it. Removed.

Worth knowing: the same reference is still on six other projects — `ApiService`,
`ApiMigrationService`, `AppHost`, `DataAccess.PlannerContext`, `ServiceDefaults` and `Tests` — and
no source file in the repository uses `Microsoft.CodeAnalysis` at all. It is also what produces
the repeated `NU1608` warnings about `Workspaces.Common`. Only the `Dtos` one mattered for
packaging; the rest is a tidy-up.

## Done: splitting the SDK, not the DTOs

There *is* a split worth making, and it is inside `AgilePlanner.PluginSdk` rather than anywhere
near `AgilePlanner.Dtos`.

The SDK pins `Microsoft.EntityFrameworkCore` 10.0.9 and `Npgsql.EntityFrameworkCore.PostgreSQL`
10.0.0 so that plugins owning their own tables can build an EF model. As a package those become
declared dependencies of **every** plugin. But most plugins own no tables:

| Plugin | Owns tables |
| --- | --- |
| Jenkins | yes (`PipelinesDbContext`) |
| Planning Poker | yes (`PokerDbContext`) |
| Gitea | no |
| Wiki.js | no |
| Mattermost | no |

Three of five reference no `DbContext` at all, so a plugin that only implements `IResourceProvider`
would restore the entire EF stack and use none of it.

The shape, as built:

- **`AgilePlanner.PluginSdk`** — the contract. `IAgilePlannerPlugin`, `IResourceProvider`,
  `PluginIdentity`, `PluginCapabilityManifest`, `PluginSettingsSchema`, `IPluginData`,
  `IPluginSettings`. Depends on `AgilePlanner.Dtos` and the ASP.NET framework reference, and
  nothing else.
- **`AgilePlanner.PluginSdk.Data`** — the data helpers: `PluginDatabase` (`AddPluginDbContext`,
  `PluginReadiness`, `PluginSchemaMigrator`) and `PluginSchema`. Depends on the first, plus EF Core
  and Npgsql. Versioned in lockstep, since the two are one contract split for dependency reasons.

Two files moved, and only out of the SDK — nothing left `AgilePlanner.Dtos`, per the decision
above. Both keep the `AgilePlanner.PluginSdk` namespace, so not a single `using` changed anywhere.

The measured effect:

| | EF/Npgsql packages before | after |
| --- | --- | --- |
| Gitea, Wiki.js, Mattermost | inherited from the SDK | **0** |
| Jenkins, Planning Poker | declared directly | unchanged |

`PluginLoadContext` defers the new assembly to the host alongside the SDK, and
`PluginContractVersions` gates it, so skew is refused at load like everything else on the
contract. The host references it without using it, because deferring to an assembly that is not
present fails at load.

Verified in the built image rather than assumed: all five plugins load, and the two data-owning
ones create their per-plugin Postgres schemas — which exercises `PluginSchema` and
`AddPluginDbContext` across the load boundary from their new assembly. `dotnet ef migrations list`
still resolves the design-time model for both.

`PluginSdkPackagingTests` pins the property afterwards, because the way this erodes is somebody
adding a `PackageReference` to the contract project to fix a compile error: it builds cleanly and
quietly puts EF back into every plugin's graph.

The cost accepted: a third package to version, and a plugin author has to know which one they
need — though the question ("do you own tables?") is not subtle.

Related, and unaffected by whichever way this goes: both EF packages are host-deferred at runtime
by `PluginLoadContext`, so a plugin resolving a different version from the host is skew that
compiles cleanly. The load-time gate already covers them.

## Sequence

1. ~~Remove the unused Roslyn reference from `AgilePlanner.Dtos`.~~ Done.
2. ~~Decide and make the SDK split.~~ Done.
3. ~~`dotnet pack` all three to a local folder feed and build the template plugin out of tree
   against them.~~ Done, and it passed. The packed dependency graphs are the proof the split holds
   at the package level, not just the project level:

   | Package | Depends on |
   | --- | --- |
   | `AgilePlanner.Dtos` | nothing |
   | `AgilePlanner.PluginSdk` | `AgilePlanner.Dtos` |
   | `AgilePlanner.PluginSdk.Data` | `AgilePlanner.PluginSdk`, EF Core, Npgsql |

   `AgilePlanner.Dtos` having *no* dependencies is what removing the unused Roslyn reference
   bought — it would otherwise have been listed there.

4. ~~Package the frontend SDK as npm, which is the hole the gate named.~~ Done — `packages/plugin-sdk`,
   packed by `npm run pack:sdk`. The template now has both halves and both build out of tree.
5. Publish, once four plugins and a template have shaped the surface. Nothing else is in the way:
   the remaining work is choosing a registry and a release process, not contract work.
