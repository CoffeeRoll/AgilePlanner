import { useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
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
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tooltip,
  Typography,
} from "@mui/material";
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import {
  useDeleteTestRunMutation,
  useGetProjectQuery,
  useGetTestPlanQuery,
  useGetTestRunsQuery,
  useStartTestRunMutation,
} from "../store/api";
import type { TestRunDto } from "../types";
import { canEditProject } from "../permissions";
import { runStatusInfo } from "../testRunStatus";

/** A test plan's run history on its own page: open a run, start a new one, or delete a run. */
export default function TestPlanRunsPage() {
  const projectId = Number(useParams().projectId);
  const planId = Number(useParams().planId);
  const navigate = useNavigate();

  const { data: project } = useGetProjectQuery(projectId);
  const { data: plan } = useGetTestPlanQuery(planId, { skip: !planId });
  const { data: runs = [], isLoading } = useGetTestRunsQuery({ testPlanId: planId }, { skip: !planId });
  const [startRun, { isLoading: starting }] = useStartTestRunMutation();
  const [deleteRun] = useDeleteTestRunMutation();

  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");
  const canEdit = canEditProject(project);
  const hasSteps = (plan?.steps?.length ?? 0) > 0;

  const [confirm, setConfirm] = useState<TestRunDto | null>(null);

  const openRun = (id: number) => navigate(`/projects/${projectId}/testruns/${id}`);

  const runAgain = () => {
    startRun({ testPlanId: planId })
      .unwrap()
      .then((r) => openRun(r.id))
      .catch(fail);
  };

  const doDelete = () => {
    if (!confirm) return;
    deleteRun(confirm.id)
      .unwrap()
      .then(() => setConfirm(null))
      .catch(fail);
  };

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>Loading…</Typography>
  );

  return (
    <Box>
      <Button
        size="small"
        startIcon={<ArrowBackIcon />}
        onClick={() => navigate(`/projects/${projectId}/testplans/${planId}`)}
        sx={{ mb: 1 }}
      >
        {plan ? `${plan.refCode} ${plan.title}` : "Test plan"}
      </Button>

      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "center",
          flexWrap: "wrap",
          gap: 1,
          mb: 2
        }}>
        <Typography variant="h5">Runs</Typography>
        {canEdit && (
          <Tooltip title={hasSteps ? "" : "Add steps before running"}>
            <span>
              <Button variant="contained" color="success" startIcon={<PlayArrowIcon />} disabled={!hasSteps || starting} onClick={runAgain}>
                Run again
              </Button>
            </span>
          </Tooltip>
        )}
      </Stack>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>Loading…</Typography>
      ) : runs.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography sx={{
            color: "text.secondary"
          }}>Never run — start one to record step-by-step outcomes.</Typography>
        </Paper>
      ) : (
        <Paper variant="outlined" sx={{ overflowX: "auto" }}>
          <Table size="small" sx={{ minWidth: 640 }}>
            <TableHead>
              <TableRow>
                <TableCell>Run</TableCell>
                <TableCell>Result</TableCell>
                <TableCell>Started</TableCell>
                <TableCell>Tester</TableCell>
                <TableCell>Completed</TableCell>
                {canEdit && <TableCell />}
              </TableRow>
            </TableHead>
            <TableBody>
              {runs.map((r) => (
                <TableRow key={r.id} hover sx={{ cursor: "pointer" }} onClick={() => openRun(r.id)}>
                  <TableCell sx={{ whiteSpace: "nowrap" }}>
                    <Chip size="small" variant="outlined" label={r.refCode} />
                  </TableCell>
                  <TableCell>
                    <Chip size="small" color={runStatusInfo(r.status).color} label={runStatusInfo(r.status).label} />
                  </TableCell>
                  <TableCell sx={{ whiteSpace: "nowrap" }}>{new Date(r.startedAt).toLocaleString()}</TableCell>
                  <TableCell>{r.createdByName}</TableCell>
                  <TableCell sx={{ whiteSpace: "nowrap" }}>
                    {r.completedAt ? new Date(r.completedAt).toLocaleString() : "—"}
                  </TableCell>
                  {canEdit && (
                    <TableCell align="right" onClick={(e) => e.stopPropagation()}>
                      <Tooltip title="Delete run">
                        <IconButton size="small" onClick={() => setConfirm(r)} aria-label="Delete run">
                          <DeleteOutlineIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    </TableCell>
                  )}
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Paper>
      )}

      <Dialog open={confirm != null} onClose={() => setConfirm(null)} maxWidth="xs" fullWidth>
        <DialogTitle>Delete run?</DialogTitle>
        <DialogContent>
          <Typography variant="body2">
            {confirm?.refCode} and its recorded step results will be permanently removed.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirm(null)}>Cancel</Button>
          <Button color="error" variant="contained" onClick={doDelete}>
            Delete
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}
