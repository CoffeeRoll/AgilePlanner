import { useEffect, useState } from "react";
import { Link as RouterLink, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  Divider,
  Link,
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
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import LockOpenIcon from "@mui/icons-material/LockOpen";
import {
  useGetProjectQuery,
  useGetTestRunQuery,
  useUpdateTestRunMutation,
  useUpdateTestRunStepMutation,
} from "../store/api";
import { ProjectRole, type TestRunStepDto } from "../types";
import { canEditProject } from "../permissions";
import { RUN_STATUSES, STEP_STATUSES, runStatusInfo, stepStatusInfo, suggestRunStatus } from "../testRunStatus";
import { formatDate } from "../format";

/**
 * The manual test runner: work through a run's (snapshotted) steps as a grid - one step per
 * row - marking each passed / failed / partial / skipped with notes, then set the overall
 * outcome. Step outcomes save immediately; the overall status saves from the summary card
 * (with a suggestion computed from the steps). Work items can reference this run by its RUN-n.
 */
export default function TestRunPage() {
  const projectId = Number(useParams().projectId);
  const runId = Number(useParams().runId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: run } = useGetTestRunQuery(runId, { skip: !runId });

  const [updateRun, { isLoading: savingRun }] = useUpdateTestRunMutation();
  const [updateStep] = useUpdateTestRunStepMutation();

  const canEditProj = canEditProject(project);
  // Reopening rewrites a finished record, so it's an admin-only escape hatch (the API
  // enforces the same rule).
  const isAdmin = project?.myRole === ProjectRole.Admin;

  const [status, setStatus] = useState("in-progress");
  const [notes, setNotes] = useState("");
  const [confirmReopen, setConfirmReopen] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

  useEffect(() => {
    if (run) {
      setStatus(run.status);
      setNotes(run.notes ?? "");
    }
  }, [run]);

  if (!project || !run) return (
    <Typography sx={{
      color: "text.secondary"
    }}>Loading…</Typography>
  );

  // A finished run is a record of what happened, not a worksheet: once it has an outcome
  // it's locked, so results can't be rewritten after the fact.
  const isCompleted = run.status !== "in-progress";
  const canEdit = canEditProj && !isCompleted;

  const steps = run.steps ?? [];
  const summaryDirty = status !== run.status || notes !== (run.notes ?? "");
  const suggested = suggestRunStatus(steps.map((s) => s.status));
  const counts = STEP_STATUSES.map((s) => ({ ...s, count: steps.filter((x) => x.status === s.value).length }))
    .filter((s) => s.count > 0);

  const setStepStatus = (step: TestRunStepDto, value: string | null) => {
    if (!value || value === step.status) return;
    updateStep({ stepId: step.id, body: { status: value, notes: step.notes } }).unwrap().catch(fail);
  };

  const saveStepNotes = (step: TestRunStepDto, value: string) => {
    if (value === (step.notes ?? "")) return;
    updateStep({ stepId: step.id, body: { status: step.status, notes: value || null } }).unwrap().catch(fail);
  };

  const saveSummary = () =>
    updateRun({ id: run.id, body: { status, notes: notes || null } }).unwrap().catch(fail);

  // Back to "in-progress" - the server clears the completion stamp, unlocking the steps.
  const reopen = () =>
    updateRun({ id: run.id, body: { status: "in-progress", notes: run.notes ?? null } })
      .unwrap()
      .then(() => setConfirmReopen(false))
      .catch(fail);

  return (
    <Box>
      <Stack
        direction="row"
        spacing={1}
        sx={{
          alignItems: "center",
          flexWrap: "wrap",
          mb: 0.5
        }}>
        <Button
          size="small"
          startIcon={<ArrowBackIcon />}
          component={RouterLink}
          to={`/projects/${projectId}/testplans`}
        >
          Test plans
        </Button>
      </Stack>
      <Stack
        direction="row"
        spacing={1}
        sx={{
          alignItems: "center",
          flexWrap: "wrap",
          mb: 2
        }}>
        <Chip variant="outlined" label={run.refCode} />
        <Typography variant="h5" sx={{ overflowWrap: "anywhere" }}>
          {run.planTitle}
        </Typography>
        <Chip size="small" variant="outlined" label={run.planRefCode} />
        <Chip color={runStatusInfo(run.status).color} label={runStatusInfo(run.status).label} />
        <Typography variant="caption" sx={{
          color: "text.secondary"
        }}>
          Started {formatDate(run.startedAt, "dateTime")} by {run.createdByName}
          {run.completedAt ? ` · completed ${formatDate(run.completedAt, "dateTime")}` : ""}
        </Typography>
      </Stack>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {/* Steps grid - one step per row */}
      {steps.length === 0 ? (
        <Typography variant="body2" sx={{
          color: "text.secondary"
        }}>
          This run has no steps - the plan had none when the run started.
        </Typography>
      ) : (
        <Box sx={{ overflowX: "auto" }}>
          <Table size="small" sx={{ minWidth: 760 }}>
            <TableHead>
              <TableRow>
                <TableCell sx={{ width: 40 }}>#</TableCell>
                <TableCell>Step</TableCell>
                <TableCell>Expected result</TableCell>
                <TableCell sx={{ width: 100 }}>Image</TableCell>
                <TableCell sx={{ width: 160 }}>Result</TableCell>
                <TableCell>Notes / actual result</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {steps.map((step, i) => (
                <TableRow key={step.id}>
                  <TableCell sx={{ verticalAlign: "top", pt: 1.5, color: "text.secondary" }}>{i + 1}</TableCell>
                  <TableCell sx={{ verticalAlign: "top", minWidth: 180 }}>
                    <Typography variant="body2" sx={{ whiteSpace: "pre-wrap" }}>
                      {step.description}
                    </Typography>
                  </TableCell>
                  <TableCell sx={{ verticalAlign: "top", minWidth: 180 }}>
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
                    {step.imageDataUrl && (
                      <Box
                        component="img"
                        src={step.imageDataUrl}
                        alt={`Step ${i + 1}`}
                        sx={{ maxWidth: 88, maxHeight: 72, borderRadius: 1, border: 1, borderColor: "divider" }}
                      />
                    )}
                  </TableCell>
                  <TableCell sx={{ verticalAlign: "top" }}>
                    {canEdit ? (
                      <TextField
                        select
                        size="small"
                        value={step.status}
                        onChange={(e) => setStepStatus(step, e.target.value)}
                        aria-label={`Step ${i + 1} result`}
                        sx={{ minWidth: 140 }}
                      >
                        {STEP_STATUSES.map((s) => (
                          <MenuItem key={s.value} value={s.value}>
                            <Chip size="small" color={s.color} label={s.label} />
                          </MenuItem>
                        ))}
                      </TextField>
                    ) : (
                      <Chip size="small" color={stepStatusInfo(step.status).color} label={stepStatusInfo(step.status).label} />
                    )}
                  </TableCell>
                  <TableCell sx={{ verticalAlign: "top", minWidth: 160 }}>
                    <StepNotes step={step} canEdit={canEdit} onCommit={saveStepNotes} />
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Box>
      )}

      {/* Overall result */}
      <Paper variant="outlined" sx={{ p: 2, mt: 2 }}>
        <Stack spacing={1.5}>
          <Stack
            direction="row"
            spacing={1}
            sx={{
              alignItems: "center",
              flexWrap: "wrap"
            }}>
            <Typography variant="subtitle1" sx={{ flexGrow: 1 }}>
              Overall result
            </Typography>
            {counts.map((s) => (
              <Chip key={s.value} size="small" variant="outlined" color={s.color} label={`${s.count} ${s.label.toLowerCase()}`} />
            ))}
          </Stack>
          {canEdit ? (
            <>
              <Stack
                direction="row"
                spacing={1}
                sx={{
                  alignItems: "center",
                  flexWrap: "wrap"
                }}>
                <TextField
                  select
                  size="small"
                  label="Status"
                  value={status}
                  onChange={(e) => setStatus(e.target.value)}
                  sx={{ minWidth: 160 }}
                >
                  {RUN_STATUSES.map((s) => (
                    <MenuItem key={s.value} value={s.value}>
                      {s.label}
                    </MenuItem>
                  ))}
                </TextField>
                {suggested !== status && (
                  <Button size="small" onClick={() => setStatus(suggested)}>
                    Suggest: {runStatusInfo(suggested).label}
                  </Button>
                )}
              </Stack>
              <TextField
                fullWidth
                multiline
                minRows={2}
                size="small"
                label="Run notes (optional)"
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
              />
              <Box>
                <Button variant="contained" disabled={!summaryDirty || savingRun} onClick={() => void saveSummary()}>
                  {savingRun ? "Saving…" : "Save result"}
                </Button>
              </Box>
            </>
          ) : (
            <>
              {run.notes && (
                <Typography variant="body2" sx={{ whiteSpace: "pre-wrap" }}>
                  {run.notes}
                </Typography>
              )}
              {isCompleted && canEditProj && (
                <>
                  <Typography variant="caption" sx={{
                    color: "text.secondary"
                  }}>
                    This run finished {run.completedAt ? formatDate(run.completedAt, "dateTime") : ""} and can no
                    longer be edited. Start a new run from the test plan to test again.
                  </Typography>
                  {isAdmin &&
                    (confirmReopen ? (
                      <Stack
                        direction="row"
                        spacing={1}
                        useFlexGap
                        sx={{
                          alignItems: "center",
                          flexWrap: "wrap"
                        }}>
                        <Typography variant="body2" sx={{
                          color: "warning.main"
                        }}>
                          Reopen {run.refCode} for editing? Its completion time will be cleared.
                        </Typography>
                        <Button size="small" variant="contained" color="warning" disabled={savingRun} onClick={() => void reopen()}>
                          {savingRun ? "Reopening…" : "Reopen"}
                        </Button>
                        <Button size="small" disabled={savingRun} onClick={() => setConfirmReopen(false)}>
                          Cancel
                        </Button>
                      </Stack>
                    ) : (
                      <Box>
                        <Button size="small" variant="outlined" startIcon={<LockOpenIcon />} onClick={() => setConfirmReopen(true)}>
                          Reopen run
                        </Button>
                      </Box>
                    ))}
                </>
              )}
            </>
          )}
        </Stack>
      </Paper>

      <Divider sx={{ my: 2 }} />
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        Work items can reference this run as {run.refCode} - open a task, type it into the
        References panel, and the run (with its live status) links up.{" "}
        <Link component={RouterLink} to={`/projects/${projectId}/testplans`}>
          Back to test plans
        </Link>
      </Typography>
    </Box>
  );
}

/** Step notes save on blur (commit-on-blur avoids a request per keystroke). */
function StepNotes({
  step,
  canEdit,
  onCommit,
}: {
  step: TestRunStepDto;
  canEdit: boolean;
  onCommit: (step: TestRunStepDto, value: string) => void;
}) {
  const [value, setValue] = useState(step.notes ?? "");
  useEffect(() => {
    setValue(step.notes ?? "");
  }, [step.notes]);

  if (!canEdit) {
    return value ? (
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          whiteSpace: "pre-wrap"
        }}>
        {value}
      </Typography>
    ) : null;
  }

  return (
    <TextField
      size="small"
      fullWidth
      multiline
      variant="standard"
      placeholder="Actual result / notes"
      value={value}
      onChange={(e) => setValue(e.target.value)}
      onBlur={() => onCommit(step, value)}
    />
  );
}
