import {
  Button,
  DialogActions,
  DialogContent,
  DialogTitle,
  List,
  ListItem,
  ListItemText,
  Typography,
} from "@mui/material";
import type { CardDto } from "../types";
import { cardRef } from "../labels";
import { formatDate } from "../format";
import { useTranslation } from "react-i18next";
import ResponsiveDialog from "./ResponsiveDialog";

/**
 * Confirms closing a work item from somewhere other than the board, and warns before REOPENING one.
 *
 * Closing is not just a state change: it stamps `CompletedAt`, which drives sprint burndown,
 * velocity, the reports page and epic completion roll-up. A mis-click moves numbers other people
 * read. So rather than "Are you sure?", this says what is about to happen - the part nobody can
 * currently see.
 *
 * See Specs/ArchivePage.md for which paths are confirmed and which are deliberately not: the board
 * drag and the subtask checkbox are exempt, because confirming the gesture a workflow is built
 * around just teaches people to dismiss dialogs.
 */
export default function ConfirmCloseDialog({
  card,
  mode,
  sprintName,
  onConfirm,
  onCancel,
}: {
  card: CardDto;
  mode: "close" | "reopen";
  /** The sprint this counts toward, when it is in one. */
  sprintName?: string | null;
  onConfirm: () => void;
  onCancel: () => void;
}) {
  const { t } = useTranslation();
  const ref = cardRef(card);
  const today = formatDate(new Date(), "monthDay");
  const completed = card.completedAt
    ? formatDate(card.completedAt, "monthDayYear")
    : null;

  if (mode === "reopen") {
    return (
      <ResponsiveDialog open onClose={onCancel} maxWidth="xs" fullWidth>
        <DialogTitle>{t("cards.close.reopenTitle", { ref })}</DialogTitle>
        <DialogContent>
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
            {/* The data-loss part, and the reason this warning is NOT gated on the project setting:
                moving off Closed sets CompletedAt back to null, so the original date is gone. */}
            {completed
              ? t("cards.close.completedOn", { title: card.title, date: completed })
              : t("cards.close.completed", { title: card.title })}{" "}
            {sprintName ? t("cards.close.reopenClearsSprint", { sprint: sprintName }) : t("cards.close.reopenClears")}
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={onCancel}>{t("common.cancel")}</Button>
          <Button color="warning" variant="contained" onClick={onConfirm}>
            {t("cards.close.reopen")}
          </Button>
        </DialogActions>
      </ResponsiveDialog>
    );
  }

  return (
    <ResponsiveDialog open onClose={onCancel} maxWidth="xs" fullWidth>
      <DialogTitle>{t("cards.close.closeTitle", { ref })}</DialogTitle>
      <DialogContent>
        <Typography variant="body2" sx={{
          color: "text.secondary"
        }}>
          {t("cards.close.willComplete", { title: card.title, date: today })}
        </Typography>
        {/* Each line appears only when it applies - a confirmation that lists things that aren't
            true is worse than one that says nothing. */}
        <List dense sx={{ mt: 0.5 }}>
          {sprintName && (
            <ListItem disableGutters sx={{ py: 0 }}>
              <ListItemText
                primary={t("cards.close.countsToward", { sprint: sprintName })}
                slotProps={{ primary: { variant: "body2", color: "text.secondary" } }}
              />
            </ListItem>
          )}
          {card.epicTitle && (
            <ListItem disableGutters sx={{ py: 0 }}>
              <ListItemText
                // No sibling count: knowing whether this is the LAST open item would mean fetching
                // the whole project to draw a dialog. Naming the epic is the honest, cheap half -
                // it says a roll-up may follow without claiming to know that it will.
                primary={t("cards.close.rollsUp", { epic: card.epicTitle })}
                slotProps={{ primary: { variant: "body2", color: "text.secondary" } }}
              />
            </ListItem>
          )}
        </List>
      </DialogContent>
      <DialogActions>
        <Button onClick={onCancel}>{t("common.cancel")}</Button>
        <Button color="primary" variant="contained" onClick={onConfirm}>
          {t("cards.close.closeTask")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
