# Installing plugins without a restart

> **Status:** Design - Not built. Load a plugin without restarting the API.

## Status

Design. No code changed. Three pieces, and the ORDER has been decided: keep the restart, make it
painless, and leave live loading until the edge cases are worth paying for.

- **Part 1** was a bug: "Restart the API to finish" was shown for every installed plugin, always,
  and it took the Update button with it. **Fixed** - see the status note under Part 1.
- **Part 2** is the chosen near-term work: **nobody should have to run a command to restart.** Less
  new machinery than it sounds - the button already exists and already works in one of the two
  deployments.
- **Part 3** is live loading, **deferred**. Kept here because the analysis holds and the conditions
  that would justify it are worth naming.

Read with [PluginInstallation.md](PluginInstallation.md) (what install means to a user) and
[PluginActivation.md](PluginActivation.md) (which bytes are live on disk).

---

# Part 1 — The restart banner is always on, and it is wrong

## Status: fixed

Done as this section prescribed, including the refactor rather than only the one-line fix.

- `LoadedPackageIds(IEnumerable<LoadedPlugin>)` keys the loaded set on the **assembly name**.
- `PendingRestart(IEnumerable<PluginLiveness>)` is now a pure function of what it is given, where
  `PluginLiveness` is a record whose every field is documented as a **package id** - the vocabulary
  mismatch stated in a type, since that is what the defect actually was.
- Both are `internal static`, so `PluginPendingRestartTests` covers all three cases named below plus
  the identity question, with no host, database or static catalog involved.

The guard was checked by **reintroducing the bug and watching it fail**, not by assuming: with
`Path.GetFileName(p.Directory)` restored, `LoadedPackageIdsAreIdsNotDirectoryNames` reports
`["AgilePlanner.Tests@1.2.0"]` against an expected `["AgilePlanner.Tests"]`, and
`APluginLoadedFromAVersionedDirectoryDoesNotAskForARestartForever` reproduces the reported symptom
exactly. Full suite: 316 passing, 10 skipped (they need `AGP_TEST_PLUGIN_FEED`).

Still open from this part: **Failed** as a state distinct from **Needs restart**, under
"While in there" below. Nothing in the fix addressed that, and the banner still says "restart to
finish" to a plugin that will never load.

The analysis below is kept as written - it is the record of what was wrong and why.

## What was happening

`PluginInstallController` builds the set of loaded plugins from their DIRECTORY NAME:

```csharp
var installedIds = PluginCatalog.Plugins
    .Select(p => Path.GetFileName(p.Directory))
    .ToHashSet(StringComparer.OrdinalIgnoreCase);
```

Since [PluginActivation.md](PluginActivation.md) that directory is `<id>@<version>` -
`AgilePlanner.Plugins.Jenkins@2.3.4`, not `AgilePlanner.Plugins.Jenkins`. So the set contains
directory names and never contains a package id.

`PendingRestart` then asks whether each installed package id is in that set:

```csharp
.Where(id => !loadedIds.Contains(id) || DiskVersion(id) != InstalledVersion(id))
```

`!loadedIds.Contains(id)` is therefore **always true**, and every installed plugin is permanently
"pending restart". Restarting cannot clear it, which is exactly what makes it read as broken.

This is a regression from the versioned layout: `InstalledVersion` and `DiskVersion` were both moved
off folder-name matching at the time, and this one was missed. The versioned directory is right; the
code that assumed a folder is named after its package is what needs updating.

## Why this is worse than a stray banner

Two consequences beyond the noise:

1. **The Update button never appears.** `UpdateAvailable` is computed as
   `!awaitingRestart && …`, and `awaitingRestart` is true for everything - so the flag is always
   false, for every plugin, no matter what the catalog offers. Updating has to be reached another
   way.
