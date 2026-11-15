import { useState } from "react";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Box,
  Button,
  Dialog,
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
  useGetProjectQuery,
  useGetProjectCardsQuery,
  useUpdateCardMutation,
} from "../store/api";
import { CardType, type CardDto } from "../types";
import { apiErrorMessage } from "../apiError";

/**
 * A lightweight editor for timeline-native items: a program's Program Epics and Milestones,
 * and milestone CREATION in regular projects. (Everything else uses the full card editor -
 * this dialog saves only title/dates/parent, so cards with board placement must not round-trip
 * through it.) A Milestone is a single date; a Program Epic has a start/due range and - when
 * the program is itself under another program - an optional parent Program Epic.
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
  const type = card?.type ?? createType ?? CardType.ProgramEpic;
  const isMilestone = type === CardType.Milestone;

  const { data: project } = useGetProjectQuery(projectId);
  const parentId = project?.parentProjectId ?? 0;
  // A program under another program: its Program Epics MAY parent to one of the PARENT
  // program's Program Epics (optional - schedule constraints apply only when set).
  const { data: parentCards = [] } = useGetProjectCardsQuery(parentId, { skip: !parentId || isMilestone });
  const parentProgramEpics = parentCards.filter((c) => c.type === CardType.ProgramEpic);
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
    setProgramEpicId(card?.programEpicId != null ? String(card.programEpicId) : "");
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
          programEpicId: offersParentEpic && programEpicId ? Number(programEpicId) : null,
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
            programEpicId: offersParentEpic && programEpicId ? Number(programEpicId) : null,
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

  const typeName = isMilestone ? t("timeline.item.milestone") : t("timeline.item.programEpic");

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        {isCreate ? (isMilestone ? t("timeline.item.newMilestone") : t("timeline.item.newProgramEpic")) : card?.title}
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
    </Dialog>
  );
}
