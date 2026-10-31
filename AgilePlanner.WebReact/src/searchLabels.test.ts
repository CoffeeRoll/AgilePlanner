import { beforeAll, describe, expect, it } from "vitest";
import { i18n } from "./i18n";
import { DEFAULT_LOCALE } from "./i18n/negotiate";
import { columnsFor, DEFAULT_COLUMNS } from "./searchColumns";
import { chipLabel, fieldLabel, operatorLabel, sortLabel, valueLabel } from "./searchLabels";
import type { SearchFieldDto, SearchNodeDto } from "./types";

/** A few fields as GET search/fields serves them. */
const FIELDS: SearchFieldDto[] = [
  { key: "text", kind: "text", operators: ["contains"], sortable: false, values: [], keywords: [], suggested: false },
  { key: "type", kind: "cardType", operators: ["in"], sortable: true, values: [], keywords: [], suggested: true },
  { key: "assignee", kind: "user", operators: ["in", "has"], sortable: true, values: [], keywords: ["me", "none"], suggested: true },
  { key: "points", kind: "number", operators: ["in", "gt", "gte", "lt", "lte", "between", "has"], sortable: true, values: [], keywords: ["none"], suggested: false },
  { key: "due", kind: "calendarDate", operators: ["in", "gt", "gte", "lt", "lte", "between", "has"], sortable: true, values: [], keywords: ["today", "none"], suggested: false },
  { key: "is", kind: "is", operators: ["in"], sortable: false, values: ["open", "closed", "blocked"], keywords: [], suggested: false },
  { key: "title", kind: "text", operators: ["contains"], sortable: true, values: [], keywords: [], suggested: false },
];

const node = (field: string, op: string, values: string[], negate = false): SearchNodeDto => ({ field, op, values, negate });

beforeAll(async () => {
  await i18n.changeLanguage(DEFAULT_LOCALE);
});

describe("chipLabel", () => {
  it.each([
    [node("type", "in", ["Bug", "Story"]), "Type: Bug or Story"],
    [node("type", "in", ["Bug"], true), "Type is not: Bug"],
    [node("assignee", "in", ["me", "none"]), "Assignee: Me or None"],
    [node("is", "in", ["open", "Blocked"]), "Is: Open or Blocked"],
    [node("points", "gte", ["5"]), "Story points ≥ 5"],
    [node("due", "lt", ["today"]), "Due date < Today"],
    [node("due", "between", ["-7d", "+7d"]), "Due date: 7 days ago to In 7 days"],
    [node("assignee", "has", []), "Assignee is set"],
    [node("assignee", "has", [], true), "Assignee is empty"],
    [node("title", "contains", ["login"]), "Title contains login"],
    [node("text", "contains", ["checkout timeout"]), "“checkout timeout”"],
    [node("text", "contains", ["draft"], true), "Not “draft”"],
  ])("labels %o as %s", (clause, label) => {
    expect(chipLabel(clause, FIELDS)).toBe(label);
  });

  it("shows a field or value the catalog does not know as written", () => {
    expect(chipLabel(node("triage.severity", "in", ["High"]), FIELDS)).toBe("triage.severity: High");
    expect(fieldLabel("triage.severity")).toBe("triage.severity");
  });
});

describe("operator and value labels", () => {
  it("words dates as before and after", () => {
    expect(operatorLabel("gte", "number")).toBe("at least");
    expect(operatorLabel("gte", "calendarDate")).toBe("on or after");
    expect(operatorLabel("has", "calendarDate")).toBe("is set");
  });

  it("labels fixed values and keywords, and leaves data as it is", () => {
    const is = FIELDS.find((f) => f.key === "is");
    const assignee = FIELDS.find((f) => f.key === "assignee");
    expect(valueLabel(is, "CLOSED")).toBe("Closed");
    expect(valueLabel(assignee, "Me")).toBe("Me");
    expect(valueLabel(assignee, "alice")).toBe("alice");
  });

  it("writes the sort keys in order", () => {
    expect(sortLabel([{ field: "priority", desc: true }, { field: "due", desc: false }])).toBe(
      "Sorted by Priority (descending), Due date",
    );
  });
});

describe("columnsFor", () => {
  it("is the default columns when nothing readable is stored", () => {
    expect(columnsFor(null).map((c) => c.key)).toEqual(DEFAULT_COLUMNS);
    expect(columnsFor({ not: "a list" }).map((c) => c.key)).toEqual(DEFAULT_COLUMNS);
  });

  it("keeps the catalog's order and the fixed columns, and drops keys it no longer knows", () => {
    expect(columnsFor(["points", "gone", "assignee"]).map((c) => c.key)).toEqual(["ref", "title", "assignee", "points"]);
  });
});
