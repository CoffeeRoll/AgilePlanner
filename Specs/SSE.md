# Server-sent events

> **Status:** Design - Not built. Reverses the earlier rejection: three features now want live updates.

## Summary

Pages that show shared, changing state learn about changes from the server instead of asking on a
timer. One stream per open project tab carries short notices ("card 42 changed", "poker session 7
changed"); the page then reloads what it shows through the endpoints it already uses.

Three features use it:

- **The board** updates when someone else moves or edits a card, with an option to turn that off.
- **Planning poker** stops polling every 3 and 5 seconds.
- **Pipelines** stop polling between builds, and the list stops polling altogether, once Jenkins
  tells AgilePlanner when a build starts and finishes. Stage progress inside a running build is
  still polled: Jenkins says nothing at stage boundaries.

This document first evaluated server-sent events and recommended against them, for one consumer
(pipeline status). It named the conditions that would change the answer, and the first one is now
met: "A second and third live consumer appear - notifications, a board that updates as other people
move cards, presence." The history of that decision is at the end.

## Where the app polls today

| Page | Polls | While | File |
| --- | --- | --- | --- |
| Planning poker room | every 3s | the room is open | `planningpoker/web/src/PokerPage.tsx` |
| Planning poker lobby | every 5s | the lobby is open | same |
| Pipeline run view | every 3s, or 15s when nothing is running | the view is open and focused | `jenkins/web/src/PipelineRunView.tsx` |
| Pipelines list | every 6s | any pipeline is building | `jenkins/web/src/PipelinesPage.tsx` |

Core pages do not poll, and do not reload when the tab regains focus. A board left open shows what
it loaded until the reader navigates ([CodebaseReview](CodebaseReview.md), S4 and F8).

A poker room with six people open for an hour is about 7,200 requests, nearly all of them answered
with what the browser already has.

## The rules

### 1. A notice says what changed, never what it changed to

An event names a thing: its kind, its id, its project and what happened to it. It carries no
titles, no values and no votes. The page reacts by reloading through the endpoint it already uses,
with the reader's own token.

This is what keeps authorization where it is today:

- **Every read is still checked per request.** Nothing reaches a reader through the stream that they
  could not already read.
- **Poker votes stay masked**, because the masking happens in the session endpoint, and that is
  where the page reads them from.
- **Jenkins is still read with the reader's token.** "A user who cannot see a job in Jenkins must
  not see its stages here" ([PipelineEditor](PipelineEditor.md), "Identity"). A notice tells the
  page to ask; the asking is unchanged.

Events that carried the data would need every message authorized per reader, and per field (votes,
Jenkins stages). That is where push designs usually leak, and notices avoid the question.

### 2. One stream per tab, for the project being viewed

Not a stream per feature, and not one for everything the user can see.

- A browser opens at most six HTTP/1.1 connections to one host, shared by all its tabs. A stream
  holds one for as long as it is open. Three features with a stream each would starve the page's
  own requests after two tabs.
- A project is the unit of access. Checking it once, when the stream opens, covers every event the
  stream will carry.

### 3. Missing an event loses nothing

There is no replay. When a stream opens, or opens again after a drop, the page reloads what it
shows, once. Whatever happened while it was disconnected is in that reload. This is simpler than
resuming from a last-seen id, needs no buffer on the server, and is right in every case, including
a server that restarted in between.

### 4. Polling stays, and it is exercised

Some proxy somewhere will buffer the stream, and the reader will not know. When the stream is not
live (it failed to open, or no heartbeat arrived), every feature does what it does today: poker and
pipelines poll at their current rates, and the board reloads when the tab regains focus. Tests run
both paths.

## Server

### The endpoint

`GET /api/v1/projects/{id}/events`, answered with `text/event-stream`.

- **Authentication is the usual bearer header.** The browser opens the stream with `fetch`, not
  `EventSource`, because `EventSource` cannot send headers (see "Considered and rejected").
- **The reader must be able to read the project**, checked as any project read is.
- **Built on .NET 10's own support** (`TypedResults.ServerSentEvents` over an
  `IAsyncEnumerable`), so no new package.

Three kinds of message:

```text
event: change
data: {"kind":"card","id":42,"action":"updated","origin":"3f9c..."}

event: resync
data: {}

: heartbeat
```

- `change` names one thing that changed. `kind` is `card`, `sprint` or `plugin`; a plugin's notice
  also carries `plugin` and `topic` (below). `origin` is the tab that caused it, when a tab did.
