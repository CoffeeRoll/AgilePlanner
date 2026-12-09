# Specs

Design documents for AgilePlanner. Each one records not just what was built but what was
considered and rejected, which is the part that is expensive to reconstruct later.

**Read the status line first.** Every spec carries one under its title:

| Status | Means |
| --- | --- |
| **Implemented** | Built and in the product. The spec describes what is there. |
| **Partial** | Some of it shipped. The spec says which parts. |
| **Design** | Not built. A plan, not a description. |
| **Superseded** | Replaced by another spec. Kept for the reasoning. |
| **Rejected** | Evaluated and decided against, with the conditions that would change the answer. |
| **Reference** | Not a feature spec. Rules or findings. |

The folder is deliberately flat. Roughly 200 references to `Specs/<name>.md` live in source
comments across 135 files, so moving these into subdirectories would mean editing code to
reorganise documentation. This page is the index instead.

---

## Start here

| Spec | Status | What it covers |
| --- | --- | --- |
| [CodeStandards](CodeStandards.md) | Reference | How this codebase is put together: layout, naming, AutoMapper, comments, test conventions. Read before changing anything. |
| [CodeQualityReview](CodeQualityReview.md) | Reference | Pre-release review of all five repositories: security, duplication, structure, SDK gaps. |
| [CodebaseReview](CodebaseReview.md) | Reference | Review of November 2026: state held in memory, what is more complex than it needs to be, and what to build next. |

## Building a plugin

The contract a third party integrates against. Start with PluginSdk, then PluginArchitecture.

| Spec | Status | What it covers |
| --- | --- | --- |
| [PluginSdk](PluginSdk.md) | Implemented | The interfaces a plugin implements, and which bundled plugin implements each. |
| [PluginArchitecture](PluginArchitecture.md) | Implemented | Assembly load contexts, registration, how a plugin owns its own endpoints. |
| [PluginDataAccess](PluginDataAccess.md) | Implemented | Capabilities, grants, the authorizer, and the rule that a plugin can never exceed the acting user. |
| [FrontendPlugins](FrontendPlugins.md) | Implemented | How a plugin's UI ships with its backend and loads into a build that never saw it. |
| [DtoContractPackaging](DtoContractPackaging.md) | Implemented | Which assemblies are the contract, how they are packaged and versioned. |
| [PluginActivation](PluginActivation.md) | Implemented | Enabling and disabling a plugin without a restart. |
| [PluginInstallation](PluginInstallation.md) | Implemented | Installing a plugin from a feed into a running deployment. |
| [PluginPublishing](PluginPublishing.md) | Implemented | Building plugin packages and publishing them to a feed. |
| [LivePluginLoading](LivePluginLoading.md) | Design | Loading a newly installed plugin without restarting the API. |
| [InstalledPluginsLayout](InstalledPluginsLayout.md) | Design | A proposed layout for the installed-plugins screen. |

## Product features

