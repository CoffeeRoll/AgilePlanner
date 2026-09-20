# Plugin activation: how a version becomes the live one

> **Status:** Implemented - Enable/disable without a restart.

> **Historical note.** Mattermost was removed from the product in August 2026. It is still named below;
> those mentions are history, not current state. The five bundled plugins are Gitea,
> Jenkins, Wiki.js, Planning poker and Triage.

## Status

**Implemented.** `PluginState.cs` holds the pointer, `PluginInstaller.Activate` writes and swaps it,
`PluginLoader` reads it, and `CollectGarbage` runs at startup. Supersedes the on-disk mechanics
described in
[PluginInstallation.md](PluginInstallation.md) ("Uninstall", "The restart problem"); everything that
document says about catalogs, trust, confirmation and restart semantics is unchanged.

## Why this exists

The installer has been fixed four times in a row, each fix correct and each one a variation of the
same defect:

| Symptom | Fix at the time |
|---|---|
| "Access denied" deleting the replaced copy | Rename it aside instead of deleting |
| Uninstall reported failure for a running plugin | Catch `UnauthorizedAccessException`, not just `IOException` |
| A failed update deleted the working plugin | Stop the error path deleting the rolled-back directory |
| Retries lost the race on the two largest plugins | *(this one, unfixed)* |

The common cause is structural: **the installer mutates directories that the running process has
locked, and recovers per step.** Every step needs its own recovery, each recovery can be wrong in its
own way, and several are timing-dependent - so they pass in a test and fail on a real machine. There
is no amount of patching that ends this, because the design asks the filesystem for guarantees it
does not give on Windows.

## The failure that prompted this

Updating all six plugins: four succeeded, two failed.

| Plugin | Files | Result |
|---|---|---|
| Gitea, WikiJs, Mattermost, Triage | 3-4 | Updated to 2.2.0 |
| Jenkins | 9 (ships EF Core + Npgsql) | Stayed at 2.1.0 |
| PlanningPoker | 9 (ships EF Core + Npgsql) | Stayed at 1.0.1 |

The split is by *file count*, and `MoveWithRetry` in `PluginInstaller.cs` already names the mechanism
in its own comment:

> Windows refuses to move a directory while anything holds a handle inside it, and something usually
> does for a moment after tens of assemblies are written - a virus scanner or the indexer reading
> what just appeared. It hit the plugin with the most files first, which is the tell.

The response then was five retries over roughly one second. That is a probability, not a fix, and the
two biggest plugins now lose the race. A test that installs the *smallest* plugin passes every time,
which is why this reached a user.

## The idea

**Never mutate a plugin directory that anything might hold. Install by adding, activate by swapping a
pointer.**

A plugin version, once written, is immutable and never moved, renamed or deleted while the process
runs. Which version is live is a fact recorded in one small file. Installing writes a new directory
and then replaces that file; nothing else on disk changes.

Directory renames are the operation that fails under load. Replacing a small file is not - it is a
single atomic filesystem call, and nothing holds the file open between installs.

## Layout

```
plugins/
  state.json                              the pointer - the only mutable thing here
  AgilePlanner.Plugins.Jenkins@2.1.0/     immutable once written
  AgilePlanner.Plugins.Jenkins@2.2.0/     immutable once written
  AgilePlanner.Plugins.Gitea@2.2.0/
  AgilePlanner.Plugins.Triage/            legacy flat layout, still referable
```

Version directories are siblings, not nested inside a per-plugin folder, so a legacy flat directory
and a new versioned one never overlap and the old one can be removed as a unit once nothing points at
it.

```json
{
  "version": 1,
  "plugins": {
    "AgilePlanner.Plugins.Jenkins": {
      "active":   { "dir": "AgilePlanner.Plugins.Jenkins@2.2.0", "version": "2.2.0" },
      "previous": { "dir": "AgilePlanner.Plugins.Jenkins@2.1.0", "version": "2.1.0" }
    }
  }
}
```

The pointer stores a directory *name*, not a computed path, which is what lets a legacy flat
directory be referenced unchanged - so adopting this needs no migration step and moves no files.

**Completeness is defined by the pointer, not by the directory.** A directory nothing references is
not a half-installed plugin; it is garbage. That inversion is what removes the need for staging
directories, `.installing` markers and their recovery.

## Install

1. Resolve version and integrity from the catalog; download; verify the hash. *(unchanged)*
2. Choose a directory name: `<id>@<version>`, or `<id>@<version>+2`, `+3`… if that name is already
   taken by something unreferenced that cannot be removed right now. Installing must always be able
   to make progress without deleting anything.
3. Unpack **directly into that directory**. No staging, no move.
4. Verify the unpacked layout: the entry assembly and its `.deps.json` are present. This is the
   completeness check that the old `.installing` convention was trying to be.
