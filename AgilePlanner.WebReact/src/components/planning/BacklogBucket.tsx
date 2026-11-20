import { useGetBacklogQuery, useReorderCardMutation } from "../../store/api";
import { type CardDto } from "../../types";
import BucketShell, { type BucketProps } from "./BucketShell";
import { useTranslation } from "react-i18next";

/**
 * The backlog column's bucket: cards with no sprint, with list reordering. Not collapsible - the
 * backlog is the column.
 *
 * Adding lives in the column header's "+" rather than a footer box here (Specs/QuickAdd.md D1):
 * a footer on a long backlog is below the fold, and the box could only ever create one type.
 */
export default function BacklogBucket({
  projectId,
  onError,
  ...rest
}: BucketProps & { projectId: number; onError: (e: unknown) => void }) {
  const { data: cards = [] } = useGetBacklogQuery(projectId);
  const { t } = useTranslation();
  const [reorderCard] = useReorderCardMutation();

  const inBacklog = (c: CardDto) => (c.sprintId ?? null) === null;

  // Dropping a backlog card onto another backlog card reorders it there; drags coming
  // from a sprint bubble to the bucket-level drop (assign to backlog) instead.
  const dropOnCard = (target: CardDto): boolean => {
    const d = rest.dragged;
    if (!d || !inBacklog(d)) return false;
    if (d.id !== target.id) {
      reorderCard({ id: d.id, body: { beforeCardId: target.id } }).unwrap().catch(onError);
    }
    rest.setDragged(null);
    return true;
  };

  // Dropping a backlog card on the bucket's empty space sends it to the end of the list.
  const dropOnBucket = () => {
    const d = rest.dragged;
    // Under a sort the list order isn't the manual rank, so "send to the end" would move the
    // card somewhere invisible. Treat an in-place drop as a no-op instead.
    if (d && inBacklog(d) && (rest.sort ?? "default") !== "default") {
      rest.setDragged(null);
      return;
    }
    if (d && inBacklog(d)) {
      const last = cards.filter((c) => c.id !== d.id).at(-1);
      if (last) {
        reorderCard({ id: d.id, body: { afterCardId: last.id } }).unwrap().catch(onError);
      }
      rest.setDragged(null);
      return;
    }
    rest.onDrop();
  };

  return (
    <BucketShell
      title={t("planning.panels.backlog")}
      label={t("planning.panels.backlog")}
      cards={cards}
      hideTitle
      {...rest}
      onDrop={dropOnBucket}
      onDropOnCard={dropOnCard}
    />
  );
}
