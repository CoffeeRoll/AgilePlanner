import { useState } from "react";
import {
  Box,
  Button,
  Chip,
  Divider,
  IconButton,
  Menu,
  MenuItem,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import AddPhotoAlternateIcon from "@mui/icons-material/AddPhotoAlternate";
import ArrowDownwardIcon from "@mui/icons-material/ArrowDownward";
import ArrowUpwardIcon from "@mui/icons-material/ArrowUpward";
import BookmarksIcon from "@mui/icons-material/Bookmarks";
import MoreVertIcon from "@mui/icons-material/MoreVert";
import type { TestStepTemplateDto } from "../types";
import { resizeImageToDataUrl } from "../images";
import { type DraftStep, blankStep } from "../testSteps";

/**
 * One inline step as a grid row: editable description / expected result / notes / image, move
 * up/down, and a per-row menu. The reusable-set actions (insert set, save step to library) only
 * appear when their handlers are supplied - so this row serves both the plan editor and the
 * simpler step-set editor.
 */
export function StepRow({
  step,
  stepNo,
  index,
  count,
  canEdit,
  library,
  onPatch,
  onMove,
  onInsertBlank,
  onInsertSet,
  onSaveToLibrary,
  onDelete,
  onPickImage,
}: {
  step: DraftStep;
  stepNo: number;
  index: number;
  count: number;
  canEdit: boolean;
  library?: TestStepTemplateDto[];
  onPatch: (patch: Partial<DraftStep>) => void;
  onMove: (to: number) => void;
  onInsertBlank: (at: number) => void;
  onInsertSet?: (at: number) => void;
  onSaveToLibrary?: () => void;
  onDelete: () => void;
  onPickImage: (file?: File) => void;
}) {
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);
  const close = () => setMenuAnchor(null);
  const act = (fn: () => void) => () => {
    close();
    fn();
  };
  const hasLibrary = (library?.length ?? 0) > 0;

  const cell = (value: string, onChange: (v: string) => void, placeholder: string) => (
    <TextField
      size="small"
      fullWidth
      multiline
      variant="standard"
      placeholder={placeholder}
      value={value}
      onChange={(e) => onChange(e.target.value)}
      disabled={!canEdit}
      slotProps={{ input: { disableUnderline: !canEdit } }}
    />
  );

  return (
    <TableRow>
      <TableCell sx={{ verticalAlign: "top", pt: 1.5, color: "text.secondary" }}>{stepNo}</TableCell>
      <TableCell sx={{ verticalAlign: "top", minWidth: 200 }}>{cell(step.description, (v) => onPatch({ description: v }), "What to do")}</TableCell>
      <TableCell sx={{ verticalAlign: "top", minWidth: 200 }}>{cell(step.expectedResult, (v) => onPatch({ expectedResult: v }), "What should happen")}</TableCell>
      <TableCell sx={{ verticalAlign: "top", minWidth: 140 }}>{cell(step.notes, (v) => onPatch({ notes: v }), "-")}</TableCell>
      <TableCell sx={{ verticalAlign: "top" }}>
        {step.imageDataUrl ? (
          <Stack spacing={0.5} sx={{
            alignItems: "flex-start"
          }}>
            <Box
              component="img"
              src={step.imageDataUrl}
              alt={`Step ${index + 1}`}
              sx={{ maxWidth: 100, maxHeight: 72, borderRadius: 1, border: 1, borderColor: "divider" }}
            />
            {canEdit && (
              <Button size="small" color="inherit" onClick={() => onPatch({ imageDataUrl: null })}>
                Remove
              </Button>
            )}
          </Stack>
        ) : (
          canEdit && (
            <Tooltip title="Add image">
              <IconButton component="label" size="small">
                <AddPhotoAlternateIcon fontSize="small" />
                <input
                  hidden
                  type="file"
                  accept="image/*"
                  onChange={(e) => {
                    onPickImage(e.target.files?.[0]);
                    e.target.value = "";
                  }}
                />
              </IconButton>
            </Tooltip>
          )
        )}
      </TableCell>
      {canEdit && (
        <TableCell sx={{ verticalAlign: "top", whiteSpace: "nowrap" }}>
          <IconButton size="small" title="Move up" disabled={index === 0} onClick={() => onMove(index - 1)}>
            <ArrowUpwardIcon fontSize="inherit" />
          </IconButton>
          <IconButton size="small" title="Move down" disabled={index === count - 1} onClick={() => onMove(index + 1)}>
            <ArrowDownwardIcon fontSize="inherit" />
          </IconButton>
          <IconButton size="small" title="More..." onClick={(e) => setMenuAnchor(e.currentTarget)}>
            <MoreVertIcon fontSize="inherit" />
          </IconButton>
          <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={close}>
            <MenuItem onClick={act(() => onInsertBlank(index))}>Insert step above</MenuItem>
            <MenuItem onClick={act(() => onInsertBlank(index + 1))}>Insert step below</MenuItem>
            {onInsertSet && <Divider />}
            {onInsertSet && (
              <MenuItem disabled={!hasLibrary} onClick={act(() => onInsertSet(index))}>
                Insert set above...
              </MenuItem>
            )}
            {onInsertSet && (
              <MenuItem disabled={!hasLibrary} onClick={act(() => onInsertSet(index + 1))}>
                Insert set below...
              </MenuItem>
            )}
            {onSaveToLibrary && <MenuItem onClick={act(onSaveToLibrary)}>Save step to library...</MenuItem>}
            <Divider />
            <MenuItem onClick={act(onDelete)} sx={{ color: "error.main" }}>
              Delete step
            </MenuItem>
          </Menu>
        </TableCell>
      )}
    </TableRow>
  );
}

