import { useState } from "react";
import { Link as RouterLink, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  Divider,
  LinearProgress,
  List,
  ListItem,
  ListItemButton,
  ListItemText,
  Paper,
  Stack,
  Typography,
} from "@mui/material";
import BarChartIcon from "@mui/icons-material/BarChart";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import EditIcon from "@mui/icons-material/Edit";
import ListAltIcon from "@mui/icons-material/ListAlt";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import {
  useActivateSprintMutation,
  useCompleteSprintMutation,
  useGetCardsBySprintQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
} from "../store/api";
import { ProjectRole, SprintStatus, type CardDto, type SprintDto } from "../types";
import { canEditProject } from "../permissions";
import { cardRef, cardTypeColor, cardTypeLabel } from "../labels";
import { completedAmount, sprintTotal, type Measure } from "../reports";
import CardEditorDialog from "../components/CardEditorDialog";
import CardMarkers from "../components/CardMarkers";
import MeasureToggle from "../components/MeasureToggle";
import { cardMenuData, useCardFlagMenu } from "../components/useCardFlagMenu";
import CompleteSprintDialog from "../components/CompleteSprintDialog";
import EditSprintDialog from "../components/EditSprintDialog";
import UserAvatar from "../components/UserAvatar";

/**
 * Sprint overview as a master-detail view: the left column lists every sprint, the right
 * column shows the selected sprint's dates, progress, contents, and lifecycle actions
 * (activate, complete, edit, report). Creating sprints and planning tasks into them happens
 * on the Planning page.
 */
