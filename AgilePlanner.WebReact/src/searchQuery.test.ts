import { describe, expect, it } from "vitest";
import {
  addAlternative,
  addClause,
  addGroup,
  addToAlternative,
  completeKey,
  completeValue,
  emptyFilter,
  formatSearch,
  problemSpan,
  removeClause,
  replaceClause,
  singleProject,
  sortBy,
  tokenAt,
} from "./searchQuery";
import type { SearchFilterDto, SearchNodeDto } from "./types";

const clause = (field: string, op: string, ...values: string[]): SearchNodeDto => ({ field, op, values, negate: false });
const filterOf = (...all: SearchNodeDto[]): SearchFilterDto => ({ all, sort: [] });
const bug = clause("type", "in", "bug");
const mine = clause("assignee", "in", "me");
const theirs = clause("creator", "in", "me");

/**
 * The server's SearchQueryFormatterTests, case for case. The chips write text here and the server
 * reads it, so the two formatters disagreeing would mean a chip that searches for something else.
 */
describe("formatSearch", () => {
  it.each([
    ["tag", "in", "a,b", 'tag:"a,b"'],
    ["sprint", "in", "Sprint 14", 'sprint:"Sprint 14"'],
    ["title", "contains", "1..2", 'title:"1..2"'],
    ["title", "contains", "<b>", 'title:"<b>"'],
    ["title", "contains", "C:\\temp", 'title:"C:\\\\temp"'],
    ["text", "contains", "-not-negated", '"-not-negated"'],
    ["text", "contains", "OR", '"OR"'],
    ["text", "contains", "key:value", '"key:value"'],
  ])("quotes a %s value the server would read as something else: %s", (field, op, value, text) => {
    expect(formatSearch(filterOf(clause(field, op, value)))).toBe(text);
  });

  it("writes a group that shares the search in parentheses", () => {
    const filter = filterOf(clause("is", "in", "open"), {
      values: [],
      negate: false,
      any: [{ all: [clause("assignee", "in", "me")] }, { all: [clause("creator", "in", "me"), clause("type", "in", "bug")] }],
    });

    expect(formatSearch(filter)).toBe("is:open (assignee:me OR creator:me type:bug)");
  });

  it("writes a lone group as a top-level OR", () => {
    const filter = filterOf({
      values: [],
      negate: false,
      any: [{ all: [clause("type", "in", "bug")] }, { all: [clause("type", "in", "story")] }],
    });

    expect(formatSearch(filter)).toBe("type:bug OR type:story");
  });

  it("writes every operator the way it is typed", () => {
    const filter: SearchFilterDto = {
      all: [
        clause("points", "gte", "5"),
        clause("due", "lt", "today"),
        clause("created", "between", "2026-10-01", "2026-10-31"),
        { field: "assignee", op: "has", values: [], negate: true },
        clause("text", "contains", "a", "b"),
      ],
      sort: [
        { field: "due", desc: false },
        { field: "priority", desc: true },
      ],
    };

    expect(formatSearch(filter)).toBe(
      "points:>=5 due:<today created:2026-10-01..2026-10-31 -has:assignee text:a,b sort:due,-priority",
    );
  });

  it("writes free text bare, negated with a dash, and nothing for an empty search", () => {
    expect(formatSearch(filterOf({ ...clause("text", "contains", "checkout timeout"), negate: true }))).toBe(
      '-"checkout timeout"',
    );
    expect(formatSearch(filterOf(clause("text", "contains", "login")))).toBe("login");
    expect(formatSearch(emptyFilter())).toBe("");
  });
});

