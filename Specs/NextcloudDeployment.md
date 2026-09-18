# Nextcloud

> **Status:** Superseded - Written while Mattermost was still shipping. Mattermost was removed in August 2026 and the chat question is open again.

## Status

Design. No code changed. Written against the deployment as it stands after
[ChartDeployment.md](ChartDeployment.md) phase 4, and alongside
[FederatedIdentity.md](FederatedIdentity.md).

Proposed as an additional companion.

> **Superseded in part (August 2026): Mattermost has been removed.** This was written when the plan
> was to deploy Nextcloud beside it and compare the two. That comparison is no longer pending — the
> five identity workarounds Mattermost required were judged not worth the chat and call features
> they bought, and it is gone from the app, the charts and the compose bundle.
>
> What that changes here: the stack now has **no chat and no calls at all**, so Talk stops being a
> parity option and becomes the only candidate. It does not change this document's central argument,
> which was always that Nextcloud's strongest case is FILES rather than chat — nor the warning that
> group calls need an SFU and a TURN server whatever product provides them. Phase 6 ("decide whether
> Mattermost stays") is moot; phase 5 (Talk) is now a decision on its own merits.

## The honest read: its strongest case is files, not chat

Nextcloud arrives in this conversation as a possible answer to Mattermost's awkward SSO. It is a
better-behaved SSO citizen — see below — but that is not the strongest argument for it, and leading
with it would be selling the wrong thing.

**The stack has no document story at all.** Gitea holds code. Wiki.js holds pages. ArtifactKeeper
holds packages. A design PDF, a spreadsheet of estimates, an architecture diagram, a customer's
signed-off requirements document — there is nowhere for any of it, and a planning tool is exactly
where people expect to attach one. That is a gap nothing currently fills.

**As a chat replacement it is at best lateral.** Nextcloud Talk is a competent chat product but a
weaker one than Mattermost for this use: fewer integrations, a thinner bot and webhook story, and
that story is precisely what a DevOps platform wants — "this build failed", posted automatically.
Talk would come along free if Nextcloud is deployed anyway, which makes it a reasonable parity
option, not a reason to deploy.

So: **deploy it for files. Take Talk as a bonus and compare it against Mattermost with both
running**, which is what deploying both is for.

## What it would give the app

The app consumes companions through two seams, and Nextcloud fits both.

### Files as resources — the new capability

`IResourceProvider` resolves pasted input into a `ResourceDescriptor` carrying a `Kind`. Today's
providers declare `pull-request`, `issue`, `commit`, `branch`, `repository` (Gitea), `job`, `build`,
`pipeline` (Jenkins), and `page` (Wiki.js).

A Nextcloud provider would add `file`, `folder`, and `share`: paste a Nextcloud share link onto a
card and it resolves to a descriptor with the file's name, type, size and owner, refreshed on demand
like every other ref. Nothing in core changes — this is exactly the seam the provider interface
exists for.

That is the piece worth building. It makes "the spec for this epic" a first-class attachment rather
than a URL in a comment.

### Talk as a contact provider — parity with Mattermost

The Mattermost plugin implements `IMemberContactProvider`: resolve a project member's handle by
email, return a deep link that opens a conversation. Talk can serve the same shape, and the
interface already carries a provider key and display name, so two contact providers can coexist and
the Team page can show whichever is configured.

Note what this means: **the app's chat feature is handle lookup and deep linking, not chat itself.**
Whichever of the two wins, that seam is unchanged.

## What it costs

### The companion shape — familiar

Nextcloud follows the pattern the other four already established, and adds nothing new to it:

| Piece | Notes |
|---|---|
| Database | Its own database on the shared Postgres, created by the existing parameterised Job. Nextcloud supports PostgreSQL, so no new engine — unlike Rocket.Chat, which would bring MongoDB |
| Deployment | One replica, `Recreate`, like the others |
| Volume | A data volume, and a **larger** one than any current companion — this one holds user files and grows with use |
| Setup Job | Nextcloud configures through its `occ` CLI, the same shape as Gitea's CLI-driven OIDC Job: run `occ` against the same image and data volume |
| Ingress | One more host-based route |
| Trusted domains | Nextcloud refuses requests whose Host is not in `trusted_domains`; that has to be set from the chart's hostname or every request 400s |

### The provisioner wall — the real structural cost

This is the part worth deciding before building, because Nextcloud is where it starts to hurt.

`KeycloakOptions` carries **five hard-coded confidential-client pairs** — Gitea, Wiki.js, Jenkins,
Mattermost, ArtifactKeeper — and `ProvisionerWorker` makes five corresponding
`EnsureConfidentialClientAsync` calls. ArtifactKeeper already noted this as a wall it hit
([ArtifactKeeperDeployment.md](ArtifactKeeperDeployment.md), "the deployment bundle cannot add an
SSO companion on its own"). Nextcloud makes it six.

**Recommendation: generalise it before adding the sixth.** A list of `{clientId, secret, mappers?}`
read from configuration, with the existing five expressed as defaults, turns "add an SSO companion"
from a core code change into a values change. That is a small refactor now and a shrinking one later.

It is also the difference between a chart that can integrate something and a chart that needs the
application rebuilt to do it.

### Storage, stated plainly

Every other companion's volume holds configuration and metadata. This one holds **files people
care about**, and it is the first component in the stack where losing the volume loses user data
that exists nowhere else — Gitea's repositories have clones, Wiki.js lives in Postgres, the registry
can be re-published. It needs `helm.sh/resource-policy: keep` like the others, and it deserves a
sentence in the README that the others do not: back it up.

## SSO

Nextcloud has a first-party OIDC app (`user_oidc`), which is expected to speak standard OIDC —
authorization code with PKCE, a string subject, no numeric-id requirement, no reserved-word
constraint on scopes. If so, it needs **none** of the five workarounds Mattermost required:

| Mattermost needs | Nextcloud expected to need |
|---|---|
| `mattermost_id`, an FNV-1a hash, because it demands a numeric id | Nothing — string subjects are fine |
| An attribute backfill so federated users get that id | Nothing |
| Unmanaged user attributes permitted on the realm | Nothing |
| `admin` renamed to `sysadmin` (reserved route) | To be checked |
| A scope that must not contain `openid` | Nothing — it is an OIDC client |

> **Verify before building.** The above is the expected shape of a standard OIDC client, not
> something confirmed against a running Nextcloud. `user_oidc`'s configuration surface, whether it
> is configurable entirely through `occ`, and how it maps claims to Nextcloud user ids all need
> checking in phase 1. The claim-to-user-id mapping is the one to watch: it decides whether a
> Keycloak user and a Nextcloud account line up, which is the same class of problem that produced
> `gitea_username`.

If it does hold, it is worth recording as evidence for the argument in
[FederatedIdentity.md](FederatedIdentity.md): the awkwardness is Mattermost-specific, not inherent
to federating companions.

## Overlaps to avoid

Nextcloud ships an app ecosystem, and two of them collide with this product:

- **Deck** is a kanban board. It is AgilePlanner's core feature, deployed beside it, with its own
  cards that nothing syncs. Ship it disabled.
- **Calendar / Tasks** overlap with sprints and work items less sharply, but the same argument
  applies: a second place to put a deadline is a way to have two answers.

The chart should install a **deliberate, minimal app set** rather than Nextcloud's defaults, and say
why in the values file. This is the inverse of the usual companion problem — not "how do we
configure it", but "how do we stop it offering things that compete with the host".

## Phasing

| Phase | Deliverable |
|---|---|
| 1 | Nextcloud deployed with its database and volume; reachable; `trusted_domains` correct. **Verify the `user_oidc` questions above.** |
| 2 | OIDC configured through a setup Job; realm users sign in. Requires the sixth Keycloak client — do the provisioner refactor here. |
| 3 | Deliberate app set: Deck and competing apps disabled, in values with the reasoning. |
| 4 | `IResourceProvider` plugin for `file` / `folder` / `share`, published like the other first-party plugins. **This is the capability that justifies the work.** |
| 5 | Optional: Talk as a second `IMemberContactProvider`, running beside Mattermost for comparison. |
| 6 | Decide, with both deployed, whether Mattermost stays. Not before. |

Phases 1–3 deliver a working file store federated with the realm. Phase 4 is where the app gains
something it does not have today. Phase 5 is the parity option, and phase 6 is the decision this
whole exercise is meant to inform — deliberately last, and deliberately made with evidence.

## Open questions

1. **Is the file capability the point, or is chat?** This document argues files. If chat is the real
   goal, phases 4 and 5 swap priority, and the case for Nextcloud over keeping Mattermost gets much
   weaker.
2. **Generalise the provisioner's client list now, or hard-code a sixth?** Recommended now; it is
   the smallest it will ever be.
3. **Talk's High Performance Backend.** Text chat should not need the separate signalling server;
   calls do. If Talk is only ever a deep-link target, this is moot — but it should be confirmed
   rather than discovered.
4. **How large a default volume?** It holds real user files. Whatever is chosen will be wrong for
   somebody, and the README note about backups matters more than the number.
5. **Does the resource provider need write access?** Resolving and refreshing links is read-only.
   Creating a folder per project — the obvious next feature — is not, and needs a service account
   with the same shape as Gitea's.
6. **Which chart?** It is a companion, so `agileplanner-full` — but the file capability is arguably
   more core than chat is.
