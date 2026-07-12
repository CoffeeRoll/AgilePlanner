import { useState } from "react";
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Stack,
  TextField,
} from "@mui/material";
import { useUpdateSprintMutation } from "../store/api";
import type { SprintDto } from "../types";

export const todayIso = () => new Date().toISOString().slice(0, 10);
export const twoWeeksIso = () => new Date(Date.now() + 14 * 86400000).toISOString().slice(0, 10);

interface Props {
  sprint: SprintDto;
  /** Shown when the dialog was opened because activation requires dates. */
  activationNote?: boolean;
  onClose: () => void;
  onSaved?: (sprint: SprintDto) => void;
}

/** Edit a sprint's name, goal, and dates. Dates default to today → two weeks out. */
export default function EditSprintDialog({ sprint, activationNote, onClose, onSaved }: Props) {
  const [updateSprint, { isLoading: saving }] = useUpdateSprintMutation();

  const [name, setName] = useState(sprint.name);
  const [goal, setGoal] = useState(sprint.goal ?? "");
  const [start, setStart] = useState(sprint.startDate ? sprint.startDate.slice(0, 10) : todayIso());
  const [end, setEnd] = useState(sprint.endDate ? sprint.endDate.slice(0, 10) : twoWeeksIso());
  const [error, setError] = useState<string | null>(null);

  // Save enables only when a field differs from the sprint. A dateless sprint pre-fills
  // default dates, so it counts as changed immediately — exactly the activation flow.
  const dirty =
    name.trim() !== sprint.name ||
    (goal.trim() || null) !== (sprint.goal ?? null) ||
    start !== (sprint.startDate ? sprint.startDate.slice(0, 10) : "") ||
    end !== (sprint.endDate ? sprint.endDate.slice(0, 10) : "");

  const save = async () => {
    if (!name.trim() || !start || !end) return;
    if (new Date(end) < new Date(start)) {
      setError("The end date must be after the start date.");
      return;
    }
    setError(null);
    try {
      const updated = await updateSprint({
        id: sprint.id,
        body: {
          name: name.trim(),
          goal: goal.trim() || null,
          startDate: new Date(start).toISOString(),
          endDate: new Date(end).toISOString(),
          status: sprint.status,
        },
      }).unwrap();
      onSaved?.(updated);
      onClose();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Could not save the sprint.");
    }
  };

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>Edit sprint</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2} mt={0.5}>
          {activationNote && (
            <Alert severity="info">Start and end dates are required before this sprint can be activated.</Alert>
          )}
          {error && <Alert severity="error">{error}</Alert>}
          <TextField label="Name" value={name} onChange={(e) => setName(e.target.value)} fullWidth required />
          <TextField label="Goal (optional)" value={goal} onChange={(e) => setGoal(e.target.value)} fullWidth multiline />
          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField
              label="Start date"
              type="date"
              slotProps={{ inputLabel: { shrink: true } }}
              value={start}
              onChange={(e) => setStart(e.target.value)}
              required
              sx={{ flex: 1 }}
            />
            <TextField
              label="End date"
              type="date"
              slotProps={{ inputLabel: { shrink: true } }}
              value={end}
              onChange={(e) => setEnd(e.target.value)}
              required
              sx={{ flex: 1 }}
            />
          </Stack>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Cancel</Button>
        <Button variant="contained" onClick={save} disabled={!dirty || saving || !name.trim() || !start || !end}>
          {saving ? "Saving…" : "Save"}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
