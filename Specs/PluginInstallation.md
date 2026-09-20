# Installing plugins from the app

> **Status:** Implemented - Installing from a feed at runtime.

> **Historical note.** Mattermost was removed from the product in August 2026. It is still named below;
> those mentions are history, not current state. The five bundled plugins are Gitea,
> Jenkins, Wiki.js, Planning poker and Triage.

How a system administrator finds a plugin, decides whether to trust it, installs it, and
understands what state the system is in afterwards.

Design only. Nothing here is implemented; the pieces it builds on are.

The five questions this spec originally left open have been answered and are folded into the
sections below — version choice, unreachable catalogs, upgrades, and what the confirmation says.

## Where this starts from

Phase 5 of `Specs/FrontendPlugins.md` landed the mechanism:

- `PluginInstaller` downloads a NuGet package and unpacks its `plugin/` folder into the plugins
  directory. It resolves the feed's own service index, so it works against any v3 feed.
- `POST /api/v1/system/plugins/install` and `GET /api/v1/system/plugins/available` exist, both
  system-admin only.
- The System settings → Plugins tab already lists what is *installed*, with enable/disable,
  capability approval and per-plugin settings.

What is missing is the half a person touches: **there is no UI, and discovery is a guess.**
`SearchAsync` asks the feed for `AgilePlanner.Plugins` and keeps whatever comes back whose id
starts with that. That is a naming convention doing the work of a contract.

## The problem with searching the feed

Worth being specific, because "just search the registry" is the obvious answer and it is wrong for
four separate reasons.

**A prefix is not a permission.** Anything published to the feed named
`AgilePlanner.Plugins.Anything` is offered for installation. On a shared registry that is a
publish away from an administrator being shown a plugin nobody vetted, in a list that looks
exactly like the first-party ones.

**Feed search is not a stable interface.** This already bit us: the packages are tagged
`agileplanner-plugin`, and the development registry does not index tags, so the tag query returned
nothing and the code fell back to matching the id. A different registry will have different
semantics again.

**A nuspec cannot say what an administrator needs to know.** What does this plugin *do*? Who
publishes it? What will it be able to touch? Which SDK majors does it work with? Does it own
database tables? Today the only way to learn what capabilities a plugin requests is to install it
and look — which is exactly backwards, since installing is the consequential step.

**There is no curation.** No way to say "these are the plugins we support", to deprecate one, or
to mark a version as withdrawn.

## The catalog

So: **a manifest describes what is available; the feed stores the bytes.** The two answer
different questions and should not be the same thing.

```jsonc
{
  "schema": 1,
  "name": "AgilePlanner first-party plugins",
  "publisher": { "name": "AgilePlanner", "url": "https://…" },
  "generated": "2026-08-09T15:00:00Z",
  "plugins": [
    {
      "id": "AgilePlanner.Plugins.Gitea",     // the package id; also the install directory
      "backendPlugin": "Gitea",               // IAgilePlannerPlugin.Name — what settings and
                                              // enable/disable key on
      "name": "Gitea",
      "summary": "Reference Gitea repositories, issues and pull requests, and create branches from tasks.",
      "icon": "gitea.svg",
      "homepage": "https://…",
      "source": "https://…",                  // where the code is, for anyone who wants to look
      "versions": [                         // every published version, newest first
        {
          "version": "1.0.0",
          "sdk": "^1",                        // checked before install, not after
          "license": {                        // shown on the pane AND in the confirmation
            "expression": "MIT",              // SPDX id where there is one
            "url": "https://…/LICENSE"
          },
          "published": "2026-08-09T14:55:00Z",
          "feed": "default",                  // which configured feed holds it
          "integrity": "sha384-…",            // of the .nupkg
          "capabilities": {                   // what it will ASK for, shown before installing
            "required": ["graph:write"],
            "optional": [],
            "requiresSystemActor": false,
            "rationale": "Links a branch it created back to the task it was created from."
          },
          "hasFrontend": true,
          "ownsTables": false,                // i.e. it will run migrations on first start
          "deprecated": false
        }
      ]
    }
  ]
}
```

