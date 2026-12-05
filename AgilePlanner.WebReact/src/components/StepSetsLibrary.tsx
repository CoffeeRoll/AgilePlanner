import { useMemo, useState } from "react";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Box,
  Button,
  Chip,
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
import ConfirmDeleteDialog from "./ConfirmDeleteDialog";
import { formatDate } from "../format";
import { i18n } from "../i18n";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "./ResponsiveDialog";

const usedBy = (n: number) => (n > 0 ? i18n.t("testPlans.sets.usedBy", { count: n }) : i18n.t("testPlans.sets.unused"));

/**
 * The project's reusable step-set library: browse, create, edit, duplicate, and delete the
 * common workflows (SET-n) that test plans reference. Editing a set updates every plan that
 * live-references it - the "Used by" column and the editor's banner show that blast radius.
 */
export default function StepSetsLibrary({ projectId, canEdit }: { projectId: number; canEdit: boolean }) {
  const { data: sets = [], isLoading } = useGetTestStepTemplatesQuery(projectId);
  const [createSet] = useCreateTestStepTemplateMutation();
  const [deleteSet] = useDeleteTestStepTemplateMutation();
  const { t } = useTranslation();

  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(apiErrorMessage(e));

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
    createSet({ projectId, name: t("testPlans.sets.copyName", { name: s.name }), stepsJson: s.stepsJson })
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
            {t("testPlans.sets.new")}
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
        }}>{t("common.loading")}</Typography>
      ) : sets.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography sx={{
            color: "text.secondary"
          }}>
            {canEdit ? t("testPlans.sets.noneCanEdit") : t("testPlans.sets.none")}
          </Typography>
        </Paper>
      ) : (
        <>
          <TextField
            size="small"
            placeholder={t("testPlans.sets.search")}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            sx={{ minWidth: 220, mb: 1.5 }}
          />
          <Paper variant="outlined" sx={{ overflowX: "auto" }}>
            <Table size="small" sx={{ minWidth: 680 }}>
              <TableHead>
                <TableRow>
                  <TableCell>{t("testPlans.sets.columns.ref")}</TableCell>
                  <TableCell>{t("testPlans.sets.columns.name")}</TableCell>
                  <TableCell align="right">{t("testPlans.sets.columns.steps")}</TableCell>
                  <TableCell>{t("testPlans.sets.columns.usedBy")}</TableCell>
                  <TableCell>{t("testPlans.sets.columns.updated")}</TableCell>
                  <TableCell>{t("testPlans.sets.columns.createdBy")}</TableCell>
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

      <ConfirmDeleteDialog
        open={confirmDelete != null}
        title={t("testPlans.sets.deleteTitle")}
        onCancel={() => setConfirmDelete(null)}
        onConfirm={doDelete}
      >
        {confirmDelete && confirmDelete.usedByPlanCount > 0
          ? t("testPlans.sets.deleteBodyUsed", {
              ref: confirmDelete.refCode,
              name: confirmDelete.name,
              count: confirmDelete.usedByPlanCount,
            })
          : t("testPlans.sets.deleteBody", { ref: confirmDelete?.refCode, name: confirmDelete?.name })}
      </ConfirmDeleteDialog>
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
  const { t } = useTranslation();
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
      <TableCell sx={{ whiteSpace: "nowrap" }}>{formatDate(set.updatedAt)}</TableCell>
      <TableCell>{set.createdByName}</TableCell>
      {canEdit && (
        <TableCell align="right" onClick={(e) => e.stopPropagation()}>
          <IconButton size="small" aria-label={t("testPlans.actions.more")} onClick={(e) => setMenuAnchor(e.currentTarget)}>
            <MoreVertIcon fontSize="small" />
          </IconButton>
          <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={closeMenu}>
            <MenuItem
              onClick={() => {
                closeMenu();
                onOpen();
              }}
            >
              {t("testPlans.actions.edit")}
            </MenuItem>
            <MenuItem
              onClick={() => {
                closeMenu();
                onDuplicate();
              }}
            >
              {t("testPlans.sets.duplicate")}
            </MenuItem>
            <MenuItem
              onClick={() => {
                closeMenu();
                onDelete();
              }}
              sx={{ color: "error.main" }}
            >
              {t("common.delete")}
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
  const { t } = useTranslation();

  const [name, setName] = useState("");
  const [steps, setSteps] = useState<DraftStep[]>([]);

  useAdjustOnChange([open, set], () => {
    if (open) {
      setName(set?.name ?? "");
      setSteps(set ? parseSetSteps(set.stepsJson) : []);
    }
  });

  const save = () => {
    const stepsJson = serializeSteps(steps);
    const body = { name: name.trim(), stepsJson };
    const req = set ? updateSet({ id: set.id, body }) : createSet({ projectId, name: body.name, stepsJson });
    req.unwrap().then(onClose).catch(onError);
  };

  return (
    <ResponsiveDialog open={open} onClose={onClose} maxWidth="md" fullWidth>
      <DialogTitle>{set ? t("testPlans.sets.editTitle", { ref: set.refCode }) : t("testPlans.sets.newTitle")}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{
          mt: 0.5
        }}>
          {set && set.usedByPlanCount > 0 && (
            <Alert severity="info">{t("testPlans.sets.savingUpdates", { count: set.usedByPlanCount })}</Alert>
          )}
          <TextField
            autoFocus
            size="small"
            label={t("testPlans.sets.name")}
            placeholder={t("testPlans.sets.namePlaceholder")}
            required
            value={name}
            onChange={(e) => setName(e.target.value)}
            disabled={!canEdit}
          />
          <Box>
            <Typography variant="subtitle2" gutterBottom>
              {t("testPlans.sets.steps")}
            </Typography>
            <StepsGrid steps={steps} onChange={setSteps} canEdit={canEdit} onError={onError} />
          </Box>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{canEdit ? t("common.cancel") : t("testPlans.close")}</Button>
        {canEdit && (
          <Button variant="contained" disabled={!name.trim() || creating || updating} onClick={save}>
            {set ? t("common.save") : t("testPlans.sets.create")}
          </Button>
        )}
      </DialogActions>
    </ResponsiveDialog>
  );
}
