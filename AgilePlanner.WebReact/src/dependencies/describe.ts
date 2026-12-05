/**
 * The words the dependency graph uses: when a card is planned, what a link says, and what each
 * problem means. They run outside React and translate through the instance, while rendering.
 */
import { i18n } from "../i18n";
import { formatDate } from "../format";
import { parseDay } from "../components/timeline/dates";
import type { CardLinkDto, DependencyCardDto, DependencyProblemDto, DependencyProblemKind, LinkTypeDto } from "../types";
import type { SprintsById } from "./plan";
import { isSymmetric } from "./plan";

export const PROBLEM_KIND_KEYS = {
  outOfOrder: "dependencies.problems.kind.outOfOrder",
  notPlanned: "dependencies.problems.kind.notPlanned",
  loop: "dependencies.problems.kind.loop",
  sameSprint: "dependencies.problems.kind.sameSprint",
  overlaps: "dependencies.problems.kind.overlaps",
} as const satisfies Record<DependencyProblemKind, string>;

const PROBLEM_TEXT_KEYS = {
  outOfOrder: "dependencies.problems.text.outOfOrder",
  notPlanned: "dependencies.problems.text.notPlanned",
  loop: "dependencies.problems.text.loop",
  sameSprint: "dependencies.problems.text.sameSprint",
  overlaps: "dependencies.problems.text.overlaps",
} as const satisfies Record<DependencyProblemKind, string>;

export function problemKindLabel(kind: DependencyProblemKind): string {
  return i18n.t(PROBLEM_KIND_KEYS[kind]);
}

const day = (iso: string) => formatDate(parseDay(iso), "date");

/** When a card happens, in words: its sprint, its dates, or "Backlog". */
export function slotLabel(card: DependencyCardDto, sprints: SprintsById, projectId: number): string {
  if (card.sprintId != null) {
    const sprint = sprints.get(card.sprintId);
    if (!sprint) return i18n.t("dependencies.slot.notPlanned");
    return sprint.projectId === projectId
      ? sprint.name
      : i18n.t("dependencies.slot.otherProject", { sprint: sprint.name, project: sprint.projectKey });
  }
  const start = card.startDate ?? card.dueDate;
  const end = card.dueDate ?? card.startDate;
  if (start && end) return start.slice(0, 10) === end.slice(0, 10) ? day(start) : i18n.t("dependencies.slot.dates", { start: day(start), end: day(end) });
  return card.projectId === projectId ? i18n.t("dependencies.slot.backlog") : i18n.t("dependencies.slot.notPlanned");
}

/** A problem as a sentence: "CHK-13 waits on PAY-4, which is planned later (Sprint 16 in PAY)." */
export function problemText(
  problem: DependencyProblemDto,
  cards: ReadonlyMap<number, DependencyCardDto>,
  sprints: SprintsById,
  projectId: number,
): string {
  const ref = (id: number) => cards.get(id)?.ref ?? `#${id}`;
  if (problem.kind === "loop") {
    return i18n.t(PROBLEM_TEXT_KEYS.loop, { cards: problem.cardIds.map(ref).join(", ") });
  }
  const [prerequisiteId, dependentId] = problem.cardIds;
  const prerequisite = cards.get(prerequisiteId);
  const dependent = cards.get(dependentId);
  const slotOf = (card: DependencyCardDto | undefined) => (card ? slotLabel(card, sprints, projectId) : "");
  const slot = problem.kind === "outOfOrder" ? slotOf(prerequisite) : slotOf(dependent);
  return i18n.t(PROBLEM_TEXT_KEYS[problem.kind], {
    prerequisite: ref(prerequisiteId),
    dependent: ref(dependentId),
    slot,
    prerequisiteSlot: slotOf(prerequisite),
  });
}

/** One way to link two cards: a type, read forward or in reverse. */
export interface RelationOption {
  /** "{typeId}:out" or "{typeId}:in". */
  key: string;
  typeId: number;
  /** True when the relation reads from the second card: the link is stored the other way. */
  reverse: boolean;
  label: string;
}

/** Every relation, as the card editor offers them: each type forward, and in reverse when it differs. */
export function relationOptions(types: readonly LinkTypeDto[]): RelationOption[] {
  return types.flatMap((type) => {
    const options: RelationOption[] = [{ key: `${type.id}:out`, typeId: type.id, reverse: false, label: type.forwardLabel }];
    if (!isSymmetric(type)) options.push({ key: `${type.id}:in`, typeId: type.id, reverse: true, label: type.reverseLabel });
    return options;
  });
}

/** What a link says: "CHK-9 blocks CHK-12", with the type's own label. */
export function linkText(link: CardLinkDto, types: ReadonlyMap<number, LinkTypeDto>): string {
  const label = types.get(link.linkTypeId)?.forwardLabel ?? "";
  return i18n.t("dependencies.link.reads", { source: link.sourceRef, relation: label.toLowerCase(), target: link.targetRef });
}
