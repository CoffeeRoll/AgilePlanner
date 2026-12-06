import type { ComponentType, ReactElement } from "react";
import type { CardDto, ProjectDto, RequirementDto } from "../types";

/**
 * The major version of this contract, which the app compares against each plugin manifest's
 * `sdk` range before importing its bundle.
 *
 * A major is the promise that everything below keeps working. Once plugins ship separately they
 * are built against a version of this file rather than THIS file, so a plugin can outlive the
 * app it was built for - and the failure, without this check, is a TypeError from somewhere
 * inside the plugin's own render, which reads as the plugin being broken.
 *
 * Raise it when something here changes in a way an existing plugin would not survive.
 *
 * 1 -> 2: the named `PipelineAction` and `PipelineStepPicker` slots were replaced by the generic
 * `slots` mechanism below. A plugin built against 1 declares fields that no longer exist, so the
 * loader skips it with a message rather than letting it fail somewhere inside its own render.
 *
 * 2 -> 3: moved with the contract as a whole, which Specs/PluginPublishing.md requires - one
 * version across both SDKs, both majors moving when either half changes shape. The backend half
 * dropped IWorkItemAccess and IEstimateWriter. Nothing in THIS half changed, and it still has to
 * move: a plugin author sees one contract, and contractVersion.test.ts holds the two numbers
 * together.
 */
export const SDK_MAJOR = 3;

export type ProviderChipColor = "primary" | "secondary" | "success" | "info" | "warning" | "error" | "default";

/** Context handed to requirement-editor extension slots. */
export interface RequirementSlotContext {
  requirement: RequirementDto;
  canEdit: boolean;
}

/** Context handed to card-editor extension slots (e.g. gitea's "Create branch"). */
export interface CardSlotContext {
  card: CardDto;
  canEdit: boolean;
}

/**
 * A contribution to a NAMED extension point.
 *
 * This is how a plugin extends another plugin without core knowing either of them exists. The
 * slot's owner picks the name and defines what context it passes; contributors name the same
 * string. Core only moves components from one to the other.
 *
 * A slot declared here by name (a `PipelineAction`, say) would make core's plugin contract know
 * what a pipeline is, for the benefit of one plugin extending another, and either carry that
 * vocabulary forever or break the contract to remove it.
 *
 * **Name slots with the owning plugin's key**, e.g. `"jenkins:pipeline-action"`. The string is the
 * entire agreement between two plugins, so a bare `"action"` is a collision waiting to happen.
 *
 * The context type is the OWNER's business. Core passes it through untyped; a contributor in a
 * different package declares the shape it expects and structural typing does the rest. That
 * duplication is real and is the price of not making every contributor depend on the owner's
 * package.
 */
export interface SlotContribution<TContext = unknown> {
  /** The extension point's name, namespaced by its owner. */
  slot: string;
  /** Rendered with whatever context the slot's owner supplies. */
  Component: ComponentType<TContext>;
  /** Sort position among contributions to the same slot. Lower renders first; defaults to 100. */
  order?: number;
}

/** One contribution as the slot's owner receives it. */
export interface SlotEntry<TContext = unknown> {
  /** The contributing plugin's key, for React list keys and debugging. */
  key: string;
  Component: ComponentType<TContext>;
}

/**
 * A project-scoped navigation menu item contributed by a plugin. Core items carry orders
 * 10, 20, 30 ... so a plugin can slot anywhere between them; items render sorted by order.
 */
export interface ProjectNavItem {
  /**
   * Text, or a function the host calls each time the menu renders. Only the function follows a
   * change of language: `label: () => host.t("nav.pipelines")`.
   */
  label: string | (() => string);
  /** Instantiated icon element (e.g. <RocketLaunchIcon fontSize="small" />). */
  icon: ReactElement;
  /** Path relative to the project base, e.g. "/pipelines" -> /projects/{id}/pipelines. */
  path: string;
  /** Sort position among nav items (core items use 10, 20, ... 120). */
  order: number;
  /** Optional visibility check (e.g. behind a project feature flag). Defaults to visible. */
  isVisible?: (project: ProjectDto) => boolean;
  /**
   * Left off a phone's menu, below the `sm` breakpoint (Specs/MobileLayout.md D12), for a page that
   * needs a desk's screen. Give its route the same flag. Contract 3.7.0.
   */
  hideOnPhone?: boolean;
}

/** An extra body view for the requirements editor (rendered as a toggle next to
 * Write/Preview - e.g. the wikijs plugin's live "Wiki page" tab). */
