import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button, Checkbox, DialogActions, DialogContent, DialogTitle, FormControlLabel, TextField } from "@mui/material";
import ResponsiveDialog from "../ResponsiveDialog";

/**
 * Names a new layout made from the columns on screen, and, for a project admin, shares it with the
 * project (Specs/PlanningLayouts.md, "Changing columns").
 */
export default function SaveLayoutDialog({
  canShare,
  onSave,
  onClose,
}: {
  canShare: boolean;
  onSave: (name: string, shared: boolean) => Promise<unknown>;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const [name, setName] = useState("");
  const [shared, setShared] = useState(false);
  const [saving, setSaving] = useState(false);
  const save = () => {
    if (!name.trim()) return;
    setSaving(true);
    onSave(name.trim(), shared)
      .then(onClose)
      .catch(() => {
        // The page shows why; the dialog stays open so the name is not lost.
      })
      .finally(() => setSaving(false));
  };
  return (
    <ResponsiveDialog open onClose={saving ? undefined : onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t("planning.layouts.saveAsTitle")}</DialogTitle>
      <DialogContent>
        <TextField
          autoFocus
          fullWidth
          margin="dense"
          label={t("planning.layouts.name")}
          value={name}
          onChange={(e) => setName(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") save();
          }}
          slotProps={{ htmlInput: { maxLength: 80 } }}
        />
        {canShare && (
          <FormControlLabel
            control={<Checkbox checked={shared} onChange={(e) => setShared(e.target.checked)} />}
            label={t("planning.layouts.shareWithProject")}
          />
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={saving}>
          {t("common.cancel")}
        </Button>
        <Button variant="contained" onClick={save} disabled={saving || !name.trim()}>
          {t("common.save")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
