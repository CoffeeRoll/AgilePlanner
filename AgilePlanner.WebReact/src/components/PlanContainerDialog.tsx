import {
  Alert,
  Button,
  DialogActions,
  DialogContent,
  DialogTitle,
  List,
  ListItem,
  ListItemText,
  Typography,
} from "@mui/material";
import { useTranslation } from "react-i18next";
import { useGetPlanPreviewQuery, usePlanContainerMutation } from "../store/api";
import type { CardDto, PlanItemDto } from "../types";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "./ResponsiveDialog";

interface Props {
  container: CardDto;
  /** The sprint to plan into, or null for the backlog. */
  sprintId: number | null;
  /** Its name, for the title; ignored for the backlog. */
  sprintName?: string;
  onClose: () => void;
}

const points = (items: PlanItemDto[]) => items.reduce((s, i) => s + (i.storyPoints ?? 0), 0);

/**
 * Asks before planning a container: what moves, what stays in the running sprint, and what is
 * already closed or there (Specs/CardHierarchy.md, "Planning a container"). The container itself
 * never goes in a sprint; its open work does, each card as a drag would move it.
 */
export default function PlanContainerDialog({ container, sprintId, sprintName, onClose }: Props) {
  const { t } = useTranslation();
  const { data: preview, isLoading, error } = useGetPlanPreviewQuery({ id: container.id, sprintId });
  const [plan, { isLoading: planning, error: planError }] = usePlanContainerMutation();

  const commit = () =>
    plan({ id: container.id, sprintId })
      .unwrap()
      .then(onClose)
      .catch(() => {});

  const failure = error ?? planError;

  return (
    <ResponsiveDialog open onClose={planning ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        {sprintId == null
          ? t("planning.plan.toBacklog", { title: container.title })
          : t("planning.plan.intoSprint", { title: container.title, sprint: sprintName ?? "" })}
      </DialogTitle>
      <DialogContent dividers>
        {failure && (
          <Alert severity="error" sx={{ mb: 2 }}>
            {apiErrorMessage(failure)}
          </Alert>
        )}
        {isLoading || !preview ? (
          !failure && <Typography sx={{ color: "text.secondary" }}>{t("common.loading")}</Typography>
        ) : preview.moving.length === 0 ? (
          <Typography>{t("planning.plan.nothing")}</Typography>
        ) : (
          <>
            <Typography sx={{ mb: 1 }}>
              {t("planning.plan.moving", { count: preview.moving.length, points: points(preview.moving) })}
            </Typography>
            <List dense disablePadding sx={{ mb: 1 }}>
              {preview.moving.map((item) => (
                <ListItem key={item.id} disableGutters>
                  <ListItemText
                    primary={`${item.ref} · ${item.title}`}
                    secondary={item.sprintName ?? t("planning.panels.backlog")}
                  />
                </ListItem>
              ))}
            </List>
          </>
        )}
        {preview && preview.inRunningSprint.length > 0 && (
          <>
            <Typography sx={{ mt: 1 }}>
              {t("planning.plan.staying", {
                count: preview.inRunningSprint.length,
                sprint: preview.inRunningSprint[0].sprintName ?? "",
              })}
            </Typography>
            <List dense disablePadding>
              {preview.inRunningSprint.map((item) => (
                <ListItem key={item.id} disableGutters>
                  <ListItemText primary={`${item.ref} · ${item.title}`} />
                </ListItem>
              ))}
            </List>
          </>
        )}
        {preview && preview.closed > 0 && (
          <Typography sx={{ mt: 1, color: "text.secondary" }}>{t("planning.plan.closed", { count: preview.closed })}</Typography>
        )}
        {preview && preview.alreadyThere > 0 && (
          <Typography sx={{ mt: 0.5, color: "text.secondary" }}>
            {t("planning.plan.alreadyThere", { count: preview.alreadyThere })}
          </Typography>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={planning}>
          {t("common.cancel")}
        </Button>
        <Button variant="contained" onClick={commit} disabled={planning || !preview || preview.moving.length === 0}>
          {t("planning.plan.confirm")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
