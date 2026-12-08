import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Alert, Button, DialogActions, DialogContent, DialogTitle, Stack, TextField } from "@mui/material";
import { useCreateSprintMutation } from "../store/api";
import type { SprintDto } from "../types";
import { nextSprint, overlapping } from "../sprintSchedule";
import { useSprintLength } from "../hooks/useSprintLength";
import { toIso } from "./timeline/dates";
import SprintOverlapWarning from "./SprintOverlapWarning";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "./ResponsiveDialog";

interface Props {
  projectId: number;
  /** The project's sprints, which the new one is named after and dated from. */
  sprints: SprintDto[];
  onClose: () => void;
}

/**
 * A new sprint, prefilled from the latest one (Specs/SprintAndContainerPages.md section 2): the
 * next name in its series, starting the day after it ends, as long as it was.
 *
 * The planning page has its own name box for a sprint made in the middle of planning, which
 * starts without dates. This is the complete way in, so the dates are offered, but they can still
 * be cleared: a sprint without dates is allowed, and only activating it asks for them.
 */
export default function NewSprintDialog({ projectId, sprints, onClose }: Props) {
  const { t } = useTranslation();
  const lengthLabel = useSprintLength();
  const [createSprint, { isLoading: creating }] = useCreateSprintMutation();

  // Computed once: the form is the user's from here, and a refetch must not overwrite what they typed.
  const [offered] = useState(() =>
    nextSprint(sprints, toIso(new Date()).slice(0, 10), (n) => t("sprints.new.defaultName", { n })),
  );
  const [name, setName] = useState(offered.name);
  const [start, setStart] = useState(offered.start ?? "");
  const [end, setEnd] = useState(offered.end ?? "");
  const [goal, setGoal] = useState("");
  const [error, setError] = useState<string | null>(null);

  const dated = start !== "" && end !== "";
  const halfDated = (start === "") !== (end === "");
  const backwards = dated && end < start;
  const overlaps = dated && !backwards ? overlapping(start, end, sprints) : [];
  const length = dated && !backwards ? lengthLabel(start, end) : null;

  const create = async () => {
    if (!name.trim() || halfDated || backwards) return;
    setError(null);
    try {
      await createSprint({
        projectId,
        name: name.trim(),
        goal: goal.trim() || null,
        // Midnight UTC of the day picked, as EditSprintDialog stores a sprint's dates.
        startDate: dated ? new Date(start).toISOString() : null,
        endDate: dated ? new Date(end).toISOString() : null,
      }).unwrap();
      onClose();
    } catch (e) {
      setError(apiErrorMessage(e, t("sprints.new.failed")));
    }
  };

  return (
    <ResponsiveDialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t("sprints.new.title")}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2} sx={{ mt: 0.5 }}>
          {error && <Alert severity="error">{error}</Alert>}
          <TextField
            label={t("planning.edit.name")}
            value={name}
            onChange={(e) => setName(e.target.value)}
            fullWidth
            required
            autoFocus
          />
          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField
              label={t("planning.edit.startDate")}
              type="date"
              slotProps={{ inputLabel: { shrink: true } }}
              value={start}
              onChange={(e) => setStart(e.target.value)}
              sx={{ flex: 1 }}
            />
            <TextField
              label={t("planning.edit.endDate")}
              type="date"
              slotProps={{ inputLabel: { shrink: true } }}
              value={end}
              onChange={(e) => setEnd(e.target.value)}
              error={backwards}
              helperText={backwards ? t("planning.edit.endBeforeStart") : length}
              sx={{ flex: 1 }}
            />
          </Stack>
          {halfDated && <Alert severity="info">{t("sprints.new.datesTogether")}</Alert>}
          <SprintOverlapWarning sprints={overlaps} />
          <TextField label={t("planning.edit.goal")} value={goal} onChange={(e) => setGoal(e.target.value)} fullWidth multiline />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t("common.cancel")}</Button>
        <Button variant="contained" onClick={create} disabled={creating || !name.trim() || halfDated || backwards}>
          {creating ? t("sprints.new.creating") : t("sprints.new.create")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
