/**
 * A card found by search, in the shape the dependency graph draws, so a card that is not in the
 * graph's response yet can be dropped onto it and linked.
 */
import { cardRef } from "../../labels";
import type { CardDto, DependencyCardDto } from "../../types";

/** The MIME type a side-list row carries while it is dragged. */
export const CARD_DRAG_TYPE = "application/x-agileplanner-card";

export function fromCardDto(card: CardDto, inScope: boolean): DependencyCardDto {
  return {
    id: card.id,
    projectId: card.projectId,
    ref: cardRef(card),
    title: card.title,
    cardTypeId: card.type,
    typeName: card.typeName,
    typeNameKey: card.typeNameKey ?? null,
    typeColor: card.typeColor,
    levelRank: card.levelRank ?? null,
    isDone: !!card.completedAt,
    sprintId: card.sprintId ?? null,
    startDate: card.startDate ?? null,
    dueDate: card.dueDate ?? null,
    parentId: card.parentId ?? null,
    parentTitle: card.parentTitle ?? null,
    assignedUserId: card.assignedUserId ?? null,
    assignedUserName: card.assignedUserName ?? null,
    storyPoints: card.storyPoints ?? null,
    inScope,
    listed: false,
    hiddenLinks: 0,
  };
}
