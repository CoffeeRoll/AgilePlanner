# Installing plugins from the app

How a system administrator finds a plugin, decides whether to trust it, installs it, and
understands what state the system is in afterwards.

Design only. Nothing here is implemented; the pieces it builds on are.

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
      "versions": [
        {
          "version": "1.0.0",
          "sdk": "^1",                        // checked before install, not after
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

Catalog and feed URLs are **deployment configuration and never request input**. They decide what
code this API will run, which is the same reason `Plugins:Feed` is configuration today.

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

The app cannot restart the API — nor should it be able to, since that is the orchestrator's job
and an app that can restart itself is an app that can be made to.

So: **a persistent, dismissible banner on the Plugins tab** listing plugins that are installed but
not loaded, worded as an instruction (`docker compose restart api`, or the equivalent). It clears
by itself, because the condition is computable rather than remembered: a plugin is "pending" when
its directory exists and `PluginCatalog` has no entry for it. That also covers the case nobody
plans for — the plugin that fails to load after the restart stays pending and visibly so, instead
of quietly never appearing.

### Uninstall

Delete the directory; the plugin is gone at the next restart, and its frontend disappears
immediately.

**Its data is not deleted.** A data-owning plugin's schema stays exactly where it is, and the
confirmation says so. Uninstall is frequently a step in troubleshooting or upgrading, and a
product that drops a schema because someone removed a plugin for ten minutes has destroyed
something it cannot restore. Removing the data should be a separate, explicit, and loudly-worded
action — or, initially, a documented manual one.

Settings and capability grants are keyed on the plugin name and also survive, so reinstalling
returns to where you were.

## What this needs that does not exist

| | |
| --- | --- |
| Catalog format and a generator in the plugins repo | The document above, produced at release |
| `Plugins:Catalogs` configuration and a catalog reader | Fetch, parse, cache, tolerate one bad catalog |
| Merge installed + available into one view | Keyed on package id; drives the badges |
| Integrity verification before unpacking | The gap named above |
| `DELETE /api/v1/system/plugins/{id}` | Uninstall |
| The two sections and the install flow in the UI | The part a person touches |

## Decisions taken

- **A catalog describes; a feed stores.** Searching the feed is not discovery — it is a naming
  convention with no curation, no capability disclosure, and semantics that vary by registry.
- **The catalog is generated from what was published**, so it cannot describe a package that is
  not there.
- **Multiple catalogs, configured by the deployment.** Trust attaches to a catalog.
- **Capabilities are shown before installing**, which is the only order in which showing them
  helps.
- **Integrity is verified before unpacking**, or it is not claimed at all.
- **The app never restarts itself**; it tells you, and it can tell whether the restart worked.
- **Uninstalling never deletes plugin data.**
- **No new repository** — the catalog belongs with the plugins that produce it, until it describes
  more than one publisher's.

## Open questions

1. **Does the catalog list every version, or only the latest?** Every version is more useful (an
   administrator pinning after a bad release) and makes the document grow without bound. Probably:
   the latest per major, plus whatever is currently installed anywhere.

2. **What happens when a catalog is unreachable?** Silently showing fewer plugins is the wrong
   answer — it looks like the plugin was withdrawn. The Available list should say which catalog
   could not be read.

3. **Should install offer a version, or always take the latest?** Latest is right for the common
   case; pinning matters exactly when something has gone wrong, which is when a UI is least
   welcome. Possibly an advanced control rather than a required choice.

4. **Upgrades and settings.** A plugin that adds a required setting in a new version is, after
   upgrade, installed and misconfigured. The settings form already distinguishes unset-and-required;
   whether upgrade should surface that proactively is open.

5. **Where do third-party plugins get their capabilities approved?** Installing already implies
   consent for the required set (`Specs/PluginDataAccess.md` §C). A plugin from an unfamiliar
   catalog is arguably a different case, and might warrant approval as a separate step from
   installation.