5. Replace `state.json`: write `state.json.tmp` beside it, then `File.Move(tmp, state.json,
   overwrite: true)` - one atomic replace. `previous` becomes the outgoing `active`.
6. Report success. The frontend is live immediately; the backend half at the next restart, as before.

If any step before 5 fails, the pointer never changed, so **the running plugin is exactly as it
was.** No rollback path exists because nothing was taken away.

### Crash safety

| Interrupted at | On disk | Consequence |
|---|---|---|
| Download | nothing written | none |
| Unpack | an unreferenced directory | collected at next start; active untouched |
| Between unpack and pointer | an unreferenced directory | same |
| Pointer replace | old file or new file, never both, never partial | atomic |
| After pointer | new version active | intended |

There is no window in which the installed plugin is at risk. That is the property the current design
cannot state.

## Uninstall

Remove the plugin's entry from `state.json`. **No files are deleted.** The frontend disappears
immediately, the backend at the next restart, and the directory is collected at startup like any
other unreferenced one.

This deletes the entire uninstall failure mode: there is no `Directory.Delete` on a loaded assembly,
so there is no exception to catch and no rename-aside to get wrong. Data, settings and capability
grants survive exactly as [PluginInstallation.md](PluginInstallation.md) requires.

## Startup

1. Read `state.json`. A missing or unreadable file means "nothing installed here", not a crash - the
   shipped plugins in the image still load.
2. Load exactly the referenced directories. Nothing else on disk is even looked at, which also
   removes the old hazard where a directory holding one stray assembly shadowed the shipped copy.
3. **Collect garbage**: delete every directory not referenced as `active` or `previous`. Nothing is
   loaded yet, so these deletes succeed. Failures are logged and retried next start; never fatal.

Retaining `previous` is what makes rollback a pointer swap rather than a re-download - a capability
the current design cannot offer at all. One previous version per plugin is proposed; the cost is
bounded and small.

## What this removes

Not "makes safer" - removes, so the bug cannot recur:

- `MoveWithRetry` and every directory rename. **This is the current failure.**
- `Discard` on the install path, and the delete/rename asymmetry it exists to paper over.
- The `.previous` and `.installing` conventions and the `PurgeRemoved` glob sweep, replaced by one
  rule: unreferenced is garbage.
- The error path that deleted a freshly installed or rolled-back directory - install never touches
  the active directory, so it has nothing to undo.
- The `IOException` vs `UnauthorizedAccessException` distinction, which stops mattering once nothing
  on the live path deletes.

`Discard` survives only in garbage collection, where it runs at startup with nothing loaded.

## What this does not solve

Stated plainly, because a design that claims too much is how the last one got trusted:

- **A restart is still required** for the backend half. Assemblies cannot be unloaded; that is
  unchanged and not a filesystem problem.
- **A plugin that fails to load still fails to load.** This governs which bytes are live, not whether
  they work.
- **Antivirus can still make an individual file write fail.** The install then fails cleanly with the
  active version untouched - a clear error instead of a corrupted directory, which is the achievable
  goal, not immunity.
- **Disk grows** by one retained previous version per plugin.
- **Two API replicas sharing one plugins volume** need a cross-process lock on `state.json`; a
  read-modify-write from two processes can lose an entry. In-process locking covers the default
  single-writer deployment. See open questions.

## Migration

None required, which is the point of storing a directory name.

On first start the file is absent: treat every existing flat `<id>/` directory as that plugin's
active entry and write the file. Nothing moves, nothing is renamed, and a rollback to the old build
finds the directories exactly where it left them. The first *new* install of any plugin creates a
versioned directory beside the flat one and repoints; the flat one is then unreferenced and collected
at the next start.

## Open questions

1. **How many previous versions to keep?** One is enough for rollback and bounds disk growth. More
   only helps if rollback-two-versions is a real need.
2. **Does rollback get a UI control now?** The mechanism makes it nearly free, but it is a new
   product surface and [InstalledPluginsLayout.md](InstalledPluginsLayout.md) has not budgeted a row
   action for it.
3. ~~**Cross-process locking for shared volumes.**~~ **Settled: one API replica is the supported
   configuration** ([Deployments.md](Deployments.md), "One node, one replica"), so a process-wide
   lock is sufficient and is what is implemented. Two replicas sharing a plugins volume remains
   unsupported, and a lock file with atomic-create semantics is the known fix if that ever changes.
4. **Should the shipped-in-image plugins move into this scheme too?** They are currently loaded from
   a different directory with installed copies taking precedence. Folding them in would make one rule
   instead of two, at the cost of writing `state.json` into an image layer.