describe("tokenAt", () => {
  it("is the key while no colon has been typed", () => {
    expect(tokenAt("type:bug ass", 12)).toEqual({ keyStart: 9, end: 12, key: null, valueStart: 9, prefix: "ass" });
  });

  it("starts after the dash of a negated word", () => {
    expect(tokenAt("-ta", 3)).toMatchObject({ keyStart: 1, key: null, prefix: "ta" });
  });

  it("is a value of its key after the colon", () => {
    expect(tokenAt("assignee:al", 11)).toMatchObject({ key: "assignee", valueStart: 9, prefix: "al" });
  });

  it("is the value after the last comma, a comparison or a range", () => {
    expect(tokenAt("state:new,act", 13)).toMatchObject({ key: "state", valueStart: 10, prefix: "act" });
    expect(tokenAt("due:>=to", 8)).toMatchObject({ key: "due", valueStart: 6, prefix: "to" });
    expect(tokenAt("due:2026-10-01..to", 18)).toMatchObject({ key: "due", valueStart: 16, prefix: "to" });
  });

  it("reads a quoted value without its quote, and a comma inside quotes as part of it", () => {
    expect(tokenAt('sprint:"Spr', 11)).toMatchObject({ key: "sprint", valueStart: 7, prefix: "Spr" });
    expect(tokenAt('tag:"a,b', 8)).toMatchObject({ key: "tag", valueStart: 4, prefix: "a,b" });
  });

  it("splits words at parentheses, and runs to the end of the word for replacing", () => {
    expect(tokenAt("(assignee:me OR creator:m)", 25)).toMatchObject({ keyStart: 16, end: 25, key: "creator", prefix: "m" });
    expect(tokenAt("assignee:alice", 11)).toMatchObject({ end: 14, prefix: "al" });
  });

  it("is nothing between words or inside a phrase", () => {
    expect(tokenAt("type:bug ", 9)).toBeNull();
    expect(tokenAt('"checkout ti', 12)).toBeNull();
    expect(tokenAt("", 0)).toBeNull();
  });
});

describe("completing a word", () => {
  it("puts a picked key in place, ready for its value", () => {
    const text = "type:bug -ass is:open";
    expect(completeKey(text, tokenAt(text, 13)!, "assignee")).toEqual({
      text: "type:bug -assignee: is:open",
      cursor: 19,
    });
  });

  it("puts a picked value in place, quoted when it needs to be, with a space at the end", () => {
    const text = "sprint:Spr";
    expect(completeValue(text, tokenAt(text, 10)!, "Sprint 14")).toEqual({ text: 'sprint:"Sprint 14" ', cursor: 19 });

    const middle = "state:new,ac type:bug";
    expect(completeValue(middle, tokenAt(middle, 12)!, "Active")).toEqual({ text: "state:new,Active type:bug", cursor: 16 });
  });
});

describe("chip edits", () => {
  it("builds a group from its first clause and adds alternatives to it", () => {
    let filter = addGroup(addClause(emptyFilter(), bug), mine);
    filter = addAlternative(filter, 1, theirs);
    filter = addToAlternative(filter, 1, 1, clause("is", "in", "open"));

    expect(formatSearch(filter)).toBe("type:bug (assignee:me OR creator:me is:open)");
  });

  it("replaces a clause inside a group without touching the rest", () => {
    const filter = addAlternative(addGroup(emptyFilter(), mine), 0, theirs);
    const next = replaceClause(filter, { index: 0, alternative: 1, inner: 0 }, bug);

    expect(formatSearch(next)).toBe("assignee:me OR type:bug");
    expect(formatSearch(filter)).toBe("assignee:me OR creator:me");
  });

  it("removes an alternative left empty, and a group left with none", () => {
    const filter = addAlternative(addGroup(addClause(emptyFilter(), bug), mine), 1, theirs);

    const one = removeClause(filter, { index: 1, alternative: 0, inner: 0 });
    expect(one.all[1].any).toHaveLength(1);
    expect(removeClause(one, { index: 1, alternative: 0, inner: 0 }).all).toEqual([bug]);
  });

  it("sorts by one field as a column header does", () => {
    expect(formatSearch(sortBy(filterOf(bug), "due", true))).toBe("type:bug sort:-due");
  });
});

describe("singleProject", () => {
  it("is the project a search is confined to at its top level", () => {
    expect(singleProject(filterOf(clause("project", "in", "AGP"), bug))).toBe("AGP");
  });

  it("is nothing when the search could span projects", () => {
    expect(singleProject(filterOf(bug))).toBeNull();
    expect(singleProject(filterOf(clause("project", "in", "AGP", "APOL")))).toBeNull();
    expect(singleProject(filterOf({ ...clause("project", "in", "AGP"), negate: true }))).toBeNull();
    expect(singleProject(addGroup(emptyFilter(), clause("project", "in", "AGP")))).toBeNull();
    expect(singleProject(null)).toBeNull();
  });
});

describe("problemSpan", () => {
  it("is where the server said the search went wrong", () => {
    expect(problemSpan({ at: 9, length: 7, field: "asignee" })).toEqual({ at: 9, length: 7 });
    expect(problemSpan({ at: 4 })).toEqual({ at: 4, length: 0 });
  });

  it("is nothing when the error points nowhere, as a filter sent as data does", () => {
    expect(problemSpan({ at: -1, length: 0 })).toBeNull();
    expect(problemSpan({ zone: "Mars/Olympus" })).toBeNull();
  });
});
