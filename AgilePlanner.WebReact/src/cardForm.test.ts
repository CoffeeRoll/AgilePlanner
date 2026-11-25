import { describe, expect, it } from "vitest";
import { CardType, type CardDto } from "./types";
import { cardToForm, formIsDirty, formToRequest, type CardForm, type SaveContext } from "./cardForm";

const card: CardDto = {
  id: 7,
  projectId: 1,
  projectKey: "AGP",
  number: 42,
  title: "Fix the login",
  description: "Steps to reproduce",
  tags: ["auth"],
  type: CardType.Task,
  typeName: "Task",
  typeColor: "#607d8b",
  schedulable: true,
  timelineMarker: false,
  canContainChildren: false,
  state: "In Progress",
  assignedUserId: "u-1",
  sprintId: 3,
  parentId: 9,
  parentTitle: "Accounts",
  storyPoints: 5,
  allocatedMinutes: 150,
  spentMinutes: 30,
  pluginState: JSON.stringify({ triage: { severity: "high" } }),
  startDate: "2026-11-01T00:00:00Z",
  dueDate: "2026-11-20T00:00:00Z",
  color: null,
  priority: 4,
  boardId: 10,
  columnId: 20,
  swimlaneId: 30,
  sortOrder: 65536,
  version: 812,
  isFlagged: false,
  isBlocked: false,
  commentCount: 0,
  checklistDone: 0,
  checklistTotal: 0,
  plannable: false,
  itemCount: 0,
  doneItemCount: 0,
  totalPoints: 0,
  donePoints: 0,
  createdAt: "2026-10-01T00:00:00Z",
  updatedAt: "2026-11-02T00:00:00Z",
  createdByName: "alice",
};

const context: SaveContext = {
  cardFields: [
    {
      provider: "triage",
      providerName: "Triage",
      package: "AgilePlanner.Plugins.Triage",
      fields: [{ key: "severity", label: "Severity", type: "select", options: ["low", "high"] }],
    },
  ],
};

/** A value for each field that differs from what `card` gives it. */
const changed: { [K in keyof CardForm]: CardForm[K] } = {
  title: "Fix the logout",
  description: "Other steps",
  type: CardType.Bug,
  state: "Closed",
  assignee: "u-2",
  sprint: "4",
  parent: { id: 12, label: "Billing" },
  storyPoints: "8",
  tags: ["auth", "urgent"],
  allocated: "3h",
  spent: "1h",
  pluginFields: { triage: { severity: "low" } },
  startDate: "2026-11-02",
  dueDate: "2026-11-21",
  color: "#123456",
  priority: "2",
};

describe("cardForm", () => {
  it("fills the form from the card, as the person would read it", () => {
    expect(cardToForm(card)).toEqual({
      title: "Fix the login",
      description: "Steps to reproduce",
      type: CardType.Task,
      state: "In Progress",
      assignee: "u-1",
      sprint: "3",
      parent: { id: 9, label: "Accounts" },
      storyPoints: "5",
      tags: ["auth"],
      allocated: "2h 30m",
      spent: "30m",
      pluginFields: { triage: { severity: "high" } },
      startDate: "2026-11-01",
      dueDate: "2026-11-20",
      color: "",
      priority: "4",
    });
  });

  it("is clean as filled, and saving it changes nothing on the card", () => {
    const form = cardToForm(card);

    expect(formIsDirty(form, card)).toBe(false);
    const request = formToRequest(form, card, context);
    expect(request).toMatchObject({
      title: card.title,
      description: card.description,
      type: card.type,
      state: card.state,
      sprintId: card.sprintId,
      parentId: card.parentId,
      storyPoints: card.storyPoints,
      tags: card.tags,
      allocatedMinutes: card.allocatedMinutes,
      spentMinutes: card.spentMinutes,
      startDate: card.startDate,
      dueDate: card.dueDate,
      priority: card.priority,
      assignedUserId: card.assignedUserId,
      pluginFields: { triage: { severity: "high" } },
    });
  });

  // The guard for "a new field is one line in each function": every field the form holds counts
  // as an edit when changed, and reaches the save. A field added to the form and forgotten in
  // either function fails here, by name.
  it.each(Object.keys(changed) as (keyof CardForm)[])("counts a change to %s, and saves it", (field) => {
    // Only epics and milestones keep a color, so a color is tried on an epic.
    const base: CardDto = field === "color" ? { ...card, type: CardType.Epic, parentId: null } : card;
    const form = { ...cardToForm(base), [field]: changed[field] };

    expect(formIsDirty(form, base)).toBe(true);
    expect(formToRequest(form, base, context)).not.toEqual(formToRequest(cardToForm(base), base, context));
  });

  it("holds exactly the fields this test changes", () => {
    expect(Object.keys(cardToForm(card)).sort()).toEqual(Object.keys(changed).sort());
  });

  it("sends the board, column, lane, place and version of the card it was filled from", () => {
    expect(formToRequest(cardToForm(card), card, context)).toMatchObject({
      boardId: 10,
      columnId: 20,
      swimlaneId: 30,
      sortOrder: 65536,
      version: 812,
    });
  });

  it("reads a duration by what it means, and keeps the stored one when it does not parse", () => {
    const sameTime = { ...cardToForm(card), allocated: "150m" };
    const unreadable = { ...cardToForm(card), allocated: "soon" };

    expect(formIsDirty(sameTime, card)).toBe(false);
    expect(formToRequest(unreadable, card, context).allocatedMinutes).toBe(150);
  });

  it("drops a color the type cannot have", () => {
    const task = { ...cardToForm(card), color: "#123456" };

    expect(formToRequest(task, card, context).color).toBeNull();
  });

  /**
   * A cleared parent must stay cleared. The server reads the older epicId and programEpicId only
   * when parentId is absent, so sending a stale one would put the parent back.
   */
  it("sends only the one parent, never the older names for it", () => {
    const cleared = formToRequest({ ...cardToForm(card), parent: null }, card, context);

    expect(cleared.parentId).toBeNull();
    expect(cleared.epicId).toBeUndefined();
    expect(cleared.programEpicId).toBeUndefined();
  });
});
