import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { i18n } from "./i18n";
import { DEFAULT_LOCALE } from "./i18n/negotiate";
import { columnLabel, columnsFor, DEFAULT_COLUMNS, pluginColumns, pluginValue } from "./searchColumns";
import { chipLabel, fieldLabel, operatorLabel, pluginHeading, sortLabel, valueLabel } from "./searchLabels";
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

/** A plugin's select, listed most severe first, as the Triage plugin declares it. */
const SEVERITY: SearchFieldDto = {
  key: "triage.severity",
  kind: "select",
  operators: ["in", "gt", "gte", "lt", "lte", "between", "has"],
  sortable: true,
  values: ["Critical", "High", "Medium", "Low"],
  keywords: ["none"],
  suggested: false,
  plugin: { provider: "triage", providerName: "Triage", package: "test.triage", label: "Severity", projectIds: [1] },
};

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

describe("a plugin's fields", () => {
  it("are named by what the plugin declared while its catalog has nothing", () => {
    expect(fieldLabel("triage.severity", [SEVERITY])).toBe("Severity");
    expect(chipLabel(node("triage.severity", "gte", ["high"]), [...FIELDS, SEVERITY])).toBe("Severity ≥ High");
    expect(sortLabel([{ field: "triage.severity", desc: true }], [SEVERITY])).toBe("Sorted by Severity (descending)");
    expect(pluginHeading(SEVERITY.plugin!)).toBe("Triage");
  });

  describe("with the plugin's catalog", () => {
    beforeAll(() => {
      i18n.addResourceBundle(DEFAULT_LOCALE, "test.triage", {
        fields: { title: "Triage board", severity: { label: "How bad", options: { High: "Bad" } } },
      });
    });
    afterAll(() => {
      i18n.removeResourceBundle(DEFAULT_LOCALE, "test.triage");
    });

    it("are named, headed and valued from it", () => {
      expect(fieldLabel("triage.severity", [SEVERITY])).toBe("How bad");
      expect(pluginHeading(SEVERITY.plugin!)).toBe("Triage board");
      expect(valueLabel(SEVERITY, "high")).toBe("Bad");
      expect(valueLabel(SEVERITY, "Low")).toBe("Low");
    });
  });

  it("each have a column, sorted with the most significant first", () => {
    const [column] = pluginColumns([...FIELDS, SEVERITY]);
    expect(column).toMatchObject({ key: "triage.severity", sort: "triage.severity", firstClickDescending: true });
    expect(columnLabel(column!)).toBe("Severity");
    expect(columnsFor(["title", "triage.severity"], [SEVERITY]).map((c) => c.key)).toEqual(["ref", "title", "triage.severity"]);
    // Until the fields load, or once the plugin is off everywhere, the column is not offered.
    expect(columnsFor(["title", "triage.severity"]).map((c) => c.key)).toEqual(["ref", "title"]);
  });

  it("sort a select that is not a scale as the plugin lists it", () => {
    const outcome: SearchFieldDto = { ...SEVERITY, key: "triage.outcome", operators: ["in", "has"], values: ["Pending", "Accepted"] };
    expect(pluginColumns([outcome])[0]).toMatchObject({ sort: "triage.outcome", firstClickDescending: false });
  });

  it("show what is stored, and nothing where the plugin is off", () => {
    const card = (projectId: number, pluginState: string | null) => ({ projectId, pluginState });
    expect(pluginValue(SEVERITY, card(1, '{"triage":{"severity":"High"}}'))).toBe("High");
    expect(pluginValue({ ...SEVERITY, key: "triage.score" }, card(1, '{"triage":{"score":7}}'))).toBe("7");
    expect(pluginValue(SEVERITY, card(2, '{"triage":{"severity":"High"}}'))).toBeNull();
    expect(pluginValue(SEVERITY, card(1, '{"other":{"severity":"High"}}'))).toBeNull();
    expect(pluginValue(SEVERITY, card(1, '{"triage":"High"}'))).toBeNull();
    expect(pluginValue(SEVERITY, card(1, "not json"))).toBeNull();
    expect(pluginValue(SEVERITY, card(1, null))).toBeNull();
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
