import type { ReactNode } from "react";
import {
  Button,
  DialogActions,
  DialogContent,
  DialogTitle,
  Typography,
} from "@mui/material";
import { useTranslation } from "react-i18next";
import ResponsiveDialog from "./ResponsiveDialog";
interface Props {
  open: boolean;
  /** The question, e.g. "Delete requirement?". Phrased as a question, because it is one. */
  title: string;
  /**
   * What will happen, in the caller's own words. This is deliberately not a prop with a default:
   * the consequence differs per entity and is the only part of the dialog a user reads carefully
   * ("its past runs are kept" versus "permanently removed" is the whole decision).
   */
  children: ReactNode;
  onCancel: () => void;
  onConfirm: () => void;
  /** Overrides the confirm button label where "Delete" is not the right verb. */
  confirmLabel?: string;
  /** Disables both buttons while the delete is in flight, so it cannot be fired twice. */
  busy?: boolean;
}

/**
 * The confirmation shown before anything is destroyed.
 *
 * Six components hand-rolled this dialog with the same structure and near-identical copy
 * (Specs/CodeQualityReview.md C5). Sharing it is not really about the lines saved. A destructive
 * confirmation is a safety control, and the useful property of a safety control is that it looks
 * and behaves the same everywhere: the same red on the same side, the same wording, cancel always
 * in the same place. Six copies drift, and a user who has learned one of them has not learned the
 * others.
 *
 * It also gives the pattern one place to grow. If a delete ever needs a typed confirmation, or an
 * "N items will also be removed" count, that is a change here rather than six changes and an
 * argument about which ones need it.
 */
export default function ConfirmDeleteDialog({
  open,
  title,
  children,
  onCancel,
  onConfirm,
  confirmLabel,
  busy = false,
}: Props) {
  const { t } = useTranslation();
  return (
    <ResponsiveDialog open={open} onClose={busy ? undefined : onCancel} maxWidth="xs" fullWidth>
      <DialogTitle>{title}</DialogTitle>
      <DialogContent>
        <Typography variant="body2">{children}</Typography>
      </DialogContent>
      <DialogActions>
        {/* Cancel first, and not the error colour: the safe choice should be the easy one. */}
        <Button onClick={onCancel} disabled={busy}>
          {t("common.cancel")}
        </Button>
        <Button color="error" variant="contained" onClick={onConfirm} disabled={busy}>
          {confirmLabel ?? t("common.delete")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
