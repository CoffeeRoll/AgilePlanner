import { describe, expect, it } from "vitest";
import { isCardSort, sortCards } from "./cardSort";
import { CardType, type CardDto } from "./types";

/** Minimal card: only the fields the comparator reads actually matter here. */
const card = (id: number, over: Partial<CardDto> = {}): CardDto =>
  (({
    id,
    projectId: 1,
    number: id,
    title: `Card ${id}`,
    type: CardType.Task,
    state: "New",
    isFlagged: false,
    isBlocked: false,
    commentCount: 0,
    checklistDone: 0,
    checklistTotal: 0,
    plannable: false,
    ...over
  }) as CardDto);

const ids = (cards: CardDto[]) => cards.map((c) => c.id);

describe("sortCards", () => {
  it("returns the input untouched for the default sort", () => {
    const cards = [card(3), card(1), card(2)];
    expect(sortCards(cards, "default")).toBe(cards);
  });

  it("does not mutate the input array", () => {
    const cards = [card(1, { priority: 2 }), card(2, { priority: 5 })];
    sortCards(cards, "priority");
    expect(ids(cards)).toEqual([1, 2]);
  });

  it("orders priority highest first", () => {
    const cards = [card(1, { priority: 2 }), card(2, { priority: 5 }), card(3, { priority: 3 })];
    expect(ids(sortCards(cards, "priority"))).toEqual([2, 3, 1]);
  });

  it("orders due date soonest first", () => {
    const cards = [
      card(1, { dueDate: "2026-03-01" }),
      card(2, { dueDate: "2026-01-15" }),
      card(3, { dueDate: "2026-02-10" }),
    ];
    expect(ids(sortCards(cards, "dueDate"))).toEqual([2, 3, 1]);
  });

  it("sinks cards with no value to the bottom in both directions", () => {
    const noPriority = [card(1), card(2, { priority: 1 })];
    expect(ids(sortCards(noPriority, "priority"))).toEqual([2, 1]);

    const noDue = [card(1), card(2, { dueDate: "2030-12-31" })];
    expect(ids(sortCards(noDue, "dueDate"))).toEqual([2, 1]);
  });

  it("treats null and undefined values alike", () => {
    const cards = [card(1, { priority: null }), card(2), card(3, { priority: 4 })];
    expect(ids(sortCards(cards, "priority"))).toEqual([3, 1, 2]);
  });

  it("keeps the server order for ties", () => {
    const cards = [card(7, { priority: 3 }), card(4, { priority: 3 }), card(9, { priority: 3 })];
    expect(ids(sortCards(cards, "priority"))).toEqual([7, 4, 9]);
  });
});

describe("isCardSort", () => {
  it("accepts the known sorts and rejects anything else", () => {
    expect(isCardSort("default")).toBe(true);
    expect(isCardSort("priority")).toBe(true);
    expect(isCardSort("dueDate")).toBe(true);
    expect(isCardSort("storyPoints")).toBe(false);
    expect(isCardSort(null)).toBe(false);
  });
});