export default function SprintsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId);

  const [activateSprint] = useActivateSprintMutation();
  const [completeSprint, { isLoading: completingBusy }] = useCompleteSprintMutation();

  const isAdmin = project?.myRole === ProjectRole.Admin;
  const canAct = canEditProject(project);

  const [measure, setMeasure] = useState<Measure>("points");
  const [selectedSprintId, setSelectedSprintId] = useState<number | null>(null);
  const [completing, setCompleting] = useState<SprintDto | null>(null);
  const [editing, setEditing] = useState<{ sprint: SprintDto; forActivation: boolean } | null>(null);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

  const { openMenu, menu } = useCardFlagMenu({ canEdit: canAct, onOpen: setSelected, onError: fail });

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

  // Derived selection: falls back to the first sprint, and survives the list changing.
  const activeSprint = ordered.find((s) => s.id === selectedSprintId) ?? ordered[0] ?? null;

  return (
    <Box sx={{ maxWidth: 1100 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="center" mb={1} flexWrap="wrap" gap={1}>
        <Typography variant="h4">Sprints</Typography>
        <Stack direction="row" spacing={1.5} alignItems="center">
          <MeasureToggle value={measure} onChange={setMeasure} />
          <Button startIcon={<ListAltIcon />} component={RouterLink} to={`/projects/${projectId}`}>
            Plan work
          </Button>
        </Stack>
      </Stack>
      <Typography variant="body2" color="text.secondary" mb={2}>
        Select a sprint to see its progress and contents. Create sprints and plan tasks into them on the
        planning page.
      </Typography>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {ordered.length === 0 ? (
        <Typography color="text.secondary">No sprints yet — create one on the planning page.</Typography>
      ) : (
        <Box
          sx={{
            display: "grid",
            gridTemplateColumns: { xs: "1fr", md: "320px minmax(0, 1fr)" },
            gap: 2,
            alignItems: "start",
          }}
        >
          <Paper variant="outlined" sx={{ overflow: "hidden", position: { md: "sticky" }, top: { md: 16 } }}>
            <List disablePadding>
              {ordered.map((s, i) => (
                <SprintListItem
                  key={s.id}
                  sprint={s}
                  measure={measure}
                  selected={s.id === activeSprint?.id}
                  onSelect={() => setSelectedSprintId(s.id)}
                  divider={i < ordered.length - 1}
                />
              ))}
            </List>
          </Paper>

          {activeSprint && (
            <SprintDetail
              sprint={activeSprint}
              projectId={projectId}
              canEdit={isAdmin}
              canAct={canAct}
              measure={measure}
              onEdit={() => setEditing({ sprint: activeSprint, forActivation: false })}
              onActivate={() => requestActivate(activeSprint)}
              onComplete={() => setCompleting(activeSprint)}
              onOpenCard={setSelected}
              onCardContextMenu={openMenu}
            />
          )}
        </Box>
      )}

      {menu}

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

      <CardEditorDialog card={selected} onClose={() => setSelected(null)} readOnly={!canAct} />
    </Box>
  );
}

function daysLeftLabel(endDate?: string | null): string | null {
  if (!endDate) return null;
  const days = Math.ceil((new Date(endDate).getTime() - Date.now()) / 86_400_000);
  if (days > 1) return `${days} days left`;
  if (days === 1) return "1 day left";
  if (days === 0) return "ends today";
  return `${-days} day${days === -1 ? "" : "s"} overdue`;
}

function statusChip(sprint: SprintDto) {
  if (sprint.isActive) return <Chip size="small" color="warning" label="Active" />;
  if (sprint.status === SprintStatus.Completed) return <Chip size="small" label="Completed" />;
  return <Chip size="small" variant="outlined" label="Planned" />;
}

function SprintListItem({
  sprint,
  measure,
  selected,
  onSelect,
  divider,
}: {
  sprint: SprintDto;
  measure: Measure;
  selected: boolean;
  onSelect: () => void;
  divider: boolean;
}) {
  const { data: cards = [] } = useGetCardsBySprintQuery(sprint.id);
  const total = sprintTotal(sprint, cards, measure);
  const done = completedAmount(cards, measure);
  const pct = total > 0 ? (done / total) * 100 : 0;
  const unit = measure === "points" ? "pts" : "tasks";

  return (
    <ListItemButton selected={selected} onClick={onSelect} divider={divider} sx={{ alignItems: "flex-start", py: 1.25 }}>
      <Box sx={{ width: "100%", minWidth: 0 }}>
        <Stack direction="row" spacing={1} alignItems="center" sx={{ minWidth: 0 }}>
          <Typography variant="body2" fontWeight={600} noWrap sx={{ flexGrow: 1, minWidth: 0 }}>
            {sprint.name}
          </Typography>
          {statusChip(sprint)}
        </Stack>
        <Stack direction="row" spacing={1} alignItems="center" sx={{ mt: 0.75 }}>
          <LinearProgress variant="determinate" value={pct} sx={{ flexGrow: 1, height: 6, borderRadius: 3 }} />
          <Typography variant="caption" color="text.secondary" sx={{ whiteSpace: "nowrap" }}>
            {cards.length === 0 ? "empty" : `${done}/${total} ${unit}`}
          </Typography>
        </Stack>
      </Box>
    </ListItemButton>
  );
}

interface SprintDetailProps {
  sprint: SprintDto;
  projectId: number;
  canEdit: boolean;
  canAct: boolean;
  measure: Measure;
  onEdit: () => void;
  onActivate: () => void;
  onComplete: () => void;
  onOpenCard: (c: CardDto) => void;
  onCardContextMenu: (e: React.MouseEvent, c: CardDto) => void;
}

function SprintDetail({
  sprint,
  projectId,
  canEdit,
  canAct,
  measure,
  onEdit,
  onActivate,
  onComplete,
  onOpenCard,
  onCardContextMenu,
}: SprintDetailProps) {
  const { data: cards = [] } = useGetCardsBySprintQuery(sprint.id);

  const total = sprintTotal(sprint, cards, measure);
  const done = completedAmount(cards, measure);
  const pct = total > 0 ? (done / total) * 100 : 0;
  const unit = measure === "points" ? "pts" : "tasks";

  const byState = new Map<string, number>();
  for (const c of cards) byState.set(c.state, (byState.get(c.state) ?? 0) + 1);
  const assignees = [
    ...new Map(cards.filter((c) => c.assignedUserName != null).map((c) => [c.assignedUserName as string, c])).values(),
  ];

  const dates =
    sprint.startDate || sprint.endDate
      ? `${sprint.startDate ? new Date(sprint.startDate).toLocaleDateString() : "—"} – ${
          sprint.endDate ? new Date(sprint.endDate).toLocaleDateString() : "—"
        }`
      : "No dates";

  const isCompleted = sprint.status === SprintStatus.Completed;
  const daysLeft = sprint.isActive ? daysLeftLabel(sprint.endDate) : null;

  return (
    <Paper variant="outlined" sx={{ p: 2.5 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="flex-start" flexWrap="wrap" gap={1}>
        <Box sx={{ minWidth: 0 }}>
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
            <Typography variant="h5" sx={{ overflowWrap: "anywhere" }}>
              {sprint.name}
            </Typography>
            {statusChip(sprint)}
            {daysLeft && (
              <Typography variant="caption" color="text.secondary">
                {daysLeft}
              </Typography>
            )}
          </Stack>
          <Typography variant="caption" color="text.secondary" display="block" sx={{ mt: 0.5 }}>
            {dates} · {cards.length} item{cards.length === 1 ? "" : "s"}
          </Typography>
        </Box>
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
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

      {sprint.goal && (
        <Typography variant="body2" color="text.secondary" sx={{ mt: 1, overflowWrap: "anywhere", whiteSpace: "pre-wrap" }}>
          {sprint.goal}
        </Typography>
      )}

      <Stack direction="row" spacing={1} alignItems="center" sx={{ mt: 2 }}>
        <LinearProgress variant="determinate" value={pct} sx={{ flexGrow: 1, height: 8, borderRadius: 4 }} />
        <Typography variant="caption" color="text.secondary" sx={{ whiteSpace: "nowrap" }}>
          {Math.round(pct)}%
        </Typography>
      </Stack>
      <Typography variant="body2" color="text.secondary" sx={{ mt: 0.75 }}>
        {done}/{total} {unit} done
      </Typography>

      {(byState.size > 0 || assignees.length > 0) && (
        <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mt: 1.5 }}>
          {[...byState].map(([state, count]) => (
            <Chip key={state} size="small" variant="outlined" label={`${count} ${state}`} />
          ))}
          <Box sx={{ flexGrow: 1 }} />
          {assignees.map((c) => (
            <UserAvatar key={c.assignedUserName} name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={26} />
          ))}
        </Stack>
      )}

      <Divider sx={{ my: 2 }} />

      <Typography variant="subtitle2" color="text.secondary" sx={{ mb: 0.5 }}>
        Contents ({cards.length})
      </Typography>
      {cards.length === 0 ? (
        <Typography variant="body2" color="text.secondary">
          Nothing planned into this sprint yet.
        </Typography>
      ) : (
        <List dense disablePadding>
          {cards.map((c) => (
            <SprintCardRow key={c.id} card={c} onOpenCard={onOpenCard} onCardContextMenu={onCardContextMenu} />
          ))}
        </List>
      )}
    </Paper>
  );
}

/** A single card row in a sprint's contents. Completed cards read as struck-through. */
function SprintCardRow({
  card: c,
  onOpenCard,
  onCardContextMenu,
}: {
  card: CardDto;
  onOpenCard: (c: CardDto) => void;
  onCardContextMenu: (e: React.MouseEvent, c: CardDto) => void;
}) {
  const done = c.completedAt != null;
  return (
    <ListItem disablePadding disableGutters>
      <ListItemButton
        onClick={() => onOpenCard(c)}
        onContextMenu={(e) => onCardContextMenu(e, c)}
        {...cardMenuData(c)}
        sx={{
          borderRadius: 1,
          bgcolor: c.isFlagged ? "board.flagged" : undefined,
          borderLeft: (t) => (c.isBlocked ? `3px solid ${t.palette.error.main}` : undefined),
        }}
      >
        <Chip size="small" color={cardTypeColor(c.type)} label={cardTypeLabel(c.type)} sx={{ mr: 1, minWidth: 64 }} />
        <ListItemText
          primary={c.title}
          secondary={cardRef(c)}
          slotProps={{
            primary: {
              variant: "body2",
              noWrap: true,
              sx: done ? { textDecoration: "line-through", color: "text.secondary" } : undefined,
            },
            secondary: { variant: "caption" },
          }}
        />
        <Stack direction="row" spacing={0.5} alignItems="center" sx={{ ml: 1 }}>
          <CardMarkers card={c} />
        </Stack>
        <Chip size="small" variant="outlined" label={c.state} sx={{ ml: 1 }} />
        {c.storyPoints != null && (
          <Chip size="small" variant="outlined" label={`${c.storyPoints} pt`} sx={{ ml: 0.5 }} />
        )}
        {c.assignedUserName && (
          <Box sx={{ ml: 1 }}>
            <UserAvatar name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={24} />
          </Box>
        )}
      </ListItemButton>
    </ListItem>
  );
}
