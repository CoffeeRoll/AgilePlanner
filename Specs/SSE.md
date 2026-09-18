# Server-sent events

> **Status:** Rejected - Evaluated and recommended against, with the conditions that would flip the answer.

## Status

Design. **Recommended against for now** - not because the idea is wrong, but because the three
things it needs are each a real change to how this app authenticates, deploys and scales, and the
thing it would replace is currently two polls inside one plugin.

This document exists so the question does not have to be researched again. It records what SSE would
cost here, what it would and would not save, the cheaper option that fits this codebase better, and
the specific conditions that flip the answer to yes.

## The question

Pipeline run status is polled: `PipelineRunView` asks every 3 seconds while a build is live, and the
pipelines list every 6 seconds while any build is running. Could the server push instead?

## What SSE would actually save

Less than it first appears, and the reason is authorization.

**The upstream polling does not go away.** Reading a run forwards *the caller's* bearer token to
Jenkins, deliberately: "A user who cannot see a job in Jenkins must not see its stages here"
(`PipelineEditor.md`, "Identity"). A single server-side poller fanning one result out to many
subscribers would have to read Jenkins as somebody - a service account - and that quietly launders
authorization, which that spec rejects outright.

So the saving is **browser to API**, not API to Jenkins:

| | Polling (today) | SSE |
|---|---|---|
| Browser -> API, per 10-minute build, one tab | ~200 requests | 1 connection |
| API -> Jenkins | 1 per subscriber per tick | **unchanged** - still per subscriber, still their token |
| Latency to first paint of a state change | up to 3s | ~immediate |

The browser-to-API column is a genuine improvement - it matters on mobile, and it empties a lot of
access log. The Jenkins column is the one people assume SSE fixes, and it does not.

## What it would cost here

Three obstacles, all specific to this codebase rather than to SSE in general.

### 1. The browser cannot authenticate an EventSource

`EventSource` cannot set request headers, and this app authenticates every API call with
`Authorization: Bearer` (`store/api.ts`, `prepareHeaders`). The two usual workarounds are both
closed:

- **A cookie** - the SPA container's nginx sends `proxy_set_header Cookie ""` on `/api/`,
  deliberately, so no cookie reaches the API at all.
- **A token in the query string** - it lands in access logs and proxy logs, which is exactly where a
  Keycloak access token must not be.

What is left: a `fetch`-based stream (`ReadableStream`), which can carry the header but is no longer
EventSource - no automatic reconnect, no `Last-Event-ID` resumption, more code to write and get
right - or a short-lived single-use ticket exchanged over an authenticated request and presented on
the stream URL. Both are workable. Neither is small.

### 2. ~~The default deployment runs two API replicas~~ - RESOLVED, and this obstacle is gone

**Superseded.** `api.replicaCount` is now **1**, and a single API replica is the supported
configuration ([Deployments.md](Deployments.md), "One node, one replica"). One process holds every
connection, so there is nothing to join: no sticky sessions, no backplane, and no Redis to add to
every install.

*Originally: an SSE connection lives on ONE replica and an event raised on the other never reaches
it, which made a backplane a new stateful dependency for every deployment. That was the most
expensive of the three obstacles and it no longer applies.*

**This does not by itself make SSE the right answer.** Obstacles 1 and 3 below are untouched, and so
is the finding that the upstream polling does not go away - the saving is browser-to-API only. What
changes is the price: it is now a feature decision rather than an infrastructure one, and the
recommendation below should be re-read with that in mind rather than treated as still settled.

*(For the pipeline case specifically this is dodgeable - each subscriber's stream can do its own
upstream read, so no cross-replica event needs to exist. But that is true only while the events come
from polling something else. The moment anything raises an event in-process - a card moved, a
comment posted - the backplane is back.)*

### 3. The proxy in front of it buffers

The SPA container proxies `/api/` with `proxy_buffering` at its default (on) and no
`proxy_http_version 1.1`, so nginx talks HTTP/1.0 upstream and will not stream a chunked response.
An SSE endpoint behind it would appear to hang and then deliver everything at once. That is fixable -
`proxy_buffering off`, `proxy_http_version 1.1`, a raised `proxy_read_timeout` - but it is a change
in a file whose comments already record two subtle production bugs, and it has to be right in Caddy
and any tunnel as well.

## The cheaper option that fits better

**Long-polling.** The client asks for the run and the server holds the request open until something
changes or a timeout expires, then answers; the client immediately asks again.

It fits this codebase specifically because:

- **It uses the existing auth unchanged.** It is an ordinary request, so the bearer header works, and
  the caller's token still reaches Jenkins.
- **It is stateless per request**, so any replica can serve it. No sticky sessions, no backplane.
- **It collapses the request count nearly as well as SSE**: one request per change (or per timeout)
  instead of one per tick.
- **It degrades to what exists.** A client that gives up long-polling is a client that polls.

Its costs are real but smaller: a held request occupies a server connection (Kestrel handles this
well), and the same proxy read-timeout question appears - though a 30-second hold is inside default
timeouts where an indefinite stream is not.

## Recommendation

1. **Do nothing for now.** Polling was just bounded to live runs (it previously ran forever, which is
   what made it feel expensive), so a finished pipeline costs zero requests and an active build costs
   200 over ten minutes from one tab.
2. **If pipeline latency or request volume becomes a real complaint, add long-polling** to the two
   pipeline endpoints. Contained in the plugin, no infrastructure, no auth change.
3. **Build SSE when there is a second consumer**, not before - see the conditions below.

## When this becomes yes

Any one of these makes SSE the right answer rather than an expensive way to save two polls:

- **A second and third live consumer appear** - notifications, a board that updates as other people
  move cards, presence. One event channel serving several features is worth its infrastructure; one
  serving pipeline status is not.
- **Jenkins pushes to us.** A webhook on build start/finish would mean the server genuinely knows
  something changed without asking, and then the fan-out has something to fan out. Per-stage
  granularity still needs a read, but the read stops being a timer.
- **A backplane arrives for another reason** - caching, rate limiting, background jobs. The cost that
  dominates this decision is Redis, and if something else pays it the calculation changes.

## If it is built anyway, build it like this

- **Transport:** `fetch` + `ReadableStream`, not `EventSource`, because of the header. Reconnect and
  resume-from-last-id are then the client's job and must be written deliberately, not assumed.
- **Scope:** one endpoint per subject (`/api/v1/pipelines/{id}/runs/stream`), not a firehose. A
  channel that carries everything needs per-message authorization, which is where these designs
  usually spring a leak.
- **Authorization on subscribe AND on send.** Project access is checked when the stream opens; it
  must be re-checked before anything is pushed, because a user's access can be removed while a
  connection is open - a thing polling gets right by accident and streaming gets wrong by default.
- **Heartbeat**, so an idle stream is distinguishable from a dead one, and so proxies with idle
  timeouts do not close it silently.
- **A polling fallback that is not a fallback in name only.** It has to be exercised: the SSE path
  will be unavailable behind somebody's proxy, and finding that out from a user is the failure mode
  this spec is trying to prevent.

## Out of scope

**WebSockets.** They buy bidirectionality this has no use for, and cost a protocol upgrade through
every proxy in the chain. If the only direction that matters is server to client, SSE (or a stream)
is the smaller tool - and this document's conclusion is that even that is not yet earned.
