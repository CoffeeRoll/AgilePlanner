import { describe, expect, it } from "vitest";
import { levelPlural } from "./labels";

describe("levelPlural", () => {
  it("shows a seeded plural by its translation", () => {
    expect(levelPlural({ name: "Epic", pluralName: "Epics", pluralNameKey: "cards.levelPlurals.epic" })).toBe("Epics");
  });

  it("shows a renamed plural as stored", () => {
    expect(levelPlural({ name: "Theme", pluralName: "Themes" })).toBe("Themes");
  });

  /** A level from a server without plurals, or one nobody gave a plural, is called by its name. */
  it("falls back to the name", () => {
    expect(levelPlural({ name: "Feature", nameKey: "cards.levels.feature", pluralName: "" })).toBe("Feature");
  });
});
