import { useState } from "react";
import { Button, Dialog, DialogActions, DialogContent, DialogTitle, TextField } from "@mui/material";
import { useUpdateColumnMutation } from "../../store/api";
import type { BoardColumnDto } from "../../types";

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
    <Dialog open={column != null} onClose={onClose} fullWidth maxWidth="xs">
      <DialogTitle>WIP limit — {column?.name}</DialogTitle>
      <DialogContent>
        <TextField
          autoFocus
          fullWidth
          type="number"
          label="Maximum items in this column"
          value={value}
          onChange={(e) => setValue(e.target.value)}
          placeholder="No limit"
          slotProps={{ htmlInput: { min: 1 } }}
          sx={{ mt: 1 }}
          helperText={
            hardWip
              ? "This project enforces WIP limits: moves into a full column are blocked."
              : "Advisory: the column count turns red when over the limit. Enable “WIP limits” in project settings to block moves into full columns."
          }
        />
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Cancel</Button>
        <Button disabled={column?.wipLimit == null} onClick={() => save(null)}>
          Clear limit
        </Button>
        <Button
          variant="contained"
          disabled={
            value === (column?.wipLimit != null ? String(column.wipLimit) : "") ||
            (value !== "" && (!Number.isInteger(Number(value)) || Number(value) < 1))
          }
          onClick={() => save(value === "" ? null : Number(value))}
        >
          Save
        </Button>
      </DialogActions>
    </Dialog>
  );
}
