
# AgilePlanner

AgilePlanner is a fully open source DevOps and project management stack that you host yourself. It brings agile planning, requirements, test management, source control, documentation, and continuous integration together behind a single sign-on, and it is built to be extended.

The goal is simple: a complete, self-hostable DevOps platform that runs on a wide range of hardware, stays free for any number of users and any use case, and can be adapted to your workflow instead of forcing your workflow to fit the tool.

## Why AgilePlanner

- **Truly self-hostable.** The whole stack, including the companion git, wiki, and CI services, runs on your own infrastructure. Nothing calls home and nothing is gated behind a hosted tier.
- **Free at any scale.** There are no per-seat fees, no user caps, and no feature paywalls. Use it for a two person side project or a large organization, for personal, non-profit, or commercial work.
- **Runs on more hardware.** The platform is containerized and built on cross-platform runtimes, so it runs on x64 and ARM64, on Linux, Windows, and macOS. You are not tied to a single vendor's runtime or a narrow set of supported machines.
- **Extensible by design.** A first-class plugin system on both the backend and the frontend lets you add integrations and UI without forking the core. The bundled Gitea, Wiki.js, and Jenkins integrations are themselves plugins.
- **One identity across everything.** A single Keycloak realm signs users into the planner and into the git, wiki, and CI tools, so access is managed in one place.

## Features

### Planning and tracking

- Projects with selectable starting templates (Kanban, Scrum, Waterfall, Issue Tracker, or Generic) and per-project feature toggles, so every capability below can be turned on or off per project.
- Boards with configurable columns, swimlanes, a by-assignee view, drag and drop, and WIP limits that can be advisory or strictly enforced. Each sprint has its own board, and a combined project board unifies the active sprints.
- Configurable per-task-type workflows. Task state drives completion and board placement, so "done" is defined by your states rather than a fixed last column.
- Backlog and epic management with drag and drop, epic progress rollups, and list reordering.
- Sprints with planning, multiple concurrent active sprints, completion with automatic carryover of unfinished work, and a completed-sprint archive.
- Story points and facilitator-led planning poker rooms. The deck is Fibonacci plus a "needs discussion" and a "not enough information" card, votes stay hidden until revealed, and the agreed estimate applies straight to the task.
- Task priorities, start and due dates, assignees, flags, and blocked markers.
- A timeline (Gantt) view for scheduling epics and tasks by date, with drag to move, resize, and schedule, plus epic completion rollups.

### Requirements and test management

- A requirements editor for capturing what must be built, with markdown bodies, lifecycle statuses, and one-click publishing to the wiki.
- Test plans authored as a grid of steps (description, expected result, notes, and an optional image per step), with a project library of reusable step sets that can be inserted as an editable copy or linked as a live reference that stays in sync.
- Manual test runs that snapshot a plan's steps at start, record a per-step outcome and notes, and roll up to an overall result. Runs remain accurate historical records even after the plan changes.

### Continuous integration and source control

- A visual pipeline editor for authoring Jenkinsfiles without writing Groovy, including a reusable stage library and a "clone from Gitea" step.
- Trigger a pipeline in Jenkins directly from the planner. Runs are attributed to the user who started them through shared single sign-on, and the pipeline definition is synced to the job before each run.
- Create a git branch for a task in the style of a developer panel: pick a repository and base branch, and the new branch is named from the task and linked back to it.

### Connecting the work

- A reference graph links work items to git pull requests, issues, commits, branches, and repositories, to wiki pages, to CI jobs and builds, and to requirements, test plans, test runs, pipelines, other cards, and plain URLs. References carry live status and refresh on demand.
- Cross-project task dependency links, with visibility rules that only surface links whose other end lives in a project you can access.

### Reporting and administration

- Burndown, burnup, and velocity charts. The burnup reflects scope added mid-sprint, and charts can be viewed by story points or by task count.
- Project roles (Admin, Member, and read-only Observer) and project visibility that is either open to any signed-in user in read-only mode or restricted to members.
- System settings to enable or disable plugins instance-wide, and per-project plugin toggles so a project can opt out of an integration it does not need.
- Light and dark themes, and rich markdown rendering with GitHub-flavored markdown, math, and Mermaid diagrams.

## Architecture

