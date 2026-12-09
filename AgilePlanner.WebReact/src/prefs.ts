/**
 * Central registry of persisted UI preferences. Every localStorage key lives here so names
 * never drift between readers and writers (auth token storage stays in auth.ts - it's a
 * session, not a preference).
 *
 * Keys are read and written through `storage.ts`, which is the only module that touches
 * `localStorage` directly. This file names them; that one reaches them safely.
 */
export const prefKeys = {
  /** "light" | "dark" */
  theme: "agileplanner.theme",
  /** Last project shown in the sidebar's project section. */
  sidebarProject: "agileplanner.sidebar.project",
  /** "1" | "0" - desktop sidebar collapsed to an icon rail. */
  sidebarCollapsed: "agileplanner.sidebar.collapsed",
  /**
   * "1" switches the whole app to the en-XA pseudo-locale (i18n/pseudo.ts). Set by hand from the
   * console to check the translation work; nothing in the interface writes it.
   */
  pseudoLocale: "agileplanner.i18n.pseudo",
  /**
   * JSON map of banner id to the `updatedAt` of the version this reader dismissed.
   *
   * Per browser rather than per account: a dismissal is a reading convenience, and storing the
   * VERSION rather than a flag is what makes an edited banner reappear on its own.
   */
  bannerDismissals: "agileplanner.banners.dismissed",
  /**
   * JSON array of visible planning panels for a project, from before layouts. Read once, to open
   * the preset that matches it, then removed.
   */
  planningPanels: (projectId: number) => `agileplanner.planning.panels.${projectId}`,
  /** The planning layout last used in a project: "preset:{id}" or "saved:{id}". */
  planningLayout: (projectId: number) => `agileplanner.planning.layout.${projectId}`,
  /** JSON array of the columns shown in a project when they differ from its layout's, unsaved. */
  planningColumns: (projectId: number) => `agileplanner.planning.columns.${projectId}`,
  /** "1" | "0" - hide completed tasks on the planning page. */
  planningHideCompleted: (projectId: number) => `agileplanner.planning.hideCompleted.${projectId}`,
  /** "default" | "priority" | "dueDate" - display-only card order on the planning page. */
  planningSort: (projectId: number) => `agileplanner.planning.sort.${projectId}`,
  /** "default" | "startDate" - project timeline row order (programs are always start-ordered). */
  timelineOrder: (projectId: number) => `agileplanner.timeline.order.${projectId}`,
  /** JSON array of the container ids collapsed on a project's or program's timeline. */
  timelineCollapsed: (projectId: number) => `agileplanner.timeline.collapsed.${projectId}`,
  /**
   * JSON array of the container ids open in a project's containers outline. Open rather than
   * collapsed, unlike the timeline's, because the outline starts with everything closed.
   */
  containersOpen: (projectId: number) => `agileplanner.containers.open.${projectId}`,
  /** "configured" | "assignee" - board lane mode, per board. */
  boardLanes: (boardId: number) => `agileplanner.board.lanes.${boardId}`,
  /**
   * The card type this user last created in a project, seeding the quick-add picker
   * (Specs/QuickAdd.md D3). Per project because projects define their own custom types, so a
   * single global memory would keep offering one that does not exist where you are standing.
   */
  lastCardType: (projectId: number) => `agileplanner.quickadd.lastType.${projectId}`,
  /**
   * "cards" | "table" - the list/grid toggle on each of the four browse pages.
   *
   * These four were written as bare names (`sprints.view`) directly in the pages, outside this
   * registry and without the `agileplanner.` prefix every other key uses
   * (Specs/CodeQualityReview.md D1). Renaming them here resets the toggle once per user, which is
   * a one-click preference on a page they are already looking at.
   */
  listView: (page: "sprints" | "epics" | "requirements" | "testplans") =>
    `agileplanner.${page}.view`,
  /** The same choice made on a phone, for a page that offers one there (`useListView`). */
  listViewPhone: (page: "sprints" | "epics" | "requirements" | "testplans") =>
    `agileplanner.${page}.view.phone`,
  /**
   * "flow" | "lanes" - the dependency graph's layout, per scope kind (Specs/DependencyGraph.md,
   * "Layouts"): a sprint reads best in lanes and a container in flow, so each remembers its own.
   */
  dependencyLayout: (scopeKind: string) => `agileplanner.dependencies.layout.${scopeKind}`,
  /** "right" | "left" | "below" - where the dependency graph's Sprint lanes puts the backlog. */
  dependencyBacklogAt: "agileplanner.dependencies.backlogAt",
  /**
   * "1" | "0" - whether Sprint lanes gives every sprint that is not completed a lane, empty or not
   * ("1", the default), or only the sprints holding a card.
   */
  dependencyEverySprint: "agileplanner.dependencies.everySprint",
  /** The link type id a link drawn on the dependency graph gets. */
  dependencyLinkType: "agileplanner.dependencies.linkType",
  /** "chips" | "text" - how the search page shows the search. */
  searchMode: "agileplanner.search.mode",
  /** JSON array of the column keys shown in the search results, in any order. */
  searchColumns: "agileplanner.search.columns",
};
