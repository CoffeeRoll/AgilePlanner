import { useState } from "react";
import { Link as RouterLink, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  Paper,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import BarChartIcon from "@mui/icons-material/BarChart";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import EditIcon from "@mui/icons-material/Edit";
import ListAltIcon from "@mui/icons-material/ListAlt";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import {
  useActivateSprintMutation,
  useCompleteSprintMutation,
  useCreateSprintMutation,
  useGetCardsBySprintQuery,
  useGetMembersQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
} from "../store/api";
import { ProjectRole, SprintStatus, type CardDto, type SprintDto } from "../types";
import CardEditorDialog from "../components/CardEditorDialog";
import CompleteSprintDialog from "../components/CompleteSprintDialog";
import EditSprintDialog, { todayIso, twoWeeksIso } from "../components/EditSprintDialog";

/**
 * Sprint management: create (admins only), activate, complete, and review sprints.
 * Sorting tasks into sprints stays on the project planning page.
 */
export default function SprintsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId);
  const { data: members = [] } = useGetMembersQuery(projectId);

  const [createSprint, { isLoading: creating }] = useCreateSprintMutation();
  const [activateSprint] = useActivateSprintMutation();
  const [completeSprint, { isLoading: completingBusy }] = useCompleteSprintMutation();

  const isAdmin = project?.myRole === ProjectRole.Admin;
  const canAct = project != null && project.myRole !== ProjectRole.Observer;

  const [name, setName] = useState("");
  const [goal, setGoal] = useState("");
  const [start, setStart] = useState(todayIso());
  const [end, setEnd] = useState(twoWeeksIso());
  const [completing, setCompleting] = useState<SprintDto | null>(null);
  const [editing, setEditing] = useState<{ sprint: SprintDto; forActivation: boolean } | null>(null);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

  const addSprint = () => {
    if (!name.trim()) return;
    createSprint({
      projectId,
      name: name.trim(),
      goal: goal.trim() || null,
      startDate: start ? new Date(start).toISOString() : null,
      endDate: end ? new Date(end).toISOString() : null,
    })
      .unwrap()
      .then(() => {
        setName("");
        setGoal("");
        setStart(todayIso());
        setEnd(twoWeeksIso());
      })
      .catch(fail);
  };

  // Activation requires dates; when missing, open the editor (prefilled with defaults) instead.
  const requestActivate = (sprint: SprintDto) => {
    if (!sprint.startDate || !sprint.endDate) {
      setEditing({ sprint, forActivation: true });
      return;
    }
    activateSprint(sprint.id).unwrap().catch(fail);
  };

  const confirmComplete = () => {
    if (!completing) return;
    completeSprint(completing.id)
      .unwrap()
      .then(() => setCompleting(null))
      .catch((e) => {
        setCompleting(null);
        fail(e);
      });
  };

  // Active first, then planned, then completed (newest completion first).
  const ordered = [...sprints].sort((a, b) => {
    const rank = (s: SprintDto) =>
      s.isActive ? 0 : s.status === SprintStatus.Completed ? 2 : 1;
    return rank(a) - rank(b);
  });

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  return (
    <Box sx={{ maxWidth: 760 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="center" mb={2} flexWrap="wrap" gap={1}>
        <Typography variant="h4">Sprints</Typography>
        <Button startIcon={<ListAltIcon />} component={RouterLink} to={`/projects/${projectId}`}>
          Back to planning
        </Button>
      </Stack>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {isAdmin ? (
        <Card sx={{ mb: 3 }}>
          <CardContent>
            <Typography variant="h6" gutterBottom>
              New sprint
            </Typography>
            <Stack spacing={2}>
              <TextField label="Name" value={name} onChange={(e) => setName(e.target.value)} fullWidth required />
              <TextField
                label="Goal (optional)"
                value={goal}
                onChange={(e) => setGoal(e.target.value)}
                fullWidth
                multiline
              />
              <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
                <TextField
                  label="Start date"
                  type="date"
                  InputLabelProps={{ shrink: true }}
                  value={start}
                  onChange={(e) => setStart(e.target.value)}
                  sx={{ flex: 1 }}
                />
                <TextField
                  label="End date"
                  type="date"
                  InputLabelProps={{ shrink: true }}
                  value={end}
                  onChange={(e) => setEnd(e.target.value)}
                  sx={{ flex: 1 }}
                />
              </Stack>
              <Box>
                <Button
                  variant="contained"
                  startIcon={<AddIcon />}
                  onClick={addSprint}
                  disabled={creating || !name.trim()}
                >
                  Create sprint
                </Button>
                <Typography variant="caption" color="text.secondary" sx={{ ml: 2 }}>
                  Dates are required to activate a sprint and drive burndown charts.
                </Typography>
              </Box>
            </Stack>
          </CardContent>
        </Card>
      ) : (
        <Alert severity="info" sx={{ mb: 3 }}>
          {canAct
            ? "Only project admins can create sprints. You can still plan tasks into existing sprints from the planning page."
            : "You are an Observer on this project — sprints are read-only for you."}
        </Alert>
      )}

      {ordered.length === 0 ? (
        <Typography color="text.secondary">No sprints yet.</Typography>
      ) : (
        <Stack spacing={1.5}>
          {ordered.map((s) => (
            <SprintRow
              key={s.id}
              sprint={s}
              projectId={projectId}
              canEdit={isAdmin}
              canAct={canAct}
              onEdit={() => setEditing({ sprint: s, forActivation: false })}
              onActivate={() => requestActivate(s)}
              onComplete={() => setCompleting(s)}
            />
          ))}
        </Stack>
      )}

      {completing && (
        <CompleteSprintDialog
          sprint={completing}
          busy={completingBusy}
          onConfirm={confirmComplete}
          onClose={() => setCompleting(null)}
          onOpenCard={(c) => {
            setCompleting(null);
            setSelected(c);
          }}
        />
      )}

      {editing && (
        <EditSprintDialog
          sprint={editing.sprint}
          activationNote={editing.forActivation}
          onClose={() => setEditing(null)}
        />
      )}

      <CardEditorDialog
        card={selected}
        members={members}
        sprints={sprints.filter((s) => s.status !== SprintStatus.Completed)}
        onClose={() => setSelected(null)}
        readOnly={!canAct}
      />
    </Box>
  );
}

interface SprintRowProps {
  sprint: SprintDto;
  projectId: number;
  canEdit: boolean;
  canAct: boolean;
  onEdit: () => void;
  onActivate: () => void;
  onComplete: () => void;
}

function SprintRow({ sprint, projectId, canEdit, canAct, onEdit, onActivate, onComplete }: SprintRowProps) {
  const { data: cards = [] } = useGetCardsBySprintQuery(sprint.id);
  const total = cards.reduce((s, c) => s + (c.storyPoints ?? 0), 0);
  const done = cards.reduce((s, c) => s + (c.completedAt ? c.storyPoints ?? 0 : 0), 0);

  const dates =
    sprint.startDate || sprint.endDate
      ? `${sprint.startDate ? new Date(sprint.startDate).toLocaleDateString() : "—"} – ${
          sprint.endDate ? new Date(sprint.endDate).toLocaleDateString() : "—"
        }`
      : "No dates";

  const isCompleted = sprint.status === SprintStatus.Completed;

  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="flex-start" flexWrap="wrap" gap={1}>
        <Box sx={{ minWidth: 0 }}>
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
            <Typography fontWeight={600} sx={{ overflowWrap: "anywhere" }}>
              {sprint.name}
            </Typography>
            {sprint.isActive && <Chip size="small" color="warning" label="Active" />}
            {isCompleted && <Chip size="small" label="Completed" />}
            {!sprint.isActive && !isCompleted && <Chip size="small" variant="outlined" label="Planned" />}
          </Stack>
          <Typography variant="caption" color="text.secondary" display="block">
            {dates} · {cards.length} item{cards.length === 1 ? "" : "s"} · {done}/{total} pts done
          </Typography>
          {sprint.goal && (
            <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5, overflowWrap: "anywhere" }}>
              {sprint.goal}
            </Typography>
          )}
        </Box>
        <Stack direction="row" spacing={1}>
          {canEdit && !isCompleted && (
            <Button size="small" startIcon={<EditIcon />} onClick={onEdit}>
              Edit
            </Button>
          )}
          {canAct && !sprint.isActive && !isCompleted && (
            <Button size="small" variant="outlined" startIcon={<PlayArrowIcon />} onClick={onActivate}>
              Activate
            </Button>
          )}
          {canAct && sprint.isActive && (
            <Button size="small" variant="outlined" color="success" startIcon={<CheckCircleIcon />} onClick={onComplete}>
              Complete
            </Button>
          )}
          {isCompleted && (
            <Button size="small" startIcon={<BarChartIcon />} component={RouterLink} to={`/projects/${projectId}/reports`}>
              Report
            </Button>
          )}
        </Stack>
      </Stack>
    </Paper>
  );
}
