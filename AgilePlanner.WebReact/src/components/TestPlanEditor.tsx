import { useEffect, useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import {
  Box,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  List,
  ListItem,
  ListItemButton,
  ListItemText,
  MenuItem,
  Paper,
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
import BookmarksIcon from "@mui/icons-material/Bookmarks";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import {
  useCreateTestStepTemplateMutation,
  useGetTestPlanQuery,
  useGetTestRunsQuery,
  useGetTestStepTemplatesQuery,
  useSaveTestPlanStepsMutation,
  useStartTestRunMutation,
  useUpdateTestPlanMutation,
} from "../store/api";
import type { SaveTestPlanStepDto, TestPlanDto, TestStepTemplateDto } from "../types";
import ReferencesPanel from "./ReferencesPanel";
import { resizeImageToDataUrl } from "../images";
import { RefSetHeaderRow, RefStepRow, StepRow } from "./StepsGrid";
import { runStatusInfo } from "../testRunStatus";
import { PLAN_STATUSES } from "../testPlanStatus";
import { type DraftStep, blankStep, parseSetSteps, refEntry, serializeSteps, stepsKey } from "../testSteps";

/**
 * The test plan editor: procedures as an ordered GRID of steps (one row each - description,
 * expected result, notes, optional image), with a preamble and lifecycle status. Steps can be
 * inserted anywhere and saved to / inserted from the project's reusable step library. Plans
 * run as test runs (each snapshots the steps and records per-step outcomes); plans (TST-n) and
 * runs (RUN-n) are reference-graph nodes work items can cite.
 */
export default function TestPlanEditor({
  plan,
  projectId,
  canEdit,
  onError,
  onDelete,
}: {
  plan: TestPlanDto;
  projectId: number;
  canEdit: boolean;
  onError: (e: unknown) => void;
  onDelete: () => void;
}) {
  const navigate = useNavigate();
  // The list omits steps (they carry images); the editor fetches the full plan.
  const { data: full } = useGetTestPlanQuery(plan.id);
  const { data: runs = [] } = useGetTestRunsQuery({ testPlanId: plan.id });
  const { data: library = [] } = useGetTestStepTemplatesQuery(projectId);

  const [updateTestPlan, { isLoading: savingPlan }] = useUpdateTestPlanMutation();
  const [saveSteps, { isLoading: savingSteps }] = useSaveTestPlanStepsMutation();
  const [startRun, { isLoading: starting }] = useStartTestRunMutation();
  const [createTemplate] = useCreateTestStepTemplateMutation();

  const [title, setTitle] = useState(plan.title);
  const [body, setBody] = useState(plan.body);
  const [status, setStatus] = useState(plan.status);
  const [steps, setSteps] = useState<DraftStep[]>([]);

  // Set library dialogs: picking a set to insert (at an index), and naming a new set.
  const [pickerAt, setPickerAt] = useState<number | null>(null);
  const [saving, setSaving] = useState<{ steps: DraftStep[]; name: string } | null>(null);
  const [confirmingDelete, setConfirmingDelete] = useState(false);

  const savedSteps: DraftStep[] = useMemo(
    () =>
      (full?.steps ?? []).map((s) =>
        s.testStepTemplateId != null
          ? { id: s.id, templateId: s.testStepTemplateId, description: "", expectedResult: "", notes: "", imageDataUrl: null }
          : {
              id: s.id,
              description: s.description,
              expectedResult: s.expectedResult,
              notes: s.notes ?? "",
              imageDataUrl: s.imageDataUrl ?? null,
            },
      ),
    [full],
  );

  // Steps flattened for numbering/rendering: inline entries as one row; a reference entry as a
  // header row plus its set's current steps (read-only, resolved from the loaded library).
  const renderRows = useMemo(() => {
    type Row =
      | { kind: "inline"; entryIndex: number; stepNo: number; step: DraftStep }
      | { kind: "ref-header"; entryIndex: number; template?: TestStepTemplateDto; setStepCount: number }
      | { kind: "ref-step"; key: string; stepNo: number; step: DraftStep };
    const rows: Row[] = [];
    let no = 0;
    steps.forEach((entry, entryIndex) => {
      if (entry.templateId == null) {
        no += 1;
        rows.push({ kind: "inline", entryIndex, stepNo: no, step: entry });
        return;
      }
      const template = library.find((t) => t.id === entry.templateId);
      const setSteps = template ? parseSetSteps(template.stepsJson) : [];
      rows.push({ kind: "ref-header", entryIndex, template, setStepCount: setSteps.length });
      setSteps.forEach((s, j) => {
        no += 1;
        rows.push({ kind: "ref-step", key: `${entryIndex}-${j}`, stepNo: no, step: s });
      });
    });
    return rows;
  }, [steps, library]);

  const effectiveCount = renderRows.filter((r) => r.kind !== "ref-header").length;

  /** Reference entries expanded to their set's steps - for "save as set" (no nested refs). */
  const expandForLibrary = (entries: DraftStep[]): DraftStep[] =>
    entries.flatMap((s) => {
      if (s.templateId == null) return [s];
      const tpl = library.find((t) => t.id === s.templateId);
      return tpl ? parseSetSteps(tpl.stepsJson) : [];
    });

  // Server-confirmed updates re-sync the form; steps arrive with the full plan.
  useEffect(() => {
    if (full) {
      setTitle(full.title);
      setBody(full.body);
      setStatus(full.status);
      setSteps(savedSteps);
    }
  }, [full, savedSteps]);

  const planDirty = full != null && (title !== full.title || body !== full.body || status !== full.status);
  const stepsDirty = full != null && stepsKey(steps) !== stepsKey(savedSteps);
  const dirty = planDirty || stepsDirty;
  const busy = savingPlan || savingSteps;

  // Warn before a browser refresh/close would drop unsaved edits.
  useEffect(() => {
    if (!dirty) return;
    const handler = (e: BeforeUnloadEvent) => {
      e.preventDefault();
      e.returnValue = "";
    };
    window.addEventListener("beforeunload", handler);
    return () => window.removeEventListener("beforeunload", handler);
  }, [dirty]);

  const save = async () => {
    try {
      if (planDirty) {
        await updateTestPlan({ id: plan.id, body: { title: title.trim(), body, status } }).unwrap();
      }
      if (stepsDirty) {
        const payload: SaveTestPlanStepDto[] = steps.map((s) =>
          s.templateId != null
            ? { id: s.id ?? null, description: "", expectedResult: "", notes: null, imageDataUrl: null, testStepTemplateId: s.templateId }
            : {
                id: s.id ?? null,
                description: s.description,
                expectedResult: s.expectedResult,
                notes: s.notes || null,
                imageDataUrl: s.imageDataUrl,
                testStepTemplateId: null,
              },
        );
        await saveSteps({ id: plan.id, steps: payload }).unwrap();
      }
    } catch (e) {
      onError(e);
    }
  };

  const patchStep = (index: number, patch: Partial<DraftStep>) =>
    setSteps((prev) => prev.map((s, i) => (i === index ? { ...s, ...patch } : s)));

  const moveStep = (index: number, to: number) =>
    setSteps((prev) => {
      if (to < 0 || to >= prev.length) return prev;
      const next = [...prev];
      const [item] = next.splice(index, 1);
      next.splice(to, 0, item);
      return next;
    });

  /** Insert steps at a position (blank when none given) - powers insert-anywhere. */
  const insertAt = (index: number, newSteps: DraftStep[] = [blankStep()]) =>
    setSteps((prev) => {
      const next = [...prev];
      next.splice(index, 0, ...newSteps);
      return next;
    });

  const pickImage = (index: number, file?: File) => {
    if (!file) return;
    resizeImageToDataUrl(file)
      .then((url) => patchStep(index, { imageDataUrl: url }))
      .catch(onError);
  };

  const saveSet = async (name: string, setSteps: DraftStep[]) => {
    try {
      await createTemplate({ projectId, name: name.trim(), stepsJson: serializeSteps(setSteps) }).unwrap();
      setSaving(null);
    } catch (e) {
      onError(e);
    }
  };

  const run = () => {
    startRun({ testPlanId: plan.id })
      .unwrap()
      .then((created) => navigate(`/projects/${plan.projectId}/testruns/${created.id}`))
      .catch(onError);
  };

  if (!full) return (
    <Typography sx={{
      color: "text.secondary"
    }}>Loading…</Typography>
  );

  return (
    <Paper variant="outlined" sx={{ p: 2.5 }}>
      <Stack spacing={2}>
        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            flexWrap: "wrap"
          }}>
          <Chip variant="outlined" label={full.refCode} />
          <TextField
            fullWidth
            size="small"
            label="Title"
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            disabled={!canEdit}
            sx={{ flex: 1, minWidth: 240 }}
          />
          <TextField
            select
            size="small"
            label="Status"
            value={status}
            onChange={(e) => setStatus(e.target.value)}
            disabled={!canEdit}
            sx={{ minWidth: 150 }}
          >
            {PLAN_STATUSES.map((s) => (
              <MenuItem key={s.value} value={s.value}>
                {s.label}
              </MenuItem>
            ))}
          </TextField>
          {canEdit && (
            <Tooltip title={effectiveCount === 0 ? "Add steps before running" : dirty ? "Save your changes first" : ""}>
              <span>
                <Button
                  variant="outlined"
                  color="success"
                  startIcon={<PlayArrowIcon />}
                  disabled={starting || effectiveCount === 0 || dirty}
                  onClick={run}
                >
                  Run
                </Button>
              </span>
            </Tooltip>
          )}
        </Stack>

        <TextField
          fullWidth
          multiline
          minRows={2}
          label="Purpose & preconditions (markdown)"
          value={body}
          onChange={(e) => setBody(e.target.value)}
          disabled={!canEdit}
        />

        {/* Steps grid */}
        <Stack direction="row" spacing={1} sx={{
          alignItems: "center"
        }}>
          <Typography variant="subtitle1" sx={{ flexGrow: 1 }}>
            Steps
          </Typography>
          {canEdit && effectiveCount > 0 && (
            <Button
              size="small"
              startIcon={<BookmarksIcon />}
              onClick={() => setSaving({ steps: expandForLibrary(steps), name: title.trim() })}
            >
              Save all as set
            </Button>
          )}
        </Stack>

        {steps.length === 0 ? (
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
            No steps yet.{canEdit ? " Add one below, or insert a reusable set." : ""}
          </Typography>
        ) : (
          <Box sx={{ overflowX: "auto" }}>
            <Table size="small" sx={{ minWidth: 720 }}>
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
                {renderRows.map((r) => {
                  if (r.kind === "inline") {
                    return (
                      <StepRow
                        key={`i-${r.entryIndex}-${r.step.id ?? "new"}`}
                        step={r.step}
                        stepNo={r.stepNo}
                        index={r.entryIndex}
                        count={steps.length}
                        canEdit={canEdit}
                        library={library}
                        onPatch={(patch) => patchStep(r.entryIndex, patch)}
                        onMove={(to) => moveStep(r.entryIndex, to)}
                        onInsertBlank={(at) => insertAt(at)}
                        onInsertSet={(at) => setPickerAt(at)}
                        onSaveToLibrary={() => setSaving({ steps: [r.step], name: "" })}
                        onDelete={() => setSteps((prev) => prev.filter((_, j) => j !== r.entryIndex))}
                        onPickImage={(file) => pickImage(r.entryIndex, file)}
                      />
                    );
                  }
                  if (r.kind === "ref-header") {
                    return (
                      <RefSetHeaderRow
                        key={`h-${r.entryIndex}`}
                        entryIndex={r.entryIndex}
                        count={steps.length}
                        template={r.template}
                        setStepCount={r.setStepCount}
                        canEdit={canEdit}
                        hasLibrary={library.length > 0}
                        onMove={(to) => moveStep(r.entryIndex, to)}
                        onInsertBlank={(at) => insertAt(at)}
                        onInsertSet={(at) => setPickerAt(at)}
                        onDetach={() =>
                          setSteps((prev) => {
                            const next = [...prev];
                            const tpl = r.template;
                            next.splice(r.entryIndex, 1, ...(tpl ? parseSetSteps(tpl.stepsJson) : []));
                            return next;
                          })
                        }
                        onDelete={() => setSteps((prev) => prev.filter((_, j) => j !== r.entryIndex))}
                      />
                    );
                  }
                  return <RefStepRow key={`s-${r.key}`} step={r.step} stepNo={r.stepNo} canEdit={canEdit} />;
                })}
              </TableBody>
            </Table>
          </Box>
        )}

        {canEdit && (
          <Stack direction="row" spacing={1} useFlexGap sx={{
            flexWrap: "wrap"
          }}>
            <Button size="small" startIcon={<AddIcon />} onClick={() => insertAt(steps.length)}>
              Add step
            </Button>
            <Button size="small" startIcon={<BookmarksIcon />} onClick={() => setPickerAt(steps.length)}>
              Insert set
            </Button>
          </Stack>
        )}

        {canEdit && (
          <Stack direction="row" spacing={1} sx={{
            justifyContent: "space-between"
          }}>
            <Button color="error" size="small" startIcon={<DeleteOutlineIcon />} onClick={() => setConfirmingDelete(true)}>
              Delete
            </Button>
            <Button variant="contained" disabled={busy || !dirty || !title.trim()} onClick={() => void save()}>
              {busy ? "Saving…" : "Save"}
            </Button>
          </Stack>
        )}

        {/* Recent runs - the full history lives on the runs page. */}
        <Divider />
        <Stack direction="row" spacing={1} sx={{
          alignItems: "center"
        }}>
          <Typography variant="subtitle1" sx={{ flexGrow: 1 }}>
            Recent runs
          </Typography>
          {runs.length > 0 && (
            <Button size="small" onClick={() => navigate(`/projects/${plan.projectId}/testplans/${plan.id}/runs`)}>
              View all runs ({runs.length}) →
            </Button>
          )}
        </Stack>
        {runs.length === 0 ? (
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
            Never run.{canEdit ? " Save the plan, then click Run to execute it step by step." : ""}
          </Typography>
        ) : (
          <List dense disablePadding>
            {runs.slice(0, 3).map((r) => (
              <ListItemButton key={r.id} onClick={() => navigate(`/projects/${plan.projectId}/testruns/${r.id}`)}>
                <ListItemText
                  primary={
                    <Stack direction="row" spacing={1} sx={{
                      alignItems: "center"
                    }}>
                      <Chip size="small" variant="outlined" label={r.refCode} />
                      <Chip size="small" color={runStatusInfo(r.status).color} label={runStatusInfo(r.status).label} />
                      <Typography variant="body2" sx={{
                        color: "text.secondary"
                      }}>
                        {new Date(r.startedAt).toLocaleString()} · {r.createdByName}
                      </Typography>
                    </Stack>
                  }
                />
              </ListItemButton>
            ))}
          </List>
        )}

        <Divider />
        <Typography variant="subtitle1">References</Typography>
        <Typography
          variant="caption"
          sx={{
            color: "text.secondary",
            mt: -1.5
          }}>
          Link the requirements this plan verifies and the work items / PRs it exercises.
        </Typography>
        <ReferencesPanel subject="testplans" subjectId={full.id} projectId={full.projectId} readOnly={!canEdit} />

        <Typography variant="caption" sx={{
          color: "text.secondary"
        }}>
          Created {new Date(full.createdAt).toLocaleDateString()} by {full.createdByName} · Work items can
          reference this as {full.refCode}, and each run as its RUN-n ref.
        </Typography>
      </Stack>

      {/* Reusable-set picker (manage sets - edit/delete - in the Step sets tab) */}
      <SetPickerDialog
        open={pickerAt != null}
        library={library}
        onClose={() => setPickerAt(null)}
        onInsert={(template, mode) => {
          if (pickerAt != null) {
            insertAt(pickerAt, mode === "reference" ? [refEntry(template.id)] : parseSetSteps(template.stepsJson));
          }
          setPickerAt(null);
        }}
      />

      {/* Save-as-set naming dialog */}
      <SaveSetDialog
        open={saving != null}
        initialName={saving?.name ?? ""}
        count={saving?.steps.length ?? 0}
        onClose={() => setSaving(null)}
        onSave={(name) => saving && void saveSet(name, saving.steps)}
      />

      <Dialog open={confirmingDelete} onClose={() => setConfirmingDelete(false)} maxWidth="xs" fullWidth>
        <DialogTitle>Delete test plan?</DialogTitle>
        <DialogContent>
          <Typography variant="body2">
            {full.refCode} “{title}” will be removed. Its past runs are kept as a historical record.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirmingDelete(false)}>Cancel</Button>
          <Button
            color="error"
            variant="contained"
            onClick={() => {
              setConfirmingDelete(false);
              onDelete();
            }}
          >
            Delete
          </Button>
        </DialogActions>
      </Dialog>
    </Paper>
  );
}

