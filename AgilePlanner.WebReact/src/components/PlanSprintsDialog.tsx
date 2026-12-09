import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Button,
  DialogActions,
  DialogContent,
  DialogTitle,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import { useCreateSprintsMutation } from "../store/api";
import type { SprintDto } from "../types";
import { MAX_SPRINT_RUN, nextSprint, overlapping, sprintLength, sprintRun } from "../sprintSchedule";
import { useLengthText } from "../hooks/useSprintLength";
import { formatDate } from "../format";
import { parseDay, toIso } from "./timeline/dates";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "./ResponsiveDialog";
import SprintOverlapWarning from "./SprintOverlapWarning";

/** The lengths offered, in days, first and last day counted: one to four weeks. */
const WEEKS = [7, 14, 21, 28];

/** How many sprints may be asked for, from one to the most the server takes at once. */
const COUNTS = Array.from({ length: MAX_SPRINT_RUN }, (_, i) => i + 1);

interface Props {
  projectId: number;
  /** The project's sprints, which the run is named after and dated from. */
  sprints: SprintDto[];
  onClose: () => void;
}

/**
 * Several sprints back to back, for a team on a fixed cadence that sets up a quarter at once
 * (Specs/SprintAndContainerPages.md section 2).
 *
 * It starts where "New sprint" would, the day after the last sprint ends and as long as it was,
 * and shows every sprint it will create before it does. They are created in one request, so a
 * failure creates none rather than leaving a gap in the run.
 */
export default function PlanSprintsDialog({ projectId, sprints, onClose }: Props) {
  const { t } = useTranslation();
  const lengthText = useLengthText();
  const [createSprints, { isLoading: creating }] = useCreateSprintsMutation();
  const fallback = (n: number) => t("sprints.new.defaultName", { n });

  // Computed once, like "New sprint": a refetch must not move what the user is looking at.
  const [offered] = useState(() => nextSprint(sprints, toIso(new Date()).slice(0, 10), fallback));
  const offeredLength = sprintLength(offered.start!, offered.end!);
  const [start, setStart] = useState(offered.start ?? "");
  const [length, setLength] = useState(offeredLength);
  const [count, setCount] = useState(4);
  const [error, setError] = useState<string | null>(null);

  // A length the last sprint had that is not a whole number of weeks is offered too, first.
  const lengths = WEEKS.includes(offeredLength) ? WEEKS : [offeredLength, ...WEEKS];
  const run = start ? sprintRun(sprints, start, length, count, fallback) : [];
  const overlaps = run.length > 0 ? overlapping(run[0].start, run[run.length - 1].end, sprints) : [];
  const day = (d: string | null) => (d ? formatDate(parseDay(d)) : "-");

  const create = async () => {
    if (run.length === 0) return;
    setError(null);
    try {
      await createSprints(
        run.map((s) => ({
          projectId,
          name: s.name,
          goal: null,
          // Midnight UTC of each day, as EditSprintDialog stores a sprint's dates.
          startDate: new Date(s.start!).toISOString(),
          endDate: new Date(s.end!).toISOString(),
        })),
      ).unwrap();
      onClose();
    } catch (e) {
      setError(apiErrorMessage(e, t("sprints.plan.failed")));
    }
  };

  return (
    <ResponsiveDialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t("sprints.plan.title")}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2} sx={{ mt: 0.5 }}>
          {error && <Alert severity="error">{error}</Alert>}
          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField
              label={t("sprints.plan.start")}
              type="date"
              slotProps={{ inputLabel: { shrink: true } }}
              value={start}
              onChange={(e) => setStart(e.target.value)}
              required
              sx={{ flex: 1 }}
            />
            <TextField
              select
              label={t("sprints.plan.length")}
              value={length}
              onChange={(e) => setLength(Number(e.target.value))}
              sx={{ flex: 1 }}
            >
              {lengths.map((days) => (
                <MenuItem key={days} value={days}>
                  {lengthText(days)}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              select
              label={t("sprints.plan.count")}
              value={count}
              onChange={(e) => setCount(Number(e.target.value))}
              sx={{ minWidth: 120 }}
            >
              {COUNTS.map((n) => (
                <MenuItem key={n} value={n}>
                  {n}
                </MenuItem>
              ))}
            </TextField>
          </Stack>
          <Stack component="ul" spacing={0.5} sx={{ listStyle: "none", m: 0, p: 0 }} aria-label={t("sprints.plan.preview")}>
            {run.map((s) => (
              <Stack component="li" key={s.name} direction="row" spacing={2}>
                <Typography variant="body2" sx={{ fontWeight: 500, minWidth: 160 }}>
                  {s.name}
                </Typography>
                <Typography variant="body2" sx={{ color: "text.secondary" }}>
                  {t("sprints.dates", { start: day(s.start), end: day(s.end) })}
                </Typography>
              </Stack>
            ))}
          </Stack>
          <SprintOverlapWarning sprints={overlaps} />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t("common.cancel")}</Button>
        <Button variant="contained" onClick={create} disabled={creating || run.length === 0}>
          {creating ? t("sprints.new.creating") : t("sprints.plan.create", { count: run.length })}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