### Generated, not hand-written

**The catalog is a build artifact of whatever publishes the plugins**, not a file somebody edits.

Hand-maintaining it guarantees drift: a catalog claiming 1.2.0 against a feed that only has 1.1.0
produces an install that fails after the administrator has already decided to trust it. Every
field above is derivable at release time — `capabilities` from the plugin's own
`IPluginCapabilityDeclaration`, `sdk` from what it compiled against, `integrity` from the package
that was just pushed, `ownsTables` from whether it references `AgilePlanner.PluginSdk.Data`.

That makes the release step: build → pack → push → regenerate catalog → publish catalog. If the
catalog is generated from what was actually pushed, it cannot describe something that is not there.

**One thing it cannot derive today.** The plugin packages carry no license metadata — the nuspec
`scripts/pack-plugins.mjs` writes has an id, version, authors, description and tags, and nothing
else. Since the confirmation below must state the license, the packaging has to set it first
(`<license type="expression">` in the nuspec, from a property in `Directory.Build.props`). A
catalog cannot generate a field the package does not have, and a licence field that is sometimes
absent is worse than one that is always present, because the confirmation would have to say
nothing on exactly the occasions it matters.

### Where it lives

**An HTTP-reachable JSON document at a URL the deployment configures.** Nothing more specific,
because nothing more specific is needed.

> **On the offer of another git repository: I do not think you need one.** The natural home for
> the first-party catalog is the `AgilePlanner.Plugins` repository that produces the packages —
> generated into `catalog/catalog.json` by the release script and served by its raw URL. Keeping
> the catalog beside the thing it describes is what makes "generated, not hand-written" easy to
> hold to; a separate repository immediately raises the question of what keeps the two in step.
>
> A separate repository earns its place only when the catalog stops being about one publisher's
> plugins — an aggregated index of several publishers, which is a marketplace and a different
> spec. For the development instance, a raw git URL or any static file the API can reach is enough.

**Multiple catalogs, configured as a list.** One entry ships by default (the first-party one);
an administrator can add others. This is the model apt and the editor extension galleries use, and
it is the one that scales to third parties without anyone running a central registry. It also
makes the trust boundary legible: you trust a *catalog*, and the plugins in it inherit that.

```
Plugins__Catalogs__0=https://…/catalog.json
Plugins__Feeds__default=http://…/v3/index.json
```

**Catalogs can be added from the app; the feed cannot.** An earlier draft of this spec said both
were deployment configuration "never supplied by a caller", and two paragraphs above said an
administrator could add catalogs — a contradiction, resolved in favour of adding.

The argument for locking it down was that a catalog URL decides what code the server will run.
True, and weaker than it looks: a system administrator can already install any plugin from a
configured catalog, which is already arbitrary code execution with the server's permissions.
Choosing *which publisher* to trust is not a new power, and every install is still confirmed with
its permissions and licence first. Against that, on a small deployment the administrator IS the
operator, and telling them to edit an environment variable and restart is telling them to go and
ask themselves.

So, mirroring the precedence plugin settings already use:

> **Deployment configuration is the floor; catalogs added in the app sit on top.**

Catalogs from `Plugins:Catalogs` are shown as coming from the server and cannot be removed in the
app — they are the operator's baseline. Added ones are stored, audited like every other write, and
removable. Which catalog offered a plugin is already shown on every entry, so the trust boundary
stays legible either way.

## Trust, plainly

Installing a plugin puts an assembly on disk that the API loads into its own process, with the
API's permissions, at the next restart. This is the most consequential thing the product can be
asked to do, and the UI should not pretend otherwise.

What the design owes the administrator:

| Concern | Answer |
| --- | --- |
| Who may install | System administrators only — already enforced on both endpoints |
| What it will be able to do | Capabilities shown **before** install, from the catalog, not discovered after |
| Is this the file the publisher built | `integrity` from the catalog, verified against the downloaded package **before unpacking** |
| Where did it come from | Catalog name and publisher shown on every entry |
| Can I undo it | Disable (immediate, exists today) and uninstall (below) |

