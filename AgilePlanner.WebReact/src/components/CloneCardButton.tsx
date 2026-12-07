import { useState } from "react";
import {
  Button,
  DialogActions,
  DialogContent,
  DialogTitle,
  MenuItem,
  Snackbar,
  TextField,
  Typography,
} from "@mui/material";
import ContentCopyIcon from "@mui/icons-material/ContentCopy";
import { useTranslation } from "react-i18next";
import { useCreateCardMutation, useGetProjectsQuery } from "../store/api";
import type { CardDto } from "../types";
import { cardRef } from "../labels";
import { canEditProject } from "../permissions";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "./ResponsiveDialog";

/**
 * Clone a task into an editable project's backlog (details copied; comments/completion not).
 * Works from read-only (public) projects too: the copy lands in one of the caller's own
 * projects. Renders nothing when there's no editable target.
 */
export default function CloneCardButton({ card }: { card: CardDto }) {
  const { data: allProjects = [] } = useGetProjectsQuery();
  const cloneTargets = allProjects.filter(canEditProject);
  const [open, setOpen] = useState(false);
  const [target, setTarget] = useState("");
  const [message, setMessage] = useState<string | null>(null);
  const [createCard, { isLoading: cloning }] = useCreateCardMutation();
  const { t } = useTranslation();

  if (cloneTargets.length === 0) {
    return null;
  }

  const openDialog = () => {
    // Default to cloning in place when the caller can edit here, else their first project.
    const preferred = cloneTargets.find((p) => p.id === card.projectId) ?? cloneTargets[0];
    setTarget(preferred ? String(preferred.id) : "");
    setOpen(true);
  };

  const clone = async () => {
    const targetId = Number(target);
    const project = cloneTargets.find((p) => p.id === targetId);
    try {
      await createCard({
        projectId: targetId,
        title: card.title,
        description: card.description,
        type: card.type,
        priority: card.priority,
        storyPoints: card.storyPoints,
        // Membership isn't guaranteed across projects; keep the assignee only in-project.
        assignedUserId: targetId === card.projectId ? card.assignedUserId : undefined,
      }).unwrap();
      setOpen(false);
      setMessage(t("cards.clone.done", { title: card.title, project: project?.key ?? "" }));
    } catch (e) {
      setOpen(false);
      setMessage(apiErrorMessage(e, t("cards.clone.failed")));
    }
  };

  return (
    <>
      <Button startIcon={<ContentCopyIcon />} onClick={openDialog}>
        {t("cards.clone.button")}
      </Button>

      <ResponsiveDialog open={open} onClose={() => setOpen(false)} maxWidth="xs" fullWidth>
        <DialogTitle>{t("cards.clone.title", { ref: cardRef(card) })}</DialogTitle>
        <DialogContent>
          <Typography
            variant="body2"
            sx={{
              color: "text.secondary",
              mb: 2
            }}>
            {t("cards.clone.help")}
          </Typography>
          <TextField
            select
            fullWidth
            size="small"
            label={t("cards.clone.into")}
            value={target}
            onChange={(e) => setTarget(e.target.value)}
          >
            {cloneTargets.map((p) => (
              <MenuItem key={p.id} value={String(p.id)}>
                {p.key} · {p.name}
              </MenuItem>
            ))}
          </TextField>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setOpen(false)}>{t("common.cancel")}</Button>
          <Button variant="contained" disabled={cloning || !target} onClick={() => void clone()}>
            {cloning ? t("cards.clone.cloning") : t("cards.clone.button")}
          </Button>
        </DialogActions>
      </ResponsiveDialog>

      <Snackbar
        open={message != null}
        autoHideDuration={4000}
        onClose={() => setMessage(null)}
        message={message}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
      />
    </>
  );
}