/** A referenced set's header row: the set summary + set-level actions (the steps below are
 * read-only). Moving/deleting/inserting operate on the whole reference entry. */
export function RefSetHeaderRow({
  entryIndex,
  count,
  template,
  setStepCount,
  canEdit,
  hasLibrary,
  onMove,
  onInsertBlank,
  onInsertSet,
  onDetach,
  onDelete,
}: {
  entryIndex: number;
  count: number;
  template?: TestStepTemplateDto;
  setStepCount: number;
  canEdit: boolean;
  hasLibrary: boolean;
  onMove: (to: number) => void;
  onInsertBlank: (at: number) => void;
  onInsertSet: (at: number) => void;
  onDetach: () => void;
  onDelete: () => void;
}) {
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);
  const close = () => setMenuAnchor(null);
  const act = (fn: () => void) => () => {
    close();
    fn();
  };

  return (
    <TableRow sx={{ bgcolor: "action.hover" }}>
      <TableCell sx={{ verticalAlign: "middle", color: "text.secondary" }}>
        <BookmarksIcon fontSize="small" />
      </TableCell>
      <TableCell colSpan={4} sx={{ verticalAlign: "middle" }}>
        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            flexWrap: "wrap"
          }}>
          {template ? (
            <>
              <Chip size="small" variant="outlined" label={template.refCode} />
              <Typography sx={{
                fontWeight: 600
              }}>{template.name}</Typography>
              <Typography variant="caption" sx={{
                color: "text.secondary"
              }}>
                {setStepCount} step{setStepCount === 1 ? "" : "s"}
              </Typography>
            </>
          ) : (
            <Typography color="error" variant="body2">
              Referenced set was deleted
            </Typography>
          )}
          <Tooltip title="Read-only - edits to this set apply to every plan that uses it.">
            <Chip size="small" color="secondary" variant="outlined" label="Referenced" />
          </Tooltip>
        </Stack>
      </TableCell>
      {canEdit && (
        <TableCell sx={{ verticalAlign: "top", whiteSpace: "nowrap" }}>
          <IconButton size="small" title="Move up" disabled={entryIndex === 0} onClick={() => onMove(entryIndex - 1)}>
            <ArrowUpwardIcon fontSize="inherit" />
          </IconButton>
          <IconButton size="small" title="Move down" disabled={entryIndex === count - 1} onClick={() => onMove(entryIndex + 1)}>
            <ArrowDownwardIcon fontSize="inherit" />
          </IconButton>
          <IconButton size="small" title="More..." onClick={(e) => setMenuAnchor(e.currentTarget)}>
            <MoreVertIcon fontSize="inherit" />
          </IconButton>
          <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={close}>
            <MenuItem onClick={act(() => onInsertBlank(entryIndex))}>Insert step above</MenuItem>
            <MenuItem onClick={act(() => onInsertBlank(entryIndex + 1))}>Insert step below</MenuItem>
            <Divider />
            <MenuItem disabled={!hasLibrary} onClick={act(() => onInsertSet(entryIndex))}>
              Insert set above...
            </MenuItem>
            <MenuItem disabled={!hasLibrary} onClick={act(() => onInsertSet(entryIndex + 1))}>
              Insert set below...
            </MenuItem>
            <MenuItem disabled={!template} onClick={act(onDetach)}>
              Detach into editable steps
            </MenuItem>
            <Divider />
            <MenuItem onClick={act(onDelete)} sx={{ color: "error.main" }}>
              Remove set
            </MenuItem>
          </Menu>
        </TableCell>
      )}
    </TableRow>
  );
}