AgilePlanner is a set of services orchestrated by .NET Aspire.

| Layer | Technology |
| --- | --- |
| Orchestration | .NET Aspire AppHost |
| API | ASP.NET Core Web API on .NET 10 |
| Web client | React 18, TypeScript, Redux Toolkit and RTK Query, MUI, built with Vite and served by nginx |
| Identity | Keycloak (OpenID Connect), one realm shared by the app and all companion services |
| Database | PostgreSQL with Entity Framework Core migrations applied automatically at startup |
| Container runtime | Docker or Podman |

The web client authenticates against Keycloak and talks to the API through an nginx reverse proxy, so the browser stays single-origin. Database migrations run through a dedicated migration service before the API starts, and an identity provisioner seeds the Keycloak realm, its clients, and the default accounts.

## Bundled integrations

These companion services run as containers alongside the platform, share the same PostgreSQL server and the same Keycloak realm, and are wired up automatically on first run.

- **Gitea** for git hosting, on `http://localhost:3000`.
- **Wiki.js** for documentation, on `http://localhost:3001`.
- **Jenkins** for CI/CD, reached through a single sign-on gateway on `http://localhost:8090`.

Keycloak is published on `https://localhost:8080`. The web application's URL is assigned by Aspire and shown in the Aspire dashboard when the stack starts.

## Extensibility

Integrations are plugins, not core code, and they live in their own repository. The backend defines its contracts in `AgilePlanner.PluginSdk` and loads plugin assemblies at startup, each in its own load context. The frontend fetches a manifest and imports each plugin's bundle at runtime, resolving React, MUI and the SDK through an import map so a plugin shares the app's instances. Gitea, Wiki.js, Jenkins and Planning poker are built against the published SDK packages and installed the same way a third-party plugin is - there is no shortcut they take that anyone else cannot.

See `PLUGINS.md` for the full extension guide, including the resource provider, source control, and pipeline runner interfaces and the frontend slot system.

## Getting started

### Prerequisites

- The .NET 10 SDK and the .NET Aspire workload.
- Docker or Podman for the database, Keycloak, and the companion containers.
- Node.js is required only for frontend development. The web client container builds itself.

### Run the whole stack

From the repository root:

```
dotnet run --project AgilePlanner.AppHost
```

Aspire starts PostgreSQL, Keycloak, the migration service, the identity provisioner, the API, the web client, and the Gitea, Wiki.js, and Jenkins companions. The Aspire dashboard opens automatically and lists every service with its URL and logs. First-run setup of the companion services, including their single sign-on configuration, is automated.

### Default accounts

The identity provisioner seeds a system administrator and several standard users in the `agileplanner` realm. Sign in as the administrator to create your first project, then add members from the project settings page.

The standard users (`member`, `alice`, `bob`) exist so the multi-user flows — planning poker needs several voters — can be exercised on a laptop. Their passwords are literals in the source, so they are opted into by the AppHost and **not** created by a server install: that seeds the administrator alone, with a generated password.

