import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button, DialogActions, DialogContent, DialogTitle, TextField, Typography } from "@mui/material";
import ResponsiveDialog from "../ResponsiveDialog";

/**
 * Names a new sprint from the dependency graph. Like one added on the planning page, it starts
 * without dates and goes after the other planned sprints. Mounted only while open, so each opening
 * starts from the suggested name.
 */
export default function NewSprintDialog({
  suggested,
  busy,
  onCreate,
  onClose,
}: {
  suggested: string;
  busy: boolean;
  onCreate: (name: string) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const [name, setName] = useState(suggested);
  const submit = () => {
    if (name.trim() && !busy) onCreate(name.trim());
  };
  return (
    <ResponsiveDialog open onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t("dependencies.newSprint.title")}</DialogTitle>
      <DialogContent>
        <TextField
          autoFocus
          fullWidth
          size="small"
          label={t("dependencies.newSprint.name")}
          value={name}
          onChange={(e) => setName(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") submit();
          }}
          sx={{ mt: 1 }}
        />
        <Typography variant="body2" sx={{ color: "text.secondary", mt: 1 }}>
          {t("dependencies.newSprint.hint")}
        </Typography>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t("common.cancel")}</Button>
        <Button variant="contained" disabled={busy || !name.trim()} onClick={submit}>
          {t("dependencies.newSprint.create")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
