import {
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Stack,
  Typography,
} from "@mui/material";
import CheckCircleOutlineIcon from "@mui/icons-material/CheckCircleOutlined";
import ReplayIcon from "@mui/icons-material/Replay";
import { useGetCardsBySprintQuery, useGetProjectQuery } from "../store/api";
import { projectFeatures } from "../features";
import type { CardDto, SprintDto } from "../types";

interface Props {
  sprint: SprintDto;
  busy: boolean;
  onConfirm: () => void;
  onClose: () => void;
  /** When provided, listed items become clickable (cancels completion and opens the card). */
  onOpenCard?: (card: CardDto) => void;
}

/** Confirmation dialog for completing a sprint, previewing exactly what will happen. */
export default function CompleteSprintDialog({ sprint, busy, onConfirm, onClose, onOpenCard }: Props) {
  const { data: cards = [] } = useGetCardsBySprintQuery(sprint.id);
  const { data: project } = useGetProjectQuery(sprint.projectId, { skip: !sprint.projectId });
  // A "board" on a non-sprint project is just a dateless sprint; relabel the noun to match.
  const noun = projectFeatures(project).sprints ? "sprint" : "board";
  const done = cards.filter((c) => c.completedAt);
  const open = cards.filter((c) => !c.completedAt);
  const pts = (list: CardDto[]) => list.reduce((s, c) => s + (c.storyPoints ?? 0), 0);

  return (
    <Dialog open onClose={busy ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>Complete "{sprint.name}"?</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2}>
          <Stack direction="row" spacing={1} sx={{
            alignItems: "flex-start"
          }}>
            <CheckCircleOutlineIcon color="success" fontSize="small" sx={{ mt: 0.25 }} />
            <Typography variant="body2">
              <b>
                {done.length} completed item{done.length === 1 ? "" : "s"} ({pts(done)} pts)
              </b>{" "}
              will be archived with this {noun}.
            </Typography>
          </Stack>

          <Stack direction="row" spacing={1} sx={{
            alignItems: "flex-start"
          }}>
            <ReplayIcon color="warning" fontSize="small" sx={{ mt: 0.25 }} />
            <Typography variant="body2">
              <b>
                {open.length} unfinished item{open.length === 1 ? "" : "s"} ({pts(open)} pts)
              </b>{" "}
              will return to the backlog for re-planning.
            </Typography>
          </Stack>

          {open.length > 0 && (
            <Stack direction="row" spacing={1} useFlexGap sx={{
              flexWrap: "wrap"
            }}>
              {open.map((c) => (
                <Chip
                  key={c.id}
                  size="small"
                  variant="outlined"
                  clickable={!!onOpenCard}
                  onClick={onOpenCard ? () => onOpenCard(c) : undefined}
                  label={`${c.title}${c.storyPoints != null ? ` (${c.storyPoints} pt)` : ""}`}
                />
              ))}
            </Stack>
          )}

          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            The {noun}'s committed scope ({pts(cards)} pts) is recorded for reports. This can't be undone.
          </Typography>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          Cancel
        </Button>
        <Button variant="contained" color="success" onClick={onConfirm} disabled={busy}>
          {busy ? "Completing..." : `Complete ${noun}`}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