**Integrity verification is a gap worth naming.** `PluginInstaller` does not verify anything about
the package it downloads today. The catalog gives it something to verify against, and that check
belongs in the same commit as reading the catalog — a hash that is displayed but not enforced is
worse than none, because it looks like a guarantee.

Package signing is the eventual answer and is deliberately out of scope here. The catalog carrying
a hash, fetched over TLS from a configured URL, is a meaningful step and does not foreclose it.

## The UI

Lives in **System settings → Plugins**, which already has the installed list, enable/disable,
capability approval and settings. Installing joins that page rather than adding a new one — an
administrator managing plugins should not have to know which of two screens a plugin is on.

The tab gains two sections:

**Installed** — what is there now. Unchanged, except each entry gains an *Update available* badge
when a catalog offers a newer version, and an **Uninstall** action.

**Available** — everything the configured catalogs offer that is not installed. Per entry: name,
summary, publisher, latest version, and the capabilities it will request. An **Install** button.

### What install looks like

1. A confirmation that states what is about to happen: the plugin, its version, its publisher, the
   capabilities it requests, and that **the API will need restarting**.
2. Progress while it downloads and unpacks.
3. The result, which is a genuinely odd state and must be described as it is:

> **Gitea 1.0.0 installed.** Its pages are available now. Its server-side features start working
> after the API restarts.

That half-state is real: the manifest endpoint reads the plugins directory per request, so the
frontend half works immediately, while the backend half loads only at startup. A UI that says
"installed" and nothing else produces a plugin whose pages render and whose API calls 404.

### The restart problem

> **Two updates since this was written**, both in [LivePluginLoading.md](LivePluginLoading.md): the
> banner described below is currently shown for every plugin always, which is a bug and takes the
> Update button with it; and there is a staged design for removing the restart entirely.

The app cannot restart the API — nor should it be able to, since that is the orchestrator's job
and an app that can restart itself is an app that can be made to.

So: **a persistent, dismissible banner on the Plugins tab** listing plugins that are installed but
not loaded, worded as an instruction (`docker compose restart api`, or the equivalent). It clears
by itself, because the condition is computable rather than remembered: a plugin is "pending" when
its directory exists and `PluginCatalog` has no entry for it. That also covers the case nobody
plans for — the plugin that fails to load after the restart stays pending and visibly so, instead
of quietly never appearing.

### Uninstall

Stop pointing at the plugin's directory; it is gone at the next restart, and its frontend disappears
immediately. Nothing is deleted at the time — the directory is collected at the next startup, when
nothing holds it. See [PluginActivation.md](PluginActivation.md) for why removal is a pointer edit
rather than a delete.

**Its data is not deleted.** A data-owning plugin's schema stays exactly where it is, and the
confirmation says so. Uninstall is frequently a step in troubleshooting or upgrading, and a
product that drops a schema because someone removed a plugin for ten minutes has destroyed
something it cannot restore. Removing the data should be a separate, explicit, and loudly-worded
action — or, initially, a documented manual one.

Settings and capability grants are keyed on the plugin name and also survive, so reinstalling
returns to where you were.

## Plugins that need an external service

Four of the five first-party plugins are useless on their own: Gitea needs a Gitea server, Jenkins
needs Jenkins, Wiki.js needs Wiki.js, Mattermost needs Mattermost. Only Planning poker is
self-contained.

**Today this fails silently.** Install the Gitea plugin without a Gitea instance and it loads,
appears in the list, reports itself enabled, and does nothing — `CanResolve` returns false and
every search returns an empty list, because `BaseUrl` is unset. Nothing anywhere says why. The
only trace is a required field inside that plugin's settings form, which an administrator has to
open and read to find.

So: yes, tell them at install. But a notice shown once is the weakest of the three things worth
doing, because the condition it warns about outlives the dialog.

### Declare the dependency

A plugin states what it needs, beside the capabilities it requests:

```csharp
public PluginRequirements Requires => new()
{
    Services =
    [
        new("Gitea",
            Description: "A reachable Gitea server, 1.20 or later.",
            ConfiguredBy: "baseUrl"),   // the setting that points at it
    ],
};
```

