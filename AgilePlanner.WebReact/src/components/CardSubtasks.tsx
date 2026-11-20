import { useState } from "react";
import { Box, Button, Checkbox, IconButton, LinearProgress, Stack, TextField, Tooltip, Typography } from "@mui/material";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import { useTranslation } from "react-i18next";
import {
  useCreateCardMutation,
  useDeleteCardMutation,
  useGetSubtasksQuery,
  useSetCardStateMutation,
} from "../store/api";
import { CardType } from "../types";
import { cardRef } from "../labels";

const CLOSED = "Closed";
const OPEN = "New";

/**
 * The subtasks of a container card (a Task): a lightweight checklist you can add to, check off,
 * and remove. Subtasks are real cards of type Subtask parented via ParentId - non-schedulable, so
 * they live here under the parent rather than on the backlog/board.
 */
export default function CardSubtasks({
  parentId,
  projectId,
  canEdit,
}: {
  parentId: number;
  projectId: number;
  canEdit: boolean;
}) {
  const { data: subtasks = [] } = useGetSubtasksQuery(parentId);
  const { t } = useTranslation();
  const [createCard, { isLoading: adding }] = useCreateCardMutation();
  const [setState] = useSetCardStateMutation();
  const [deleteCard] = useDeleteCardMutation();
  const [title, setTitle] = useState("");

  const done = subtasks.filter((s) => s.completedAt != null).length;

  const add = () => {
    if (!title.trim()) return;
    createCard({ projectId, title: title.trim(), type: CardType.Subtask, parentId })
      .unwrap()
      .then(() => setTitle(""))
      .catch(() => {});
  };

  return (
    <Box>
      <Stack
        direction="row"
        spacing={1}
        sx={{
          alignItems: "center",
          mb: 0.5
        }}>
        <Typography variant="subtitle2">{t("cards.subtasks.title")}</Typography>
        {subtasks.length > 0 && (
          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            {t("cards.subtasks.done", { done, total: subtasks.length })}
          </Typography>
        )}
      </Stack>

      {subtasks.length > 0 && (
        <LinearProgress
          variant="determinate"
          value={(done / subtasks.length) * 100}
          sx={{ height: 5, borderRadius: 3, mb: 0.5 }}
        />
      )}

      <Stack spacing={0}>
        {subtasks.map((s) => {
          const isDone = s.completedAt != null;
          return (
            <Stack key={s.id} direction="row" spacing={0.5} sx={{
              alignItems: "center"
            }}>
              {/* Named for its subtask, so a screen reader says what is being ticked off. */}
              <Checkbox
                size="small"
                checked={isDone}
                disabled={!canEdit}
                onChange={() => setState({ id: s.id, state: isDone ? OPEN : CLOSED })}
                slotProps={{ input: { "aria-label": s.title } }}
                sx={{ p: 0.5 }}
              />
              <Typography
                variant="caption"
                sx={{
                  color: "text.secondary",
                  whiteSpace: "nowrap"
                }}>
                {cardRef(s)}
              </Typography>
              <Typography
                variant="body2"
                sx={{ flexGrow: 1, ...(isDone ? { textDecoration: "line-through", color: "text.secondary" } : {}) }}
              >
                {s.title}
              </Typography>
              {canEdit && (
                <Tooltip title={t("cards.subtasks.delete")}>
                  <IconButton size="small" onClick={() => deleteCard(s.id)} aria-label={t("cards.subtasks.delete")}>
                    <DeleteOutlineIcon fontSize="inherit" />
                  </IconButton>
                </Tooltip>
              )}
            </Stack>
          );
        })}
      </Stack>

      {canEdit && (
        <Stack direction="row" spacing={1} sx={{
          mt: 1
        }}>
          <TextField
            size="small"
            fullWidth
            placeholder={t("cards.subtasks.placeholder")}
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter") add();
            }}
          />
          <Button variant="outlined" disabled={adding || !title.trim()} onClick={add}>
            {t("common.add")}
          </Button>
        </Stack>
      )}
    </Box>
  );
}
