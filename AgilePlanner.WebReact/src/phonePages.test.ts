import { describe, expect, it } from "vitest";
import { programHome, shownOn } from "./phonePages";

describe("shownOn", () => {
  const items = [{ name: "board" }, { name: "timeline", hideOnPhone: true }, { name: "team", hideOnPhone: false }];

  it("shows a desktop every entry", () => {
    expect(shownOn(items, false).map((i) => i.name)).toEqual(["board", "timeline", "team"]);
  });

  it("leaves what is hidden from phones off a phone", () => {
    expect(shownOn(items, true).map((i) => i.name)).toEqual(["board", "team"]);
  });
});

describe("programHome", () => {
  it("opens a program at its timeline on a desktop and at its dashboard on a phone", () => {
    expect(programHome(7, false)).toBe("/projects/7/timeline");
    expect(programHome(7, true)).toBe("/projects/7/dashboard");
  });
});
