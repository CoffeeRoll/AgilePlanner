import { useState } from "react";
import { Button, Stack, TextField } from "@mui/material";
import { useCreateCardMutation, useGetBacklogQuery, useReorderCardMutation } from "../../store/api";
import { CardType, type CardDto } from "../../types";
import BucketShell, { type BucketProps } from "./BucketShell";

/**
 * The backlog column's bucket: cards with no sprint, with list reordering and a pinned
 * add-item footer. Not collapsible - the backlog is the column.
 */
export default function BacklogBucket({
  projectId,
  defaultCardType,
  onError,
  ...rest
}: BucketProps & { projectId: number; defaultCardType: CardType; onError: (e: unknown) => void }) {
  const { data: cards = [] } = useGetBacklogQuery(projectId);
  const [createCard] = useCreateCardMutation();
  const [reorderCard] = useReorderCardMutation();
  const [title, setTitle] = useState("");

  const add = () => {
    if (!title.trim()) return;
    createCard({ projectId, title: title.trim(), type: defaultCardType })
      .unwrap()
      .then(() => setTitle(""))
      .catch(onError);
  };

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
      title="Backlog"
      cards={cards}
      hideTitle
      {...rest}
      onDrop={dropOnBucket}
      onDropOnCard={dropOnCard}
      footer={
        rest.canEdit ? (
          <Stack direction="row" spacing={1} sx={{
            mt: 1.5
          }}>
            <TextField
              size="small"
              fullWidth
              placeholder="Add a backlog item"
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === "Enter") add();
              }}
            />
            <Button variant="contained" disabled={!title.trim()} onClick={add}>
              Add
            </Button>
          </Stack>
        ) : undefined
      }
    />
  );
}
