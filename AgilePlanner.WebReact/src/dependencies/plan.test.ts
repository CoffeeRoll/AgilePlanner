import { describe, expect, it } from "vitest";
import { chainOf, isSymmetric, linkLooks, orderTypeIds, problemCounts, sortedProblems, wouldLoop } from "./plan";
import type { CardLinkDto, DependencyCardDto, DependencyGraphDto, DependencyProblemDto, LinkTypeDto } from "../types";

const types: LinkTypeDto[] = [
  { id: 1, forwardLabel: "Blocks", reverseLabel: "Is blocked by", isBuiltIn: true, setsOrder: true },
  { id: 3, forwardLabel: "Relates to", reverseLabel: "Relates to", isBuiltIn: true, setsOrder: false },
];
const orders = orderTypeIds(types);

const link = (id: number, from: number, to: number, type = 1): CardLinkDto => ({
  id,
  linkTypeId: type,
  sourceCardId: from,
  sourceRef: `C-${from}`,
  sourceTitle: "",
  targetCardId: to,
  targetRef: `C-${to}`,
  targetTitle: "",
});

const card = (id: number, isDone = false) => ({ id, isDone }) as DependencyCardDto;

const graph = (links: CardLinkDto[], problems: DependencyProblemDto[] = [], cards = [card(1), card(2), card(3)]): DependencyGraphDto => ({
  scope: { kind: "sprint", id: 1, title: "", depth: null },
  cards,
  links,
  sprints: [],
  problems,
  linkedTotal: 0,
  listedTotal: 0,
  truncated: false,
  longestChain: null,
});

describe("how a link is drawn", () => {
  it("takes its status from the problem it is in, else from its ends and type", () => {
    const looks = linkLooks(
      graph(
        [link(10, 1, 2), link(11, 2, 3), link(12, 1, 3, 3), link(13, 3, 1)],
        [
          { kind: "outOfOrder", severity: "error", linkIds: [10], cardIds: [1, 2] },
          { kind: "sameSprint", severity: "warning", linkIds: [11], cardIds: [2, 3] },
        ],
        [card(1), card(2), card(3, true)],
      ),
      types,
    );
    expect(looks.get(10)!.status).toBe("error");
    expect(looks.get(11)!.status).toBe("warning");
    expect(looks.get(12)).toMatchObject({ status: "noOrder", symmetric: true });
    expect(looks.get(13)!.status).toBe("done");
  });

  it("shows a link that is in a loop and another problem as the loop", () => {
    const looks = linkLooks(
      graph(
        [link(10, 1, 2)],
        [
          { kind: "sameSprint", severity: "warning", linkIds: [10], cardIds: [1, 2] },
          { kind: "loop", severity: "error", linkIds: [10], cardIds: [1, 2] },
        ],
      ),
      types,
    );
    expect(looks.get(10)!.status).toBe("loop");
  });

  it("calls a type with one label both ways symmetric", () => {
    expect(isSymmetric(types[1])).toBe(true);
    expect(isSymmetric(types[0])).toBe(false);
  });
});

describe("problems", () => {
  const problems: DependencyProblemDto[] = [
    { kind: "sameSprint", severity: "warning", linkIds: [1], cardIds: [1, 2] },
    { kind: "notPlanned", severity: "error", linkIds: [2], cardIds: [3, 2] },
    { kind: "loop", severity: "error", linkIds: [3, 4], cardIds: [4, 5] },
  ];

  it("lists errors first, loops at the top", () => {
    expect(sortedProblems(problems).map((p) => p.kind)).toEqual(["loop", "notPlanned", "sameSprint"]);
  });

  it("counts each card's problems once per problem", () => {
    expect(problemCounts(problems).get(2)).toBe(2);
    expect(problemCounts(problems).get(4)).toBe(1);
  });
});

describe("a card's chain", () => {
  it("is everything it waits on and everything waiting on it, plus what it relates to", () => {
    const links = [link(1, 1, 2), link(2, 2, 3), link(3, 4, 2), link(4, 3, 5, 3), link(5, 2, 6, 3)];
    expect([...chainOf(2, links, orders)].sort()).toEqual([1, 2, 3, 4, 6]);
  });
});

describe("a new link that would close a loop", () => {
  const cards = new Map([1, 2, 3].map((id) => [id, card(id)]));

  it("is found, with the way round it", () => {
    expect(wouldLoop(3, 1, [link(1, 1, 2), link(2, 2, 3)], orders, cards)).toEqual([3, 1, 2, 3]);
  });

  it("is not a loop through a done card or a link that sets no order", () => {
    const done = new Map(cards).set(2, card(2, true));
    expect(wouldLoop(3, 1, [link(1, 1, 2), link(2, 2, 3)], orders, done)).toBeNull();
    expect(wouldLoop(3, 1, [link(1, 1, 2, 3), link(2, 2, 3)], orders, cards)).toBeNull();
  });
});
