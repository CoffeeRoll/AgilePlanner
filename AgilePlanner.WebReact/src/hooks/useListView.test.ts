import { describe, expect, it } from "vitest";
import { shownView } from "./useListView";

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
