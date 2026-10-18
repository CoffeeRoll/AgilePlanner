import { beforeAll, describe, expect, it } from "vitest";
import { i18n } from "./i18n";
import { pluginOptionText, pluginText } from "./pluginText";

const TRIAGE = "AgilePlanner.Plugins.Triage";

describe("text core shows for a plugin", () => {
  beforeAll(() => {
    i18n.addResourceBundle("en-US", TRIAGE, {
      fields: {
        title: "Triage (from the catalog)",
        outcome: { label: "Outcome", options: { "Needs info": "Waiting on the reporter", "v1.2": "Version one point two" } },
      },
    });
  });

  it("uses the plugin's own words when its catalog has the key", () => {
    expect(pluginText(TRIAGE, "fields.title", "Triage")).toBe("Triage (from the catalog)");
    expect(pluginText(TRIAGE, "fields.outcome.label", "Triage outcome")).toBe("Outcome");
  });

  /** So nothing a plugin declares can show up blank, or as a key. */
  it("falls back to the English the plugin declared", () => {
    expect(pluginText(TRIAGE, "fields.notes.label", "Triage notes")).toBe("Triage notes");
    expect(pluginText("AgilePlanner.Plugins.Unknown", "fields.title", "Unknown")).toBe("Unknown");
    expect(pluginText(undefined, "fields.title", "No namespace")).toBe("No namespace");
  });

  /** A value is the plugin's data, so a dot in one must not split it into a deeper key. */
  it("translates an option by its value, dots and spaces included", () => {
    expect(pluginOptionText(TRIAGE, "fields.outcome.options", "Needs info")).toBe("Waiting on the reporter");
    expect(pluginOptionText(TRIAGE, "fields.outcome.options", "v1.2")).toBe("Version one point two");
  });

  it("shows an option's own value when the catalog does not name it", () => {
    expect(pluginOptionText(TRIAGE, "fields.outcome.options", "Rejected")).toBe("Rejected");
    expect(pluginOptionText(TRIAGE, "fields.severity.options", "High")).toBe("High");
    expect(pluginOptionText(null, "fields.outcome.options", "Needs info")).toBe("Needs info");
  });
});