> **Every credential in this repository is a development credential.** The seeded passwords, the
> companion services' client secrets (`gitea-dev-secret` and friends) and the sample registry
> login are all literals in source, published so the stack starts on a laptop with no setup. They
> are not defaults to change later — they are values that must not exist on anything reachable by
> anyone else. A server install generates its own; see [Deploying to a server](#deploying-to-a-server).

### Adding people

Create them in Keycloak, in the `agileplanner` realm — that realm is the user directory for the planner and for every companion service. Nothing else is needed: AgilePlanner creates their profile from their token the first time they sign in, and the same account signs them into Gitea, Wiki.js and Jenkins.

A new account can sign in and see nothing. Project access is separate: a project admin adds them from the project's settings page, where they will appear in the member picker once they have signed in at least once. System administrators are users holding the realm role `admin`.

## Deploying to a server

The Aspire command above is for development. To run AgilePlanner on a Linux server there is a one-command installer in the **[AgilePlanner.Deployments](https://github.com/CoffeeRoll/AgilePlanner.Deployments)** repository that brings up the whole stack — PostgreSQL, Keycloak, the API, the web client and a TLS-terminating reverse proxy — with Docker Compose.

Tested on Ubuntu Server. Docker is the only prerequisite, and the installer offers to add it.

```bash
git clone https://github.com/CoffeeRoll/AgilePlanner.Deployments.git && cd AgilePlanner.Deployments && ./install.sh
```

It asks for a hostname, a TLS mode and which companion services you want, generates every password, builds the images, runs the database migrations and identity provisioning in order, and prints the URLs and the administrator password when it finishes. Expect the first run to take several minutes while the images build.

### Choosing a TLS mode

| `--tls` | What you get | Use when |
| --- | --- | --- |
| `internal` (default) | Caddy's own CA. Browsers warn once. | A LAN box, or a first look |
| `you@example.com` | A Let's Encrypt certificate, renewed automatically | The hostname is a real, publicly resolvable domain |
| `off` | Plain HTTP | Something else already terminates TLS in front |

```bash
# A public domain with a real certificate
./install.sh --host agp.example.com --tls you@example.com

# Behind an existing reverse proxy, on a non-default port
./install.sh --host agp.internal --tls off --http-port 8080
```

Everything is served from **one hostname**: the app at `/` and Keycloak at `/auth`. That means one DNS record and one certificate.

### Companion services

The bundled integrations can be deployed alongside the platform, sharing its PostgreSQL server and its Keycloak realm, so one account signs you into all of them. Pick them at install time, or add them later:

```bash
./install.sh --with all                # Gitea, Wiki.js, Jenkins and ArtifactKeeper
./install.sh --with gitea,jenkins      # or only what you need
./install.sh --without wikijs          # drop one from a running install
```

| Service | Default URL | What it adds |
| --- | --- | --- |
| Gitea | `https://<host>:3000` | Git hosting, branch creation from a task, repo and PR references |
| Wiki.js | `https://<host>:3001` | Documentation, publishing requirements to the wiki |
| Jenkins | `https://<host>:8090` | Pipeline runs triggered from the planner, attributed to the user who clicked |

Each gets its **own port on the same hostname**, behind the same Caddy and the same certificate. Ports rather than paths because Wiki.js 2 cannot run in a subfolder; ports rather than subdomains because those would need a DNS record per service before anything worked at all. Pass `--companion-routing host` to give each its own hostname instead (`git.example.com`, `wiki.`, `ci.`, `chat.`) — which is what anything routing on the Host header, a tunnel included, requires.

Their first-run setup — realm clients, admin accounts, the Wiki.js wizard — runs in the background and takes a few minutes after the installer returns. Single sign-on may not be offered on the first page load. Gitea additionally publishes SSH on `2222` for clone URLs, since the host's own `22` is taken.

Two things to know before you enable them:

- **They multiply the resources needed.** Jenkins alone is a JVM with its own memory floor. Together they roughly triple the requirement of the base stack.
- **With `--tls internal` your browser warns once per port**, since each origin is separately untrusted. That includes the wiki pages the requirements editor embeds in an iframe, which stay blank until you have visited the wiki directly and accepted its certificate.

Nothing else changes if you skip them: AgilePlanner runs without any of it, and the plugins can equally be pointed at instances you already have by setting `ResourceProviders__<Name>__BaseUrl` on the API.

### Publishing it on the internet

The installer separates **the origin users reach** from **what Caddy itself serves**, so anything that terminates TLS in front — a Cloudflare Tunnel, an existing reverse proxy, an ingress controller — works without Caddy needing a certificate of its own:

```bash
./install.sh --public-url https://agp.example.com \
             --companion-routing host --companion-domain example.com \
             --with all --tunnel
```

`--public-url` is what everything advertises: Keycloak's issuer, the SPA's login URL, every OAuth redirect URI. Caddy keeps serving plain HTTP on the private hop. Leaving it off is what makes a `--tls off` install advertise `http://` URLs that a browser on an `https://` page then refuses to use.

`--tunnel` adds a `cloudflared` container. `cloudflared.md` in the deployment bundle has the ingress mapping, how to close the host ports entirely, and the limits a tunnel imposes — notably a 100 MB cap on `git push` over HTTPS, and that git over SSH cannot traverse a tunnel at all.

### Upgrading

```bash
git pull && ./install.sh --upgrade
```

Migrations run before the new API starts. `.env` is reused, so passwords and the hostname survive. Note that **rolling back across a database migration is not supported** — the schema moves forward only.

### Day-to-day

```bash
# from the AgilePlanner.Deployments checkout
docker compose logs -f          # follow logs
docker compose ps               # what is running
docker compose down             # stop (data is kept in volumes)
./install.sh --reset            # start over, DELETING all data
```

### Back up before you need to

Nothing is backed up automatically. Two things matter:

```bash
# The database — both AgilePlanner's data and Keycloak's realm live here
docker compose exec -T postgres pg_dumpall -U agileplanner > agileplanner-backup.sql

# .env — the passwords. Without it you cannot reach your own database.
```

### Notes

- **`.env` holds every generated password** and is git-ignored. Back it up with your data.
- Keycloak runs in production mode against PostgreSQL, not the `start-dev` in-memory mode used for local development.
- The installer records your choices in `.env`, including which compose files make up the stack. After it has run, plain `docker compose` commands in that directory act on exactly what was installed.
- Other deployment options, including a Helm chart for Kubernetes, are described in [`Specs/Deployments.md`](Specs/Deployments.md) and [`Specs/ChartDeployment.md`](Specs/ChartDeployment.md). The chart itself lives in `AgilePlanner.Charts/`.

## Project layout

| Path | Purpose |
| --- | --- |
| `AgilePlanner.AppHost` | Aspire orchestration: defines and wires every service and container |
| `AgilePlanner.ApiService` | The main Web API |
| `AgilePlanner.ApiMigrationService` | Applies database migrations before the API starts |
| `AgilePlanner.DataAccess.PlannerContext` | Entity Framework Core context, entities, and migrations |
| `AgilePlanner.Dtos` and `AgilePlanner.Profiles` | Data transfer objects and mapping profiles |
| `AgilePlanner.IdentityProvisioner` | Seeds the Keycloak realm, clients, and default users |
| `AgilePlanner.PluginSdk` | Plugin contracts for the backend |
| `AgilePlanner.PluginSdk`, `.Data` | The plugin contract, published as NuGet packages. Plugins themselves live in the `AgilePlanner.Plugins` repository and are installed at runtime |
| `AgilePlanner.WebReact` | The React and TypeScript web client |
| `AgilePlanner.ServiceDefaults` | Shared Aspire service configuration |
| `AgilePlanner.Tests` | Automated tests |
| `deploy` | Single-host Docker Compose deployment: installer, stack, reverse proxy |
| `charts/` | Pointer only — the Helm chart moved to `AgilePlanner.Charts/` |
| `Gitea`, `Jenkins`, `Wiki.js` | Container build files and configuration for the companion services |

## Development

[`Specs/CodeStandards.md`](Specs/CodeStandards.md) covers where new code belongs, how type
conversions are done (always an AutoMapper profile), and how dependency versions are kept in step
across the two repositories. Worth reading before adding a project, a profile, or a package.

Build the backend:

```
dotnet build AgilePlanner.slnx
```

Work on the web client:

```
cd AgilePlanner.WebReact
npm install
npm run dev
```

When you change the data model, add a migration from the data access project with `dotnet ef migrations add <Name>`. Migrations apply automatically the next time the stack starts.

## Testing

Backend unit tests run with:

```
dotnet test --project AgilePlanner.Tests
```

`global.json` pins the .NET 10 SDK and names the test runner, so this works whichever other SDKs
are installed. One class at a time: add `--filter-class AgilePlanner.Tests.BannerTests`.

Every pull request runs the same things (`.github/workflows/ci.yml`): the build, with warnings as
errors; these tests, with a PostgreSQL beside them so the database-gated ones run; and the web
client's typecheck, tests, lint and build.

Frontend tests run from `AgilePlanner.WebReact` with `npm test`.

A handful of backend tests skip themselves rather than run, and say so: the plugin installer tests
need a real NuGet v3 feed to install from, so they are gated on `AGP_TEST_PLUGIN_FEED` (set it to a
feed's `index.json`) and `AGP_TEST_PLUGIN_CATALOG`. Skipping loudly is deliberate. A test that
passed quietly while its subject was unreachable would be worse than one that is visibly not
running.

### Integration tests

`AgilePlanner.IntegrationTests` is a separate project, and the command above does not include it.
It brings up the whole stack through the AppHost, waits for the realm to be provisioned, signs in
as the seeded `admin` user, and calls the API with a token Keycloak actually issued. Nothing needs
to be running first. It starts and stops everything itself:

```
dotnet run --project AgilePlanner.IntegrationTests
```

So it needs a container runtime (Docker Desktop, or Podman exposing the Docker socket) and takes a
couple of minutes, longer on a cold image cache. That is the reason it is a separate project:
`dotnet build` and the unit tests stay fast and runnable on any machine that can compile the code.

Visual Studio's Test Explorer discovers every test project in the solution, so Run All includes
these and spends those minutes starting containers. When they fail and the unit tests pass, the
thing to read is the run's own output: it carries the API's logs, the provisioner's, and every
container's, which is usually enough to tell a stack that did not come up from a deployment-shaped
defect that only shows through a real token.

### Browser tests

The same project drives the web app in a browser, through [Playwright](https://playwright.dev/dotnet/),
signed in through the app's own form. Every page is behind sign-in, so these are how a change to
one is checked without deploying it. There is a test class for each part of the app:

| Class | What it covers |
| --- | --- |
| `PageTests` | Every page opens, with its heading, without an error |
| `SignInTests`, `ShellTests` | Signing in; the quick search, the account menu, the sidebar |
| `DashboardTests` | Making a project, favorites, a project's figures, my assigned work |
| `PlanningTests`, `SprintsTests`, `EpicsTests` | The backlog, sprints and epics, and moving work between them |
| `BoardTests` | Cards on the board, columns, swimlanes, WIP limits, flags |
| `CardEditorTests`, `CardPageTests` | Editing a card, and every part of a card on its own page |
| `RequirementsTests`, `TestPlanTests` | Requirements; test plans and their runs |
| `TimelineTests`, `ReportsTests`, `ArchiveTests` | The timeline, a sprint's report, the archive |
| `ProjectSettingsTests`, `SystemSettingsTests`, `ProfileTests` | Settings, tab by tab |
| `ProgramTests` | Programs and their child projects |
| `PermissionsTests` | What members, observers and outsiders can see and do |
| `SearchTests` | Both search modes, and exporting a search |
| `SearchBuilderTests` | The advanced search's builder: filters, exclusions, "any of" groups, the text it stands for, sorting, columns, paging |

To run one class:

```
dotnet test --project AgilePlanner.IntegrationTests --filter-class AgilePlanner.IntegrationTests.BoardTests
```

- **Each test makes what it needs through the API**, in a project of its own, so none depends
  on another. Tests that change the whole instance (system settings, the administrator's
  profile) put back what they changed.
- **Most sign in as `admin`;** `PermissionsTests` signs in as the ordinary accounts the identity
  provisioner seeds (`member`, `alice`, `bob`).
- **The first run installs Chromium**, Playwright's own build of about 170 MB, into
  `%LOCALAPPDATA%\ms-playwright` (`~/.cache/ms-playwright` elsewhere). Later runs reuse it.
- **The stack uses the ports the AppHost declares**, because the web app is told Keycloak is at
  `https://localhost:8080`. Stop a stack started by hand before running these, or tell them to
  use it (below).
- **Set `AGP_TEST_STACK=running` to use a stack that is already up**, started with
  `dotnet run --project AgilePlanner.AppHost`. A run then takes seconds instead of minutes, which
  is the way to work while writing a test. The running API holds its assemblies open, so build
  only the test project (`dotnet build AgilePlanner.IntegrationTests
  -p:BuildProjectReferences=false`) and test with `--no-build`. The stack's web image is built
  when the AppHost starts, so restart it after changing the web app.
- **Every browser test also fails on an uncaught error in the page, or a server error from the
  API**, whatever its own steps check.
- **Set `AGP_E2E_HEADED=1` to watch** the browser instead of running it hidden.
- **A failing test leaves a screenshot and a trace** in `TestResults/e2e` beside the test
  assembly. `pwsh bin/Debug/net10.0/playwright.ps1 show-trace <file>.zip` replays it step by
  step, with the page and its network requests at each one.

## License and cost

AgilePlanner is free and open source under the Apache License 2.0. You are welcome to run it, self-host it, modify it, and distribute it, for any number of users and for any purpose, including commercial use, at no cost. See the [`LICENSE`](LICENSE) file for the full terms.
