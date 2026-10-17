import { describe, expect, it } from "vitest";
import { i18n } from "./index";

describe("the i18n instance", () => {
  /**
   * Casing is the catalog's decision: en-US lowercases the type name mid-sentence. Without the
   * formatter, i18next ignores the format and prints "This Epic groups...".
   */
  it("gives the catalog a lowercase formatter", () => {
    expect(i18n.t("cards.editor.typeLocked", { type: "Epic" })).toBe(
      "This epic groups other items, so its type can't be changed.",
    );
  });
});
