import type { HierarchyLevelDto, PlanningLayoutColumnDto, PlanningLayoutDto } from "./types";

/**
 * What the planning page shows, as columns: the backlog, the sprints (boards on a project with
 * sprints off), or the containers on one level (Specs/PlanningLayouts.md, "What a layout is").
 * A column names a level by id, never a project, sprint or card, so a layout works anywhere.
 */
export type ColumnSpec = { kind: "backlog" } | { kind: "sprints" } | { kind: "level"; levelId: number };

export const MAX_COLUMNS = 3;

export const BACKLOG: ColumnSpec = { kind: "backlog" };
export const SPRINTS: ColumnSpec = { kind: "sprints" };
export const levelColumn = (level: { id: number }): ColumnSpec => ({ kind: "level", levelId: level.id });

/** One value per column a layout could hold, so the same column is never shown twice. */
export const columnKey = (c: ColumnSpec): string => (c.kind === "level" ? `level:${c.levelId}` : c.kind);

/** The built-in layouts, built from the project rather than stored. */
export type PresetId = "backlogAndSprints" | "sprintsAndTop" | "breakdown" | "planLevel";

export interface Preset {
  id: PresetId;
  columns: ColumnSpec[];
  /** The level a preset is named for: the top one, or the one it plans. */
  level?: HierarchyLevelDto;
}

/**
 * The presets that fit a project (Specs/PlanningLayouts.md, "Presets"): backlog and sprints
 * always; with containers on, the same plus the top level, a breakdown of the top two levels into
 * the backlog when there are two, and the lowest plannable level against the sprints. A preset
 * that needs a level the project does not use is not offered.
 *
 * @param levels The project's container levels, lowest first.
 * @param plannable Those of them with a plannable type, lowest first.
 */
export function presets(containers: boolean, levels: readonly HierarchyLevelDto[], plannable: readonly HierarchyLevelDto[]): Preset[] {
  const list: Preset[] = [{ id: "backlogAndSprints", columns: [BACKLOG, SPRINTS] }];
  const top = levels.at(-1);
  if (!containers || !top) return list;
  list.push({ id: "sprintsAndTop", columns: [BACKLOG, SPRINTS, levelColumn(top)], level: top });
  const next = levels.at(-2);
  if (next) list.push({ id: "breakdown", columns: [levelColumn(top), levelColumn(next), BACKLOG] });
  const low = plannable[0];
  if (low) list.push({ id: "planLevel", columns: [levelColumn(low), SPRINTS], level: low });
  return list;
}

export const presetKey = (id: PresetId) => `preset:${id}`;
export const savedKey = (id: number) => `saved:${id}`;

/** A saved layout's columns as the page shows them; a column of a kind this client lacks is skipped. */
export function columnsOf(layout: PlanningLayoutDto): ColumnSpec[] {
  return layout.columns.flatMap((c): ColumnSpec[] =>
    c.kind === "backlog" ? [BACKLOG] : c.kind === "sprints" ? [SPRINTS] : c.kind === "level" && c.levelId != null ? [{ kind: "level", levelId: c.levelId }] : [],
  );
}

/** Columns as the API takes them. */
export const columnDtos = (columns: readonly ColumnSpec[]): PlanningLayoutColumnDto[] =>
  columns.map((c) => (c.kind === "level" ? { kind: "level", levelId: c.levelId } : { kind: c.kind }));

/**
 * The preset that matches the columns a project showed before layouts, stored as a JSON array of
 * "backlog", "sprints" and "epics". Null when there was no such choice.
 */
export function presetFromOldPanels(raw: unknown): PresetId | null {
  if (!Array.isArray(raw)) return null;
  return raw.includes("epics") ? "sprintsAndTop" : "backlogAndSprints";
}

/**
 * Columns stored in the browser as JSON, if they are columns at all: whatever was there is read
 * leniently, and anything else counts as nothing stored.
 */
export function parseColumns(raw: unknown): ColumnSpec[] | null {
  if (!Array.isArray(raw) || raw.length === 0 || raw.length > MAX_COLUMNS) return null;
  const columns = raw.flatMap((c): ColumnSpec[] => {
    if (c?.kind === "backlog") return [BACKLOG];
    if (c?.kind === "sprints") return [SPRINTS];
    if (c?.kind === "level" && typeof c.levelId === "number") return [{ kind: "level", levelId: c.levelId }];
    return [];
  });
  return columns.length === raw.length ? columns : null;
}

export const sameColumns = (a: readonly ColumnSpec[], b: readonly ColumnSpec[]) =>
  a.length === b.length && a.every((c, i) => columnKey(c) === columnKey(b[i]));
