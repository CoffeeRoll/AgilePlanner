import { describe, expect, it } from "vitest";
import { shownView, storedView } from "./useListView";

describe("storedView", () => {
  it("opens as a table when nothing is stored", () => {
    expect(storedView(null)).toBe("table");
  });

  it("keeps a stored choice", () => {
    expect(storedView("cards")).toBe("cards");
    expect(storedView("table")).toBe("table");
  });

  it("reads anything it does not know as a table", () => {
    expect(storedView("grid")).toBe("table");
    expect(storedView("")).toBe("table");
  });
});

describe("shownView", () => {
  it("shows what was chosen on a wider screen", () => {
    expect(shownView(false, "table")).toBe("table");
    expect(shownView(false, "cards")).toBe("cards");
  });

  it("forces cards on a phone, even where a table was chosen", () => {
    expect(shownView(true, "table")).toBe("cards");
    expect(shownView(true, "cards")).toBe("cards");
  });
});
