import { describe, expect, it } from "vitest";
import { assignedKeyNotice, duplicateNameNotice, takenKeyNotice } from "./projectIdentity";
import { ProjectType, type ProjectDto, type ProjectKeyCheckDto } from "./types";

const project = (id: number, name: string, type = ProjectType.Generic) =>
  ({ id, name, type, key: "K" }) as ProjectDto;

const check = (over: Partial<ProjectKeyCheckDto>): ProjectKeyCheckDto => ({
  key: "AGP",
  suggested: "AGP",
  available: true,
  requested: true,
  ...over,
});

describe("duplicateNameNotice", () => {
  const projects = [project(1, "Agile Planner"), project(2, "Roadmap", ProjectType.Program)];

  it("matches regardless of case and surrounding space", () => {
    expect(duplicateNameNotice("  agile planner ", projects)).toContain("Agile Planner");
  });

  it("names the kind, so a program does not read as a project", () => {
    expect(duplicateNameNotice("Roadmap", projects)).toContain("program");
  });

  it("says duplicates are allowed - it is a warning, not a rule", () => {
    expect(duplicateNameNotice("Roadmap", projects)).toContain("allowed");
  });

  it("is silent on a free name, and on an empty one", () => {
    expect(duplicateNameNotice("Something else", projects)).toBeNull();
    expect(duplicateNameNotice("   ", projects)).toBeNull();
  });

  it("does not report a project as a duplicate of itself when renaming", () => {
    // Otherwise opening settings and saving anything would warn about the name already in the box.
    expect(duplicateNameNotice("Agile Planner", projects, 1)).toBeNull();
    expect(duplicateNameNotice("Agile Planner", projects, 2)).not.toBeNull();
  });
});

describe("takenKeyNotice", () => {
  it("says what will actually be saved", () => {
    expect(takenKeyNotice(check({ available: false, suggested: "AGP2" }), true))
      .toBe("AGP is already taken - this will be saved as AGP2.");
  });

  it("stays silent about a key that was DERIVED rather than typed", () => {
    // The field is showing AP2 because AP was taken; nobody asked for AP, so there is nothing to
    // warn about.
    expect(takenKeyNotice(check({ requested: false, available: false, key: "AP", suggested: "AP2" }), false))
      .toBeNull();
  });

  it("stays silent on a free key, and before the answer arrives", () => {
    expect(takenKeyNotice(check({}), true)).toBeNull();
    expect(takenKeyNotice(undefined, true)).toBeNull();
  });
});

describe("assignedKeyNotice", () => {
  it("reports a key that changed under the user after the dialog checked", () => {
    // The race the dialog cannot close: somebody else takes AGP while it sits open.
    expect(assignedKeyNotice("AGP", "AGP2")).toBe("AGP was taken, so this was created as AGP2.");
  });

  it("says nothing when the key is the one that was asked for", () => {
    expect(assignedKeyNotice("AGP", "AGP")).toBeNull();
    expect(assignedKeyNotice("agp", "AGP")).toBeNull();
  });

  it("says nothing when no key was asked for", () => {
    // A derived key is whatever the server picked; there was no expectation to violate.
    expect(assignedKeyNotice(null, "AGP2")).toBeNull();
  });
});
