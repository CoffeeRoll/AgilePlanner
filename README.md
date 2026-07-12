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

Integrations are plugins, not core code. The backend defines its contracts in `AgilePlanner.PluginSdk` and loads plugin assemblies dynamically at startup, each in its own load context. The frontend discovers plugin modules under `src/plugins` at build time. The bundled Gitea, Wiki.js, and Jenkins integrations follow exactly the same seams that a third-party plugin would use.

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

The identity provisioner seeds a system administrator and several standard users in the `agileplanner` realm. Sign in as the administrator to create your first project, then add members from the project settings page. Change the seeded passwords before exposing an instance beyond local development.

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
| `AgilePlanner.Plugins.Gitea`, `.Jenkins`, `.WikiJs` | The bundled integration plugins |
| `AgilePlanner.WebReact` | The React and TypeScript web client |
| `AgilePlanner.ServiceDefaults` | Shared Aspire service configuration |
| `AgilePlanner.Tests` | Automated tests |
| `Gitea`, `Jenkins`, `Wiki.js` | Container build files and configuration for the companion services |

## Development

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

Backend tests run with:

```
dotnet run --project AgilePlanner.Tests
```

Frontend tests run from `AgilePlanner.WebReact` with `npm test`.

## License and cost

AgilePlanner is free and open source. You are welcome to run it, self-host it, modify it, and distribute it, for any number of users and for any purpose, including commercial use, at no cost. A `LICENSE` file with the full terms of an OSI-approved open source license should accompany any distribution.