| Spec | Status | What it covers |
| --- | --- | --- |
| [CardTypes](CardTypes.md) | Implemented | Card types as data: capabilities, custom types, subtasks, containment. |
| [CardHierarchy](CardHierarchy.md) | Implemented | Levels of container types, plannable and nestable containers, one parent column, and checklists in place of subtasks. |
| [PlanningLayouts](PlanningLayouts.md) | Implemented | Saved planning-page layouts, containers that move by drag, a browse page per level, and timeline roll-ups. |
| [DependencyGraph](DependencyGraph.md) | Implemented | A graph of the links among a card's, a sprint's, a container's or the backlog's work, edited in place, with checks against the sprint plan. |
| [Programs](Programs.md) | Implemented | Programs as a planning layer over projects. |
| [ProjectIdentity](ProjectIdentity.md) | Implemented | Project keys, card refs, and renaming. |
| [SprintsPage](SprintsPage.md) | Implemented | The sprint browse page. |
| [SprintAndContainerPages](SprintAndContainerPages.md) | Implemented | A job each for the Sprints and Containers pages: tables by default, creating sprints (one or several), and containers as an outline that nests by drag. |
| [Teams](Teams.md) | Design | Optional teams inside a project: sprints and work that belong to a team, pages that open on the reader's teams, and when a program fits better. |
| [EpicsPage](EpicsPage.md) | Implemented | The epic browse page and roll-ups. |
| [ArchivePage](ArchivePage.md) | Implemented | Archived work and restoring it. |
| [Requirements](Requirements.md) | Implemented | Requirement documents and their links to work. |
| [TestPlans](TestPlans.md) | Implemented | Test plans, reusable step sets, and manual runs. |
| [ImportExport](ImportExport.md) | Implemented | Moving work between projects and instances as files. |
| [PlanningPoker](PlanningPoker.md) | Implemented | Estimation sessions. Ships as a plugin. |
| [PipelineEditor](PipelineEditor.md) | Implemented | The visual pipeline editor. Ships with the Jenkins plugin. |
| [QuickAdd](QuickAdd.md) | Partial | One dialog that creates any type into any bucket, replacing the per-project default type. |
| [MobileLayout](MobileLayout.md) | Implemented | Making the installed PWA usable on a phone: capture, a shell that fits, moving work without dragging, and what phones deliberately do not get. |
| [DataView](DataView.md) | Design | One component for the four browse pages: filter bar, sort, table and cards. |
| [Internationalization](Internationalization.md) | Implemented | The locale mechanism, with en-US as the only locale, and what a second locale or a localized plugin would take. |
| [AdvancedSearch](AdvancedSearch.md) | Partial | Searching work items by any field, plugin fields included: a qualifier syntax and a builder over one server-side filter. |
| [Accessibility](Accessibility.md) | Design | Color vision, contrast, keyboard and screen-reader support: what fails today, measured, and the plan. |

## Deployment and identity

| Spec | Status | What it covers |
| --- | --- | --- |
| [ChartDeployment](ChartDeployment.md) | Partial | The Helm charts. **The supported way to deploy.** |
| [Telemetry](Telemetry.md) | Partial | Metrics, Grafana, and a system-health view for administrators. Health endpoints, OTLP collection, Prometheus and Grafana on the realm, and the in-app System health tab are deployed; companion metrics and alerting are next. |
| [ArtifactKeeperDeployment](ArtifactKeeperDeployment.md) | Implemented | The package registry the plugin feed runs on. |
| [ArtifactKeeperMigration](ArtifactKeeperMigration.md) | Design | Retiring the standalone dev registry for the one the chart deploys. |
| [FederatedIdentity](FederatedIdentity.md) | Partial | Where users come from, and what an external directory would take. |
| [TokenStorage](TokenStorage.md) | Design | Moving session tokens out of `localStorage`, so a frontend plugin cannot take them. |
| [WebReactStartup](WebReactStartup.md) | Design | A measured startup improvement for the SPA, not yet applied. |
| [Deployments](Deployments.md) | Superseded | The original deployment-shape analysis. Compose shipped separately; Kubernetes is ChartDeployment. |

## Evaluated and not adopted

Kept so the question does not get researched twice.

| Spec | Status | What it covers |
| --- | --- | --- |
| [SSE](SSE.md) | Rejected | Server-sent events, what they would cost here, and what would flip the answer. |
| [NextcloudDeployment](NextcloudDeployment.md) | Superseded | Nextcloud as a chat and files companion. Written while Mattermost still shipped. |

---

## Things that are true across several specs

Recorded once here rather than repeated in every affected page.

**Mattermost was removed in August 2026.** It appears throughout the older plugin and deployment
specs as a bundled plugin and a companion service. Those mentions are history. The five bundled
plugins are Gitea, Jenkins, Wiki.js, Planning poker and Triage. The chat and calls question is
open again and nothing has replaced it.

**The `deploy/` directory no longer exists.** The compose bundle moved to the
`AgilePlanner.Deployments` repository, and Kubernetes is covered by `ChartDeployment.md`. Older
specs still cite `deploy/compose.*.yaml` paths.

**Nothing is published publicly yet.** Plugin and contract packages live on the development
ArtifactKeeper only, and versions will be reset to 1.0.0 before a first public release, so version
numbers quoted in these specs are development numbers.

## Writing a new one

- One file per subject, named for it, in this folder. Add a row to the table above.
- Open with the title, then the status line, then what the document is for. One status line,
  using a status from the table above: `SpecIndexTests` checks that, and that the row here
  agrees with it.
- Record the options you rejected and why. That is the part nobody can reconstruct later.
- When something ships, update the status line. A spec that still says "Design" after the work
  landed is worse than no spec, because it is confidently wrong.
