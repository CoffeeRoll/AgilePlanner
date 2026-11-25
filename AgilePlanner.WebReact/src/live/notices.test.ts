import { describe, expect, it } from "vitest";
import { RESYNC, coreChanges, staleTags } from "./notices";

describe("staleTags", () => {
  it("reloads cards for a card change", () => {
    expect(staleTags([{ kind: "card", id: "1", action: "updated" }])).toEqual(["Cards"]);
  });

  it("reloads sprints and cards for a sprint change, since completing one moves cards", () => {
    expect(staleTags([{ kind: "sprint", id: "7", action: "completed" }])).toEqual(["Cards", "Sprints"]);
  });

  it("reloads everything for a resync", () => {
    expect(staleTags([RESYNC])).toEqual(["Cards", "Sprints"]);
  });

  it("reloads nothing of core's for a plugin's notice", () => {
    expect(staleTags([{ kind: "plugin", plugin: "planningpoker", topic: "session", id: "3", action: "updated" }])).toEqual([]);
  });

  it("names each tag once however many notices ask for it", () => {
    const notices = Array.from({ length: 50 }, (_, i) => ({ kind: "card", id: String(i), action: "updated" }));
    expect(staleTags(notices)).toEqual(["Cards"]);
  });
});

describe("coreChanges", () => {
  it("counts the notices about core's data and not plugins'", () => {
    expect(
      coreChanges([
        { kind: "card", action: "updated" },
        { kind: "sprint", action: "created" },
        { kind: "plugin", action: "updated" },
      ]),
    ).toBe(2);
  });
});
