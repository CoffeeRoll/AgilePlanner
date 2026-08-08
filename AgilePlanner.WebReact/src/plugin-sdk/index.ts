/**
 * `@agileplanner/plugin-sdk` — everything a frontend plugin is allowed to depend on.
 *
 * A plugin imports from this module and nothing else in the app; `plugin-boundary.test.ts`
 * fails the build if one reaches past it. That rule is the whole point: what a plugin can
 * reach is what we have to keep working, so it needs to be a list somebody chose rather than
 * whatever happened to be importable.
 *
 * Today this is a barrel over core's own modules and resolves through a path alias
 * (`vite.config.ts`, `tsconfig.json`). It becomes a real package, and then a host-provided
 * runtime resolved through an import map, in later phases — see Specs/FrontendPlugins.md.
 * Plugin source does not change when that happens, which is why plugins import the package
 * specifier now rather than a relative path.
 */

// ---- The contract itself -------------------------------------------------------------
// FrontendPlugin and its slot context types. This file IS the SDK's own source, not a
// re-export: the contract belongs to the SDK, and core's registry imports it from here too.
export type {
  CardSlotContext,
  FrontendPlugin,
  FrontendPluginFactory,
  PluginHost,
  PluginRoute,
  PipelineSlotContext,
  PipelineStepPickerContext,
  ProjectNavItem,
  ProviderChipColor,
  RequirementSlotContext,
  RequirementTabExtension,
} from "./contract";

// ---- Wire types ----------------------------------------------------------------------
// Bulk-exported deliberately: plugins legitimately touch a lot of the DTO surface, and
// enumerating it here would be a list nobody maintains. Type-only, so it costs no runtime.
//
// It does mean core's whole DTO module is contract, which is the same question the backend
// SDK has about AgilePlanner.Dtos (Specs/PluginPublishing.md). Narrow both, or neither,
// before anything is published — not after.
export type * from "../types";

// The four enums in that module are runtime values, so `export type *` above does not carry
// them and a plugin comparing `card.type === CardType.Epic` would fail to compile.
export { CardType, ProjectRole, ProjectType, SprintStatus } from "../types";

// ---- Data ----------------------------------------------------------------------------
// The RTK Query slice itself, so a plugin can call api.injectEndpoints() and own its
// endpoints. That is how the hooks below stop being core's problem in phase 2.
export { api } from "../store/api";

// Hooks plugins use today. Grouped by who will own them once phase 2 moves each plugin's
// endpoints into the plugin — this list is that worklist.
export {
  // → gitea
  useCreateBranchMutation,
  useGetRepoBranchesQuery,
  useGetReposQuery,
  // → wikijs
  usePublishRequirementWikiMutation,
  // → jenkins
  useRunPipelineMutation,
  // → planningpoker
  useApplyPokerPointsMutation,
  useCastPokerVoteMutation,
  useClearPokerVotesMutation,
  useCreatePokerSessionMutation,
  useEndPokerSessionMutation,
  useGetPokerSessionQuery,
  useGetPokerSessionsQuery,
  useRevealPokerVotesMutation,
  useSelectPokerCardMutation,
  // Genuinely shared: core data a plugin reads about the project it is decorating, and the
  // reference graph every provider participates in. These stay.
  useGetEntityResourcesQuery,
  useGetProjectCardsQuery,
  useGetProjectQuery,
  useGetResourceContentQuery,
  useGetResourceProvidersQuery,
  useGetSprintsQuery,
  useRefreshResourceMutation,
} from "../store/api";

// ---- Utilities -----------------------------------------------------------------------
export { apiErrorMessage } from "../apiError";
export { projectFeatures } from "../features";
export { cardRef } from "../labels";
export { canEditProject } from "../permissions";

// ---- Components ----------------------------------------------------------------------
// Host components a plugin may render. CardEditorDialog is the interesting one: it renders
// the plugin registry's card actions, so a plugin that opened its own copy would get a
// second registry. Exporting it from here means a plugin always gets the host's instance —
// the reason the SDK has to be a runtime and not a library once plugins ship separately.
export { default as CardEditorDialog } from "../components/CardEditorDialog";
export { default as CardTypeChip } from "../components/CardTypeChip";
export { default as MarkdownView } from "../components/MarkdownView";
export { default as UserAvatar } from "../components/UserAvatar";

// ---- Pipeline authoring --------------------------------------------------------------
// Jenkinsfile step shapes, used by the gitea plugin's "clone from Gitea" step picker.
// Core-owned only until phase 2 moves it into the Jenkins plugin, which owns pipelines.
export type { PipelineStep } from "../pipelines/jenkinsfile";
