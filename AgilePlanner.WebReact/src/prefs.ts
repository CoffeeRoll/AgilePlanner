/**
 * Central registry of persisted UI preferences. Every localStorage key lives here so names
 * never drift between readers and writers (auth token storage stays in auth.ts - it's a
 * session, not a preference).
 */
export const prefKeys = {
  /** "light" | "dark" */
  theme: "agileplanner.theme",
  /** Last project shown in the sidebar's project section. */
  sidebarProject: "agileplanner.sidebar.project",
  /** "1" | "0" - desktop sidebar collapsed to an icon rail. */
  sidebarCollapsed: "agileplanner.sidebar.collapsed",
  /** JSON array of visible planning panels for a project. */
  planningPanels: (projectId: number) => `agileplanner.planning.panels.${projectId}`,
  /** "1" | "0" - hide completed tasks on the planning page. */
  planningHideCompleted: (projectId: number) => `agileplanner.planning.hideCompleted.${projectId}`,
  /** "default" | "priority" | "dueDate" - display-only card order on the planning page. */
  planningSort: (projectId: number) => `agileplanner.planning.sort.${projectId}`,
  /** "default" | "startDate" - project timeline row order (programs are always start-ordered). */
  timelineOrder: (projectId: number) => `agileplanner.timeline.order.${projectId}`,
  /** "configured" | "assignee" - board lane mode, per board. */
  boardLanes: (boardId: number) => `agileplanner.board.lanes.${boardId}`,
  /**
   * The card type this user last created in a project, seeding the quick-add picker
   * (Specs/QuickAdd.md D3). Per project because projects define their own custom types, so a
   * single global memory would keep offering one that does not exist where you are standing.
   */
  lastCardType: (projectId: number) => `agileplanner.quickadd.lastType.${projectId}`,
};
