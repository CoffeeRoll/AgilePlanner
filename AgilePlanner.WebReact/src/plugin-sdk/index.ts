/**
 * `@agileplanner/plugin-sdk` - everything a frontend plugin is allowed to depend on.
 *
 * A plugin imports from this module and nothing else in the app; `plugin-boundary.test.ts`
 * fails the build if one reaches past it. That rule is the whole point: what a plugin can
 * reach is what we have to keep working, so it needs to be a list somebody chose rather than
 * whatever happened to be importable.
 *
 * Today this is a barrel over core's own modules and resolves through a path alias
 * (`vite.config.ts`, `tsconfig.json`). It becomes a real package, and then a host-provided
 * runtime resolved through an import map, in later phases - see Specs/FrontendPlugins.md.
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
  PluginTranslate,
  ProjectNavItem,
  ProviderChipColor,
  RequirementSlotContext,
  RequirementTabExtension,
  SlotContribution,
  SlotEntry,
} from "./contract";

// A value, not a type: the loader compares it against each plugin manifest's `sdk` range.
export { SDK_MAJOR } from "./contract";

// ---- Wire types ----------------------------------------------------------------------
// Bulk-exported deliberately: plugins legitimately touch a lot of the DTO surface, and
// enumerating it here would be a list nobody maintains. Type-only, so it costs no runtime.
//
// It does mean core's whole DTO module is contract, which is the same question the backend
// SDK has about AgilePlanner.Dtos (Specs/PluginPublishing.md). Narrow both, or neither,
// before anything is published - not after.
export type * from "../types";

// The four enums in that module are runtime values, so `export type *` above does not carry
// them. CardType names the seeded types' ids; ask what a card is with the helpers below instead
// of comparing it, so a project's own types answer too.
export { CardType, ProjectRole, ProjectType, SprintStatus } from "../types";

// What a card is, by its type's level: work, a container, or a marker (Specs/CardHierarchy.md).
export { isContainer, isMarker, isWorkItem } from "../cardKinds";

// ---- Data ----------------------------------------------------------------------------
// The RTK Query slice itself, so a plugin can call api.injectEndpoints() and own its
// endpoints, rather than core declaring hooks on its behalf.
export { api } from "../store/api";

// Core data a plugin reads about the project it is decorating, and the reference graph every
// provider participates in. Each plugin's OWN endpoints live in that plugin's endpoints.ts and
// are injected into the slice above, so this list is only what is genuinely shared.
export {
  useGetEntityResourcesQuery,
  useGetProjectCardsQuery,
  useGetProjectQuery,
  useGetResourceContentQuery,
  useGetResourceProvidersQuery,
  useGetSprintsQuery,
  useRefreshResourceMutation,
} from "../store/api";

// ---- Utilities -----------------------------------------------------------------------
// apiMessageText shows a MessageDto (a coded message inside a successful response) the way
// apiErrorMessage shows a refusal: from the catalog when it has the code, else the English.
export { apiErrorMessage, apiMessageText } from "../apiError";

// ---- Text --------------------------------------------------------------------------
// Core's own useTranslation and Trans, bound to the plugin's namespace, so a plugin can do with
// its words whatever core can (AgilePlanner.Plugins/Specs/Internationalization.md 2.2). Through
// the SDK rather than react-i18next, which stays out of the shared modules: imported directly,
// its version would become part of this contract.
export { Trans, useTranslation } from "./text";
export type { TransProps } from "./text";
export { ciStatusInfo, isCiBuilding, isCiFail, isCiPass } from "../ciStatus";
export { projectFeatures } from "../features";
export { formatDate, formatList, timeAgo } from "../format";
export type { DateFormat } from "../format";
export { cardRef } from "../labels";
export { canEditProject } from "../permissions";

// ---- Phones -------------------------------------------------------------------------
// The one question core asks before a layout switches for a phone (Specs/MobileLayout.md D1),
// and the dialog that fills a phone's screen (D4). A plugin page asks the same question and gets
// the same answer, so a plugin's screens change where core's do, and nowhere else: a desktop sees
// no difference (D11).
export { useIsPhone } from "../hooks/useIsPhone";
export { default as ResponsiveDialog } from "../components/ResponsiveDialog";

// ---- Components ----------------------------------------------------------------------
// Host components a plugin may render. CardEditorDialog is the interesting one: it renders
// the plugin registry's card actions, so a plugin that opened its own copy would get a
// second registry. Exporting it from here means a plugin always gets the host's instance -
// the reason the SDK has to be a runtime and not a library once plugins ship separately.
export { default as CardEditorDialog } from "../components/CardEditorDialog";
export { default as CardTypeChip } from "../components/CardTypeChip";
export { default as MarkdownView } from "../components/MarkdownView";
export { default as ReferencesPanel } from "../components/ReferencesPanel";
export { default as UserAvatar } from "../components/UserAvatar";

// ---- Slots ------------------------------------------------------------------------------
// A plugin that hosts a surface other plugins extend reads its own slot and renders what it
// finds. The Jenkins plugin owns the pipeline editor and reads "jenkins:pipeline-step-picker";
// the gitea plugin contributes to that name. Core knows neither.
//
// A slot is a string its owner chooses, so "plugins extending plugins" does not route through
// core's contract, and adding an extension point costs no core change at all.
//
// It works for the same reason CardEditorDialog above does: there is one registry, the host's,
// and the SDK is how you reach it.
export { slotContributions } from "../plugin-registry";

// Core's own extension points (Specs/CodeQualityReview.md B7).
export { CoreSlots } from "./coreSlots";
export type {
  CoreSlotContext,
  BoardSlotContext,
  DashboardSlotContext,
  SprintSlotContext,
  ProjectSettingsSlotContext,
} from "./coreSlots";
