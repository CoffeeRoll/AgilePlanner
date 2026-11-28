import { useState } from "react";
import type { KeyboardEvent } from "react";
import {
  Box,
  Button,
  Checkbox,
  IconButton,
  LinearProgress,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import DragIndicatorIcon from "@mui/icons-material/DragIndicator";
import { useTranslation } from "react-i18next";
import {
  useAddChecklistItemMutation,
  useDeleteChecklistItemMutation,
  useGetChecklistQuery,
  useReorderChecklistMutation,
  useUpdateChecklistItemMutation,
} from "../store/api";
import type { ChecklistItemDto } from "../types";
import { moveItem } from "../checklistOrder";

/**
 * A card's checklist: lines to tick off on the way to finishing the card. Add, tick, rename (click
 * the title), reorder (drag the handle, or Alt+Up/Down on it) and delete.
 *
 * The items are not cards (Specs/CardHierarchy.md, "Checklists"), so there is nothing here to
 * open, assign or plan.
 */
export default function CardChecklist({ cardId, canEdit }: { cardId: number; canEdit: boolean }) {
  const { t } = useTranslation();
  const { data: items = [] } = useGetChecklistQuery(cardId);
  const [addItem, { isLoading: adding }] = useAddChecklistItemMutation();
  const [updateItem] = useUpdateChecklistItemMutation();
  const [deleteItem] = useDeleteChecklistItemMutation();
  const [reorder] = useReorderChecklistMutation();
  const [title, setTitle] = useState("");
  const [editing, setEditing] = useState<{ id: number; title: string } | null>(null);
  const [dragged, setDragged] = useState<number | null>(null);

  const done = items.filter((i) => i.isDone).length;

  const add = () => {
    if (!title.trim()) return;
    addItem({ cardId, title: title.trim() })
      .unwrap()
      .then(() => setTitle(""))
      .catch(() => {});
  };

  const saveRename = () => {
    if (!editing) return;
    const item = items.find((i) => i.id === editing.id);
    if (item && editing.title.trim() && editing.title.trim() !== item.title) {
      updateItem({ cardId, itemId: item.id, title: editing.title.trim() });
    }
    setEditing(null);
  };

  const moveTo = (itemId: number, toIndex: number) => {
    const order = moveItem(items.map((i) => i.id), itemId, toIndex);
    if (order) reorder({ cardId, itemIds: order });
  };

  const onHandleKey = (e: KeyboardEvent, item: ChecklistItemDto, index: number) => {
    if (!e.altKey || (e.key !== "ArrowUp" && e.key !== "ArrowDown")) return;
    e.preventDefault();
    moveTo(item.id, e.key === "ArrowUp" ? index - 1 : index + 1);
  };

  return (
    <Box>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 0.5 }}>
        <Typography variant="subtitle2">{t("cards.checklist.title")}</Typography>
        {items.length > 0 && (
          <Typography variant="caption" sx={{ color: "text.secondary" }}>
            {t("cards.checklist.done", { done, total: items.length })}
          </Typography>
        )}
      </Stack>

      {items.length > 0 && (
        <LinearProgress
          variant="determinate"
          value={(done / items.length) * 100}
          sx={{ height: 5, borderRadius: 3, mb: 0.5 }}
        />
      )}

      <Stack spacing={0}>
        {items.map((item, index) => (
          <Stack
            key={item.id}
            direction="row"
            spacing={0.5}
            sx={{ alignItems: "center", opacity: dragged === item.id ? 0.5 : 1 }}
            onDragOver={(e) => {
              if (dragged != null) e.preventDefault();
            }}
            onDrop={(e) => {
              e.preventDefault();
              if (dragged != null) moveTo(dragged, index);
              setDragged(null);
            }}
          >
            {canEdit && (
              <Tooltip title={t("cards.checklist.move", { title: item.title })}>
                <IconButton
                  size="small"
                  draggable
                  onDragStart={() => setDragged(item.id)}
                  onDragEnd={() => setDragged(null)}
                  onKeyDown={(e) => onHandleKey(e, item, index)}
                  aria-label={t("cards.checklist.move", { title: item.title })}
                  sx={{ cursor: "grab", p: 0.25 }}
                >
                  <DragIndicatorIcon fontSize="inherit" />
                </IconButton>
              </Tooltip>
            )}
            {/* Named for its item, so a screen reader says what is being ticked off. */}
            <Checkbox
              size="small"
              checked={item.isDone}
              disabled={!canEdit}
              onChange={() => updateItem({ cardId, itemId: item.id, isDone: !item.isDone })}
              slotProps={{ input: { "aria-label": item.title } }}
              sx={{ p: 0.5 }}
            />
            {editing?.id === item.id ? (
              <TextField
                size="small"
                fullWidth
                autoFocus
                value={editing.title}
                onChange={(e) => setEditing({ id: item.id, title: e.target.value })}
                onBlur={saveRename}
                onKeyDown={(e) => {
                  if (e.key === "Enter") saveRename();
                  if (e.key === "Escape") setEditing(null);
                }}
                slotProps={{ htmlInput: { "aria-label": t("cards.checklist.rename", { title: item.title }) } }}
              />
            ) : (
              <Typography
                variant="body2"
                onClick={canEdit ? () => setEditing({ id: item.id, title: item.title }) : undefined}
                sx={{
                  flexGrow: 1,
                  overflowWrap: "anywhere",
                  cursor: canEdit ? "text" : "default",
                  ...(item.isDone ? { textDecoration: "line-through", color: "text.secondary" } : {}),
                }}
              >
                {item.title}
              </Typography>
            )}
            {canEdit && (
              <Tooltip title={t("cards.checklist.delete", { title: item.title })}>
                <IconButton
                  size="small"
                  onClick={() => deleteItem({ cardId, itemId: item.id })}
                  aria-label={t("cards.checklist.delete", { title: item.title })}
                >
                  <DeleteOutlineIcon fontSize="inherit" />
                </IconButton>
              </Tooltip>
            )}
          </Stack>
        ))}
      </Stack>

      {canEdit && (
        <Stack direction="row" spacing={1} sx={{ mt: 1 }}>
          <TextField
            size="small"
            fullWidth
            placeholder={t("cards.checklist.placeholder")}
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter") add();
            }}
            slotProps={{ htmlInput: { "aria-label": t("cards.checklist.placeholder") } }}
          />
          <Button variant="outlined" disabled={adding || !title.trim()} onClick={add}>
            {t("common.add")}
          </Button>
        </Stack>
      )}
    </Box>
  );
}
