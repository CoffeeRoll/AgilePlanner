import { useEffect, useMemo, useState } from "react";
import {
  Alert,
  Box,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  Menu,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import MoreVertIcon from "@mui/icons-material/MoreVert";
import {
  useCreateTestStepTemplateMutation,
  useDeleteTestStepTemplateMutation,
  useGetTestStepTemplatesQuery,
  useUpdateTestStepTemplateMutation,
} from "../store/api";
import type { TestStepTemplateDto } from "../types";
import { type DraftStep, parseSetSteps, serializeSteps } from "../testSteps";
import StepsGrid from "./StepsGrid";

const usedBy = (n: number) => (n > 0 ? `${n} plan${n === 1 ? "" : "s"}` : "unused");

/**
 * The project's reusable step-set library: browse, create, edit, duplicate, and delete the
 * common workflows (SET-n) that test plans reference. Editing a set updates every plan that
 * live-references it - the "Used by" column and the editor's banner show that blast radius.
 */
export default function StepSetsLibrary({ projectId, canEdit }: { projectId: number; canEdit: boolean }) {
  const { data: sets = [], isLoading } = useGetTestStepTemplatesQuery(projectId);
  const [createSet] = useCreateTestStepTemplateMutation();
  const [deleteSet] = useDeleteTestStepTemplateMutation();

  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

  const [search, setSearch] = useState("");
  // null = closed; { set: undefined } = new; { set } = edit an existing one.
  const [editing, setEditing] = useState<{ set?: TestStepTemplateDto } | null>(null);
  const [confirmDelete, setConfirmDelete] = useState<TestStepTemplateDto | null>(null);

  const shown = useMemo(() => {
    const q = search.trim().toLowerCase();
    return [...sets]
      .filter((s) => !q || `${s.refCode} ${s.name}`.toLowerCase().includes(q))
      .sort((a, b) => Date.parse(b.updatedAt) - Date.parse(a.updatedAt));
  }, [sets, search]);

  const duplicate = (s: TestStepTemplateDto) => {
    createSet({ projectId, name: `${s.name} (copy)`, stepsJson: s.stepsJson })
      .unwrap()
      .catch(fail);
  };

  const doDelete = () => {
    if (!confirmDelete) return;
    deleteSet(confirmDelete.id)
      .unwrap()
      .then(() => setConfirmDelete(null))
      .catch(fail);
  };

  return (
    <Box>
      {canEdit && (
        <Stack
          direction="row"
          sx={{
            justifyContent: "flex-end",
            mb: 1.5
          }}>
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => setEditing({})}>
            New set
          </Button>
        </Stack>
      )}

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>Loading…</Typography>
      ) : sets.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography sx={{
            color: "text.secondary"
          }}>
            No reusable sets yet.{canEdit ? " Create one, or save a plan's steps as a set from the plan editor." : ""}
          </Typography>
        </Paper>
      ) : (
        <>
          <TextField
            size="small"
            placeholder="Search sets…"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            sx={{ minWidth: 220, mb: 1.5 }}
          />
          <Paper variant="outlined" sx={{ overflowX: "auto" }}>
            <Table size="small" sx={{ minWidth: 680 }}>
              <TableHead>
                <TableRow>
                  <TableCell>Ref</TableCell>
                  <TableCell>Name</TableCell>
                  <TableCell align="right">Steps</TableCell>
                  <TableCell>Used by</TableCell>
                  <TableCell>Updated</TableCell>
                  <TableCell>Created by</TableCell>
                  {canEdit && <TableCell />}
                </TableRow>
              </TableHead>
              <TableBody>
                {shown.map((s) => (
                  <SetRow
                    key={s.id}
                    set={s}
                    canEdit={canEdit}
                    onOpen={() => setEditing({ set: s })}
                    onDuplicate={() => duplicate(s)}
                    onDelete={() => setConfirmDelete(s)}
                  />
                ))}
              </TableBody>
            </Table>
          </Paper>
        </>
      )}

      <SetEditorDialog
        key={editing?.set?.id ?? "new"}
        open={editing != null}
        set={editing?.set}
        projectId={projectId}
        canEdit={canEdit}
        onClose={() => setEditing(null)}
        onError={fail}
      />

      <Dialog open={confirmDelete != null} onClose={() => setConfirmDelete(null)} maxWidth="xs" fullWidth>
        <DialogTitle>Delete step set?</DialogTitle>
        <DialogContent>
          <Typography variant="body2">
            {confirmDelete?.refCode} “{confirmDelete?.name}” will be removed.
            {confirmDelete && confirmDelete.usedByPlanCount > 0
              ? ` ${usedBy(confirmDelete.usedByPlanCount)} that reference it will lose these steps.`
              : ""}
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirmDelete(null)}>Cancel</Button>
          <Button color="error" variant="contained" onClick={doDelete}>
            Delete
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function SetRow({
  set,
  canEdit,
  onOpen,
  onDuplicate,
  onDelete,
}: {
  set: TestStepTemplateDto;
  canEdit: boolean;
  onOpen: () => void;
  onDuplicate: () => void;
  onDelete: () => void;
}) {
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);
  const closeMenu = () => setMenuAnchor(null);
  const count = parseSetSteps(set.stepsJson).length;

  return (
    <TableRow hover sx={{ cursor: "pointer" }} onClick={onOpen}>
      <TableCell sx={{ whiteSpace: "nowrap" }}>
        <Chip size="small" variant="outlined" label={set.refCode} />
      </TableCell>
      <TableCell>{set.name}</TableCell>
      <TableCell align="right">{count}</TableCell>
      <TableCell sx={{ whiteSpace: "nowrap" }}>
        <Typography variant="body2" color={set.usedByPlanCount > 0 ? "text.primary" : "text.secondary"}>
          {usedBy(set.usedByPlanCount)}
        </Typography>
      </TableCell>
      <TableCell sx={{ whiteSpace: "nowrap" }}>{new Date(set.updatedAt).toLocaleDateString()}</TableCell>
      <TableCell>{set.createdByName}</TableCell>
      {canEdit && (
        <TableCell align="right" onClick={(e) => e.stopPropagation()}>
          <IconButton size="small" aria-label="More actions" onClick={(e) => setMenuAnchor(e.currentTarget)}>
            <MoreVertIcon fontSize="small" />
          </IconButton>
          <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={closeMenu}>
            <MenuItem
              onClick={() => {
                closeMenu();
                onOpen();
              }}
            >
              Edit
            </MenuItem>
            <MenuItem
              onClick={() => {
                closeMenu();
                onDuplicate();
              }}
            >
              Duplicate
            </MenuItem>
            <MenuItem
              onClick={() => {
                closeMenu();
                onDelete();
              }}
              sx={{ color: "error.main" }}
            >
              Delete
            </MenuItem>
          </Menu>
        </TableCell>
      )}
    </TableRow>
  );
}