2. **A banner that is always on is not a banner.** The one time it genuinely matters - a plugin
   really is installed and not loaded - is indistinguishable from the noise, which is precisely the
   failure this signal was designed to avoid ("computed rather than remembered, so it clears
   itself").

## The fix

Key the loaded set on the ASSEMBLY name rather than the folder, which is what `InstalledVersion`
already does two methods below:

```csharp
var loadedIds = PluginCatalog.Plugins
    .Select(p => p.AssemblyName)
    .Where(n => !string.IsNullOrEmpty(n))
    .ToHashSet(StringComparer.OrdinalIgnoreCase);
```

The package id and the assembly name are the same string by construction - the loader loads
`<directory>/<packageId>.dll` - so this is the identity the rest of the code should be using
everywhere. Worth a sweep for any other place that derives a plugin's identity from a path.

## The test that would have caught it

Neither this bug nor the layout change that caused it is covered. One test would have caught both:

- **After a normal start, nothing is pending.** Loaded version equals active version, so the list is
  empty.
- **After an update, exactly the updated plugin is pending.** The active directory is newer than the
  loaded one.
- **A plugin that failed to load stays pending**, which is the behaviour worth keeping.

The obstacle is that `PluginCatalog` is static and populated by the loader at startup, so a test
cannot present a "loaded" set. Making the pending calculation a pure function of two inputs - what
the pointer says is active, and what is loaded - would make all three cases testable without a host.
That refactor is small and is the actual deliverable here; the one-line fix without it just waits to
regress again.

## While in there

The banner says "Restart the API to finish" for a plugin that **failed to load**, where restarting
will not help. [InstalledPluginsLayout.md](InstalledPluginsLayout.md) already wants **Failed** as a
state distinct from **Needs restart**. The two are distinguishable today - a failed load logs and
leaves no catalog entry, an awaiting-restart plugin is identical from the outside - which is the
honest reason they are currently merged. Splitting them needs the loader to record its failures
somewhere the controller can read, which is a small addition to `PluginCatalog`.

---

# Part 2 — Nobody should have to run a command

The goal is not to remove the restart. It is to remove the **terminal**. Restarting a service is a
reasonable thing for an app to ask; opening a shell on the host, finding the right compose project
or namespace, and remembering the incantation is not - and in plenty of environments the person
administering AgilePlanner has no shell on that machine at all.

## Most of this already exists

Worth establishing before designing anything, because it changes the size of the job:

```csharp
[HttpPost("restart")]
public IActionResult Restart(IHostApplicationLifetime lifetime, …)
```

`PluginInstallController` already has a restart endpoint, the Plugins page already has a **Restart
now** button, and the mechanism is right: **the app does not restart itself, it exits and something
else brings it back.** No privileges, no cluster credentials, no extra service.

It is gated on `Plugins:RestartSupervised`, default false, because exiting is only safe where
something is watching. And that flag is:

| Deployment | Supervised? | Flag set? | Button offered? |
|---|---|---|---|
| `AgilePlanner.Deployments` (compose) | Yes - `restart: unless-stopped` | **Yes** | **Yes, and it works** |
| Helm chart (`AgilePlanner.Charts/agileplanner`) | Yes - a Deployment restarts its pods | **No** | No |
| Aspire (development) | Yes - the dashboard has its own restart | No | No, and it does not need one |

**So the gap is Kubernetes only.** In compose this problem is already solved and has been all along.

## What is left to do

**Set `Plugins__RestartSupervised` in the Helm chart.** That is the whole of it.

This section used to carry a convergence design - each replica watching the pointer file and exiting
itself, with a stagger, a minimum uptime and a crash-loop guard - because `StopApplication()` stops
only the process that served the request, and with two replicas the other kept running the old
plugin set.

**That design is no longer needed.** `api.replicaCount` is now 1 and a single API replica is the
supported configuration ([Deployments.md](Deployments.md), "One node, one replica"). One process
receives the request, exits, and comes back on the new pointer. Nothing to converge.

Worth keeping in view rather than forgetting: **if a second replica ever returns, this problem
returns with it**, and the convergence approach is the answer that needs no cluster privileges -
each process compares the pointer it loaded against the pointer on disk and cycles itself. The
guards are the work, not the mechanism. Deployments.md lists it as one of the four things that would
have to be built.

## Why not ship Rancher (or Portainer, or similar)

The instinct is right - the Aspire dashboard proves the experience is what people want. The tool is
the wrong size, and for a specific reason rather than a general "too heavy":

- **It grants far more than it is being used for.** A cluster management console can do anything to
  anything. Shipping one so an administrator can restart one Deployment hands whoever reaches it the
  keys to everything else on that cluster - and AgilePlanner is an app that deliberately runs
  third-party plugin code. The blast radius of a mistake stops being "the app".
- **It has its own authentication, separate from AgilePlanner's.** A second login, a second set of
  accounts to deprovision, and a second place where "who can restart the API" is decided. The
  restart button, by contrast, is already behind `SystemAdmin` and the app's own session.
- **It becomes the operator's problem to patch.** A bundled cluster console is a permanent supply of
  CVEs in something nobody chose to run.
- **It is not available where the same problem exists.** The compose deployment is not Kubernetes at
  all, and a cluster UI does nothing there - so the "no terminal" promise would hold in one
  deployment and not the other, which is the situation being fixed.

None of that argues against an operator who *already runs* Rancher using it. It argues against
shipping one as the restart mechanism.

## The alternative that does use Kubernetes, and when it earns its place

`kubectl rollout restart deployment/agileplanner-api` is the native answer and gives a genuine
rolling restart with no gap. Doing it from the app needs a ServiceAccount with `patch` on that
Deployment.

That is a real privilege - the app gains the ability to modify its own workload - and it is granted
to a process that executes plugin code. Worth offering as an **opt-in** for operators who want
zero-gap restarts and accept the trade, and worth defaulting to off. The self-exit design needs no
privileges at all, which is why it is the default.

## What Part 2 actually involves

| Work | Size |
|---|---|
| Set `Plugins__RestartSupervised` in the Helm chart | Trivial |
| Confirm a pod that exits is restarted with the plugin volume intact | Small - a check, not a change |
| Tell the user what is happening - "restarting, back in a few seconds" - rather than a silent reload | Small, and it is what makes it feel finished |
| Optional: rollout-restart via RBAC, off by default, for anyone running more than one replica | Moderate |

Once single-replica is the assumption, Part 2 is close to configuration. Part 3 is a rewrite of how
services and controllers are registered - weeks, with a long tail.

## What this leaves unsolved

Stated plainly, because it is the reason Part 3 is not being deleted:

- **A restart is still a restart.** In-flight requests end, caches are cold, and anyone using the app
  sees it reconnect. Acceptable for a deliberate administrative action, and not acceptable if
  installing plugins ever becomes routine or self-service.
- **The gap.** With one replica, exiting means the API is down until it comes back - a few seconds,
  and the page says so. That is the honest cost of the simplification, and the reason the
  rollout-restart option stays worth offering to anyone who later runs more than one.
- **It is still modal.** "Install, then wait for a restart" remains two steps, and the second one is
  the app telling the user to do something. Part 3 is what removes the step rather than smoothing it.

---

# Part 3 — Loading the backend half live (DEFERRED)

**Not being built now.** Part 2 removes the pain this was aimed at, for a fraction of the cost, and
the edge cases below are real. Kept because the analysis is sound and the conditions that would
justify revisiting it are worth having written down.

**What would change the decision:** installing plugins becoming routine rather than occasional; a
deployment where restarting is genuinely disruptive (a long-lived in-memory cache, or users who
notice a reconnect); or a plugin marketplace where trying something out should not cost an outage.


## What already works without a restart

Worth being precise, because it explains why install feels *nearly* done today:

| Half | Restart needed? | Why |
|---|---|---|
| Frontend pages, menu items | **No** | `PluginAssetsController` reads `web/plugin.json` from disk per request; a browser refresh picks up a new plugin |
| Enable / disable | **No** | `PluginGate` reads the setting per request |
| Capability grants | **No** | Same - read at call time |
| Backend services, controllers, data | **Yes** | Everything below |

So the restart exists for exactly one thing: getting a plugin's **assembly** into the process, and
its **services and controllers** into the running application.

## Why that needs a restart today

Three walls, in increasing order of difficulty:

1. **The DI container is immutable once built.** Plugins register services during startup -
   `PluginLoader.LoadPlugins(builder)` at `Program.cs:175`, `builder.Build()` at `:228`. After that
   there is no supported way to add a registration.
2. **MVC discovers controllers once.** Plugin assemblies are added as `ApplicationParts` before the
   app is built; the action descriptor collection is computed from them.
3. **Assemblies cannot be unloaded** unless they were loaded into a *collectible*
   `AssemblyLoadContext` and nothing anywhere still references them. The loader currently uses
   non-collectible contexts, deliberately, because nothing needed unloading.

## The asymmetry that makes this tractable

**Installing something new needs none of wall 3.** Unloading is only required to *replace* or
*remove* a plugin. That splits the problem into a part worth doing soon and a part that may never be
worth doing:

| Operation | Needs unload? | Difficulty |
|---|---|---|
| Install a plugin that was not there | No | Moderate |
| Update a plugin to a new version | Yes, or side-by-side | Hard |
| Uninstall | Yes, or just stop routing to it | Moderate, if "stop routing" is accepted |
| Enable / disable | No | **Already works** |

The most painful case for a user - "I just installed something and nothing happened" - is the one
that does not need unloading.

## Design

### A. Services: a container per plugin, not a mutable root

The root container cannot change, so do not try. Give each plugin its own `IServiceProvider`, built
when the plugin loads, with the host's root as its fallback for everything the plugin did not
register itself.

- The host's singletons must be **shared, not duplicated** - two `ApplicationDbContext` pools or two
  copies of a cache would be a subtle disaster. The plugin's collection is seeded with delegating
  registrations that resolve from the root.
- Plugins already receive a `PluginSetupContext` wrapping `IServiceCollection`, so the shape of
  their `ConfigureServices` call does not change. What changes is which collection they are handed.
- The host already knows which plugin a service instance came from
  (`PluginCatalog.FindByAssembly`, used by the enable/disable gate), so the reverse lookup this
  needs is not new machinery.

### B. Controllers: application parts plus a route refresh

ASP.NET Core supports adding an `ApplicationPart` after startup and then signalling that the action
descriptors changed (`IActionDescriptorChangeProvider`). The parts that need care:

- A plugin's controller must be **activated from that plugin's provider**, not the root - so a
  custom `IControllerActivator` that maps a controller's assembly to its plugin's provider. Again,
  `FindByAssembly` is the mapping.
- Route conflicts: a plugin arriving with a route another plugin owns must be rejected at load, not
  discovered at request time.

### C. Data-owning plugins: mostly solved already

This is the strongest reason to believe the whole thing is feasible. `PluginSchemaMigrator<TContext>`
is an `IHostedService` that takes a Postgres advisory lock, runs `MigrateAsync`, and then sets
`PluginReadiness<TContext>.Ready`.

Two things follow:

- **Migration is already asynchronous and already gated.** "Installed, tables not there yet" is a
  state the system models today, so a live install has somewhere to be while the schema is created.
- **A hosted service can be started by hand.** Hosted services registered after `Build()` are not
  started by the host, so a live install must start the plugin's own hosted services itself - and
  stop them on uninstall. That is a real piece of work, but a small and well-defined one.

### D. Unload, and planning for it to fail

Only needed for update and uninstall. A collectible `AssemblyLoadContext` unloads when **every**
reference is gone: controller descriptors, DI singletons, cached EF models, hosted services, event
subscriptions, static caches in the host, and anything a plugin handed out. In practice one stray
reference keeps it resident, and finding it is a memory-profiler exercise.

So do not make correctness depend on it:

- Attempt the unload; if the context has not collected after a few seconds, keep it and report the
  plugin as "replaced - the old copy stays in memory until the next restart".
- Memory growth is bounded by the retention policy already in
  [PluginActivation.md](PluginActivation.md): one previous version.
- **Uninstall does not need unload at all** if "uninstalled" means "no longer routed to and no
  longer listed", which is what a user actually asks for. The pointer already stops referencing it;
  the assembly lingering is invisible.

## Staged plan

Each phase is shippable and useful alone.

| Phase | What | Needs |
|---|---|---|
| **0** | Fix the banner; make the pending calculation a pure, tested function; split Failed from Needs restart | Nothing new |
| **1** | Live install of a plugin that was not previously loaded | Per-plugin provider (A), part registration + route refresh (B), start its hosted services (C) |
| **2** | Live update, side by side: load the new version into a new context, repoint, abandon the old | Phase 1, plus route/service swap under a request |
| **3** | Best-effort unload | Collectible contexts, reference discipline, and a documented fallback |

Phase 0 is hours. Phase 1 is the substantial one and delivers most of the user-visible gain. Phases
2 and 3 are where the cost concentrates, and Phase 2 is where a mistake is most visible - a request
arriving mid-swap must get either the old plugin or the new one, never half of each.

## What must not regress

- **A broken plugin must never take the API down.** Currently guaranteed by loading at startup
  inside a try/catch; a live load must be at least as contained, and it now has a request thread to
  fail on rather than a startup path.
- **Capability grants and enablement keep gating.** A live-loaded plugin is not a more trusted
  plugin.
- **The pointer stays the source of truth** for which version is live. Loading must follow it, not
  race it.
- **A failed live load must not leave a half-registered plugin** - routes without services, or a
  hosted service running for an assembly that failed. That is the same "half-written state" hazard
  [PluginActivation.md](PluginActivation.md) removed from the file system, arriving in the process
  instead, and it wants the same treatment: build everything to one side, then swap.

## Open questions

1. **Can a plugin add middleware?** The request pipeline is built once, and nothing in the SDK
   currently offers it - worth confirming before a plugin starts wanting it, because middleware is
   the one extension point that cannot be made dynamic cheaply.
2. ~~**Multiple API replicas.**~~ **Settled for now: one replica**
   ([Deployments.md](Deployments.md), "One node, one replica"). Recorded because it comes straight
   back if that changes - each process must load the plugin itself and they will not do it at the
   same instant, so a plugin live on one replica and not the other is a failure mode with no
   equivalent today, where a rolling restart makes it uniform.
3. **Does a live install need its own audit trail?** Installing is already recorded; "loaded into
   the process at 14:32" is a different event, and if something misbehaves afterwards it is the one
   somebody will want.
4. **Is Phase 1 enough on its own?** If installing is live but updating still needs a restart, the
   banner stays for updates. That may be a perfectly good place to stop - it is worth deciding
   deliberately rather than discovering after Phase 2 is half-built.
