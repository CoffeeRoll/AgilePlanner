import { describe, expect, it } from "vitest";
import { columnsOf, columnDtos, parseColumns, presetFromOldPanels, presets, sameColumns, type ColumnSpec } from "./planningLayouts";
import type { HierarchyLevelDto, PlanningLayoutDto } from "./types";

const level = (id: number, rank: number, name: string): HierarchyLevelDto => ({ id, rank, name, pluralName: `${name}s` });
const FEATURE = level(2, 1, "Feature");
const EPIC = level(3, 2, "Epic");

describe("presets", () => {
  it("offers the backlog and sprints alone when containers are off", () => {
    expect(presets(false, [FEATURE, EPIC], [FEATURE]).map((p) => p.id)).toEqual(["backlogAndSprints"]);
  });

  it("builds the rest from the levels the project uses", () => {
    const list = presets(true, [FEATURE, EPIC], [FEATURE]);

    expect(list.map((p) => p.id)).toEqual(["backlogAndSprints", "sprintsAndTop", "breakdown", "planLevel"]);
    expect(list[1].columns).toEqual([{ kind: "backlog" }, { kind: "sprints" }, { kind: "level", levelId: 3 }]);
    expect(list[2].columns).toEqual([{ kind: "level", levelId: 3 }, { kind: "level", levelId: 2 }, { kind: "backlog" }]);
    expect(list[3].columns).toEqual([{ kind: "level", levelId: 2 }, { kind: "sprints" }]);
  });

  it("leaves out a preset that needs a level the project lacks", () => {
    expect(presets(true, [EPIC], []).map((p) => p.id)).toEqual(["backlogAndSprints", "sprintsAndTop"]);
  });
});

describe("saved layouts", () => {
  it("round-trip their columns, skipping a kind this client does not know", () => {
    const saved = {
      columns: [{ kind: "level", levelId: 3 }, { kind: "burndown" }, { kind: "backlog" }],
    } as unknown as PlanningLayoutDto;
    const columns = columnsOf(saved);

    expect(columns).toEqual([{ kind: "level", levelId: 3 }, { kind: "backlog" }]);
    expect(columnDtos(columns)).toEqual([{ kind: "level", levelId: 3 }, { kind: "backlog" }]);
  });

  it("compare by what they show, in order", () => {
    const a: ColumnSpec[] = [{ kind: "backlog" }, { kind: "level", levelId: 3 }];

    expect(sameColumns(a, [{ kind: "backlog" }, { kind: "level", levelId: 3 }])).toBe(true);
    expect(sameColumns(a, [{ kind: "level", levelId: 3 }, { kind: "backlog" }])).toBe(false);
  });
});

describe("parseColumns", () => {
  it("reads columns back and refuses anything else", () => {
    expect(parseColumns([{ kind: "sprints" }, { kind: "level", levelId: 2 }])).toEqual([{ kind: "sprints" }, { kind: "level", levelId: 2 }]);
    expect(parseColumns([{ kind: "level" }])).toBeNull();
    expect(parseColumns([])).toBeNull();
    expect(parseColumns({ kind: "backlog" })).toBeNull();
  });
});

describe("presetFromOldPanels", () => {
  it("opens the preset that matches the columns shown before layouts", () => {
    expect(presetFromOldPanels(["backlog", "sprints", "epics"])).toBe("sprintsAndTop");
    expect(presetFromOldPanels(["backlog", "sprints"])).toBe("backlogAndSprints");
    expect(presetFromOldPanels("nonsense")).toBeNull();
  });
});