/** Create or edit a reusable set - its name and steps. Editing a live-referenced set updates
 * every plan that references it, so the blast radius is stated up front. */
function SetEditorDialog({
  open,
  set,
  projectId,
  canEdit,
  onClose,
  onError,
}: {
  open: boolean;
  set?: TestStepTemplateDto;
  projectId: number;
  canEdit: boolean;
  onClose: () => void;
  onError: (e: unknown) => void;
}) {
  const [createSet, { isLoading: creating }] = useCreateTestStepTemplateMutation();
  const [updateSet, { isLoading: updating }] = useUpdateTestStepTemplateMutation();

  const [name, setName] = useState("");
  const [steps, setSteps] = useState<DraftStep[]>([]);

  useEffect(() => {
    if (open) {
      setName(set?.name ?? "");
      setSteps(set ? parseSetSteps(set.stepsJson) : []);
    }
  }, [open, set]);

  const save = () => {
    const stepsJson = serializeSteps(steps);
    const body = { name: name.trim(), stepsJson };
    const req = set ? updateSet({ id: set.id, body }) : createSet({ projectId, name: body.name, stepsJson });
    req.unwrap().then(onClose).catch(onError);
  };

  return (
    <Dialog open={open} onClose={onClose} maxWidth="md" fullWidth>
      <DialogTitle>{set ? `Edit ${set.refCode}` : "New step set"}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{
          mt: 0.5
        }}>
          {set && set.usedByPlanCount > 0 && (
            <Alert severity="info">Saving updates the {usedBy(set.usedByPlanCount)} that reference this set.</Alert>
          )}
          <TextField
            autoFocus
            size="small"
            label="Set name"
            placeholder="e.g. Log in as admin"
            required
            value={name}
            onChange={(e) => setName(e.target.value)}
            disabled={!canEdit}
          />
          <Box>
            <Typography variant="subtitle2" gutterBottom>
              Steps
            </Typography>
            <StepsGrid steps={steps} onChange={setSteps} canEdit={canEdit} onError={onError} />
          </Box>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{canEdit ? "Cancel" : "Close"}</Button>
        {canEdit && (
          <Button variant="contained" disabled={!name.trim() || creating || updating} onClick={save}>
            {set ? "Save" : "Create set"}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}