- `resync` tells the page to reload everything it shows: the server dropped notices for this stream
  (below).
- A heartbeat comment every 20 seconds, so an idle stream is told apart from a dead one, and so no
  proxy closes it for being quiet. The shortest idle limit on the way is nginx's 60 seconds.

### Where notices come from

**Core changes.** `EntityLifecycle` already raises an event for every card created, changed or
deleted, and for sprint transitions, with the kind, id and project. The live hub listens there,
as core code rather than as a plugin hook.

**Only after the change is committed.** Card changes raise their lifecycle events inside the
database transaction (`CardChanges`, run inside `PlannerTransaction`). A notice sent at that moment
reaches a page that reloads and reads the old data. So notices raised during a request are held in
a per-request buffer and sent when the request ends successfully; a request that fails sends
nothing. A change made outside any request is sent once it is saved.

**One notice per thing per request.** An import of 200 cards sends 200 notices, which the page
gathers (below). Within a request, repeated notices for the same thing are sent once.

**Plugins.** A new host service in the SDK, implemented by core like `IChangeOrigin` and
`IProjectAccess`:

```csharp
public interface ILiveNotices
{
    /// Tells pages open on the project that something of this plugin's changed.
    void Changed(long projectId, string topic, string? id = null);
}
```

- The host stamps the plugin's own key on the notice, so one plugin cannot send another's.
- A plugin disabled in the project sends nothing (`IPluginGate`, as for lifecycle hooks).
- The same after-commit buffer applies.
- An addition to the contract: the minor version goes up in both version files
  ([DtoContractPackaging](DtoContractPackaging.md)).

### Who stays connected

- **When the reader's access token expires, the stream ends.** The server reads the token's expiry
  when the stream opens and closes it then. The page reconnects at once with a fresh token, which
  checks project access again. Keycloak's default token life is five minutes, and this repository
  does not change it, so access removed while a stream is open lasts at most that long.
- **Sooner when it is known.** Removing a member from a project closes that member's streams for it
  straight away.
- **At most 10 streams per user**, so a misbehaving client cannot hold unlimited connections.
- **Streams end when the API begins to stop.** A held request delays a graceful shutdown until the
  host's 30-second timeout, and plugin installs restart the API. On `ApplicationStopping`, every
  stream is closed and the pages reconnect to the new process.

### The hub

A singleton holding, per project, the open streams. Each stream has a bounded queue (256 notices).
A reader too slow to keep up has its queue emptied and gets one `resync` instead, so a slow
connection cannot grow server memory.

