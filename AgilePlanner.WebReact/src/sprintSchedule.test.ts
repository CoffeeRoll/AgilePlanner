import { afterAll, describe, expect, it } from "vitest";
import { SprintStatus, type SprintDto } from "./types";
import { addDays, daysBetween, nextName, nextSprint, overlapping, sprintLength, sprintRun } from "./sprintSchedule";

// West of UTC, where a stored midnight read as local time is the day before. The functions under
// test must not care; components/timeline/dates.test.ts says why this zone.
const zone = process.env.TZ;
process.env.TZ = "America/New_York";
afterAll(() => {
  if (zone === undefined) delete process.env.TZ;
  else process.env.TZ = zone;
});

const sprint = (over: Partial<SprintDto> & { id: number; name: string }): SprintDto => ({
  projectId: 1,
  goal: null,
  startDate: null,
  endDate: null,
  isActive: false,
  status: SprintStatus.Planned,
  committedPoints: null,
  itemCount: 0,
  doneItemCount: 0,
  totalPoints: 0,
  donePoints: 0,
  completedAt: null,
  createdAt: "2027-01-01T00:00:00Z",
  updatedAt: "2027-01-01T00:00:00Z",
  ...over,
});

// A sprint stored the way EditSprintDialog stores one: midnight UTC of each day picked.
const dated = (id: number, name: string, start: string, end: string, over: Partial<SprintDto> = {}) =>
  sprint({ id, name, startDate: `${start}T00:00:00.000Z`, endDate: `${end}T00:00:00.000Z`, ...over });

const fallback = (n: number) => `Sprint ${n}`;

describe("addDays and daysBetween", () => {
  it("count calendar days across a month and a clock change", () => {
    expect(addDays("2027-03-10", 14)).toBe("2027-03-24");
    expect(addDays("2027-01-31", 1)).toBe("2027-02-01");
    expect(daysBetween("2027-03-03", "2027-03-17")).toBe(14);
    expect(daysBetween("2027-10-30", "2027-11-08")).toBe(9);
  });

  it("count a sprint's first and last day in its length", () => {
    expect(sprintLength("2027-03-01", "2027-03-14")).toBe(14);
    expect(sprintLength("2027-03-01", "2027-03-01")).toBe(1);
    expect(sprintLength("2027-03-14", "2027-03-01")).toBe(1);
  });
});

describe("nextName", () => {
  it("raises the last number by one", () => {
    expect(nextName("Sprint 27", ["Sprint 27"], fallback)).toBe("Sprint 28");
    expect(nextName("PI 3.4", ["PI 3.4"], fallback)).toBe("PI 3.5");
    expect(nextName("Sprint 9 (auth)", ["Sprint 9 (auth)"], fallback)).toBe("Sprint 10 (auth)");
  });

  it("keeps leading zeros", () => {
    expect(nextName("Sprint 09", ["Sprint 09"], fallback)).toBe("Sprint 10");
    expect(nextName("S-007", ["S-007"], fallback)).toBe("S-008");
  });

  it("skips a name already in use, whatever its case", () => {
    expect(nextName("Sprint 27", ["Sprint 27", "sprint 28"], fallback)).toBe("Sprint 29");
  });

  it("starts the project's own series when the name has no number", () => {
    expect(nextName("Hardening", ["Hardening", "Polish"], fallback)).toBe("Sprint 3");
    expect(nextName(undefined, [], fallback)).toBe("Sprint 1");
  });

  it("skips a fallback name already in use", () => {
    expect(nextName("Hardening", ["Hardening", "Sprint 3"], fallback)).toBe("Sprint 4");
  });
});

