# Server-sent events

> **Status:** Partial - Built on feat/live-updates in both repositories; the Jenkins callback still needs a run against a real Jenkins.

## Summary

Pages that show shared, changing state learn about changes from the server instead of asking on a
timer. One stream per open project tab carries short notices ("card 42 changed", "poker session 7
changed"); the page then reloads what it shows through the endpoints it already uses.

Three features use it:

- **The board** updates when someone else moves or edits a card, with an option to turn that off.
- **Planning poker** stops polling every 3 and 5 seconds.
- **Pipelines** show a build starting at once, and poll Jenkins far less once Jenkins tells
  AgilePlanner when a build starts and finishes. Stage progress inside a running build is still
  polled: Jenkins says nothing at stage boundaries.

Notices travel on a bus and reach browsers through sinks, so neither one API instance nor
server-sent events is built in: a broker between replicas, or another transport, is a new
implementation of one interface ("Where notices travel").

This document first evaluated server-sent events and recommended against them, for one consumer
(pipeline status). It named the conditions that would change the answer, and the first one is now
met: "A second and third live consumer appear - notifications, a board that updates as other people
move cards, presence." The history of that decision is at the end.

## Where the app polled before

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
data: {"kind":"card","id":"42","action":"updated","origin":"3f9c..."}

event: resync
data: {}

event: heartbeat
data: {}
```

- `change` names one thing that changed. `kind` is `card`, `sprint` or `plugin`; a plugin's notice
  also carries `plugin` and `topic` (below). `id` is text, so a plugin's ids need not be numbers,
  and is absent when several things changed at once (an import). `origin` is the tab that caused
  it, when a tab did.
- `resync` tells the page to reload everything it shows: the server dropped notices for this stream
  (below).
- `heartbeat` as soon as the stream opens, and after every 20 seconds with nothing else to say, so
  the page knows the stream works, an idle stream is told apart from a dead one, and no proxy
  closes it for being quiet. The shortest idle limit on the way is nginx's 60 seconds. It is an
  event rather than a comment line because .NET's `SseItem` cannot write comments.

### Where notices come from

**Core changes.** `EntityLifecycle` already raises an event for every card created, changed or
deleted, and for sprint transitions, with the kind, id and project; every card change, moves
included, goes through `CardChanges`, which raises them. `EntityLifecycle` turns each into a
notice, as core code rather than as a plugin hook, named by the event (`created`, `updated`,
`deleted`) or the transition (`activated`, `completed`).

Two writers raise no lifecycle event and add notices directly: sprint create, edit and delete
(`SprintService`), and an import, which sends one card notice for the whole file rather than one
per card (`TaskImportService`).

**Only after the change is committed.** Card changes raise their lifecycle events inside the
database transaction (`CardChanges`, run inside `PlannerTransaction`). A notice sent at that moment
reaches a page that reloads and reads the old data. So notices raised during a request are held in
a per-request buffer and sent when the request ends successfully; a request that fails sends
nothing. A change made outside any request is sent once it is saved.

**One notice per thing per request.** An import of 200 cards sends 200 notices, which the page
gathers (below). Within a request, repeated notices for the same thing are sent once.

**Plugins.** A host service in the SDK, `ILiveNotices`, with the same shape as
`IPluginData<TPlugin>` ([PluginSdk](PluginSdk.md)):

```csharp
// In ConfigureServices:
context.Services.AddLiveNotices<MyPlugin>(context.Identity);

// Injected as ILiveNotices<MyPlugin>:
void Changed(long projectId, string topic, string? id = null);
```

- The host binds it to the plugin's host-issued identity and puts the plugin's name on every
  notice, so one plugin cannot send as another.
- A plugin disabled in the project sends nothing.
- The same after-commit buffer applies.
- A topic that is not 1 to 64 letters, digits, `.`, `-` or `_`, or an id over 64 characters, is
  refused with an `ArgumentException`.
- Contract 3.6.0, published to the dev feed with the plugins moved onto it.

### Who stays connected

- **When the reader's access token expires, the stream ends**, and after 30 minutes at most
  whatever the token says. The server reads the token's expiry when the stream opens and closes it
  then. The page reconnects at once with a fresh token, which checks project access again.
  Keycloak's default token life is five minutes, and this repository does not change it, so
  access removed while a stream is open lasts at most that long.
- **Sooner when it is known.** Removing a member from a project closes all of that user's streams,
  on every project, straight away. Each reconnects and is checked again, which also covers the
  projects the membership reached through a program, without repeating those rules here.
- **At most 10 streams per user**, so a misbehaving client cannot hold unlimited connections.
- **Streams end when the API begins to stop.** A held request delays a graceful shutdown until the
  host's 30-second timeout, and plugin installs restart the API. On `ApplicationStopping`, every
  stream is closed and the pages reconnect to the new process.

### Where notices travel

Two seams, so that live updates are tied neither to one API instance nor to server-sent events:

```text
change --> LiveNoticeBuffer --> ILiveNoticeBus --> ILiveNoticeSink(s) --> readers
           (held until the     (between API        (one per transport
            request succeeds)   instances)           in this process)
```

- **`ILiveNoticeBus`** carries a notice from where the change was made to every place a reader may
  be connected. Today's is `InProcessLiveNoticeBus`, which hands it straight to this process's
  sinks: enough for one replica.
- **`ILiveNoticeSink`** delivers to the readers connected to this process over one transport.
  `LiveNoticeHub`, the server-sent events hub, is the only sink today. Another transport would
  register beside it, and every notice would reach both. A sink that fails is logged and keeps the
  notice from no other.

Nothing that raises a notice knows about either, so a broker or a new transport changes no caller.

**The hub.** The server-sent events sink: the streams open on this process. Each stream has a
bounded queue (256 notices). A reader too slow to keep up has its queue emptied and gets one
`resync` instead, so a slow connection cannot grow server memory.

### Several replicas

The API runs as one replica ([Deployments](Deployments.md), "One node, one replica"), so every
stream and every change are in the same process and the in-process bus is enough. **A second
replica needs a bus that reaches the others**: each instance publishes its notices to it and
delivers what it receives to its own sinks. That belongs on the list in Deployments.md's "If this
changes", and it is not the only item there: plugin installs and the restart that loads them
assume one replica too, so a broker alone does not make several replicas work.

The candidates, for notices a few hundred bytes long:

| Bus | For | Against |
| --- | --- | --- |
| **PostgreSQL `LISTEN/NOTIFY`** | Every install already runs PostgreSQL: nothing new to deploy, back up or upgrade. Payloads up to 8,000 bytes, far more than a notice. | A dedicated listening connection per instance. Delivery is at-most-once, which rule 3 already allows for. |
| **RabbitMQ** | A fanout exchange is exactly this shape, and it is a good general broker: worth adding if background jobs or sending events to other systems need one too. | A new stateful service in every install, through the chart, Compose, upgrades and backups. The same cost that ruled Redis out before. |
| **Redis pub/sub** | Simple, fast. | The same new-service cost, for nothing PostgreSQL cannot do here. |

**Recommended: PostgreSQL `LISTEN/NOTIFY` first**, and RabbitMQ when something else needs a broker
too, at which point it earns its place for this as well.

**Whichever it is, it stays behind the API.** Connecting browsers to a broker directly (RabbitMQ's
Web STOMP or Web MQTT, say) was considered and is rejected below.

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

**Checked through the real chain, not assumed.** The browser tests (`LiveUpdatesTests`) wait for
the page's stream to open through the web container, then change a card through the API and
expect the open board to show it. A buffering proxy shows up there as a board that never moves.
Timed by hand on the local stack, a notice reached a reader the moment its change was made, and
quiet streams heard a heartbeat every 20 seconds.

## Browser

### The connection

One `LiveNoticesProvider`, mounted by the project layout (`AppLayout`'s project route, keyed by
project), so it opens when a project page opens and closes when the reader leaves the project.
Plugin pages sit under it too.

- **Transport:** `fetch` with the `Authorization` header from `getAccessToken()` (so it works with
  either outcome of [TokenStorage](TokenStorage.md)), reading the body as a stream. The event-stream
  format is a few lines of parsing (`live/eventStream.ts`); no new package.
- **Reconnect** after a drop, waiting 1, 2, 5, 10, then 30 seconds between tries, with jitter. After
  a stream that opened and then ended (the token-expiry close), at once. A refusal (no access) is
  not retried.
- **On every open**, the page reloads what it shows (rule 3). The first open, just after the page
  loaded its data, reloads too but counts as no change for a reader holding reloads back.
- **A hidden tab lets go.** Hidden for more than two minutes, the stream closes; when the tab is
  shown again it reopens and reloads. This keeps forgotten tabs from holding connections. Showing
  a tab also applies at once what it gathered while hidden, since browsers hold a hidden tab's
  timers back.
- **Live or not** is exposed to the page: live from the first message until the connection drops,
  and not live otherwise. A stream silent for 45 seconds is dropped and reopened, which is how a
  buffering proxy shows itself.

### Turning notices into reloads

- `card` notices reload the `Cards` queries, `sprint` notices the `Sprints` queries, through RTK
  Query's tag invalidation.
- **Gathered for half a second**, so a burst (an import, a sprint completing and moving its
  unfinished cards) becomes one reload, not hundreds.
- **A tab ignores its own changes.** Every write a tab sends carries a header with an id made when
  the tab loaded (`X-Client-Id`); the server puts it on the notice as `origin`. The tab's own write
  already updated its view.

### For plugins

The web plugin SDK gains two hooks (contract 3.6):

- `useLiveNotice(plugin, topic, handler)` calls the handler for each of the plugin's notices on the
  topic from the current project, and with null whenever the stream (re)opens or the server asked
  for a resync. `plugin` is the plugin's name as its backend declares it (`IAgilePlannerPlugin.Name`),
  which is what the host puts on its notices.
- `useLiveStatus()` says whether the stream is live, so a plugin stops polling only when it can.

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

- The server sends a `session` notice with the room's id on every change to a room: started, task
  picked, vote, reveal, clear, points applied, ended. A change it refuses sends nothing.
- The room reloads on its own room's notice. The lobby reloads on any, since it shows each room's
  task and voter count; one topic serves both.
- **While live, neither polls.** When not live, both keep the old 3 and 5 seconds.
- Votes reach other readers exactly as before: masked by the session endpoint until revealed.

Checked on the local stack: a vote cast through the API appeared in a room open in the browser
with one reload, and the room asked for nothing in between.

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
  adds the endpoint, on a new job and on the sync before each run, so no job is configured by
  hand. A job already posting to a valid address for its project is left alone, so the
  configuration is not rewritten on every run (`Pipelines/BuildNotices.cs`).
- **The callback** is an anonymous plugin endpoint, `POST api/v1/pipelines/build-notices/{token}`.
  The token is the project id signed with the API's own data-protection keys: no secret to set or
  store, and the keys rotate on their own schedule (a token signed with a retired key stops
  validating, and the next run writes a fresh one). A valid token sends the project a `run` notice
  with no id; nothing Jenkins sends is read. A token that leaked lets someone make one project's
  pipelines pages reload, and nothing more.
- **On when "Callback URL" is set**: a new plugin setting for where Jenkins reaches the API, which
  inside a cluster is the API's service address, not the public one. `GET api/v1/pipelines/build-notices`
  tells the pages whether it is set.

**What polling remains.** When Jenkins reports builds back and the live stream is open:

| Page | While a build runs | Between builds |
| --- | --- | --- |
| Pipelines list | Every 30s instead of 6s, and on every `run` notice | Not at all, as before |
| Run view | Every 3s, as before | Every 60s instead of 15s, and on its pipeline's or Jenkins' `run` notices |

The run view keeps 3 seconds while a build runs because the Notification plugin reports when a
build starts and finishes, not each stage, and changing the user's pipeline script to report
stages is not this design's business. The slower polls are a safety net for a notice that never
came. Without callbacks, or without a live stream, both pages poll as before. **Jobs AgilePlanner
does not manage** (linked jobs whose script lives in source control) get no property, send no
callback, and are polled as before.

**Still to check:** the property's element names follow the Notification plugin's documented
format (as Jenkins Job Builder writes it) and have not yet been accepted by a running Jenkins.
Before relying on it: install the plugin (the local stack's Jenkins image builds from the main
plugins checkout's `plugins.txt` until this branch merges), set Callback URL to an address
Jenkins can reach, run a pipeline, and watch the project's stream for a `run` notice with no id.

The reader's own token still reads Jenkins throughout: a notice only says when to read.

## What was built

In three phases, each leaving the app working, on `feat/live-updates` in both repositories.

1. **The stream and the board** (core). The endpoint, hub, after-commit buffer, `X-Client-Id`, the
   nginx location, the browser provider, the board's live updates and switch, and reload-on-focus
   when not live; then the bus and sink seams. Tested: the hub (queues, overflow to `resync`,
   closing a user's streams, stopping, expiry); the endpoint (refuses without project access, the
   per-user limit, lifetime); notices sent only after a request succeeds; each source of notices;
   the bus and its wiring; the browser client (parsing, reconnecting, silence); and browser tests
   with the switch on and off.
2. **Plugins and planning poker.** `ILiveNotices` and the web hooks (contract 3.6.0, published),
   the plugins moved to it, and planning poker moved from polling to notices. Tested in the plugins
   repository and by hand on the local stack. There is no browser test for it: core's browser
   suite does not test plugins.
3. **Pipelines.** The `run` notice from the run endpoint, the Notification plugin in Jenkins, the
   property written into managed jobs, the callback endpoint, its setting, and the polling reduced
   as above. Unit-tested; the run against a real Jenkins is still to do (above).

## What this is the start of

- **Notifications** (the "Watch tickets" backlog item). A notification is something a person reads
  later, on any device, and marks read: that is a table in the database, an inbox, not a message
  on a broker. This stream is how a page learns there is a new one, the same way it learns a card
  moved, through a notice that names it.
- **A notice on an open card** when someone else changes it, so its editor can say so before the
  save is refused.
- **Presence** ("who else is looking"), which would need the stream to carry readers as well as
  changes.
- **One connection shared by all of a browser's tabs**, if connection counts ever matter.
- **Several replicas**, through a bus that reaches them (above).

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
- **Browsers connected to a broker directly** (RabbitMQ's Web STOMP or Web MQTT over a WebSocket).
  It works, and it is a common pattern elsewhere, but here it costs more than it gives:
  - *Access rules twice.* Who may hear a project changes with memberships, programs and public
    settings. The broker would need its own copy of those rules (topic permissions mapped from
    Keycloak scopes), kept in step with the API's. Behind the API they are checked once, when a
    stream opens, and again on every reload.
  - *Another public endpoint.* The broker's WebSocket would have to pass every proxy in front of
    the app, as the stream already does.
  - *Delivery retries do not remove the resync.* Retrying is right between services that will
    come back. A closed tab may never come back, so its queue either goes with its connection or
    grows without end, and a page still reloads what it shows when it reconnects (rule 3).
  - *One connection either way.* The stream already carries every topic for a tab.

  A broker between the API's instances keeps what it is good at; see "Several replicas".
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
