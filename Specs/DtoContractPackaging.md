# What `AgilePlanner.Dtos` becomes when the SDK is published

**Status:** decision needed. Nothing here is implemented.
**Blocks:** the first publish of `AgilePlanner.PluginSdk` (Specs/PluginPublishing.md).

## The problem in one paragraph

`AgilePlanner.PluginSdk` has a `ProjectReference` to `AgilePlanner.Dtos`, because the plugin data
surface speaks the app's wire types — `IWorkItemAccess` returns `CardDto`, `IResourceGraph` speaks
`ResourceLinkDto`. **A NuGet package cannot reference a project.** The moment the SDK ships as a
package, whatever it references has to ship as a package too. So the question is not whether to
package something alongside the SDK, but *what*.

This matters more than it looks, because a published package is a promise. Every type in it
becomes something a third-party plugin can compile against, and therefore something that cannot
change without a major version and a migration story.

## What is actually on the contract

Measured rather than assumed:

| | Count |
| --- | --- |
| Public types in `AgilePlanner.Dtos` | **87** |
| Types reachable from the SDK's surface (transitive closure, file granularity) | **10** |

The ten live in four files, all under `AgilePlanner.Dtos/Planner/`:

- `CardDto.cs` — `CardDto`
- `SprintDto.cs` — `SprintDto`
- `CardCommentDto.cs` — `CardCommentDto`
- `ResourceDtos.cs` — `AttachResourceDto`, `ResolveResourceRequestDto`, `ResourceContentDto`,
  `ResourceLinkDto`, `ResourceProviderDto`, `ResourceRefDto`, `ResourceSearchResultDto`

The first-party plugins use `CardDto` and `AttachResourceDto` from core and nothing else; every
other `…Dto` in their source (`PokerSessionDto`, `RepositoryDto`, `WikiPageLinkDto`,
`MemberContactDto`) is the plugin's own.

So **88% of `AgilePlanner.Dtos` has nothing to do with plugins.**

## Two things worth knowing before choosing

**`AgilePlanner.Dtos` carries an unused Roslyn dependency.** Its csproj references
`Microsoft.CodeAnalysis` 5.3.0, and no source file in the project uses it — removing it builds
clean. Published as-is, that becomes a *declared dependency* of the package, so every plugin's
restore pulls Roslyn for nothing. It should be removed regardless of what is decided here.

**Namespaces do not have to match assembly names.** This is what makes the extraction option
cheap: the four files can move to a different project while keeping
`namespace AgilePlanner.Dtos.Planner`, so no consuming file changes a single `using`.

## The options

### 1. Publish `AgilePlanner.Dtos` as it stands

Two packages, versioned together.

- Nothing moves; the change is packaging metadata only.
- **Core's entire wire format becomes public contract.** All 87 types. A plugin can compile
  against `TestPlanRunDto` — and once one does, changing it is a breaking change to a published
  package, whether or not that was ever intended.
- Every core DTO change is a version bump on a package third parties consume, so the SDK's
  version stops meaning "the plugin contract changed" and starts meaning "anything changed".
- Drags the Roslyn reference along unless it is removed first.

### 2. Move the SDK's DTOs into `AgilePlanner.PluginSdk`

One package.

- Simplest dependency graph, and the published surface is exactly the contract.
- **But it inverts the layering:** `AgilePlanner.Dtos` would then reference the SDK to get
  `CardDto` back, and the SDK carries `Microsoft.EntityFrameworkCore` and
  `Npgsql.EntityFrameworkCore.PostgreSQL`. Everything that references `AgilePlanner.Dtos` —
  including `AgilePlanner.Profiles`, which has no business knowing about EF — inherits them.
- Avoidable only by splitting the SDK into a contracts half and an EF half, which is option 3
  with extra steps.

### 3. Extract the ten types into their own project — *recommended*

A new `AgilePlanner.Dtos.Contracts` (name open) holding those four files, referenced by both
`AgilePlanner.Dtos` and `AgilePlanner.PluginSdk`. Two packages, but the second is small and its
whole purpose is to be stable.

- The published surface is exactly what the SDK's signatures need, so "is this type part of the
  plugin contract?" is answered by which project it is in, not by a convention.
- **Keeping the `AgilePlanner.Dtos.Planner` namespace means no consuming code changes at all** —
  core keeps referencing `AgilePlanner.Dtos`, which references the new project transitively.
- `PluginLoadContext` defers `AgilePlanner.Dtos` to the host today; it would defer the new
  assembly instead, so types still unify across the load boundary.
- Costs one project file, four `git mv`s, and two `ProjectReference` edits.
- The honest downside: two packages whose versions must move together, and a second name for
  contributors to learn.

## Recommendation

**Option 3, and remove the Roslyn reference while doing it.**

The argument is not the package size — it is that option 1 makes a decision by default that
nobody would make deliberately. Publishing all 87 types does not just expose them; it makes every
future change to any of them a compatibility question, forever, because there is no way to tell a
third party "that one was not meant for you" after the fact. Option 3 costs an afternoon now and
is the kind of change that becomes awkward the moment one external plugin exists.

Option 1 is a reasonable choice if the intent is that plugins *should* have the whole wire format
available — that is a real position, and it is the one to take deliberately if so. It just should
not be arrived at because a `ProjectReference` happened to point there.

## Related, and not decided here

The SDK pins `Microsoft.EntityFrameworkCore` 10.0.9 and `Npgsql.EntityFrameworkCore.PostgreSQL`
10.0.0 so data-owning plugins can build their EF model. As a package those become declared
dependencies, while at runtime both are host-deferred — so a plugin resolving different versions
from the host is skew that compiles cleanly and fails later. The load-time version gate
(Specs/PluginPublishing.md) should cover the data stack, not just the SDK.
