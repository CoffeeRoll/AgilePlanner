import { useState } from "react";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Box,
  Button,
  DialogActions,
  DialogContent,
  DialogTitle,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import {
  useCreateCardMutation,
  useDeleteCardMutation,
  useGetCardTypesQuery,
  useGetProjectEpicsQuery,
  useGetProjectQuery,
  useUpdateCardMutation,
} from "../store/api";
import type { CardDto, CardType } from "../types";
import { canParent } from "../hierarchy";
import { seededName } from "../labels";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "./ResponsiveDialog";

/**
 * A lightweight editor for timeline-native items: a program's own containers and markers, and
 * marker CREATION in regular projects. (Everything else uses the full card editor - this dialog
 * saves only title/dates/parent, so cards with board placement must not round-trip through it.) A
 * marker is a single date; a container has a start/due range and - when the program is itself
 * under another program - an optional parent there that the hierarchy allows.
 */
export default function TimelineItemDialog({
  card,
  createType,
  projectId,
  canEdit,
  onClose,
}: {
  card: CardDto | null;
  createType?: CardType;
  projectId: number;
  canEdit: boolean;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const isCreate = card == null;
  const { data: types = [] } = useGetCardTypesQuery(projectId);
  const type = (card?.type ?? createType ?? 0) as CardType;
  const typeDef = types.find((ct) => ct.type === type);
  const isMilestone = !!typeDef?.timelineMarker;

  const { data: project } = useGetProjectQuery(projectId);
  const parentId = project?.parentProjectId ?? 0;
  // A program under another program: its containers MAY sit in one of the PARENT program's that
  // the hierarchy allows (optional - its date rules apply only when set).
  const { data: parentContainers } = useGetProjectEpicsQuery(parentId, { skip: !parentId || isMilestone });
  const parentProgramEpics = (parentContainers?.epics ?? []).filter((c) => {
    const parentType = types.find((ct) => ct.type === c.type);
    return !!typeDef && !!parentType && canParent(typeDef, parentType, "ParentProgram");
  });
  const offersParentEpic = !isMilestone && parentId > 0;

  const [createCard, { isLoading: creating }] = useCreateCardMutation();
  const [updateCard, { isLoading: updating }] = useUpdateCardMutation();
  const [deleteCard] = useDeleteCardMutation();

  const [title, setTitle] = useState("");
  const [startDate, setStartDate] = useState("");
  const [dueDate, setDueDate] = useState("");
  const [programEpicId, setProgramEpicId] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [confirmingDelete, setConfirmingDelete] = useState(false);

  useAdjustOnChange([card, createType], () => {
    setTitle(card?.title ?? "");
    setStartDate(card?.startDate ? card.startDate.slice(0, 10) : "");
    setDueDate(card?.dueDate ? card.dueDate.slice(0, 10) : "");
    setProgramEpicId(card?.parentId != null ? String(card.parentId) : "");
    setError(null);
    setConfirmingDelete(false);
  });

  const readOnly = !canEdit;

  const save = async () => {
    if (!title.trim()) return;
    setError(null);
    // A milestone stores its single date in both bounds; the server mirrors it anyway.
    const start = isMilestone ? dueDate || startDate : startDate;
    const due = isMilestone ? dueDate || startDate : dueDate;
    try {
      if (isCreate) {
        await createCard({
          projectId,
          title: title.trim(),
          type,
          startDate: start ? `${start}T00:00:00Z` : null,
          dueDate: due ? `${due}T00:00:00Z` : null,
          parentId: offersParentEpic && programEpicId ? Number(programEpicId) : null,
        }).unwrap();
      } else {
        await updateCard({
          id: card!.id,
          body: {
            title: title.trim(),
            type,
            state: card!.state,
            description: card!.description ?? null,
            color: card!.color ?? null,
            startDate: start ? `${start}T00:00:00Z` : null,
            dueDate: due ? `${due}T00:00:00Z` : null,
            parentId: offersParentEpic && programEpicId ? Number(programEpicId) : null,
          },
        }).unwrap();
      }
      onClose();
    } catch (e) {
      setError(apiErrorMessage(e, t("timeline.item.saveFailed")));
    }
  };

  const remove = async () => {
    try {
      await deleteCard(card!.id).unwrap();
      onClose();
    } catch (e) {
      setError(apiErrorMessage(e, t("timeline.item.deleteFailed")));
    }
  };

  const typeName = typeDef ? seededName(typeDef.name, typeDef.nameKey) : card?.typeName ?? "";

  return (
    <ResponsiveDialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        {isCreate ? t("timeline.item.newItem", { type: typeName }) : card?.title}
        {!isCreate && (
          <Typography
            variant="caption"
            sx={{
              color: "text.secondary",
              display: "block"
            }}>
            {card?.projectKey}-{card?.number} · {typeName}
          </Typography>
        )}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{
          mt: 1
        }}>
          <TextField
            label={t("timeline.item.title")}
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            autoFocus
            required
            disabled={readOnly}
          />

          {offersParentEpic && (
            <TextField
              select
              label={t("timeline.item.parent")}
              value={programEpicId}
              onChange={(e) => setProgramEpicId(e.target.value)}
              disabled={readOnly}
              helperText={project?.parentProjectName ? t("timeline.item.parentHint", { program: project.parentProjectName }) : t("timeline.item.parentHintUnnamed")}
            >
              <MenuItem value="">{t("common.none")}</MenuItem>
              {parentProgramEpics.map((pe) => (
                <MenuItem key={pe.id} value={String(pe.id)}>
                  {pe.projectKey}-{pe.number} · {pe.title}
                </MenuItem>
              ))}
            </TextField>
          )}

          {isMilestone ? (
            <TextField
              label={t("timeline.item.date")}
              type="date"
              slotProps={{ inputLabel: { shrink: true } }}
              value={dueDate}
              onChange={(e) => setDueDate(e.target.value)}
              disabled={readOnly}
            />
          ) : (
            <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
              <TextField
                label={t("timeline.item.startDate")}
                type="date"
                slotProps={{ inputLabel: { shrink: true } }}
                value={startDate}
                onChange={(e) => setStartDate(e.target.value)}
                disabled={readOnly}
                sx={{ flex: 1 }}
              />
              <TextField
                label={t("timeline.item.dueDate")}
                type="date"
                slotProps={{ inputLabel: { shrink: true } }}
                value={dueDate}
                onChange={(e) => setDueDate(e.target.value)}
                disabled={readOnly}
                error={Boolean(startDate && dueDate && dueDate < startDate)}
                helperText={startDate && dueDate && dueDate < startDate ? t("timeline.item.dueBeforeStart") : undefined}
                sx={{ flex: 1 }}
              />
            </Stack>
          )}

          {error && <Alert severity="error">{error}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        {!isCreate && !readOnly && (
          <Box sx={{ mr: "auto" }}>
            {confirmingDelete ? (
              <Stack direction="row" spacing={1} sx={{
                alignItems: "center"
              }}>
                <Typography variant="body2">{t("timeline.item.confirmDelete")}</Typography>
                <Button size="small" color="error" onClick={remove}>
                  {t("timeline.item.yes")}
                </Button>
                <Button size="small" onClick={() => setConfirmingDelete(false)}>
                  {t("timeline.item.no")}
                </Button>
              </Stack>
            ) : (
              <Button size="small" color="error" startIcon={<DeleteOutlineIcon />} onClick={() => setConfirmingDelete(true)}>
                {t("common.delete")}
              </Button>
            )}
          </Box>
        )}
        <Button onClick={onClose}>{t("timeline.item.close")}</Button>
        {!readOnly && (
          <Button variant="contained" onClick={save} disabled={creating || updating || !title.trim()}>
            {isCreate ? t("timeline.item.create") : t("common.save")}
          </Button>
        )}
      </DialogActions>
    </ResponsiveDialog>
  );
}