Declared rather than inferred. A required setting of kind `Url` is a decent hint and the wrong
thing to build on: it conflates "needs a URL" with "needs a service", and it cannot say which
version, or that one service is configured by three settings between them.

`ConfiguredBy` is what ties the requirement to the thing that satisfies it, and is what lets the
UI link straight from "not working" to the field that fixes it.

### Three ways a plugin is not working yet, and they are different

This is the part that matters, because the fixes have nothing in common:

| State | How it is detected | What the administrator does |
| --- | --- | --- |
| **Installed, not loaded** | directory exists, no entry in `PluginCatalog` | Restart the API |
| **Loaded, not configured** | a required setting is unset | Fill in the settings |
| **Configured, unreachable** | the plugin says so | Fix the service or the URL |

Collapsing these into one "not working" badge would be worse than saying nothing, because it would
send people to restart an API that is running fine. The first is already computed for the restart
banner; the second is a fact the settings store already knows and nothing currently aggregates;
the third needs the plugin's help.

### Checking reachability is the plugin's job

The host cannot verify a service it knows nothing about — authentication, the health path, and
what "healthy" means all belong to the plugin. So an optional interface:

```csharp
public interface IPluginServiceCheck
{
    Task<PluginServiceStatus> CheckAsync(CancellationToken ct);   // Reachable / Unreachable / NotConfigured, plus a sentence
}
```

Invoked on demand from the settings page — a **Test connection** button — rather than on a timer.
Polling every plugin's external service in the background turns one unreachable server into log
noise and a slow settings page, and the moment an administrator actually wants to know is the
moment they are looking at it.

A plugin that does not implement it degrades to the configured/not-configured distinction, which
is still better than silence.

### What install says

The confirmation gains a line, from the declaration:

> **Requires:** a reachable Gitea server, 1.20 or later. You will configure its address after
> installing.

**Install is never blocked by it.** Installing the plugin before standing up the service is a
perfectly reasonable order to work in, and the API may well reach a service the administrator's
browser cannot. The requirement is information, not a gate.

### What this does not solve

Getting the service. The deployment already ships compose fragments for all four companions, and a
plugin could reasonably carry its own — "here is how to run one" is a natural extension of "here is
what I need". That is deployment work rather than installation work, and it is where the companion
images belong too, so it is deliberately left out of this spec.

## What this needs that does not exist

| | |
| --- | --- |
| Catalog format and a generator in the plugins repo | The document above, produced at release |
| `Plugins:Catalogs` configuration and a catalog reader | Fetch, parse, cache, tolerate one bad catalog |
| Merge installed + available into one view | Keyed on package id; drives the badges |
| Integrity verification before unpacking | The gap named above |
| License metadata in the plugin packages | The confirmation states it; the nuspec has no license field today |
| Server-side compatibility evaluation per version | So the rule lives in one place, not also in the browser |
| `PluginRequirements` on the SDK, surfaced in the catalog and the confirmation | External service dependencies |
| A plugin-level "needs configuration" state | The settings store knows it; nothing aggregates it |
| `IPluginServiceCheck` and a Test connection button | Turns silent uselessness into a diagnosis |
| `DELETE /api/v1/system/plugins/{id}` | Uninstall |
| The two sections and the install flow in the UI | The part a person touches |

## Decisions taken

- **A catalog describes; a feed stores.** Searching the feed is not discovery — it is a naming
  convention with no curation, no capability disclosure, and semantics that vary by registry.
- **The catalog is generated from what was published**, so it cannot describe a package that is
  not there.
- **Multiple catalogs.** Trust attaches to a catalog. The deployment sets a baseline that the app
  cannot remove; a system administrator can add more, which grants no capability they did not
  already have.
- **Capabilities are shown before installing**, which is the only order in which showing them
  helps.
