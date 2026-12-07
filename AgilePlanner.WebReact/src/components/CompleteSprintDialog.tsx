import {
  Button,
  Chip,
  DialogActions,
  DialogContent,
  DialogTitle,
  Stack,
  Typography,
} from "@mui/material";
import CheckCircleOutlineIcon from "@mui/icons-material/CheckCircleOutlined";
import ReplayIcon from "@mui/icons-material/Replay";
import { Trans, useTranslation } from "react-i18next";
import { useGetCardsBySprintQuery, useGetProjectQuery } from "../store/api";
import { projectFeatures } from "../features";
import type { CardDto, SprintDto } from "../types";
import ResponsiveDialog from "./ResponsiveDialog";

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
  const { t } = useTranslation();
  const { data: project } = useGetProjectQuery(sprint.projectId, { skip: !sprint.projectId });
  // A "board" on a non-sprint project is just a dateless sprint; relabel the noun to match.
  const usesSprints = projectFeatures(project).sprints;
  const done = cards.filter((c) => c.completedAt);
  const open = cards.filter((c) => !c.completedAt);
  const pts = (list: CardDto[]) => list.reduce((s, c) => s + (c.storyPoints ?? 0), 0);

  return (
    <ResponsiveDialog open onClose={busy ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t("planning.complete.title", { name: sprint.name })}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2}>
          <Stack direction="row" spacing={1} sx={{
            alignItems: "flex-start"
          }}>
            <CheckCircleOutlineIcon color="success" fontSize="small" sx={{ mt: 0.25 }} />
            <Typography variant="body2">
              {/* <Trans> because the bold part sits inside the sentence, and another language may
                  need it somewhere else. Only numbers go in: user text in a <Trans> string could
                  be read as markup. */}
              <Trans
                i18nKey={usesSprints ? "planning.complete.archivedSprint" : "planning.complete.archivedBoard"}
                count={done.length}
                values={{ points: pts(done) }}
                components={{ b: <b /> }}
              />
            </Typography>
          </Stack>

          <Stack direction="row" spacing={1} sx={{
            alignItems: "flex-start"
          }}>
            <ReplayIcon color="warning" fontSize="small" sx={{ mt: 0.25 }} />
            <Typography variant="body2">
              <Trans
                i18nKey="planning.complete.returned"
                count={open.length}
                values={{ points: pts(open) }}
                components={{ b: <b /> }}
              />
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
                  label={c.storyPoints != null ? t("planning.complete.chip", { title: c.title, count: c.storyPoints }) : c.title}
                />
              ))}
            </Stack>
          )}

          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            {usesSprints
              ? t("planning.complete.scopeSprint", { points: pts(cards) })
              : t("planning.complete.scopeBoard", { points: pts(cards) })}
          </Typography>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          {t("common.cancel")}
        </Button>
        <Button variant="contained" color="success" onClick={onConfirm} disabled={busy}>
          {busy ? t("planning.complete.completing") : usesSprints ? t("planning.complete.completeSprint") : t("planning.complete.completeBoard")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
