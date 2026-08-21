import { describe, expect, it } from "vitest";
import { exportOptionParams, exportScopeParams, filenameFrom } from "./taskTransfer";

describe("exportScopeParams", () => {
  it("names each planning bucket by what it is", () => {
    expect(exportScopeParams({ kind: "project" })).toEqual({ scope: "project" });
    expect(exportScopeParams({ kind: "backlog" })).toEqual({ scope: "backlog" });
    expect(exportScopeParams({ kind: "sprint", sprintId: 7 })).toEqual({ scope: "sprint", sprintId: "7" });
    expect(exportScopeParams({ kind: "epic", epicId: 3 })).toEqual({ scope: "epic", epicId: "3" });
  });

  it("sends the search itself, dropping the filters that are not set", () => {
    // The results page is paged, so the export cannot be "what is on screen". The query travels
    // and the server re-runs it - which also means empty filters must not become empty matches.
    expect(
      exportScopeParams({
        kind: "search",
        query: { search: "login", state: "", type: 1, tag: undefined, assignedUserId: null },
      }),
    ).toEqual({ scope: "search", search: "login", type: "1" });
  });
});

describe("exportOptionParams", () => {
  it("carries the mode and every inclusion", () => {
    expect(
      exportOptionParams({ mode: "minimal", comments: false, links: true, pluginData: false, resources: false }),
    ).toEqual({ mode: "minimal", comments: "false", links: "true", pluginData: "false", resources: "false" });
  });
});

describe("filenameFrom", () => {
  it("takes the server's name, which is the only place that knows the project and the date", () => {
    expect(filenameFrom('attachment; filename="agileplanner-agp-tasks-2026-08-11.json"'))
      .toBe("agileplanner-agp-tasks-2026-08-11.json");
    expect(filenameFrom(null)).toBeNull();
  });
});
