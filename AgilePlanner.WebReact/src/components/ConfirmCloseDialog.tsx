import {
  Button,
  Dialog,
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
  const ref = cardRef(card);
  const today = new Date().toLocaleDateString(undefined, { day: "numeric", month: "short" });
  const completed = card.completedAt
    ? new Date(card.completedAt).toLocaleDateString(undefined, { day: "numeric", month: "short", year: "numeric" })
    : null;

  if (mode === "reopen") {
    return (
      <Dialog open onClose={onCancel} maxWidth="xs" fullWidth>
        <DialogTitle>Reopen {ref}?</DialogTitle>
        <DialogContent>
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
            {/* The data-loss part, and the reason this warning is NOT gated on the project setting:
                moving off Closed sets CompletedAt back to null, so the original date is gone. */}
            “{card.title}” was completed{completed ? ` on ${completed}` : ""}. Reopening clears that
            date - if it is closed again later it will count on the new date instead
            {sprintName ? `, and ${sprintName}'s report will change` : ""}.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={onCancel}>Cancel</Button>
          <Button color="warning" variant="contained" onClick={onConfirm}>
            Reopen
          </Button>
        </DialogActions>
      </Dialog>
    );
  }

  return (
    <Dialog open onClose={onCancel} maxWidth="xs" fullWidth>
      <DialogTitle>Close {ref}?</DialogTitle>
      <DialogContent>
        <Typography variant="body2" sx={{
          color: "text.secondary"
        }}>
          “{card.title}” will be marked complete today ({today}).
        </Typography>
        {/* Each line appears only when it applies - a confirmation that lists things that aren't
            true is worse than one that says nothing. */}
        <List dense sx={{ mt: 0.5 }}>
          {sprintName && (
            <ListItem disableGutters sx={{ py: 0 }}>
              <ListItemText
                primary={`It counts toward ${sprintName}'s burndown.`}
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
                primary={`It rolls up to ${card.epicTitle}, which closes once all its work is done.`}
                slotProps={{ primary: { variant: "body2", color: "text.secondary" } }}
              />
            </ListItem>
          )}
        </List>
      </DialogContent>
      <DialogActions>
        <Button onClick={onCancel}>Cancel</Button>
        <Button color="primary" variant="contained" onClick={onConfirm}>
          Close task
        </Button>
      </DialogActions>
    </Dialog>
  );
}