/** The library view: pick a set to insert (as an editable copy or a live reference), or
 * delete sets. "Copy" splices the set's steps in (editable); "Reference" links the set so its
 * future edits flow into this plan (read-only here). */
function SetPickerDialog({
  open,
  library,
  onClose,
  onInsert,
}: {
  open: boolean;
  library: TestStepTemplateDto[];
  onClose: () => void;
  onInsert: (template: TestStepTemplateDto, mode: "copy" | "reference") => void;
}) {
  return (
    <Dialog open={open} onClose={onClose} maxWidth="sm" fullWidth>
      <DialogTitle>Insert a reusable set</DialogTitle>
      <DialogContent>
        {library.length === 0 ? (
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
            No sets yet. Save a step (or a whole plan's steps) to the library to reuse it here.
          </Typography>
        ) : (
          <>
            <Typography
              variant="body2"
              sx={{
                color: "text.secondary",
                mb: 1.5
              }}>
              <b>Copy in</b> adds editable steps you can change per plan. <b>Reference</b> links the set —
              its steps stay read-only here and any later edits to the set apply to every plan that uses it.
            </Typography>
            <List disablePadding>
              {library.map((t) => {
                const count = parseSetSteps(t.stepsJson).length;
                return (
                  <ListItem
                    key={t.id}
                    disableGutters
                    secondaryAction={
                      <Stack direction="row" spacing={1} sx={{
                        alignItems: "center"
                      }}>
                        <Button size="small" onClick={() => onInsert(t, "copy")}>
                          Copy in
                        </Button>
                        <Button size="small" variant="outlined" onClick={() => onInsert(t, "reference")}>
                          Reference
                        </Button>
                      </Stack>
                    }
                  >
                    <ListItemText
                      primary={
                        <Stack direction="row" spacing={1} sx={{
                          alignItems: "center"
                        }}>
                          <Chip size="small" variant="outlined" label={t.refCode} />
                          <Typography sx={{
                            fontWeight: 600
                          }}>{t.name}</Typography>
                          <Typography variant="caption" sx={{
                            color: "text.secondary"
                          }}>
                            {count} step{count === 1 ? "" : "s"}
                          </Typography>
                        </Stack>
                      }
                    />
                  </ListItem>
                );
              })}
            </List>
          </>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Close</Button>
      </DialogActions>
    </Dialog>
  );
}

/** Names a new reusable set (from a step or the whole plan). */
function SaveSetDialog({
  open,
  initialName,
  count,
  onClose,
  onSave,
}: {
  open: boolean;
  initialName: string;
  count: number;
  onClose: () => void;
  onSave: (name: string) => void;
}) {
  const [name, setName] = useState(initialName);
  useEffect(() => {
    if (open) setName(initialName);
  }, [open, initialName]);

  return (
    <Dialog open={open} onClose={onClose} maxWidth="xs" fullWidth>
      <DialogTitle>Save as reusable set</DialogTitle>
      <DialogContent>
        <Typography
          variant="body2"
          sx={{
            color: "text.secondary",
            mb: 2
          }}>
          Saves {count} step{count === 1 ? "" : "s"} to the project's library for reuse in any test plan.
        </Typography>
        <TextField
          autoFocus
          fullWidth
          size="small"
          label="Set name"
          placeholder="e.g. Log in as admin"
          value={name}
          onChange={(e) => setName(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter" && name.trim()) onSave(name);
          }}
        />
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Cancel</Button>
        <Button variant="contained" disabled={!name.trim()} onClick={() => onSave(name)}>
          Save set
        </Button>
      </DialogActions>
    </Dialog>
  );
}
