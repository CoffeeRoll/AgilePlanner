# WebReact container startup

> **Status:** Design - Measured and recommended, not applied.

> **Historical note.** The `deploy/` directory referenced below no longer exists. The compose bundle moved to
> the `AgilePlanner.Deployments` repository and Kubernetes is covered by
> `ChartDeployment.md`.

## Status

Design, **measured**, and recommended. The change is confined to one file
(`AgilePlanner.WebReact/Dockerfile`) and is verified to produce a byte-identical image, so it is
cheap to adopt and cheap to revert.

## The observation

`webreact` is consistently the last resource to come up in the Aspire dev stack, by a wide margin.

There are two independent reasons for that, and only one of them is a problem.

## Cause 1: the image is rebuilt from scratch on nearly every start

`AddDockerfile("webreact", "..", ...)` builds with the **repository root** as its context, and the
Dockerfile's build stage begins:

```dockerfile
COPY . .
RUN npm ci && npm run build -w agileplanner-web-react
```

`COPY . .` takes a content hash of the whole context. Editing a single `.cs` file - or a spec, or a
Jenkinsfile - changes that hash, invalidates the layer, and re-runs `npm ci` and the Vite build from
nothing. In a session where the backend is being worked on, that is *every* start.

### Measured

Podman on this machine, repository root as context:

| Step | Time |
|---|---|
| Full build, no cache | **48s** |
| ...of which `tsc -b && vite build` (3,991 modules, + PWA precache) | **12s** |
| ...of which `npm ci` (derived) | **~35s** |
| Rebuild with every layer cached | **5s** |

So roughly **three quarters of the wait is `npm ci`**, and on a backend edit none of it buys
anything: not one JavaScript dependency changed.

## Cause 2: it is gated behind the rest of the graph

```csharp
.WaitFor(apiService)
.WaitFor(keycloak)
```

and `apiService` in turn sits behind `WaitForCompletion(migrator)` and the identity provisioner. Even
with a fully cached image, `webreact` cannot start until migrations have run and Keycloak is live.

**This is correct and should not change.** The SPA renders `/config.js` and its nginx `/api` proxy
from the API's endpoint at container start; starting it earlier would only let it come up pointing at
nothing. Some of the observed "slowness" is this, and it is the stack working as designed.

## Why the current shape was chosen, and why that reason has expired

The Dockerfile is explicit about the trade it is making:

> The cacheable version needs one COPY per workspace package.json, which means a list of plugins
> maintained by hand - and this repo has already shipped an image missing a plugin because exactly
> such a list was not kept in step.

That was a sound call **when plugin frontends lived in this repository**, beside their backend
projects, and the workspace list grew every time somebody added a plugin. A hand-maintained list of
`COPY` lines silently drifting out of step with the plugin set is a genuinely nasty failure, and
paying 35s to make it impossible was reasonable.

It is no longer the situation. The plugins moved to their own repository, and the root
`package.json` now reads:

```json
"workspaces": ["packages/*", "AgilePlanner.WebReact"]
```

`packages/` contains exactly one member (`plugin-sdk`). So the "list of manifests" the comment worries
about is now expressible as **one copy of one directory** - `COPY packages ./packages` - which
enumerates nothing and therefore cannot fall out of step. Adding a workspace member under
`packages/` is picked up automatically. The hazard the current design pays 35s per start to avoid no
longer exists.

## The change

```dockerfile
FROM node:20-alpine AS build
WORKDIR /repo

# Only what npm needs to resolve the workspace. A change anywhere else in the repo - every .cs
# file, every spec - leaves these layers untouched, so `npm ci` is reused instead of re-run.
#
# `COPY packages` is a whole directory on purpose. The per-package COPY list this replaces was
# rejected for being hand-maintained and prone to drift; a directory copy has neither problem.
COPY package.json package-lock.json ./
COPY packages ./packages
COPY AgilePlanner.WebReact/package.json ./AgilePlanner.WebReact/

RUN npm ci

# Sources last: editing the frontend re-runs the build, not the install.
COPY AgilePlanner.WebReact ./AgilePlanner.WebReact
RUN npm run build -w agileplanner-web-react
```

The serve stage is unchanged.

### Result

| Scenario | Now | After |
|---|---|---|
| Cold, or `package-lock.json` changed | 48s | 52s |
| **Backend / spec / plugin edit** | ~48s | **5s** |
| Frontend edit | ~48s | ~17s (derived: 5s + the 12s build) |

The cold case is marginally *worse* - more layers to write - and that is the right trade: it happens
when dependencies change, not on every start.

### Evidence it is safe

Both Dockerfiles were built from the same context and produced **the same image ID**
(`17cb1847f234`). The build stage does not contribute to the final image, so restructuring it cannot
change what ships; the identical digest confirms it empirically rather than by argument.

## What this does not fix

- **A frontend edit still pays the Vite build (12s).** That is real work and the only way to avoid it
  is to not build (see the dev-server option below).
- **`npm ci` still re-runs when `package-lock.json` changes.** Correct: the dependencies genuinely
  changed.
- **Cause 2 is untouched**, so `webreact` still comes up after Keycloak and the API. It will still be
  last - just by seconds rather than by a minute.

## Options considered and not recommended

- **`RUN --mount=type=cache,target=/root/.npm npm ci`.** Keeps the package cache warm across builds,
  so `npm ci` re-downloads nothing. It helps, but it still *runs* `npm ci` every time; the layer
  split makes it not run at all. Worth adding on top later, not instead.
- **`COPY --parents packages/*/package.json ./`** (`# syntax=docker/dockerfile:1.7-labs`). The
  precise tool for copying manifests while preserving paths, and it would matter if `packages/` grew
  large enough that copying its sources became expensive. It is 2.0 MB. Not worth a labs-gated
  syntax directive and a hard dependency on a BuildKit frontend, especially with podman as the
  backend here.
- **Running Vite's dev server for the inner loop** (`AddNpmApp` instead of `AddDockerfile`, guarded
  by a flag). This is the *largest* possible win - no image build at all, plus hot module reload -
  and it is genuinely tempting. It is not recommended as the default because the container is where
  `40-render-config.sh` renders `/config.js` and the nginx `/api` proxy, and those are load-bearing:
  a dev loop that never exercises them means the first time anyone sees them fail is in a
  deployment. Reasonable as an opt-in for frontend-only work; not as the thing everybody runs.

## Follow-ups worth separating

- The Dockerfile's header comment ("Plugin frontends live beside their backend project
  (`AgilePlanner.Plugins.*/web`), so the sources this build needs are spread across the repo") is
  **stale** - that is why the root context is justified there. The context still has to be the root
  for the manifest/workspace layout, but the stated reason should be corrected so the next person
  does not re-derive a constraint that no longer applies.
- `deploy/compose.yaml` and `AgilePlanner.Deployments/compose.yaml` build the web image from the
  same root context and inherit the same behaviour. CI and deployment builds are cold anyway, so
  they neither gain nor lose from this - but the Dockerfile is shared, so the change reaches them.
