import { useCreateCardMutation } from "../store/api";
import type { CardDto } from "../types";

/** Clones a card into the project's backlog: details copied, comments/completion not. */
export function useCloneCard(projectId: number) {
  const [createCard, { isLoading: cloning }] = useCreateCardMutation();

  const clone = (card: CardDto) =>
    createCard({
      projectId,
      title: card.title,
      description: card.description,
      type: card.type,
      priority: card.priority,
      storyPoints: card.storyPoints,
      assignedUserId: card.assignedUserId,
    }).unwrap();

  return { clone, cloning };
}
