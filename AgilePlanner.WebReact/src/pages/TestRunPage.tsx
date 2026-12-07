import { useState } from "react";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { useTranslation } from "react-i18next";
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
  ToggleButton,
  ToggleButtonGroup,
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
import { apiErrorMessage } from "../apiError";
import { useIsPhone } from "../hooks/useIsPhone";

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
  const { t } = useTranslation();
  const isPhone = useIsPhone();

  const canEditProj = canEditProject(project);
  // Reopening rewrites a finished record, so it's an admin-only escape hatch (the API
  // enforces the same rule).
  const isAdmin = project?.myRole === ProjectRole.Admin;

  const [status, setStatus] = useState("in-progress");
  const [notes, setNotes] = useState("");
  const [confirmReopen, setConfirmReopen] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(apiErrorMessage(e));

  // The summary form takes the run's saved result and notes when those change, and only then.
  // Saving a step refetches the run, and a result or notes chosen but not yet saved must
  // survive that.
  useAdjustOnChange([run?.id, run?.status, run?.notes], () => {
    if (run) {
      setStatus(run.status);
      setNotes(run.notes ?? "");
    }
  });

  if (!project || !run) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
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
          {t("testPlans.title")}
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
          {run.completedAt
            ? t("testPlans.run.startedCompleted", {
                date: formatDate(run.startedAt, "dateTime"),
                name: run.createdByName,
                completed: formatDate(run.completedAt, "dateTime"),
              })
            : t("testPlans.run.started", { date: formatDate(run.startedAt, "dateTime"), name: run.createdByName })}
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
          {t("testPlans.run.noSteps")}
        </Typography>
      ) : isPhone ? (
        <Stack spacing={1.5}>
          {steps.map((step, i) => (
            <StepCard
              key={step.id}
              step={step}
              number={i + 1}
              canEdit={canEdit}
              onStatus={setStepStatus}
              onNotes={saveStepNotes}
            />
          ))}
        </Stack>
      ) : (
        <Box sx={{ overflowX: "auto" }}>
          <Table size="small" sx={{ minWidth: 760 }}>
            <TableHead>
              <TableRow>
                <TableCell sx={{ width: 40 }}>#</TableCell>
                <TableCell>{t("testPlans.grid.columns.step")}</TableCell>
                <TableCell>{t("testPlans.grid.columns.expected")}</TableCell>
                <TableCell sx={{ width: 100 }}>{t("testPlans.grid.columns.image")}</TableCell>
                <TableCell sx={{ width: 160 }}>{t("testPlans.run.columns.result")}</TableCell>
                <TableCell>{t("testPlans.run.columns.notes")}</TableCell>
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
                        alt={t("testPlans.stepImage", { number: i + 1 })}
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
                        // On the select itself, not the field's wrapper, so the combobox is named.
                        slotProps={{ htmlInput: { "aria-label": t("testPlans.run.stepResult", { number: i + 1 }) } }}
                        sx={{ minWidth: 140 }}
                      >
                        {STEP_STATUSES.map((s) => (
                          <MenuItem key={s.value} value={s.value}>
                            <Chip size="small" color={s.color} label={t(s.labelKey)} />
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
              {t("testPlans.run.overall")}
            </Typography>
            {counts.map((s) => (
              <Chip key={s.value} size="small" variant="outlined" color={s.color} label={t(s.countKey, { count: s.count })} />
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
                  label={t("testPlans.run.status")}
                  value={status}
                  onChange={(e) => setStatus(e.target.value)}
                  sx={{ minWidth: 160 }}
                >
                  {RUN_STATUSES.map((s) => (
                    <MenuItem key={s.value} value={s.value}>
                      {t(s.labelKey)}
                    </MenuItem>
                  ))}
                </TextField>
                {suggested !== status && (
                  <Button size="small" onClick={() => setStatus(suggested)}>
                    {t("testPlans.run.suggest", { status: runStatusInfo(suggested).label })}
                  </Button>
                )}
              </Stack>
              <TextField
                fullWidth
                multiline
                minRows={2}
                size="small"
                label={t("testPlans.run.notes")}
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
              />
              <Box>
                <Button variant="contained" disabled={!summaryDirty || savingRun} onClick={() => void saveSummary()}>
                  {savingRun ? t("testPlans.saving") : t("testPlans.run.saveResult")}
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
                    {t("testPlans.run.finished", { date: run.completedAt ? formatDate(run.completedAt, "dateTime") : "" })}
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
                          {t("testPlans.run.reopenConfirm", { ref: run.refCode })}
                        </Typography>
                        <Button size="small" variant="contained" color="warning" disabled={savingRun} onClick={() => void reopen()}>
                          {savingRun ? t("testPlans.run.reopening") : t("testPlans.run.reopen")}
                        </Button>
                        <Button size="small" disabled={savingRun} onClick={() => setConfirmReopen(false)}>
                          {t("common.cancel")}
                        </Button>
                      </Stack>
                    ) : (
                      <Box>
                        <Button size="small" variant="outlined" startIcon={<LockOpenIcon />} onClick={() => setConfirmReopen(true)}>
                          {t("testPlans.run.reopenRun")}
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
        {t("testPlans.run.referenceHint", { ref: run.refCode })}{" "}
        <Link component={RouterLink} to={`/projects/${projectId}/testplans`}>
          {t("testPlans.run.backToPlans")}
        </Link>
      </Typography>
    </Box>
  );
}

/** The outcomes a step can be marked with; pending is where every step starts. */
const OUTCOMES = STEP_STATUSES.filter(
  (s): s is Exclude<(typeof STEP_STATUSES)[number], { value: "pending" }> => s.value !== "pending",
);

/**
 * One step of a run on a phone, as a card rather than a table row (Specs/MobileLayout.md D3, and
 * D8: running a test is the phone task this page is for). What to do, what should happen and the
 * image read top to bottom, and the outcome is one tap. Tapping the marked outcome again puts the
 * step back to pending, which the desktop's select offers as an option.
 */
function StepCard({
  step,
  number,
  canEdit,
  onStatus,
  onNotes,
}: {
  step: TestRunStepDto;
  number: number;
  canEdit: boolean;
  onStatus: (step: TestRunStepDto, value: string | null) => void;
  onNotes: (step: TestRunStepDto, value: string) => void;
}) {
  const { t } = useTranslation();
  const info = stepStatusInfo(step.status);
  return (
    <Paper variant="outlined" sx={{ p: 1.5 }}>
      <Stack spacing={1}>
        <Stack direction="row" spacing={1} sx={{ alignItems: "center", justifyContent: "space-between" }}>
          <Typography variant="subtitle2">{t("testPlans.run.step", { number })}</Typography>
          {!canEdit && <Chip size="small" color={info.color} label={info.label} />}
        </Stack>
        <Typography variant="body2" sx={{ whiteSpace: "pre-wrap" }}>
          {step.description}
        </Typography>
        {step.expectedResult && (
          <Box>
            <Typography variant="caption" sx={{ color: "text.secondary", display: "block" }}>
              {t("testPlans.grid.columns.expected")}
            </Typography>
            <Typography variant="body2" sx={{ color: "text.secondary", whiteSpace: "pre-wrap" }}>
              {step.expectedResult}
            </Typography>
          </Box>
        )}
        {step.imageDataUrl && (
          <Box
            component="img"
            src={step.imageDataUrl}
            alt={t("testPlans.stepImage", { number })}
            sx={{ maxWidth: "100%", maxHeight: 240, alignSelf: "flex-start", borderRadius: 1, border: 1, borderColor: "divider" }}
          />
        )}
        {canEdit && (
          <ToggleButtonGroup
            exclusive
            fullWidth
            value={step.status}
            onChange={(_, value: string | null) => onStatus(step, value ?? "pending")}
            aria-label={t("testPlans.run.stepResult", { number })}
          >
            {OUTCOMES.map((s) => (
              <ToggleButton key={s.value} value={s.value} color={s.color}>
                {t(s.labelKey)}
              </ToggleButton>
            ))}
          </ToggleButtonGroup>
        )}
        <StepNotes step={step} canEdit={canEdit} onCommit={onNotes} />
      </Stack>
    </Paper>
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
  const { t } = useTranslation();
  useAdjustOnChange([step.notes], () => {
    setValue(step.notes ?? "");
  });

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
      placeholder={t("testPlans.run.notesPlaceholder")}
      value={value}
      onChange={(e) => setValue(e.target.value)}
      onBlur={() => onCommit(step, value)}
    />
  );
}