There is no backplane. The API runs as one replica ([Deployments](Deployments.md), "One node, one
replica"), so every stream and every change are in the same process. **If a second replica ever
returns, this needs one** (Redis or PostgreSQL `LISTEN/NOTIFY`), and that belongs on the list in
Deployments.md's "If this changes".

## The proxies in front

Every hop has to pass the stream through as it is written. From the browser in:

| Hop | Today | Needed |
| --- | --- | --- |
| Caddy (Compose installs) | Flushes `text/event-stream` responses at once by default | Nothing |
| Traefik (the chart's ingress) | Does not buffer unless a buffering middleware is added | Nothing; do not add one on this path |
| Cloudflare tunnel | Streams `text/event-stream`; closes connections idle for about 100 seconds | Nothing; the heartbeat covers it. The stream must not be compressed |
| The web container's nginx (`/api/`) | Buffers responses, and talks HTTP/1.0 to the API, which cannot stream a chunked reply | A location for the events path: `proxy_http_version 1.1`, `proxy_buffering off` |
| The API | No response compression | Keep the events path out of any compression added later |

The nginx change lives in `docker/40-render-config.sh` beside the `/api/` block it copies, with the
same cookie stripping and upstream variable. The API also sends `X-Accel-Buffering: no` on the
stream, which nginx honors per response, as a second guard.

**Checked through the real chain, not assumed.** A test against the local stack opens the stream
through the web container and fails if the first heartbeat does not arrive in time. A buffering
proxy shows up there as a stream that says nothing.

## Browser

### The connection

One `LiveNotices` provider, mounted by the project layout, so it opens when a project page opens
and closes when the reader leaves the project.

- **Transport:** `fetch` with the `Authorization` header from `getAccessToken()` (so it works with
  either outcome of [TokenStorage](TokenStorage.md)), reading the body as a stream. The event-stream
  format is a few lines of parsing; no new package.
- **Reconnect** after a drop, waiting 1, 2, 5, 10, then 30 seconds between tries, with jitter. After
  the token-expiry close, at once.
- **On every open**, the page reloads what it shows (rule 3).
- **A hidden tab lets go.** Hidden for more than two minutes, the stream closes; when the tab is
  shown again it reopens and reloads. This keeps forgotten tabs from holding connections.
- **Live or not** is exposed to the page: live once the first heartbeat arrives, not live after
  three failed tries or 45 seconds without a heartbeat.

### Turning notices into reloads

- `card` notices reload the `Cards` queries, `sprint` notices the `Sprints` queries, through RTK
  Query's tag invalidation.
- **Gathered for half a second**, so a burst (an import, a sprint completing and moving its
  unfinished cards) becomes one reload, not hundreds.
- **A tab ignores its own changes.** Every write a tab sends carries a header with an id made when
  the tab loaded (`X-Client-Id`); the server puts it on the notice as `origin`. The tab's own write
  already updated its view.

### For plugins

The web plugin SDK gains two hooks: `useLiveNotice(topic, handler)`, which hears the calling
plugin's own topics on the current project, and `useLiveStatus()`, which says whether the stream is
live, so a plugin can stop polling only when it can. An addition, so a minor version bump in
`packages/plugin-sdk` as well.

## The features

### The board

**The option.** A "Live updates" switch on the board toolbar, on by default, remembered per browser
like the board's lane mode (`prefs.ts`).

**On.** When someone else creates, moves, edits or deletes a card in this project, or a sprint
starts or completes, the board reloads its cards. Pages that show the same cards (planning, the
sprint pages) follow the same notices through the same tags.

**The whole list, not one card.** The obvious design patches the one card that changed. It is not
always right: when there is no room left between two cards' ranks, a drag gives the whole project
fresh ranks and saves them without a notice per card (`CardService.PlaceBetweenAsync`). Reloading
the list is one request, gathered, and always right. Patching single cards can come later if large
boards make the reload slow.

**Nothing moves under the reader's hand.** While the reader is dragging a card, or has a card's menu
or editor open, a reload waits until they finish. An editor whose card changed underneath it already
refuses the save with a conflict; that stays as it is.

**Off.** Nothing moves on its own. A small "Board changed - refresh" notice appears on the toolbar
when there are changes, and clicking it reloads.

**Without a live stream**, the board reloads when the tab regains focus, which is CodebaseReview
F8, done as part of this.

### Planning poker

- The server sends `session` notices on every change to a session (card picked, vote, reveal,
  clear, points applied, ended) and `lobby` notices when a session starts or ends.
- The room reloads the session on a `session` notice for it; the lobby reloads the list on `lobby`.
- **While live, neither polls.** When not live, both keep today's 3 and 5 seconds.
- Votes reach other readers exactly as they do today: masked by the session endpoint until revealed.

### Pipelines

Jenkins runs the builds, and today nothing tells AgilePlanner when one moves on. A stream alone
does not change that, so Jenkins has to report builds as well.

**Builds started from AgilePlanner.** The run endpoint sends a `run` notice for the pipeline when it
starts a build, so other readers' lists show it building at once.

**Builds reported by Jenkins.**

- **The Notification plugin** (`notification`, added to `jenkins/plugins.txt`). It is configured per
  job, as a property in the job's `config.xml`, and posts JSON when a build starts, completes and is
  finalized.
- **AgilePlanner adds the property itself.** It already writes the `config.xml` of the jobs it
  manages, to sync the pipeline's script before each run (`JenkinsPipelineRunner`). The same write
  adds the endpoint, so no job is configured by hand. The element names are checked against a
  configuration saved by the running Jenkins before this is built, as the build-log work did.
- **The callback** is a plugin endpoint Jenkins can reach without a Keycloak token. It is
  identified by a secret in its URL, generated per deployment and kept in the plugin's settings. The
  callback names a job and a build number; the plugin finds the pipelines linked to that job and
  sends each project a `run` notice. A leaked secret lets someone cause reloads and nothing more,
  since a notice carries no data. Rotating it rewrites the endpoint on each job's next sync.
- **The address Jenkins calls** is a plugin setting, because inside a cluster it is the API's
  service address, not the public one.

**What polling remains.** While live and with callbacks arriving:

- The pipelines list stops polling. It reloads on `run` notices, which also drives the server's
  re-resolve of the last run, read with the reader's token as today.
- The run view stops its 15-second poll between builds. While a build runs it keeps polling every
  3 seconds for stage progress: the Notification plugin has no per-stage events, and changing the
  user's pipeline script to report stages is not this design's business.
- **Jobs AgilePlanner does not manage** (linked jobs whose script lives in source control) get no
  property, send no callback, and keep today's polling.

The reader's own token still reads Jenkins throughout: a notice only says when to read.

## Building it

Three phases, in order, each leaving the app working.

1. **The stream and the board.** The endpoint, hub, after-commit buffer, `X-Client-Id`, the nginx
   location, the browser provider, the board's live updates and switch, and reload-on-focus when not
   live. Tests: the hub (queues, overflow to `resync`, closing on expiry and on member removal); the
   endpoint (refuses without project access); notices sent only after commit and not after a failed
   request; the stream's heartbeat through the local stack's nginx; and a browser test with two
   readers, where one moves a card and the other's board shows it, with the switch on and off.
2. **Plugins and planning poker.** `ILiveNotices`, the web SDK hooks, contract minor bumps on both
   sides, and planning poker moved from polling to notices. A browser test with two readers in one
   room.
3. **Pipelines.** The `run` notice from the run endpoint, the Notification plugin in Jenkins, the
   property written into managed jobs, the callback endpoint and its settings, and the polling
   reduced as above. Tested against the local stack's Jenkins: a build started there reaches an
   open pipelines list without it polling.

Phases 2 and 3 also change the plugins repository, on a branch of the same name.

Later, and not part of this design: a notice on an open card when someone else changes it,
notifications (the "Watch tickets" backlog item needs a way to reach a reader, and this is it),
presence ("who else is looking"), and one connection shared by all of a browser's tabs if
connection counts ever matter.

## Decided

1. **Live updates are on by default.** The point is that the board is right without asking, and a
   reader who dislikes it turns it off once.
2. **The switch is remembered per browser**, like the board's other view choices. Per account
   would need a new user setting and an endpoint to write it, for a choice people make once.
3. **The Jenkins callback is built with the rest**, in phase 3, since phases 2 and 3 change the
   plugins repository anyway.

## Considered and rejected

- **`EventSource` with the token in the query string.** The token lands in access logs and proxy
  logs, which is exactly where a Keycloak access token must not be.
- **`EventSource` with a cookie.** The web container strips cookies on `/api/` on purpose, and a
  cookie would be a second way to authenticate, with cross-site request forgery to defend against.
- **A single-use ticket** exchanged over an authenticated request, then presented on the stream URL.
  Workable, and the fallback if a `fetch` stream proves unreliable somewhere. Not first choice
  because it adds server state (the tickets) and a second request per connect, where `fetch` reuses
  the header and the token refresh the app already has.
- **Long-polling**, which this document previously recommended for pipelines alone. It suits one
  feature. For three on one page it is three held requests per tab, or one shared request carrying
  every feature's changes, which is this design without the standard format.
- **WebSockets or SignalR.** Two-way traffic is not needed here. SignalR adds a client package, and
  its browser transport also takes the token in the query string.
- **Notices that carry the changed data.** See rule 1: every message would need authorizing per
  reader and per field.
- **A Jenkins-wide build listener** (such as the Global Build Notification plugin) instead of a
  per-job property. It would also cover jobs AgilePlanner does not manage, but it is configured in
  Jenkins rather than by AgilePlanner, which makes it a manual step on every install. The per-job
  property rides on a write AgilePlanner already makes.
- **Replay from the last-seen event id.** Needs a buffer per project on the server and still fails
  across a restart. Reloading on reconnect is always right; revisit only if that reload is shown to
  be costly.

## History: the earlier rejection

First written when pipeline status was the only candidate. It found three obstacles and recommended
doing nothing, then long-polling if latency became a complaint, and server-sent events only when
more consumers appeared. What became of each obstacle:

1. **The browser cannot authenticate an `EventSource`** (no headers; cookies stripped; the query
   string leaks). Still true. Answered by using `fetch`, which carries the header.
2. **Two API replicas would need a backplane.** Gone: one replica is the supported configuration
   ([Deployments](Deployments.md)).
3. **The proxy buffers.** Still true of the web container's nginx. Answered by a location for the
   events path and `X-Accel-Buffering: no`, checked by a test through the real chain.

It also found that a stream does not stop AgilePlanner reading Jenkins per reader. That is still
true, and is why pipelines need the Jenkins callback before their polling can slow down.
