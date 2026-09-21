# Moving to the bundled ArtifactKeeper

> **Status:** Design - Partly done (NuGet plugins). The rest is blocked on one decision (section 4).

Retiring the standalone development registry in favour of the one the chart already deploys.

## Why this exists

There are two ArtifactKeeper instances and nothing says so. That cost real debugging time: plugin
packages were published to the standalone one and the API - which installs from the bundled one -
answered 404, surfacing in the UI as "The plugin couldn't be installed."

The two are easy to confuse because they are the same product, reachable from the same machine, and
the file documenting credentials describes only one of them.

| | Standalone (old) | Bundled (target) |
| --- | --- | --- |
| Address | A LAN address, plain HTTP | `artifacts.planner.local` |
| Deployed by | Hand, outside the cluster | The chart, as `agileplanner-artifactkeeper` |
| Reachable in-cluster as | Not at all | `agileplanner-artifactkeeper:8080` |
| Transport | Plain HTTP, NodePort | HTTPS via Traefik |
| Certificate | n/a | **Traefik's self-signed default** |
| Repositories | `docker-local`, `npm-local`, `nuget-local` | `nuget-local` only |
| Credentials | `ArtifactKeeper.txt` (`admin/Admin123!`) | Chart-generated, in `agileplanner-companions/artifactkeeper-admin-password` |

There is **no NodePort 30080 in the cluster** - every ArtifactKeeper service is ClusterIP. That is
the fact that settles which instance an address refers to.

## What still points at an old registry

| Consumer | Points at | Artifact | State |
| --- | --- | --- | --- |
| `AgilePlanner.Plugins/nuget.config` | `.194` | NuGet | To move |
| `AgilePlanner.Plugin.Template/nuget.config` | `.194` | NuGet | To move |
| `AgilePlanner.Plugins/.npmrc` | **`.193`** | npm | **Broken already** |
| `agileplanner-core/values.yaml` `image.registry` | `.194` | Docker | Blocked (section 4) |
| Chart READMEs, `ArtifactKeeperDeployment.md`, `ChartDeployment.md` | `.194` | docs | Follow the above |

`.193` is a decommissioned host. The npm feed for `@agileplanner/*` has been pointing at nothing for
some time; it goes unnoticed because `node_modules` already holds a copy of the SDK, so only a clean
install would fail. This is worth fixing regardless of the migration.

## The three tracks

They are independent and have very different costs, because **package pulls and image pulls happen
in different places**. A package is fetched by the API or by a developer's tooling, both of which
can be configured per project. An image is fetched by **containerd on the node**, before any
in-cluster name resolution exists and with trust configured at the host level.

### Track 1 - NuGet plugin packages. Done.

The API already installs from the bundled instance; that was never in question, and is why
publishing to `.194` produced 404s. Plugin packages 2.4.0 are published there.

What remains is developer tooling: the two `nuget.config` files still restore the SDK package from
`.194`. Moving them depends on section 4, because NuGet will refuse an untrusted HTTPS certificate
and `allowInsecureConnections` only covers plain HTTP.

### Track 2 - the npm SDK feed.

The bundled instance has no `npm-local` repository. Creating one is an API call; repointing
`.npmrc` is a line. Same certificate constraint as track 1.

This track has a prerequisite worth noting: `@agileplanner/plugin-sdk` is currently consumed as a
**published package**, which is why a fix to core's `plugin-sdk/build.ts` does not reach a plugin
build until the package is republished (`Specs/CodeQualityReview.md` B6 records where this bit).

### Track 3 - Docker images. The hard one.

Needs, in order:

1. A `docker-local` repository on the bundled instance.
2. **A way for containerd on the node to pull from it.** This is the whole difficulty. The node
   currently trusts the standalone instance as an insecure HTTP registry via `registries.yaml`; the
   bundled instance is HTTPS with a self-signed certificate, which containerd will reject.
3. An image pull secret, because `/v2/` on the bundled instance requires authentication where the
   old one effectively did not.
4. `image.registry` in `values.yaml`, plus the chart READMEs.

**This track is also the one that can break the cluster.** If images cannot be pulled, pods do not
start, and the registry holding the images is itself running in that cluster. Do it last, with the
old registry still populated as a fallback.

## 4. The decision

**How should the bundled registry be exposed?**

Everything above waits on this, because a self-signed certificate is the single thing blocking all
three tracks.

> **Partly resolved, 2026-09-20.** Option B is built: `AgilePlanner.Charts/tools/make-dev-cert.sh`
> issues a local CA and a `planner.local` + `*.planner.local` certificate, and the deployment now
> serves it on every route (release 33). Verified from inside the cluster against all seven
> hostnames with the CA as the only trust anchor, and rejected without it.
>
> That unblocks the BROWSER and developer-machine halves. **Track 3 still needs the CA trusted by
> containerd on the node**, which is host configuration this chart cannot do - the same category as
> the `registries.yaml` entry the insecure registry already needs. So the remaining work is one
> file on the node rather than a certificate story.

| | What it means | Cost | Ends up where |
| --- | --- | --- | --- |
| **A. NodePort over HTTP** | Add a NodePort to the AK service, as `.194` has | Lowest. Mirrors a setup already known to work, and `registries.yaml` already has the shape | A development-only answer, carried forever |
| **B. A real certificate** | cert-manager, or a cert for `*.planner.local` from a CA the node and developer machines trust | Highest. Needs a CA story for a `.local` domain | The only one that is also the production answer |
| **C. Distribute the self-signed CA** | Trust Traefik's cert on the node and on each developer machine | Middling, and per-machine forever | Works, ages badly |

**Recommendation: A now, B before anyone else deploys this.**

The migration's value is having one registry, and A gets that today with a mechanism already proven
on this cluster. It does not make the exposure story worse than it is - the old instance is plain
HTTP already, so nothing is being downgraded. B is the right end state and is a separate piece of
work with its own decisions (which CA, whether `planner.local` stays), and blocking a
consolidation on it means running two registries for longer.

If B is preferred immediately, tracks 1 and 2 can still proceed the moment a trusted certificate
exists; only track 3 additionally needs the node reconfigured.

## Sequencing

1. **Expose** per section 4.
2. **Create** `npm-local` and `docker-local` on the bundled instance.
3. **Repoint developer tooling**: the two `nuget.config` files and `.npmrc`. Verify a clean restore
   in a fresh clone - the current `node_modules` masks a broken npm feed.
4. **Mirror the images** currently in `.194/docker-local` into the bundled instance, at the tags the
   chart references, before changing anything that reads them.
5. **Repoint the chart**: `image.registry`, then a deploy that is watched rather than assumed. The
   pull-probe pattern used elsewhere in this session (a throwaway pod pulling the new tag) catches a
   trust problem before a rollout does.
6. **Update the docs** listed in the inventory, and `ArtifactKeeper.txt`.
7. **Decommission** `.194` only once a full deploy has run from the bundled instance.

## Related

- `Specs/ArtifactKeeperDeployment.md` - the registry itself, and why the plugin feed needs one
- `Specs/ChartDeployment.md` - the node-reachability constraint on images
- `Specs/CodeQualityReview.md` B6 - the SDK package republish that track 2 interacts with
