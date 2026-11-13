import { describe, expect, it } from "vitest";
import { exportFailureMessage, exportOptionParams, exportScopeParams, filenameFrom, importResultText } from "./taskTransfer";
import type { ImportResultDto } from "./types";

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

  it("sends an advanced search as its text, with the time zone its dates mean", () => {
    // The search runs again on the server, so "due:today" has to mean the same day it meant on screen.
    expect(
      exportScopeParams({ kind: "advancedSearch", query: "type:bug due:<today", timeZone: "Europe/Berlin" }),
    ).toEqual({ scope: "search", q: "type:bug due:<today", timeZone: "Europe/Berlin" });
    expect(exportScopeParams({ kind: "advancedSearch", query: "" })).toEqual({ scope: "search", q: "" });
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

describe("importResultText", () => {
  const result = (over: Partial<ImportResultDto>): ImportResultDto => ({
    created: 0,
    replaced: 0,
    joined: 0,
    cardIds: [],
    notices: [],
    ...over,
  });

  it("says what the import did, a sentence per part", () => {
    expect(importResultText(result({ created: 3, firstRef: "AP-10", lastRef: "AP-12", replaced: 1, joined: 2 }))).toBe(
      "Imported 3 tasks as AP-10 to AP-12. 1 existing task replaced. 2 epics joined.",
    );
    expect(importResultText(result({ created: 1 }))).toBe("Imported 1 task.");
  });

  /** The server's notices end in a full stop of their own; joining with ". " printed a second one. */
  it("adds no stop of its own after a server notice", () => {
    const english = "2 link(s) point outside this file and were dropped.";
    const messageCoded = { code: "import.linksDropped", args: { count: 2 }, detail: english };
    const text = importResultText(
      result({ created: 2, notices: [{ kind: "link", message: english, messageCoded, count: 2 }] }),
    );
    expect(text).toBe("Imported 2 tasks. 2 links point outside this file and were dropped.");
    expect(text).not.toContain("..");
  });
});

describe("exportFailureMessage", () => {
  it("reads the server's ProblemDetails rather than showing its JSON", () => {
    const body = JSON.stringify({ title: "Bad Request", status: 400, detail: "The selection holds 6000 items." });
    expect(exportFailureMessage(body)).toBe("The selection holds 6000 items.");
  });

  it("shows a plain-text body as it is, and its own words when there is none", () => {
    expect(exportFailureMessage("Export is switched off.")).toBe("Export is switched off.");
    expect(exportFailureMessage("")).toBe("The export could not be produced.");
  });
});
