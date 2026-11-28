import { describe, expect, it } from "vitest";
import { isContainer, isMarker, isWorkItem } from "./cardKinds";

describe("card kinds", () => {
  const work = { schedulable: true, canContainChildren: false, timelineMarker: false };
  const container = { schedulable: false, canContainChildren: true, timelineMarker: false };
  const marker = { schedulable: false, canContainChildren: false, timelineMarker: true };

  it("reads each kind from what the server says the type does", () => {
    expect([isWorkItem(work), isContainer(work), isMarker(work)]).toEqual([true, false, false]);
    expect([isWorkItem(container), isContainer(container), isMarker(container)]).toEqual([false, true, false]);
    expect([isWorkItem(marker), isContainer(marker), isMarker(marker)]).toEqual([false, false, true]);
  });
});
