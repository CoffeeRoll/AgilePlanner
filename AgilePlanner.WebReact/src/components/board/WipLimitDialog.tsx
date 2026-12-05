import { useState } from "react";
import { Button, DialogActions, DialogContent, DialogTitle, TextField } from "@mui/material";
import { useTranslation } from "react-i18next";
import { useUpdateColumnMutation } from "../../store/api";
import type { BoardColumnDto } from "../../types";
import ResponsiveDialog from "../ResponsiveDialog";

/**
 * View/set/clear a board column's WIP limit. Self-contained: owns the input state and the
 * column update; the board only tracks which column (if any) is being edited.
 */
export default function WipLimitDialog({
  column,
  hardWip,
  onClose,
  onError,
}: {
  column: BoardColumnDto | null;
  /** Whether the project enforces limits (blocks drops) or they're advisory. */
  hardWip: boolean;
  onClose: () => void;
  onError: (e: unknown) => void;
}) {
  const [updateColumn] = useUpdateColumnMutation();
  const { t } = useTranslation();
  const [value, setValue] = useState(column?.wipLimit != null ? String(column.wipLimit) : "");

  const save = (wipLimit: number | null) => {
    if (!column) return;
    updateColumn({
      id: column.id,
      body: { name: column.name, position: column.position, wipLimit, mappedState: column.mappedState },
    })
      .unwrap()
      .then(onClose)
      .catch(onError);
  };

  return (
    <ResponsiveDialog open={column != null} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>{t("board.wip.title", { column: column?.name })}</DialogTitle>
      <DialogContent>
        <TextField
          autoFocus
          fullWidth
          type="number"
          label={t("board.wip.label")}
          value={value}
          onChange={(e) => setValue(e.target.value)}
          placeholder={t("board.wip.placeholder")}
          slotProps={{ htmlInput: { min: 1 } }}
          sx={{ mt: 1 }}
          helperText={
            hardWip ? t("board.wip.enforced") : t("board.wip.advisory")
          }
        />
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t("common.cancel")}</Button>
        <Button disabled={column?.wipLimit == null} onClick={() => save(null)}>
          {t("board.wip.clear")}
        </Button>
        <Button
          variant="contained"
          disabled={
            value === (column?.wipLimit != null ? String(column.wipLimit) : "") ||
            (value !== "" && (!Number.isInteger(Number(value)) || Number(value) < 1))
          }
          onClick={() => save(value === "" ? null : Number(value))}
        >
          {t("common.save")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