/** A read-only step belonging to a referenced set. */
export function RefStepRow({ step, stepNo, canEdit }: { step: DraftStep; stepNo: number; canEdit: boolean }) {
  return (
    <TableRow sx={{ bgcolor: "action.hover" }}>
      <TableCell sx={{ verticalAlign: "top", pt: 1.25, color: "text.secondary" }}>{stepNo}</TableCell>
      <TableCell sx={{ verticalAlign: "top" }}>
        <Typography variant="body2" sx={{ whiteSpace: "pre-wrap" }}>
          {step.description}
        </Typography>
      </TableCell>
      <TableCell sx={{ verticalAlign: "top" }}>
        <Typography
          variant="body2"
          sx={{
            color: "text.secondary",
            whiteSpace: "pre-wrap"
          }}>
          {step.expectedResult}
        </Typography>
      </TableCell>
      <TableCell sx={{ verticalAlign: "top" }}>
        <Typography
          variant="body2"
          sx={{
            color: "text.secondary",
            whiteSpace: "pre-wrap"
          }}>
          {step.notes}
        </Typography>
      </TableCell>
      <TableCell sx={{ verticalAlign: "top" }}>
        {step.imageDataUrl && (
          <Box
            component="img"
            src={step.imageDataUrl}
            alt={`Step ${stepNo}`}
            sx={{ maxWidth: 88, maxHeight: 64, borderRadius: 1, border: 1, borderColor: "divider" }}
          />
        )}
      </TableCell>
      {canEdit && <TableCell />}
    </TableRow>
  );
}

/**
 * A flat, controlled grid of inline steps - description / expected / notes / image with
 * add / move / delete. No reusable-set references (that interleaving lives in the plan editor),
 * so this is what the step-set editor uses. `steps` / `onChange` are owned by the parent.
 */
export default function StepsGrid({
  steps,
  onChange,
  canEdit,
  onError,
}: {
  steps: DraftStep[];
  onChange: (next: DraftStep[]) => void;
  canEdit: boolean;
  onError: (e: unknown) => void;
}) {
  const patch = (index: number, p: Partial<DraftStep>) => onChange(steps.map((s, j) => (j === index ? { ...s, ...p } : s)));
  const move = (index: number, to: number) => {
    if (to < 0 || to >= steps.length) return;
    const next = [...steps];
    const [item] = next.splice(index, 1);
    next.splice(to, 0, item);
    onChange(next);
  };
  const insertAt = (index: number) => {
    const next = [...steps];
    next.splice(index, 0, blankStep());
    onChange(next);
  };
  const remove = (index: number) => onChange(steps.filter((_, j) => j !== index));
  const pickImage = (index: number, file?: File) => {
    if (!file) return;
    resizeImageToDataUrl(file)
      .then((url) => patch(index, { imageDataUrl: url }))
      .catch(onError);
  };

  return (
    <>
      {steps.length === 0 ? (
        <Typography variant="body2" sx={{
          color: "text.secondary"
        }}>
          No steps yet.{canEdit ? " Add one below." : ""}
        </Typography>
      ) : (
        <Box sx={{ overflowX: "auto" }}>
          <Table size="small" sx={{ minWidth: 620 }}>
            <TableHead>
              <TableRow>
                <TableCell sx={{ width: 40 }}>#</TableCell>
                <TableCell>Step</TableCell>
                <TableCell>Expected result</TableCell>
                <TableCell>Notes</TableCell>
                <TableCell sx={{ width: 120 }}>Image</TableCell>
                {canEdit && <TableCell sx={{ width: 96 }} />}
              </TableRow>
            </TableHead>
            <TableBody>
              {steps.map((s, i) => (
                <StepRow
                  key={s.id ?? `new-${i}`}
                  step={s}
                  stepNo={i + 1}
                  index={i}
                  count={steps.length}
                  canEdit={canEdit}
                  onPatch={(p) => patch(i, p)}
                  onMove={(to) => move(i, to)}
                  onInsertBlank={(at) => insertAt(at)}
                  onDelete={() => remove(i)}
                  onPickImage={(file) => pickImage(i, file)}
                />
              ))}
            </TableBody>
          </Table>
        </Box>
      )}
      {canEdit && (
        <Button size="small" startIcon={<AddIcon />} onClick={() => insertAt(steps.length)} sx={{ mt: 1 }}>
          Add step
        </Button>
      )}
    </>
  );
}
