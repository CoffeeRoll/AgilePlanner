/**
 * The dependency graph (GET projects/{id}/dependencies): the cards in a scope, the links among them
 * and to them, and what the plan gets wrong about those links (Specs/DependencyGraph.md).
 */
import type { CardLinkDto } from "./cards";

export type DependencyScopeKind = "card" | "sprint" | "container" | "backlog" | "all";

export type DependencyProblemKind = "outOfOrder" | "notPlanned" | "loop" | "sameSprint" | "overlaps";

export interface DependencyScopeDto {
  kind: DependencyScopeKind;
  /** The card, sprint or container id; null for the backlog and for all. */
  id: number | null;
  title: string;
  /** For a card scope, how many links out it reaches. */
  depth: number | null;
}

export interface DependencyCardDto {
  id: number;
  projectId: number;
  /** "CHK-12". */
  ref: string;
  title: string;
  cardTypeId: number;
  typeName: string;
  typeNameKey: string | null;
  typeColor: string;
  levelRank: number | null;
  isDone: boolean;
  sprintId: number | null;
  startDate: string | null;
  dueDate: string | null;
  parentId: number | null;
  parentTitle: string | null;
  assignedUserId: string | null;
  assignedUserName: string | null;
  storyPoints: number | null;
  /** False for a card outside the scope that a card in scope is linked to. */
  inScope: boolean;
  /** True for a card in scope with no links: it belongs in the side list. */
  listed: boolean;
  /** Links this card has that the response leaves out (past a card scope's edge, or a limit). */
  hiddenLinks: number;
}

export interface DependencySprintDto {
  id: number;
  projectId: number;
  projectKey: string;
  name: string;
  startDate: string | null;
  endDate: string | null;
  /** 0 planned, 1 active, 2 completed. */
  status: number;
  /** Its place in its project's sprint order. */
  ordinal: number;
}

export interface DependencyProblemDto {
  kind: DependencyProblemKind;
  severity: "error" | "warning";
  /** The link, or every link of a loop. */
  linkIds: number[];
  /** The prerequisite first, then the card that waits on it; a loop's cards in order. */
  cardIds: number[];
}

export interface DependencyGraphDto {
  scope: DependencyScopeDto;
  cards: DependencyCardDto[];
  links: CardLinkDto[];
  sprints: DependencySprintDto[];
  problems: DependencyProblemDto[];
  linkedTotal: number;
  listedTotal: number;
  truncated: boolean;
  longestChain: number | null;
}

export interface DependencyProblemCountDto {
  sprintId: number;
  errors: number;
  warnings: number;
}