export interface RequirementTabExtension {
  /** Stable view-mode id (must not collide with "write"/"preview"). */
  id: string;
  /** Text, or a function the host calls each time it renders, which follows a change of language. */
  label: string | (() => string);
  /**
   * Availability hook, called on every editor render. Plugin order is static (module-level
   * registry), so calling this in a loop keeps React's hook order stable.
   * `show` renders the toggle; `preferred` makes it the default view when it appears.
   */
  usePresence: (ctx: RequirementSlotContext) => { show: boolean; preferred: boolean };
  View: ComponentType<RequirementSlotContext>;
}

/**
 * A page a plugin owns, rendered inside the project layout at `/projects/{id}{path}`.
 *
 * A plugin that contributes a `navItems` entry pointing at `/poker` also contributes the route
 * that renders it - before this existed the menu item was the plugin's and the route was
 * core's, which meant core imported the plugin's page and "adding a plugin is adding a folder"
 * was not quite true.
 */
export interface PluginRoute {
  /** Project-relative, matching ProjectNavItem.path - "/poker" -> /projects/{id}/poker. */
  path: string;
  /** Rendered inside the project layout. Lazy it yourself if it is heavy. */
  Component: ComponentType;
  /**
   * Not rendered on a phone: the host shows its note that the page needs a bigger screen instead,
   * as it does for core's desk pages (Specs/MobileLayout.md D12). Contract 3.7.0.
   */
  hideOnPhone?: boolean;
}

/**
 * What the host hands a plugin when it constructs it.
 *
 * Deliberately an object rather than a set of imports: it is what lets the host give each
 * plugin something SCOPED to that plugin - its settings, later its logger and its endpoint
 * namespace - without the plugin naming itself every time it asks. Adding to this is how the
 * host offers plugins more, without another change to how a plugin is declared.
 */
export interface PluginHost {
  /** The plugin's own id, as declared in its manifest. Scopes anything the host looks up. */
  id: string;

  /**
   * The reader's language, such as "en-US". It changes when the reader picks another, so read
   * it when it is needed rather than once.
   */
  readonly locale: string;

  /**
   * A sentence from this plugin's own catalog, the `locales/<locale>.json` its package ships,
   * for code outside a component. A component uses `useTranslation`, which re-renders when the
   * language changes. Call it when the text is needed: `label: () => host.t("nav.pipelines")`
   * follows a change of language, and `label: host.t("nav.pipelines")` cannot.
   */
  t: PluginTranslate;
}

/**
 * A sentence from a plugin's own catalog. `values` fill its `{{placeholders}}`, and a `count` among
 * them picks the plural form, as in core's catalogs.
 */
export type PluginTranslate = (key: string, values?: Record<string, unknown>) => string;

/**
 * A frontend plugin module: drop a folder with an `index.tsx` under `src/plugins/` whose
 * default export is a FACTORY taking the host and returning one of these. It is auto-registered
 * at startup - no core edits. Each plugin decorates its backend provider (chip color) and may
 * contribute UI slots.
 *
 * The factory shape matters more than it looks. A plain object could only reach host services
 * by importing them and re-stating its own identity at each call; a factory means the host
 * constructs the plugin already scoped to it. It is also the seam that survives plugins moving
 * out of this repo, where "import the host" stops being a thing a plugin can do.
 */
export type FrontendPluginFactory = (host: PluginHost) => FrontendPlugin;

export interface FrontendPlugin {
  /** The backend provider key this plugin decorates (e.g. "gitea"). */
  key: string;

  /** Chip color for references from this provider. */
  chipColor?: ProviderChipColor;

  /** Header action in the requirements editor (e.g. "Edit on Wiki.js"). */
  RequirementAction?: ComponentType<RequirementSlotContext>;

  /** Extra body view in the requirements editor. */
  requirementTab?: RequirementTabExtension;

  /** Action in the card editor's footer (e.g. gitea's "Create branch"). The component
   * decides its own visibility (typically: its provider present for the card's project). */
  CardAction?: ComponentType<CardSlotContext>;

  /**
   * Contributions to named extension points, whether core's or another plugin's.
   *
   * The `any` is deliberate and confined to this one field: core cannot know the context type of
   * a slot a plugin invented, and requiring contributors to widen to `unknown` would cost them
   * the type checking they should have at the point of declaration.
   */
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  slots?: SlotContribution<any>[];

  /** Project-nav menu items owned by this plugin (e.g. the pipelines plugin's "Pipelines"). */
  navItems?: ProjectNavItem[];

  /** Pages owned by this plugin, typically the destinations of its navItems. */
  routes?: PluginRoute[];

  /**
   * The whole plugin stays off phones, below the `sm` breakpoint (Specs/MobileLayout.md D12): the
   * host leaves out its menu items, shows its note in place of its pages, and renders none of its
   * slot contributions, editor actions or requirement view. For a plugin that keeps some of itself
   * on a phone, `hideOnPhone` on a nav item and its route hides one page, and a component asks
   * `useIsPhone()` to hide itself. Contract 3.7.0.
   */
  hideOnPhone?: boolean;
}
