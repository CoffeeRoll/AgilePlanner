# Codebase review

> **Status:** Reference - Findings from the read of 2026-11-13, measured against `dev` at
> `bbc5313` (core) and `d4e2cad` (plugins).
>
> **Built so far:** M15 for core (CI); M16 (the pinned SDK, the warnings, the package
> advisories); M7's indexes and its foreign keys for cards; M6 (unique numbers for cards and
> every other numbered thing, and transactions); M1 (one step for every card write); M2 (one
> set of card rules); M3 for cards (one place that raises their events); M4 in part (one base
> for every listing); M5 (a stale editor's save is refused); M8 (a drag writes one card); M9
> (the AutoMapper rule); M10 (registrations); M11 (the card editor's form model); M12 (no lint
> warnings); M17 (browser tests); M18 (the spec guard). A finding's heading says when it is
> done or partly done, and the text under it says what was built. Everything else is open.
>
> Each finding describes the code as it was when the review was written. Where that has
> changed, the "done" notes under the finding are the current state.

A read of where the code stands after the advanced search merged, answering three questions:

1. **Is any state held in process memory?** The API should hold none unless a cache layer owns
   it. Part 1 is the audit.
2. **What is more complex than it needs to be, or hard to keep correct as the code grows?**
   Part 2.
3. **What should be built or improved next?** Part 3, including the two requests that prompted
   it: more of the build log in the Jenkins plugin, and a usable notes field in Triage.

It follows [CodeQualityReview](CodeQualityReview.md), whose findings are all closed. Findings
here are numbered (S for state, M for maintenance, F for features) so that later work can cite
them. Every number was measured against the tree; where something is likely but not confirmed,
the finding says so.

## Scope

| Repository | What was read |
| --- | --- |
| AgilePlanner (core) | The API's services, repositories, plugin host and data model; the web client's largest components; tests and build settings |
| AgilePlanner.Plugins | All five plugins for process state; Jenkins and Triage in depth |
| AgilePlanner.Charts | Values skimmed only |

Not read in depth: the identity provisioner, the AppHost, the Gitea and planning poker plugins'
internals, the plugin template, and the deployments repository.

## What is already good

- **Core holds one mutable static, and it is documented.** Everything else found is immutable or
  lives for one request (Part 1).
- **The build is nearly clean.** A full rebuild reported about 15 distinct warnings (none now,
  see M16), and there is not one `TODO`, `FIXME` or `HACK` in the API or the web client.
- **The house guard tests work.** The authorization sweep, the catalog checks and the search
  registry tests each failed when the thing they protect was broken on purpose.
- **Decisions are written down.** The one-replica decision, the rejected SSE design and the
  plugin data rules each saved this review from re-arguing a settled question.

---

## Part 1. State held in memory

**There is no cache layer, and core caches no application data across requests.** Nothing
registers `IMemoryCache`, `IDistributedCache`, `HybridCache`, output caching or response caching.
One plugin holds a hand-rolled cache (S1). The remaining process-level state is the plugin set
and the rate limiter (S2), both known, and both safe only because one API replica is the
supported configuration ([Deployments](Deployments.md), "One node, one replica"). That document
asks for "an audit of anything holding per-process state" before a second replica is considered.
This is that audit.

### S1. The Wiki.js plugin caches a login token in static fields (fix)

`wikijs/WikiJsResourceProvider.cs` keeps `_cachedJwt` and `_cachedJwtAt` as `private static`
fields behind a static `SemaphoreSlim`, and reuses the token for 20 minutes.

- **It is not keyed by what it was issued for.** Changing the wiki's address or credentials in
  the plugin's settings keeps sending the old token for up to 20 minutes.
- **Nothing invalidates it.** If the wiki rejects the token (a restart, a rotated secret), every
  call fails until the 20 minutes pass.
- **It is the only cross-request cache in either repository**, and nothing outside the file
  knows it exists.

**Recommendation.** Drop it if a login per request is cheap enough (measure first). Otherwise
key it by address and username, and clear it on a 401. If a second plugin ever needs a cache,
give the SDK a small cache service so that the host owns the lifetime, rather than each plugin
holding statics (F3).

### S2. Process-level state in core (known, and tied to one replica)

| What | Where | Why it is safe today |
| --- | --- | --- |
| The loaded plugins | `Resources/PluginCatalog.cs`: a static array, replaced on each registration. The only mutable static in core | Filled at startup, and it mirrors the assemblies this process loaded |
| Plugin search fields | `Services/Search/PluginSearchFields.cs`: the only singleton core registers | Immutable after startup, derived from the loaded plugins |
| The plugin pointer lock | `Resources/PluginInstaller.cs`: a static lock around `state.json` on the plugins volume | Covers one process, as the type's own comment says |
| Rate limit windows | `Resources/RateLimiting.cs`: 600 requests a minute per user, 60 anonymous, 10 imports | Counters are per process, so the ceiling multiplies with replicas |
| Plugin schema readiness | `PluginSdk.Data/PluginDatabase.cs`: a singleton and a hosted migrator per plugin database | Describes this process's own startup |
| Restart on request | `Controllers/PluginInstallController.cs`: `Task.Run`, then `StopApplication` | Restarts only the process that served the request |

Nothing here needs to change while one replica is the rule. It is the list to work through if
that rule ever changes.

### S3. Six request-scoped memos, each written by hand (two to fix)

`PluginGate`, `PluginGrantStore`, `CardTypeCatalog`, `ProjectGraphCache`,
`SearchFilterResolver.Session` and `PluginCallBudget` each keep fields for the length of one
request. All six are scoped, so none outlives the request, and each says so in a comment. Two
have problems:

- **`PluginGate` reads the database synchronously, once per project, and swallows every
  exception** (`catch { return []; }`, which fails open). A search across N projects makes N
  blocking queries, and a real database error reads as "every plugin is enabled here".
  **Recommendation.** Load the disabled set for all the projects asked about in one async query,
  and let errors surface.
- **`WikiJsResourceProvider` needs `PrepareAsync` called before its synchronous members see the
  stored settings.** Until then it silently uses the bound options. That is an ordering rule the
  types do not show. **Recommendation.** Resolve the settings in a factory, so that an instance
  cannot exist unprepared.

### S4. State on the browser side

Not the question asked, and no problem found. Plugin pages poll (Jenkins every 3 to 15 seconds,
planning poker every 3 to 5). Core pages neither poll nor refetch when the tab regains focus, so
a board left open shows what it loaded until the reader navigates. F8 covers that.

---

## Part 2. Complexity and maintenance

### Backend

#### M1. `CardService` assembles each write's side effects by hand (high) - done

`Services/CardService.cs` is 1,186 lines, with 17 constructor dependencies and 14 write methods.
Each one repeats load, change, save and enrich, and picks its own side effects:

| Write | Completion | Sprint scope | Container roll-up | Program rules | Plugin hook |
| --- | --- | --- | --- | --- | --- |
| Add | yes | yes | yes | yes | Created |
| Update (the editor's save) | yes | yes | yes | yes | Updated |
| Move (a board drag) | yes | - | yes | - | - |
| SetState | yes | - | yes | - | - |
| AssignToSprint | - | yes | yes | - | - |
| AssignToEpic | - | - | yes | - | - |
| Schedule | - | - | - | yes | - |
| AssignToUser, AssignToParent, AssignToProgramEpic, SetFlags, Reorder | - | - | - | - | - |
| Restore | - | - | yes | - | - |
| Delete | - | yes | yes | - | Deleted |

- **A plugin's `Updated` hook fires only on the editor's save.** Dragging a card to another
  column, or changing its state, assignee, sprint or dates any other way, raises nothing.
  `PLUGINS.md` and [PluginSdk](PluginSdk.md) promise "created, updated, or deleted" with no such
  limit, so a plugin that reacts to state changes misses most of them.
- **Whether the other gaps are intended cannot be told from the code.** That is the maintenance
  cost: each new write path is another chance to leave a step out, and nothing would notice.

**Recommendation.** One "card changed" step that every write path ends with. It compares the
card before and after, and applies completion, sprint scope, roll-up and the plugin hook from
that comparison. The write methods shrink to "load, change, hand over". Decide the hook question
explicitly either way, and state the answer in the SDK docs. A test in the house style can then
check that every public write method on the service goes through the step.

**Done.** `CardChanges` is that step, and every write in `CardService` ends in it.

- **A write says only what it changes.** Each method loads a card, changes it and hands it
  over with what the card was before (`CardFacts`: its state, sprint and containers). The
  step saves it and works out the rest from comparing the two. The table above is gone: no
  method chooses a side effect any more.
- **The hook decision: `Updated` is raised by every write** (decided 2026-11-14). A board
  drag, a reorder, a change of state, flags, dates, assignee, sprint, epic or parent, and a
  restore all raise it now. So does a container that closes or reopens because of its
  children, since it changes through the same step. `PLUGINS.md`, [PluginSdk](PluginSdk.md)
  and the interface's own doc comment list when each event is raised.
- **Two gaps the table hid are closed by the comparison.** An editor save that moves a card
  between epics now rolls up the epic it left, not only the one it joined. Assigning a
  program epic rolls up both, where it rolled up neither.
- **One rule got narrower, on purpose.** A container is looked at again when a child's
  state changes, or a child arrives or leaves. Renaming a child no longer reopens an epic
  that somebody closed by hand over it, which the editor's save used to do as a side effect
  and a change of assignee did not.
- **The guard.** `CardChangesTests` lists every write method with a call that exercises it.
  A method added to the service and not to the list fails one test; a method that does not
  tell plugins fails another, which is what going around the step looks like from outside.
  Making one method save by itself, dropping the roll-up of the epic a card left, and
  comparing a restored card against its old self each fail these tests.
- **`CardService` went from 1,247 lines to 992**, and most of its write methods are a few
  lines each. The rules it lost are the 250 lines of `CardChanges`. It still has sixteen
  constructor dependencies, since reading and enriching cards did not move.

An import and a sprint's carryover use the same rules: see M2.

#### M2. A card's rules are implemented two or three times (medium) - done

- `TaskImportService` has its own `ApplyCompletion`, `RecordSprintScopeAsync` and `NewCard`,
  parallel to `CardService`'s. The two `ApplyCompletion` bodies are identical.
- `CardService`'s own comment notes that sprint carryover "bypasses this path entirely" and
  edits cards through the repository.

**Recommendation.** Move the rules a card obeys (completion follows state, scope events for
active sprints, numbering) to one place that all three callers use. M1's step is the natural
home.

**Done.** `CardChanges` holds each rule once, and all three callers use it.

- **Sprint completion goes through the step.** Each unfinished card is handed over as any
  changed card is, so a plugin's `Updated` hook hears of it. No scope change is recorded,
  and not because the path is special: the sprint is already inactive, and the rule only
  records active ones. The whole completion is one transaction.
- **The import uses the shared completion and scope rules**, and its own copies are gone.
  Numbering and rank were already shared (M6, M8). The whole import is one transaction, so
  a file that fails at its last step leaves nothing in the project.
- **The import still tells no plugin and rolls up no container**, as before. It carries the
  plugin's own stored data in the file, and a `Created` hook that sets a value (Triage's
  deadline) would overwrite what was imported. Whether it should is a decision, listed
  below. The SDK docs now state the exception.
- **Tested.** Completion tells a recording hook about the card handed back and records no
  scope event. On PostgreSQL, through a connection set up as the deployed one is: an import
  lands with its references and its scope event, an import whose scope event cannot be
  saved leaves no card, and a completion hands back what is unfinished. Removing the
  import's transaction, or saving the carried cards around the step, each fails a test.

#### M3. Two plugin event mechanisms, raised from five places (medium) - done for cards

`ICardLifecycleHook` covers cards, from Add, Update and Delete. `IEntityLifecycleHook`, through
`EntityLifecycle`, is the general mechanism, and only `SprintService` raises it, twice.
Requirements, test plans, comments, links and projects raise nothing.

**Recommendation.** Raise events from M1's step and its equivalents, not per service method. Fold
card events into the general mechanism over time, keeping `ICardLifecycleHook` working for
plugins built against it.

**Cards: done.** M1's step raises every card event, through both mechanisms.

- **A card change reaches `IEntityLifecycleHook` too**, as kind `card`, on the same occasions
  as the card's own hook, since one step raises both. A plugin that observes everything
  through the general hook no longer needs a second one for cards. `ICardLifecycleHook` is
  unchanged, and stays the one that can write to the card.
- **An event says who acted.** Sprint events named whoever created the sprint, not whoever
  completed or activated it. Card and sprint events now both name the person making the
  request, as the audit trail does.
- **[PluginSdk](PluginSdk.md) documents the general hook**, which it did not mention: what
  it is, and a table of what core raises today. It also dropped its section on an interface
  that was removed with Mattermost.

**Still open: everything that is not a card or a sprint.** The SDK names five more kinds
(project, requirement, test run, comment, membership) and nothing raises them. Raising each
from its service is the per-method pattern this finding is about. The audit trail already
sees every change to every entity in one place, and is the likely place to raise them from,
but that puts plugin code inside a save and needs designing first.

#### M4. Three ways to list cards (medium) - partly done

- **`GET cards` is seven endpoints in one**, chosen by which query parameter is present: a
  project's cards, a typeahead in one project, a typeahead across projects, assigned to me, a
  sprint, a backlog, a board. The order of the `if` blocks decides which wins when two are sent.
- **`GET cards/query`** takes flat filters, through the `CardQuery` adapter, for the basic
  search, the export's scope and the plugin data surface.
- **`POST cards/search`** takes the filter model.

Behind them the repository has a method per shape (`GetByBoard`, `GetBySprint`, `GetBacklog`,
`GetAssignedTo`, `GetByProject`, `Search`, `SearchAcross`, `Query`).

**Recommendation.** Every one of these is a condition the search engine can already express.
Keep the routes, and build each as a `CardCondition` over the one compiler, so that a new card
field or rule changes one place. Retire `CardQuery` once the basic search posts a filter.

**Done: the rules every listing shares are written once.**

- **One base, one order.** Every listing in `CardRepository` starts from the cards that are
  not archived and shows them in the order they were dragged into, each written once (`Live`,
  `InOrder`). Thirteen copies of the first and nine of the second are gone. What still reads
  the table directly does so on purpose: the archive, the numbering, and the version check.
- **The typeahead matches through the search's own `text:` field.** "Title contains, or the
  ref is" was written out three times: once for each typeahead and once for the search. A
  test now checks, for several terms, that a dropdown finds exactly what a search finds.
- **`GET cards` answers one listing, or refuses.** Which of its six listings a request got
  depended on the order of the checks, so one naming a sprint and a board got the sprint's
  cards with no sign the board was ignored. Naming two is now a 400, `cards.oneScope`. No
  caller in either repository names two.

**Not done, and why:**

- **The listings are not search conditions.** A board's cards, a backlog and an epic's work
  each depend on something the search deliberately does not offer: the board a card is on
  (listed among the search's reasons for not searching a field), and a type's kind or whether
  it can be scheduled. Building them as conditions would need search fields that nobody can
  type, which is more to keep in step, not less. The search's turn comes with the board
  filter box (F7), which is where a listing and a search would meet.
- **`CardQuery` stays.** The plugin data surface takes it, so retiring it is a change to the
  plugin contract, not to core.

#### M5. No concurrency control on edits (high, and visible to users) - done

No entity has a concurrency token, and no endpoint uses `ETag` or `If-Match`. `UpdateAsync`
replaces every field from the request. The card editor also sends back the board, column, lane
and sort order it loaded (M12), so an editor left open while a colleague drags the card saves it
back where it was, and neither person is told.

**Recommendation.** A version on `Card` (PostgreSQL's `xmin` needs no data migration), returned
in `CardDto` and checked on save. A mismatch becomes a 409 the editor can explain (F5). Sending
only the fields that changed removes most collisions before they start.

**Done, as recommended.** An editor left open over a colleague's change can no longer save
it away.

- **The version is the row's `xmin`.** Every PostgreSQL row already has it, so there is no
  column to add and nothing that has to remember to update it: any write moves it on. The
  migration `CardVersion` changes nothing in the database; it records the mapping.
- **`CardDto.Version` and `UpdateCardDto.Version`**, both additive, so the contract moves to
  3.5.0 in both version files. An update that names a version is refused with a 409 and the
  code `cards.changedSinceLoaded` when the card has been written since. One that names none
  saves as before, which keeps every existing caller, a plugin among them, working.
- **Only the editor's save is checked.** It is the one write that replaces every field from
  a copy loaded earlier. A drag, a change of state or a roll-up changes one thing on the
  card as it is now, so checking them would refuse writes that conflict with nothing.
- **Compared and held in one statement.** The check is an update that matches only the
  version given, which takes the row for the rest of the transaction. A second save of the
  same copy waits for the first, then finds the version moved and is refused.
- **The editor sends the version it loaded** and, when its save is refused, keeps the
  edits in the form and says why beside the Save button. Any other failed save is shown
  there too; before, a failed save left the dialog open with nothing said.
- **Tested against PostgreSQL:** a save from a current copy goes through; one from a copy
  older than a colleague's drag is refused and leaves the drag in place; one naming no
  version saves as before; a second save of the same copy is seen by PostgreSQL waiting on
  the first and is then refused; and every kind of write moves the version on. Removing
  the hold fails the waiting test. The web client's change is checked on the dev cluster,
  since every page is behind sign-in (M17).

**Not done: sending only the fields that changed.** That is the card editor's form model
(M11), which would also let the editor say what changed instead of only that something did
(F5).

#### M6. No transactions, and card numbers can collide (medium) - done for cards

- **Nothing opens a transaction.** Every repository method calls `SaveChangesAsync` itself, so
  `CardService.AddAsync` commits up to four times: the card, the scope event, the hook's data,
  the roll-up. A failure between them leaves the earlier steps in place.
- **A card's number is `max + 1`, read before the insert, and no unique index backs it.**
  Requirements have a unique index on project and number; cards do not. Two cards created in one
  project at the same moment can receive the same ref.

**Recommendation.** One transaction per service operation, which M1's step makes easy to place.
Add the unique index on `(ProjectId, Number)` and retry on conflict.

**The card number: done.** The index on project and number is unique, and one repository
method, `AddNumberedAsync`, is now the only way a card gets a number. The retry itself now
lives in `NumberedInsert`, shared with the other numbered things (below).

- **A collision is retried, not reported.** The method reads the project's highest number,
  numbers the cards and saves. If the index refuses the save because another request took a
  number first, it reads again and saves again, up to five times. Only that refusal is retried;
  any other fails at once.
- **Both callers use it.** Creating a card, and import, which numbers its whole file in one
  save. Import reports the numbers the cards were saved with, which can differ from its preview
  if somebody created a card in between.
- **The upgrade separates cards that already share a number**, or the index could not be built
  and the upgrade would stop. The card created first keeps its number, so its ref still opens
  it; each later one takes the next free number in its project. This changes those cards' refs,
  outside the audit trail, and is expected to touch nothing: it needs two cards created in the
  same instant to have happened.
- **Tested against PostgreSQL**, since the in-memory provider enforces no unique index: a stale
  read is retried; four requests at once get four consecutive numbers; a refusal for another
  reason is not retried; and the upgrade renumbers a seeded set of duplicates as described.
  Removing the retry, or the upgrade's renumbering, each fails them.

**The other numbered things: done.** Requirements, test plans, test runs and step sets are
numbered the way cards are.

- **One path for all five.** `NumberedInsert` numbers new rows after the highest their
  project has had, saves, and tries again when the index refuses the save. Each repository's
  `AddNumberedAsync` goes through it, and the repository interfaces no longer offer a way to
  read the highest number or to add a row with a number already chosen.
- **Three more unique indexes**, on test plans, test runs and step sets, in the migration
  `UniqueDocumentNumbers`. Requirements had theirs, and had no retry, so a collision there
  was a 500.
- **The upgrade separates rows that already share a number**, by the same rule as for cards:
  the first keeps its number, later ones take the next free. Expected to touch nothing.
- **Tested against PostgreSQL.** The retry recognizes a taken number by the name of the
  index that refused it, so each of the four is tried against its own index. Four
  requirements created at once get consecutive numbers, and the upgrade renumbers seeded
  duplicates in all three tables. Breaking the name match, or removing the upgrade's
  renumbering, each fails these tests.

**Numbering under a lock: done.** The retry had a limit. Fifty-five cards created at once in
one project failed thirteen with a 500: under that much contention some requests lost five times
in a row, and inside card creation's transaction each loss first waited for the winner to commit.

- **The project's row is held while numbering.** `NumberedInsert` locks the project's row
  (`SELECT ... FOR NO KEY UPDATE`) before it reads the highest number, inside the caller's
  transaction or one of its own. A second request numbering in the same project waits for the
  first to commit, then reads past it. There is no retry and no limit: a hundred cards created
  at once through the API were numbered 1 to 100.
- **`FOR NO KEY UPDATE`, not `FOR UPDATE`.** Inserting any row that refers to the project takes
  a key-share lock on it, which `FOR UPDATE` waits for. An import adds its sprints before its
  cards, so two imports into one project would each wait for the other.
- **The cost.** Creates in one project take turns, each for as long as its transaction runs:
  for a card, its hooks and roll-ups; for an import, the whole file. A change to the project's
  own row waits the same way. Other projects are not affected.
- **The unique indexes stay**, and refuse a duplicate from anything that numbers a row some
  other way.
- **Tested against PostgreSQL.** A request arriving while another holds the project waits
  before it reads, and reads once; 25 cards, and 25 requirements, created at once get
  consecutive numbers; a refused save leaves the project free; and each of the other four kinds
  waits its turn through its own repository. Against the retry, the waiting test and both
  25-at-once tests fail.

**Transactions: done for card operations.** Each write in `CardService` runs as one
transaction (`PlannerTransaction`): the card, the scope event, what a hook returned and every
container that closed or reopened are saved together, or not at all.

- **An operation inside another joins it.** Deleting a card deletes its subtasks through the
  same method, and the whole of that is one transaction.
- **Nothing inside is retried.** The API's connection retries a statement that fails for a
  passing reason, and would retry a whole transaction the same way: the operation's code
  run a second time, over a context still holding what the first run changed. So a failure
  inside is caught, the transaction is abandoned, and the request fails with nothing saved.
  That gives up the automatic retry for card writes in exchange for never saving half of
  one.
- **A number that was taken is still read again.** Inside a transaction a refused insert
  would normally poison everything after it. EF Core undoes just that save, so M6's retry
  works unchanged.
- **Tested through a connection set up as the deployed one is**, since retries change how a
  transaction has to be started and a plain test connection would pass while production
  failed. A store of scope events that cannot save is used to fail an operation part-way:
  the card is not created, the change is not made, and a delete brings back the subtask it
  had already removed. Running with no transaction, or starting it the plain way, each
  fails these tests.
- **And once on the running stack.** `CardWriteTests`, in the integration tests, creates a
  project and two cards, closes one and deletes it, through the API as it is really
  configured and a database the migrations built. It is the one test where the connection
  is not set up by hand. The integration tests are run locally, not by CI.

**Still open under this finding:**

- **Operations that are not card writes.** Completing a sprint and importing a file are each
  one transaction too (M2). The other services mostly save once per operation, and were
  left as they are.

#### M7. The data model has few indexes and fewer foreign keys (medium) - partly done

Most relations are bare id columns with no navigation property, so EF creates neither a
constraint nor an index for them.

- **The model has 14 foreign keys across 30 tables.** `Cards` has one, to its type. Nothing
  stops a card pointing at a sprint, epic, parent or column that no longer exists.
- **`Cards` has one index, on `CardTypeId`.** Every card query filters on `ProjectId`, and most
  on a sprint, epic, parent, column or assignee, and none of those is indexed. Comments by card,
  links by card, sprints by project and scope events by sprint are not indexed either.
- **`AuditEntries` has no index and no retention.** It gains a row for every change to every
  entity, and it is read by entity name and id.

None of this hurts at today's sizes. It is the cheapest finding here to fix, and the first that
will be felt as data grows.

**Recommendation.** One migration adding the indexes the queries already imply: cards by
project, sprint, epic, parent and column; comments and links by card; audit entries by entity.
Add foreign keys where a dangling id would be a bug, starting with a card's project.

**The indexes: done.** One migration, `LookupIndexes`, adds 17, each declared in
`ApplicationDbContext` beside the query it serves:

| Table | Indexed by |
| --- | --- |
| `Cards` | project and number; sprint; epic; program epic; parent; board; column and lane; assignee |
| `CardComments` | card |
| `CardLinks` | source card; target card |
| `Sprints`, `SprintScopeEvents` | project; sprint |
| `Columns`, `Swimlanes` | board |
| `WorkflowStates` | project and card type |
| `AuditEntries` | entity name and id |

- **Checked on PostgreSQL 18.3** with 60,000 cards, 120,000 comments and 300,000 audit rows:
  each of nine repository queries (a project's cards, one card by ref, a sprint's, an epic's, a
  parent's, a board cell, "assigned to me", comment counts, audit entries) is planned as an
  index scan.
- **No retention for the audit trail.** It is indexed now, which removes the cost of reading
  it. How long to keep it is a product question, better answered with F4.

**Foreign keys for a card's references: done.** Eleven, in the migration `CardForeignKeys`.

| Reference | When the named row is removed |
| --- | --- |
| A card's project, board and sprint; a sprint's project; a column's and a lane's board | Refused. These are archived, never removed, so the row is always there |
| A card's column and lane | The card stays and stops naming one |
| A card's epic, parent and program epic | The same, when a project that does not archive removes the card outright |

- **The service decides before the database has to.** A card that names a missing row is
  now refused by the database, so `CardService` asks first. A save that only carries the
  placement along (creating a card, the editor's save) drops what is missing and keeps the
  rest, as an epic that does not fit was already dropped. A request that is itself a
  placement is answered "not found": a move to a column or lane that is gone, or an
  assignment to a sprint that is gone or archived.
- **This is the stale-editor case from M5 and M11, made harmless.** An editor left open while
  a colleague removed its column used to save a column id that named nothing. Now the edit
  is saved and the card has no column.
- **The upgrade clears references that already dangle**, on a card only, and deletes
  nothing. A card, sprint, column or lane whose project or board does not exist cannot be
  repaired that way; the application could not have produced one, and the upgrade stops if
  it finds one.
- **Tested against PostgreSQL**, with a fresh context for each step as each request has:
  removing a column and a lane, removing a card outright, each of eight references refused
  when it names nothing, the editor's save after its column was removed, and the upgrade
  over seeded dangling references. Removing the service's check, or the upgrade's clearing,
  each fails these tests.

**Still open under this finding:**

- **Comments and links to their card.** The service already removes both before it removes
  a card outright, so a cascading key would match the code. Adding it means first deleting
  any comment or link whose card is already gone, and deleting rows in an upgrade is a
  decision to take on its own.
- **A link to its link type.** A custom link type can be removed while links still use it.
  Either the removal is refused while it is in use, which the settings page has to explain,
  or its links go with it.
- **Which project a placement belongs to is not checked.** The controller checks access to
  the card's own project, and the service checks only that the board, column, lane and
  sprint exist, so a card can most likely be saved into another project's sprint or column.
  Read from the code while writing the keys, not tried, and not changed here.

#### M8. A drag rewrites its neighbours (medium) - done

- **`ReorderAsync` loads every card in the project and renumbers them all.** One drag near the
  top of a large backlog rewrites most of the project's rows, and writes an audit row for each.
- **`MoveAsync` sets `UpdatedAt` on every card in the target column**, not only the one moved.
  The search's default order is "most recently updated first", so cards that were merely
  displaced by a drag rise to the top, and `updated:today` finds them.

**Recommendation.** A rank that fits between two neighbours (a fractional or lexical rank), so
that a move writes one row. Whatever the ranking, stop stamping `UpdatedAt` on cards whose
content did not change.

**Done.** A drag writes the card that moved, and nothing else.

- **Ranks with room between them.** `SortOrder` is still a whole number, so its type on the
  wire does not change. Ranks are handed out 65,536 apart, and a dropped card takes the
  number halfway between its two neighbours' (`CardRank`). That works sixteen times in one
  spot. When two neighbours are finally adjacent, the project is ranked afresh once.
- **One order for a project.** The board used to number each cell from zero and the lists
  numbered the whole project, so the two overwrote each other. Now every list is a part of
  the project's one order. A card dropped first or last in a board cell is put directly
  beside the one neighbour it has there, so it does not jump past cards of other lists.
- **Only the moved card is stamped as updated.** `updated:today` no longer finds the cards
  a drag merely passed.
- **A new card goes last in its own project.** The old query took the highest number in a
  column, and for a card with no column that meant every project's unplaced cards at once.
- **The upgrade gives every card its own rank**, in the order each list showed it: by the
  old number, then by id where two shared one, cards with none last (`SpacedCardRanks`). It
  also indexes that order, which finding a card's neighbour reads.
- **Tested** by seeding known ranks, dragging, and checking both the order and that every
  other card still holds the rank and timestamp it was seeded with. The upgrade and both
  kinds of drag are also run on PostgreSQL. Making a drop rank the whole project, or the
  upgrade leave ranks as they were, each fails these tests.

#### M9. The "always AutoMapper" rule is not fully applied, and nothing checks it (low) - done

[CodeStandards](CodeStandards.md) section 2 bans hand-written conversions. About 60
`new ...Dto` sites remain outside profiles, in 25 files. Many are legitimate (a result built from
scratch), but these are conversions:

- `ToDtoAsync` in `SystemController` and `TestRunService`, and `ToStepDto` in `TestPlanService`
  and `TestRunService`;
- inline projections in `CardsController.GetFields`, `ProjectController`,
  `PluginSettingsController`, `PluginAssetsController`, `CardLinkService` and `ResourceService`.

**Recommendation.** Convert them, then add a guard test that fails on a new one. Or narrow the
rule's wording to what is true. A rule the code visibly breaks teaches people to ignore it,
which is the standards document's own argument.

**Done: converted, with a guard.**

- **Eighteen conversions moved into profiles**, in eleven classes: the ones listed above,
  and three more found while sorting the rest (`PluginInstallController`, and the timeline
  item and child project in `ProgramService`). Nine profiles are new and three are extended.
  Where a DTO also carries values from a second query, the profile maps the shape and the
  caller fills the rest, as [CodeStandards](CodeStandards.md) 2.3 describes.
- **`HandWrittenConversionTests` is the guard.** It reads the compiled API for every DTO
  constructed outside a profile, and fails on one that is not on its list. It reads IL, not
  source, so `new()` with the type left out is seen, and so are lambdas and async methods.
  The first run found four constructions a text search had missed.
- **The list names 45 that stay, under eight reasons.** A result assembled from several
  queries has no one source to map from; a request built to call a service is not converted
  from anything; the search filter and the export file are trees built node by node. An
  entry nothing matches any more fails too.
- **Every profile in both assemblies is now validated whole.** The API's own were checked
  one at a time, by whichever test named them.
- **What changed on the wire: nothing.** Two places needed care, and each has a test: a card
  field with no options still sends none (AutoMapper would send an empty list), and a
  secret setting's value is still left out.
- **Not covered.** A conversion to a type that is not a DTO, such as the snapshots handed to
  a plugin. `ResourceService.ToSnapshot` is one, and stays.

#### M10. 79 hand-written registrations, and nothing validates them (low) - done

`Program.cs` registers 79 scoped services line by line. A service that is added and never
registered fails on the first request that needs it, not at startup, and no test builds the
container.

**Recommendation.** A test that builds the service provider with `ValidateOnBuild` and
`ValidateScopes`. Group the registrations into one extension method per area, so that the file
reads as a table of contents.

**Done.**

- **Grouped.** `ServiceRegistration.cs` holds the registrations, one method per area:
  repositories, planning, search, import and export, documents, the reference graph, the
  plugin host and system health. `Program.cs` now reads as four steps: what core registers,
  the plugins, the HTTP side, the pipeline. Each registration moved with its comment.
- **Checked.** `ServiceRegistrationTests` builds the container those methods fill, without
  plugins, with the container's own validation on. MVC creates controllers, so the container
  cannot see what they ask for; the test checks that too, for constructors and for actions
  that take a service through `[FromServices]` (19 do).
- **One order changed.** Requirements and the test documents now register before the plugins
  load, as every other core service already did. A plugin registering one of those interfaces
  would now replace core's. None does.
- **Tried** by removing a registration a service needs, and one only a controller action
  needs. Each fails a test that names the missing type.

### Frontend

#### M11. The card editor writes its form out three times (high) - done

`components/CardEditorDialog.tsx` is 1,365 lines and holds 31 `useState` calls in one component.
The card's fields appear in three hand-written lists:

1. **A reset effect** with 25 setters, copying the card into state.
2. **A dirty check** with 17 comparisons, deciding whether closing loses work.
3. **The save body**, mapping state back to a request.

A new field must be added to all three and to the markup. Leaving it out of the dirty check
means edits are discarded on close with no warning, and nothing would catch that.

Two further problems come from the same shape:

- **The effect runs only when the card's id changes**, so a card refetched while the dialog is
  open does not refresh the form.
- **The save sends the board, column, lane and sort order as loaded**, which is what makes M5
  bite.

**Recommendation.** One form model with three pure functions beside it, each next to its own
test, as `searchQuery.ts` is: card to form, form to request, and "is it dirty" as the comparison
of the form with card-to-form. The component then holds one piece of state, and a new field is
one line in each function, with a test that a field in the form is also in the other two.

**Done, as recommended.**

- **`cardForm.ts` is the form.** `cardToForm`, `formIsDirty` and `formToRequest` are the whole
  of how a card and its form relate, each a pure function with tests beside it. The reset,
  the dirty check and the save body that were written out by hand in the component are gone.
- **The guard is the one asked for.** A test changes each field of the form in turn and
  checks both that the form counts as unsaved and that the save carries it, and another checks
  that the test knows every field the form has. A field added to the form and forgotten in
  either function fails, by name. Its first run caught that a task never keeps a color.
- **One form, and the copy it was filled from.** The component holds the 17 fields as one
  piece of state, beside the card they were filled from; its JSX is unchanged. Its state
  hooks went from 31 to 18, the rest being what the dialog shows (a menu, a confirmation).
- **A card read again now refreshes the form**, which it did not: the form followed only a
  change of card. When the form holds no unsaved edits it follows the newer copy. When it
  does, the edits are kept and the save is checked against the copy they were made on, so a
  change made meanwhile is refused with M5's message rather than undone.
- **After a save, the form is filled from what was saved.** An editor that stays open, on
  the card page or in the poker room, can then save again: its next save is checked against
  the copy it has just written, not the one it first loaded.
- **Checked by** the 23 tests of the form, the typecheck, lint, the 495 web tests and the
  build. The dialog itself is checked on the dev cluster (M17).

**Not done: sending only the fields that changed.** The save still sends every field, which
the server's update replaces. M5 makes that safe, since a save over a newer card is refused.
Sending a patch instead would need a patch endpoint, and would let the editor keep the
reader's edits on fields nobody else touched (F5).

#### M12. Derived state is synchronized in effects (medium) - done

ESLint reports 46 warnings in 26 files. 26 of them are `react-hooks/set-state-in-effect`: state
copied from props or query results inside an effect, the pattern behind M11's stale form. The
rest are refs read during render (6), components and helpers exported from one file (7), and
dependency lists (4).

**Recommendation.** Clear them file by file. Most become a value computed during render, or
state reset by a `key`. Then make lint part of CI (M15), so that the count stays at zero.

**Done.** ESLint reports nothing, and `npm run lint` now fails on a single warning, locally
and on CI.

- **State that follows a prop is adjusted while rendering.** Each of the 26 effects copied a
  prop or a query result into state after the component had already been drawn with the
  old one. They now use React's documented pattern for that, through one small hook,
  `useAdjustOnChange`, which runs the same code on the same changes before anything is
  drawn. Writing to storage and registering the service worker stay in effects, since
  they reach outside the component. Two that only ever ran once, guarded by state, are now
  plain checks in the render.
- **The hook's one hazard is stated and tested.** A dependency rebuilt on every render
  would adjust without end. Every one of the 26 was checked to be a prop, a primitive, a
  query result or a memoized value; a test shows that React stops a rebuilt one with an
  error rather than hanging.
- **The rest:** helpers moved out of the files that export a component (priorities, an
  epic's dates, a sprint's status chip); the quick search's popup anchors on its element in
  state rather than reading a ref while rendering; the requirement page listens for an
  unload only while it has unsaved edits; a diagram's element id is React's own rather
  than a random number drawn while rendering; four dependency lists are memoized on what
  they read.
- **Checked by** the typecheck, the 472 web tests and the build. The pages themselves are
  checked on the dev cluster (M17).

#### M13. Pages that are one large component (low)

| File | Lines | `useState` |
| --- | ---: | ---: |
| `components/CardEditorDialog.tsx` | 1,365 | 31 |
| `pages/BoardPage.tsx` | 1,204 | 15 |
| `pages/ProjectSettingsPage.tsx` | 963 | 19 |
| `pages/TestPlansPage.tsx` | 677 | 13 |
| `pages/ProjectDetailPage.tsx` | 650 | 13 |
| `pages/RequirementsPage.tsx` | 624 | 12 |

Size alone is not the finding. These are where the next accidental coupling will land, and
almost none of it is under test (M17). Split them when they are next changed for a feature, not
as a project of its own. [DataView](DataView.md) already plans to replace four browse pages'
filter, sort and table code with one component.

#### M14. Twelve call sites load every card in a project (low now)

`useGetProjectCardsQuery` is used in 12 places. The board and planning pages fetch all of a
project's cards and filter in the browser, which [AdvancedSearch](AdvancedSearch.md) also notes.
Fine at hundreds of cards, slow at tens of thousands. The search engine and its filter box
(F7) are the way out.

### Build, tests and process

#### M15. Nothing runs on a pull request (high) - done for core

Neither repository has a CI workflow. The pull request that merged the advanced search ran zero
checks. Every guard in the codebase (the authorization sweep, the catalog checks, the plugin
boundary test, the contract check) runs only when somebody remembers to run it.

**Recommendation.** One workflow per repository:

- build with warnings as errors (M16);
- the server tests, with a PostgreSQL service so that the gated search cases run too;
- the web client's typecheck, tests, lint and production build;
- the plugin contract check in the plugins repository.

**Core: done.** `.github/workflows/ci.yml` runs on every pull request and on `dev`:

- **Server.** Build, then `dotnet test`, with a PostgreSQL service, so the 125 search cases
  that skip on a developer's machine run here: 1,361 tests, with 9 skipped for want of a plugin
  feed.
- **Web client.** Install, typecheck, tests, lint, production build. Lint refuses any warning
  since M12 cleared the 46 there were.
- **Rehearsed before it was pushed.** Both jobs were run in Linux containers from a clean copy
  of the branch, with no sibling repositories, and passed.

A second workflow, `advisories.yml`, checks the NuGet packages for known advisories every
Monday (M16 says why that is not part of the pull request check).

**The plugins repository: open, and it needs a decision.** It restores the SDK, for NuGet and
for npm, from the registry the chart deploys (`artifacts.planner.local`), which a GitHub-hosted
runner cannot reach. Its CI needs one of:

1. a self-hosted runner on the network that has the registry;
2. the SDK packages published somewhere a hosted runner can read, such as GitHub Packages;
3. a job that checks out core at the matching version and packs the SDK into a local feed
   first, which needs a token that can read the core repository.

#### M16. The SDK is not pinned, and 15 warnings remain (low) - done

- **There is no `global.json`.** On a machine with a newer preview SDK installed, `dotnet test`
  does not run the suite, and the test executable has to be run directly. A pinned SDK makes
  local and CI builds agree.
- **A full rebuild reports about 15 distinct warnings:** 10 unused usings (`IDE0005`), a
  moderate-severity advisory on `MessagePack` 2.5.302 (`NU1902`), and two xUnit analyzer notes.

`Directory.Build.props` explains why warnings were not made errors when there were hundreds.
There are now few enough to fix in one sitting.

**Recommendation.** Fix the 15, update or replace `MessagePack`, then set
`TreatWarningsAsErrors` in CI.

**The pin: done.** `global.json` pins the .NET 10 SDK, any feature band, and names the test
runner.

- **The runner setting was the real fault.** `dotnet.config` asked for
  `Microsoft.Testing.Platform`, but only preview SDKs read that file. The released SDK reads the
  setting from `global.json`, so `dotnet test` fell back to a mode these projects do not
  support, on the .NET 10 SDK as well as on the preview of 11. With the setting moved,
  `dotnet test --project AgilePlanner.Tests` runs the suite.
- **Any 10.0 feature band, not one exact version.** The API's image is built from the floating
  `sdk:10.0` tag, and an exact pin would break that build each time the tag moved.
- **`dotnet.config` is now unused** and should be deleted. It is still in the tree.

**The unused usings: done.** All ten removed: eight in the API, two in the tests.

**The xUnit notes: done.** Both were in the search tests: a save without the test's cancellation
token, and an `Assert.Empty` over a filter where `Assert.DoesNotContain` says what is meant.

**The advisories were three, not one.** The count above came from building the test project.
Building the whole solution, and two advisories published since, gives:

| Package | Severity | Reached |
| --- | --- | --- |
| `Aspire.Dashboard.Sdk` 13.4.6 | Critical | The AppHost, and the test projects through it |
| `Aspire.Hosting`, `Aspire.Hosting.AppHost` 13.4.6 | High | The AppHost, the test projects, and the API |
| `MessagePack` 2.5.302 | Moderate | The same, through `Aspire.Hosting` |

**The API's share: done.** The API referenced `Aspire.Hosting.Keycloak`, a package for the
AppHost that orchestrates a development stack. Nothing in the API used it; it had been there
since the first commit. It brought `Aspire.Hosting`, `MessagePack`, gRPC, a Kubernetes client
and more into the deployed image.

- **Removed.** The published API goes from 85 assemblies and 38 MB to 54 and 17 MB, and has no
  package with a known advisory.
- **A plugin defers `Microsoft.*` and `System.*` assemblies to the host.** Five of the 31
  assemblies that no longer ship have those prefixes (`Microsoft.Extensions.AI.Abstractions`,
  `Microsoft.NET.StringTools`, `Microsoft.VisualStudio.Threading`,
  `Microsoft.VisualStudio.Validation`, `System.IO.Hashing`). No first-party plugin uses them. A
  third-party plugin that did was relying on an accident.

**The AppHost's share: done.** The hosting packages (`Aspire.Hosting.AppHost`, `.Keycloak`,
`.PostgreSQL`, `.Redis` and `.Testing`) move from 13.4.6 to 13.6.5, the release that fixes all
three advisories. `MessagePack` arrives through them at 2.5.307. No project in the solution has
a package with a known advisory.

- **The client integrations stay at 13.4.6.** They carry no advisory, and 13.6.5 of the
  database one requires EF Core 10.0.14, which the plugins repository must match exactly. That
  is a dependency release across both repositories, not a warning fix.
  [CodeStandards](CodeStandards.md) 3.1 now lists the two as separate families and says why.
- **That table was stale**, an instance of M18: it gave EF Core as 10.0.9 and OpenTelemetry as
  1.16.0 while the projects reference 10.0.13 and 1.17.0. Corrected in the same change.
- **13.6.5 adds a warning of its own**, `ASPIRE010`: the AppHost takes its orchestrator and
  dashboard from NuGet packages, not from an installed Aspire CLI. That is deliberate, so that
  building and testing need only the SDK and a container runtime. The AppHost project now says
  so and suppresses the warning.
- **Checked by running the stack.** The integration tests start everything through the upgraded
  AppHost, sign in and call the API: 6 of 6 pass.

**Warnings as errors on CI: done.** `Directory.Build.props` promotes every warning to an error
when `CI` is set, which GitHub Actions does. On a developer's machine they stay warnings, so a
half-finished change still builds.

- **Both kinds of warning.** The compiler's and the analyzers' are promoted by one property, and
  those a build target raises (a package's own, as `ASPIRE010` is) by another. Both are set.
- **Advisories stay warnings, even there.** One can be published at any time, against a package
  nobody touched, which is how these three arrived. Failing an unrelated pull request for it
  teaches people to ignore the check, so the weekly workflow fails on them instead.
- **Each case was tried:** a clean tree passes; an unused using fails on CI and only warns
  without it; the Aspire warning fails on CI when unsuppressed; packages with advisories still
  build.

#### M17. The user interface is tested by hand, on the cluster (medium) - done locally

The web client has 470 tests in 45 files. 43 of the files test pure logic and 2 test
components. Nothing drives a page. Every page is behind sign-in, so a change to one is verified
by deploying it to the dev cluster and looking, which is slow and leaves nothing behind.

**Recommendation.** A small end-to-end suite (Playwright) against the Aspire stack, signing in
as a seeded test user. Five flows would cover most of the risk: create a card, drag it on the
board, edit and save it, run a search in both modes, and export. It also gives agents and
reviewers a way to check a page without the cluster.

**Done, on this machine; not yet on CI.**

- **Playwright for .NET, in `AgilePlanner.IntegrationTests`.** The browser tests share the
  fixture that already starts the whole stack through the AppHost, so one run brings up
  Keycloak, PostgreSQL, the API and the web container once for both kinds of test. Using the
  .NET package rather than the npm one also kept the suite clear of M21's npm problem.
- **They sign in as a person does**, through the app's own form, as the seeded `admin`.
- **Eight tests:** signing in; a card added in a column; a card dragged to another column,
  checked on the page and in the API; an edit saved; a save over a colleague's change refused
  with M5's message, the edits kept and the colleague's change intact; the basic search; the
  advanced search typed as text; and a search exported, with the downloaded file read back.
  Each makes its own project through the API, so no test depends on another's leftovers.
- **Widened to every part of the app** in a second pass: about a hundred browser tests, a
  class per area (planning, sprints, epics, the board's columns and lanes, a card's own page,
  requirements, test plans and runs, the timeline, reports, the archive, project and system
  settings, the profile, programs), a smoke test that opens every page, and tests that sign in
  as the seeded ordinary accounts to check what members, observers and outsiders may do. Every
  browser test also fails on an uncaught page error or a server error from the API. With
  `AGP_TEST_STACK=running` they use a stack already started by hand, so a run takes seconds.
  They found a search bug (a ref matched every card of its number), project pages that loaded
  for good when the project could not be opened, an untranslated message, and a dozen controls
  with no name or no state for a screen reader; each is fixed in its own commit.
- **A failing test leaves a screenshot and a Playwright trace**, which replays every step with
  the page and its network requests. The first failure was read that way.
- **Two things the stack needed.** The testing builder randomizes ports, but the web container
  is told Keycloak's address as a fixed `https://localhost:8080`, so the fixture keeps the
  declared ports. And each board cell is now a named group (its column, and its lane when
  there are lanes), which is how the tests find a cell and how a screen reader announces it.
- **It found a bug on its first runs.** The rate limiter keyed a signed-in user by the
  token's `sub` claim, which the API's token handler renames by default, so every signed-in
  request was counted by address: everyone behind one proxy shared 60 requests a minute.
  Fixed in its own commit, with a test through a real token.
- **How to run them** is in the README, under Testing.

**Not on CI yet.** The AppHost builds the Gitea, Wiki.js and Jenkins images from the plugins
repository beside this one, which a hosted runner does not have. That is M15's open
decision for the plugins repository; once a runner can reach it, the integration project
can run there as it does here.

#### M18. Specs drift as they multiply (low) - done

There are 40 specs. Some already disagree with the code or with themselves:

- [PluginSdk](PluginSdk.md) lists `ICardFieldContributor` and `ICardLifecycleHook` as
  implemented by "none yet", though Triage implements both, and it omits planning poker.
- [PluginDataAccess](PluginDataAccess.md) carries "Implemented" and, two lines later, "DRAFT -
  for review. No code changes yet." Seven other specs also carry two status lines.

**Recommendation.** A guard test: every spec has exactly one status line, with a status the
index defines, and the index lists every spec. Fix the stale tables it cannot see by hand.

**Done.** `SpecIndexTests` holds three rules: a spec has one status line, directly under its
title; its status is one the index defines; and the index lists every spec once, with the
status the spec gives itself.

- **Nine specs were brought into line.** Eight carried a second status line. Where it added
  something ("all five phases, August 2026") it was folded into the first; where it was
  false ("DRAFT - no code changes yet", on a spec marked Implemented) it was removed.
  The ninth, [Internationalization](Internationalization.md), had only the old form, and
  the index listed it as Design although its mechanism shipped. It is Implemented in both
  places now.
- **[PluginSdk](PluginSdk.md)'s table was corrected by hand:** Triage implements the two
  card interfaces, and planning poker is a plugin.
- **The test checks form, not truth.** A spec that still says Design after its work landed
  passes. Keeping that right stays with whoever ships the work.
- **Tried** on copies: a second status line, a status the index does not define, and a spec
  missing from the index each fail a test that names the spec.

#### M21. The web client has 29 npm advisories (medium, found while doing M16) - blocked

The review counted NuGet advisories and did not run `npm audit`. It reports 29: 1 critical, 5
high, 15 moderate and 8 low.

- **The critical one is `dompurify`**, the sanitizer `mermaid` uses when it draws a diagram
  from text a user wrote. The advisories concern modes mermaid is not known to use, so this is
  most likely not reachable, but it is the one runtime dependency on the list that handles
  untrusted input.
- **Most of the rest are build and test tools**: `vite`, `vitest`, `brace-expansion`,
  `fast-uri`, and `workbox-build` through `vite-plugin-pwa`.
- **About half have a fix inside the version ranges already declared.** `npm audit fix` and
  `npm update` both crash on this workspace with npm 10.9 before changing anything, so none of
  it could be applied in passing.

**Recommendation.** Rebuild the lockfile from scratch, as [CodeStandards](CodeStandards.md) 3.4
describes for a major change, then run the typecheck, tests, lint and build that CI now runs.
Take `vite-plugin-pwa`'s major version separately. Then add `npm audit` to the weekly
advisories workflow, which leaves it out today because it would be red from its first run.

**Tried, and blocked on npm itself.** The rebuild was attempted: `node_modules` and the
lockfile removed, then a plain `npm install`. It fails the same way `npm audit fix` and
`npm update` do, with "Cannot read properties of null (reading 'edgesOut')", inside npm's own
resolution of peer dependencies. That is a bug in npm 10.9.0, the version Node 22.12 ships.
So the standards' instruction for a major change cannot be followed on this machine at all,
not only for advisories. The committed lockfile was restored and `npm ci` from it works.

- **What 29 becomes once the rebuild runs:** twelve have a fix inside the declared ranges,
  the critical `dompurify` among them. npm's other suggested fixes are downgrades to old
  majors, and are not fixes.
- **Needs a decision:** a newer npm for the rebuild (npm 11, or a Node 22 release that bundles
  a fixed npm), on this machine and on CI, which installs whatever Node 22 brings.
- **Also found:** the lockfile records the SDK workspace package as 3.0.1 while its
  `package.json` says 3.5.0. `npm ci` ignores the difference; a rebuild corrects it.

### Plugins

#### M19. The Jenkins stage log passes Jenkins's response through, untested (medium)

`PipelineRunsController.StageLog` returns the body of
`{job}/{n}/execution/node/{stageId}/wfapi/log` as `text`, without reading it, and no test
covers the call or the shape of the payload. F1 explains why that most likely produces the one
line seen today, and what to build instead.

#### M20. Triage's limits are constants (low)

`TriageDeadlineHook` hard-codes the bug type as `1`, so a custom bug-like type gets no deadline,
and the triage window as two business days. Its own comment records that a hook cannot read the
values its contributor stored, so the deadline cannot depend on severity. F2 and F3 cover both.

---

## Part 3. Features and improvements

### F1. Jenkins: show the build log, not one line (requested)

**What happens today.** Clicking a stage calls
`{job}/{n}/execution/node/{stageId}/wfapi/log` with the stage's id and shows the response in a
panel 320 pixels high.

**Why it is most likely one line.** In Jenkins's Workflow API a log belongs to a step, not to a
stage. A stage's own node carries little or no output: its output is spread across the steps
inside it, which `.../node/{stageId}/wfapi/describe` lists as `stageFlowNodes`, each with its
own log link. The log response is also a JSON envelope (`text`, `hasMore`, `length`,
`consoleUrl`) whose text is an HTML fragment capped in length, and the plugin shows the body
without reading the envelope. Confirm both against the running Jenkins before building;
[PipelineEditor](PipelineEditor.md) assumed a per-stage log link and left "how much log?" as
an open question.

**Proposed.**

1. **Steps inside a stage.** Ask for the stage's steps, then each step's log. Return them as a
   list (name, status, duration, text, truncated), read from the envelope on the server.
2. **The whole console.** A "Console" view for the run, from
   `{job}/{n}/logText/progressiveText?start=N`. Jenkins returns plain text from an offset, with
   headers saying how far it got and whether more is coming, so the page can follow a live
   build by polling with the last offset. No push channel is needed, which fits
   [SSE](SSE.md)'s conclusion.
3. **Bounded.** Cap what one request returns (the last few hundred kilobytes), say so when it
   was cut, and link to the full log in Jenkins.
4. **Readable.** Steps collapsed, with the failed one open. ANSI colors rendered. Follow the
   tail while the build runs. Wrap toggle, copy, and find within the log. A taller panel, or
   one that can be expanded.
5. **Tested.** Fixture payloads recorded from Jenkins for a stage's description and a step's
   log, so that the shape is no longer assumed (M19).

Every read keeps forwarding the caller's own token, as today, so nobody sees a log here that
Jenkins would refuse them.

### F2. Triage: a notes field people can write in, and more (requested)

**What happens today.** The card editor renders every plugin text field as a one-line input,
200 pixels wide at minimum, in a row that wraps. Triage's notes field shares a row with three
dropdowns, and its placeholder alone ("Steps to reproduce, affected customers, why this
priority") is longer than the field.

**Proposed.**

1. **A multi-line field type.** `CardFieldDefinition.Type` gains `"multiline"`. The editor
   renders it full width with several rows, growing with its content, optionally with the same
   write and preview tabs as the description. Triage's notes use it. Search treats it as text.
   This is an SDK addition (F3).
2. **Fields laid out on purpose.** Short fields in a row, long ones on their own line, in the
   order declared.
3. **A deadline that follows severity.** Critical in one business day, low in five, set from
   plugin settings instead of constants. Needs F3's "a hook can read its own values" and M1's
   hook on every write path, so that the deadline moves when the severity changes.
4. **Bug-like custom types count as bugs.** Choose the types in plugin settings (M20).
5. **A triage queue.** With the advanced search this is a saved search (F7):
   `type:bug triage.outcome:pending sort:triage.dueBy`. Add an overdue marker for
   `triage.dueBy` in results.
6. **Severity as a scale.** Triage sets `OptionOrder = HighestFirst` on severity once it builds
   against SDK 3.4.0, which makes `triage.severity:>=high` work again.

### F3. SDK additions that plugins are waiting on

Each is additive, so the contract's minor version moves.

| Addition | Unlocks |
| --- | --- |
| More card field types: `multiline`, `checkbox`, `user`, `url`, and a multi-select | F2, and richer plugins without a frontend bundle |
| A field's width or grouping hint | F2's layout |
| The hook's own stored values in `CardSnapshot` | F2's severity-driven deadline. Today a hook cannot read what its own contributor stored |
| `Updated` raised on every write path (M1) | Any plugin that reacts to state, assignee or sprint changes |
| A small cache service owned by the host | S1, without statics in plugins |

### F4. Card history

The audit trail already records every change to every card, with before and after values, who
made it, and whether a plugin did. Nothing shows it: the only reader asks who deleted a card.

**Proposed.** A History tab in the card editor: "Alice moved this from In progress to Closed,
2 hours ago". Needs the index from M7. It is also the data that
[AdvancedSearch](AdvancedSearch.md) phase 6 (`changed:state`, `was:assignee:me`) would search.

### F5. Edit conflicts the editor can explain

M5 as a feature. When a save meets a newer version, say what changed and who changed it (F4 has
the data), and offer to keep the reader's edits on the fields nobody else touched. Smaller
first step: reload the form when the open card changes underneath it (M11).

M5 is built, so the refusal exists and says to reopen the card. What remains here is making
it say what changed, and keeping the reader's edits that do not collide.

### F6. Notifications

Nothing in the product tells a person that something needs them: no code mentions
notifications at all. Assigned to me, mentioned in a comment, and a watched card changing are
the usual three.

**Proposed.** In-app first: a bell with a list. M1's "card changed" step is the one place that
would raise them, which is a second reason to build it. Email and subscriptions to saved
searches (the search spec's phase 6) follow from the same events.

### F7. Search: finish what is specified, then build on it

In [AdvancedSearch](AdvancedSearch.md)'s order:

1. **Free text over descriptions and comments** (phase 4).
2. **Saved searches**, personal and shared (phase 5). Triage's queue (F2) and most team
   dashboards are one of these.
3. **The board and planning filter box** (phase 6), which also retires M14.

And one addition the spec does not have:

4. **Bulk actions on results.** Select rows, then set state, assignee, sprint or a tag. Export
   already takes "every match"; this is the same idea for edits.

### F8. Pages that notice they are stale

A board left open shows what it loaded. [SSE](SSE.md) now designs live updates for an open
board. Its fallback, for when the stream is not live, is the cheap version: refetch the board,
sprint and backlog queries when the tab regains focus, which RTK Query supports by option. With
F5 the remaining window stops being dangerous.

### F9. Already designed, not built

For one view of the backlog. Each has a spec with the design done.

| Spec | What it would add |
| --- | --- |
| [DataView](DataView.md) | One filter, sort and table component for the four browse pages (also M13) |
| [Accessibility](Accessibility.md) | Color vision, contrast, keyboard and screen-reader support. Six phases, none started |
| [MobileLayout](MobileLayout.md) | A layout that works on a phone. Seven phases, none started |
| [InstalledPluginsLayout](InstalledPluginsLayout.md) | A clearer installed-plugins screen |
| [LivePluginLoading](LivePluginLoading.md) part 2 | Restarting to apply plugins without anybody running a command |
| [FederatedIdentity](FederatedIdentity.md) part 2 | OpenLDAP |
| [AdvancedSearch](AdvancedSearch.md) phases 4 to 6 | F7 |

---

## Suggested order

Small means a day or less, medium a few days, large a week or more.

| # | Work | Size | Why now |
| ---: | --- | --- | --- |
| 1 | CI on both repositories, a pinned SDK, the 15 warnings (M15, M16) | Small | Everything after this is checked for free. **Done for core;** the plugins repository's CI waits on a decision (M15) |
| 2 | Indexes and the card number constraint (M7, M6) | Small | One migration; removes a correctness bug and the first scaling limit. **Done** |
| 3 | Jenkins logs (F1, M19) | Medium | Requested, and self-contained in one plugin |
| 4 | Multi-line fields and Triage's notes (F2 items 1 and 2, F3) | Small | Requested. One SDK member, one editor branch |
| 5 | The "card changed" step, with transactions and the hook decision (M1, M2, M3, M6) | Large | Removes the largest source of drift, and F4 and F6 build on it |
| 6 | The card editor's form model, and a version check on save (M11, M5, F5) | Medium | Stops silent overwrites, the worst thing a user can hit today |
| 7 | The Wiki.js token and `PluginGate` (S1, S3) | Small | The two real findings from Part 1 |
| 8 | Card history (F4) | Medium | The data is already there |
| 9 | An end-to-end suite (M17) | Medium | Makes pages checkable without the cluster. **Done locally**; CI waits on the plugins repository (M15) |
| 10 | Saved searches, then notifications (F7, F6) | Large | The next features people will ask for |

The lint cleanup (M12), the shared base for card listings (M4), the AutoMapper sweep (M9),
registration validation (M10), the spec guard (M18) and ranking (M8) are done.

## Decisions needed

1. ~~Should `Updated` fire on every card write path (M1)?~~ Yes, decided 2026-11-14, and built.
2. ~~Finish the AutoMapper rule or narrow it (M9)?~~ Finished, 2026-11-14.
3. ~~Which comes first after the two requested items: the "card changed" step (5), or the
   editor and its conflict check (6)?~~ The step is built (M1).
4. **Should an import tell plugins and roll up containers** (M2)? It does neither today. It
   would need a way for a hook to see that the card arrived with its data already set.
