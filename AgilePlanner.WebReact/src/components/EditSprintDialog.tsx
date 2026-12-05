import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Button,
  DialogActions,
  DialogContent,
  DialogTitle,
  Stack,
  TextField,
} from "@mui/material";
import { useUpdateSprintMutation } from "../store/api";
import type { SprintDto } from "../types";
import { addDays, toIso } from "./timeline/dates";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "./ResponsiveDialog";

// The reader's calendar day, not UTC's: toISOString() alone is already tomorrow by evening in the US.
const todayIso = () => toIso(new Date()).slice(0, 10);
const twoWeeksIso = () => toIso(addDays(new Date(), 14)).slice(0, 10);

interface Props {
  sprint: SprintDto;
  /** Shown when the dialog was opened because activation requires dates. */
  activationNote?: boolean;
  /** False for dateless "boards" (projects with sprints disabled): the date fields are
   * hidden and the stored values are left untouched. Defaults to true. */
  requireDates?: boolean;
  onClose: () => void;
  onSaved?: (sprint: SprintDto) => void;
}

/** Edit a sprint's name, goal, and dates. Dates default to today -> two weeks out. */
export default function EditSprintDialog({ sprint, activationNote, requireDates = true, onClose, onSaved }: Props) {
  const [updateSprint, { isLoading: saving }] = useUpdateSprintMutation();
  const { t } = useTranslation();

  const [name, setName] = useState(sprint.name);
  const [goal, setGoal] = useState(sprint.goal ?? "");
  const [start, setStart] = useState(sprint.startDate ? sprint.startDate.slice(0, 10) : todayIso());
  const [end, setEnd] = useState(sprint.endDate ? sprint.endDate.slice(0, 10) : twoWeeksIso());
  const [error, setError] = useState<string | null>(null);

  // Save enables only when a field differs from the sprint. A dateless sprint pre-fills
  // default dates, so it counts as changed immediately - exactly the activation flow.
  const dirty =
    name.trim() !== sprint.name ||
    (goal.trim() || null) !== (sprint.goal ?? null) ||
    (requireDates &&
      (start !== (sprint.startDate ? sprint.startDate.slice(0, 10) : "") ||
        end !== (sprint.endDate ? sprint.endDate.slice(0, 10) : "")));

  const save = async () => {
    if (!name.trim() || (requireDates && (!start || !end))) return;
    if (requireDates && new Date(end) < new Date(start)) {
      setError(t("planning.edit.endBeforeStart"));
      return;
    }
    setError(null);
    try {
      const updated = await updateSprint({
        id: sprint.id,
        body: {
          name: name.trim(),
          goal: goal.trim() || null,
          // Boards keep whatever they had (nothing, normally) - they're dateless by design.
          startDate: requireDates ? new Date(start).toISOString() : sprint.startDate ?? null,
          endDate: requireDates ? new Date(end).toISOString() : sprint.endDate ?? null,
          status: sprint.status,
        },
      }).unwrap();
      onSaved?.(updated);
      onClose();
    } catch (e) {
      setError(apiErrorMessage(e, t("planning.edit.failed")));
    }
  };

  return (
    <ResponsiveDialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{requireDates ? t("planning.edit.titleSprint") : t("planning.edit.titleBoard")}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2} sx={{
          mt: 0.5
        }}>
          {activationNote && (
            <Alert severity="info">{t("planning.edit.datesRequired")}</Alert>
          )}
          {error && <Alert severity="error">{error}</Alert>}
          <TextField label={t("planning.edit.name")} value={name} onChange={(e) => setName(e.target.value)} fullWidth required />
          <TextField label={t("planning.edit.goal")} value={goal} onChange={(e) => setGoal(e.target.value)} fullWidth multiline />
          {/* Boards (sprints disabled) are dateless by design - no date fields at all. */}
          {requireDates && (
            <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
              <TextField
                label={t("planning.edit.startDate")}
                type="date"
                slotProps={{ inputLabel: { shrink: true } }}
                value={start}
                onChange={(e) => setStart(e.target.value)}
                required
                sx={{ flex: 1 }}
              />
              <TextField
                label={t("planning.edit.endDate")}
                type="date"
                slotProps={{ inputLabel: { shrink: true } }}
                value={end}
                onChange={(e) => setEnd(e.target.value)}
                required
                sx={{ flex: 1 }}
              />
            </Stack>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t("common.cancel")}</Button>
        <Button
          variant="contained"
          onClick={save}
          disabled={!dirty || saving || !name.trim() || (requireDates && (!start || !end))}
        >
          {saving ? t("planning.edit.saving") : t("common.save")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
