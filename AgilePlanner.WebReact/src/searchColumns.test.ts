import { describe, expect, it } from "vitest";
import { cardDetailColumns, columnsFor, SEARCH_COLUMNS, sortChoices, type SearchColumn } from "./searchColumns";

const keys = (columns: readonly SearchColumn[]) => columns.map((c) => c.key);

/** A search that sorts by a few fields, as the basic search does. */
const sortsBy =
  (...fields: string[]) =>
  (column: SearchColumn) =>
    !!column.sort && fields.includes(column.sort);

describe("cardDetailColumns", () => {
  it("leaves the ref, type and title to the card's first lines", () => {
    expect(keys(cardDetailColumns(columnsFor(["type", "state", "due"])))).toEqual(["state", "due"]);
  });

  it("keeps the reader's other columns in the menu's order", () => {
    expect(keys(cardDetailColumns(columnsFor(["due", "assignee", "points"])))).toEqual(["assignee", "points", "due"]);
  });
});

describe("sortChoices", () => {
  const canSort = sortsBy("ref", "title", "state", "due", "updated");

  it("offers the shown columns the search can sort by", () => {
    const shown = columnsFor(["state", "creator", "due"]);
    expect(keys(sortChoices(shown, SEARCH_COLUMNS, "due", canSort))).toEqual(["ref", "title", "state", "due"]);
  });

  it("adds the column the results are sorted by when it is not shown", () => {
    const shown = columnsFor(["state"]);
    expect(keys(sortChoices(shown, SEARCH_COLUMNS, "updated", canSort))).toEqual(["ref", "title", "state", "updated"]);
  });

  it("adds nothing for a sort this search cannot offer", () => {
    const shown = columnsFor(["state"]);
    expect(keys(sortChoices(shown, SEARCH_COLUMNS, "points", canSort))).toEqual(["ref", "title", "state"]);
  });
});