- **Integrity is verified before unpacking**, or it is not claimed at all.
- **The app never restarts itself**; it tells you, and it can tell whether the restart worked.
- **Uninstalling never deletes plugin data.**
- **A plugin declares the external services it needs**, and install says so without blocking on
  it. Not working yet has three distinct causes — not loaded, not configured, not reachable — and
  they are reported separately because the fixes have nothing in common.
- **No new repository** — the catalog belongs with the plugins that produce it, until it describes
  more than one publisher's.
- **Every version is listed**, latest shown by default. Incompatible versions are visible but not
  installable, with the reason given — hiding them looks like a broken catalog.
- **Compatibility is decided by the server.** The browser re-deriving it would put one rule in two
  places, and the copy in the browser is the one that can be wrong unnoticed.
- **Install defaults to the latest COMPATIBLE version**, not the latest.
- **An unreachable catalog stays visible**, with its error and a retry. Silently showing fewer
  plugins is indistinguishable from a plugin being withdrawn.
- **An upgrade that adds a required setting says so**, rather than leaving the plugin installed
  and quietly misconfigured.
- **Every plugin confirms identically** — permissions and license, first-party or not. A
  confirmation that varies by publisher teaches people that some installs need no reading.

## Choosing a version

The catalog lists **every published version**, and the UI shows the latest by default with the
rest available behind a "show all versions" control. Showing only the latest is right until
something goes wrong, which is exactly when an administrator needs to see what else exists and to
pin — and hiding history also hides that a version was withdrawn.

**Compatibility is computed by the server, not the client.** The API knows its own SDK version;
having the browser re-derive compatibility from an `sdk` range would put the same rule in two
places, and the one in the browser is the one that can be wrong without anyone noticing. Each
version in the response carries a `compatible` flag and, when false, a reason.

An incompatible version is **shown and not installable**, with the reason stated:

> **1.4.0** — requires plugin SDK 2, this server provides 1. Upgrade AgilePlanner to install this
> version.

Hiding it would be worse: an administrator looking for a version they know exists would conclude
the catalog was broken. Showing it greyed out with a reason answers the question they actually
have, which is *why can I not have this*.

**Install offers the latest COMPATIBLE version by default** — not the latest, which may be
unusable — while every version stays visible so the contents of the catalog are never a mystery.

## When a catalog cannot be read

A configured catalog that fails to load is **shown as configured and unreadable**, never omitted.
Quietly showing fewer plugins is indistinguishable from a plugin having been withdrawn, and sends
the administrator looking in the wrong place.

The Available section lists each catalog with its state, and an unreadable one carries the error
and a **Retry** control. Most failures here are transient or environmental — a typo in a URL, a
service still starting, a network the API cannot reach — so the useful affordance is to try again
without a restart. One unreadable catalog never prevents the others from being listed.

## Upgrades

An upgrade is an install of a newer version of something already present, and behaves identically
— same confirmation, same restart semantics.

One case gets explicit handling: **a new version that adds a required setting**. After the upgrade
the plugin is installed and misconfigured, and nothing about the plugin list would say so. The
settings store already distinguishes "required and unset" from "unset", so the upgrade result
states it and links straight to the plugin's settings:

> **Gitea upgraded to 1.2.0.** It needs a value for **Webhook secret** before it will work.

Proactive rather than discovered, because the alternative is an administrator concluding the
upgrade broke the plugin.

## What the confirmation says

**Every plugin is treated the same**, first-party or not. A confirmation that varies by publisher
teaches people that some installs do not need reading, which is the habit that makes the dangerous
one slip through.

Before anything is downloaded, the confirmation states:

- **What** — plugin, version, publisher, and which catalog it came from.
- **Permissions** — the capabilities it requires, in the same words the approval UI already uses,
  with the plugin's own rationale. Plus whether it asks to act with no user present, which is the
  one that deserves its own line.
- **License** — the SPDX expression and a link to the full text. Installing is accepting it, and
  an administrator cannot accept something they were never shown.
- **Consequence** — that the API must be restarted, and that the plugin will run with the server's
  permissions.

Only then, an **Install** button.

This is also why the license has to be in the package: the confirmation cannot have a field that
is sometimes blank without training people to ignore it.