describe("nextSprint", () => {
  const today = "2027-03-10";

  it("starts the day after the last sprint ends, and runs as long as it did", () => {
    const sprints = [dated(1, "Sprint 26", "2027-02-17", "2027-03-03"), dated(2, "Sprint 27", "2027-03-04", "2027-03-18")];
    expect(nextSprint(sprints, today, fallback)).toEqual({ name: "Sprint 28", start: "2027-03-19", end: "2027-04-02" });
  });

  it("copies a one-week length", () => {
    const sprints = [dated(1, "W-12", "2027-03-08", "2027-03-15")];
    expect(nextSprint(sprints, today, fallback)).toEqual({ name: "W-13", start: "2027-03-16", end: "2027-03-23" });
  });

  it("starts today when the last sprint ended in the past", () => {
    const sprints = [dated(1, "Sprint 3", "2027-01-04", "2027-01-18", { status: SprintStatus.Completed })];
    expect(nextSprint(sprints, today, fallback)).toEqual({ name: "Sprint 4", start: today, end: "2027-03-24" });
  });

  it("starts today and runs two weeks when no sprint has dates", () => {
    expect(nextSprint([sprint({ id: 1, name: "Sprint 1" })], today, fallback)).toEqual({
      name: "Sprint 2",
      start: today,
      end: "2027-03-23",
    });
    expect(nextSprint([], today, fallback)).toEqual({ name: "Sprint 1", start: today, end: "2027-03-23" });
  });

  it("follows the sprint that ends last, not the newest", () => {
    // Sprint 28 was made last, but Sprint 30, made earlier for May, ends later.
    const sprints = [dated(1, "Sprint 30", "2027-05-03", "2027-05-17"), dated(2, "Sprint 28", "2027-03-15", "2027-03-29")];
    expect(nextSprint(sprints, today, fallback)).toEqual({ name: "Sprint 31", start: "2027-05-18", end: "2027-06-01" });
  });

  it("names itself past a newer sprint made without dates", () => {
    const sprints = [dated(1, "Sprint 27", "2027-03-04", "2027-03-18"), sprint({ id: 2, name: "Sprint 28" })];
    expect(nextSprint(sprints, today, fallback).name).toBe("Sprint 29");
  });
});

describe("sprintRun", () => {
  it("runs back to back, each named after the one before", () => {
    const sprints = [dated(1, "Sprint 27", "2027-03-04", "2027-03-18")];
    expect(sprintRun(sprints, "2027-03-19", 14, 3, fallback)).toEqual([
      { name: "Sprint 28", start: "2027-03-19", end: "2027-04-01" },
      { name: "Sprint 29", start: "2027-04-02", end: "2027-04-15" },
      { name: "Sprint 30", start: "2027-04-16", end: "2027-04-29" },
    ]);
  });

  it("keeps every sprint of a two-week run on the same weekday", () => {
    // 2027-03-15 is a Monday.
    const run = sprintRun([], "2027-03-15", 14, 4, fallback);
    expect(run.map((s) => new Date(`${s.start}T00:00:00Z`).getUTCDay())).toEqual([1, 1, 1, 1]);
    expect(run.map((s) => new Date(`${s.end}T00:00:00Z`).getUTCDay())).toEqual([0, 0, 0, 0]);
  });

  it("starts a series of its own in a project without sprints", () => {
    expect(sprintRun([], "2027-03-15", 6, 2, fallback).map((s) => s.name)).toEqual(["Sprint 1", "Sprint 2"]);
  });
});

describe("overlapping", () => {
  const sprints = [
    dated(1, "Sprint 26", "2027-02-17", "2027-03-03", { status: SprintStatus.Completed }),
    dated(2, "Sprint 27", "2027-03-03", "2027-03-17", { status: SprintStatus.Active, isActive: true }),
    sprint({ id: 3, name: "Someday" }),
  ];

  it("finds an open sprint over the same days", () => {
    expect(overlapping("2027-03-10", "2027-03-24", sprints).map((s) => s.id)).toEqual([2]);
  });

  it("does not count a shared boundary day", () => {
    expect(overlapping("2027-03-17", "2027-03-31", sprints)).toEqual([]);
  });

  it("ignores completed sprints, and a sprint with no dates overlaps nothing", () => {
    expect(overlapping("2027-02-20", "2027-02-27", sprints)).toEqual([]);
    expect(overlapping(null, null, sprints)).toEqual([]);
  });
});
