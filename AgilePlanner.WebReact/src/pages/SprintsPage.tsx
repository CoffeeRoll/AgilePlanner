import { useState } from "react";
import { Link as RouterLink, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  Collapse,
  IconButton,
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
import ExpandLessIcon from "@mui/icons-material/ExpandLess";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import ListAltIcon from "@mui/icons-material/ListAlt";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import {
  useActivateSprintMutation,
  useCompleteSprintMutation,
  useGetCardsBySprintQuery,
  useGetMembersQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
} from "../store/api";
import { ProjectRole, SprintStatus, type CardDto, type SprintDto } from "../types";
import { canEditProject } from "../permissions";
import { cardRef, cardTypeColor, cardTypeLabel } from "../labels";
import CardEditorDialog from "../components/CardEditorDialog";
import CardMarkers from "../components/CardMarkers";
import { cardMenuData, useCardFlagMenu } from "../components/useCardFlagMenu";
import CompleteSprintDialog from "../components/CompleteSprintDialog";
import EditSprintDialog from "../components/EditSprintDialog";
import UserAvatar from "../components/UserAvatar";

/**
 * Sprint overview: dates, progress, contents, and lifecycle actions (activate, complete,
 * edit, report). Creating sprints and planning tasks into them happens on the Planning page.
 */
export default function SprintsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId);
  const { data: members = [] } = useGetMembersQuery(projectId);

  const [activateSprint] = useActivateSprintMutation();
  const [completeSprint, { isLoading: completingBusy }] = useCompleteSprintMutation();

  const isAdmin = project?.myRole === ProjectRole.Admin;
  const canAct = canEditProject(project);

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

  return (
    <Box sx={{ maxWidth: 860 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="center" mb={1} flexWrap="wrap" gap={1}>
        <Typography variant="h4">Sprints</Typography>
        <Button startIcon={<ListAltIcon />} component={RouterLink} to={`/projects/${projectId}`}>
          Plan work
        </Button>
      </Stack>
      <Typography variant="body2" color="text.secondary" mb={2}>
        Dates, progress, and contents of each sprint. Create sprints and plan tasks into them on the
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
        <Stack spacing={2}>
          {ordered.map((s) => (
            <SprintOverview
              key={s.id}
              sprint={s}
              projectId={projectId}
              canEdit={isAdmin}
              canAct={canAct}
              onEdit={() => setEditing({ sprint: s, forActivation: false })}
              onActivate={() => requestActivate(s)}
              onComplete={() => setCompleting(s)}
              onOpenCard={setSelected}
              onCardContextMenu={openMenu}
            />
          ))}
        </Stack>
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

function daysLeftLabel(endDate?: string | null): string | null {
  if (!endDate) return null;
  const days = Math.ceil((new Date(endDate).getTime() - Date.now()) / 86_400_000);
  if (days > 1) return `${days} days left`;
  if (days === 1) return "1 day left";
  if (days === 0) return "ends today";
  return `${-days} day${days === -1 ? "" : "s"} overdue`;
}

interface SprintOverviewProps {
  sprint: SprintDto;
  projectId: number;
  canEdit: boolean;
  canAct: boolean;
  onEdit: () => void;
  onActivate: () => void;
  onComplete: () => void;
  onOpenCard: (c: CardDto) => void;
  onCardContextMenu: (e: React.MouseEvent, c: CardDto) => void;
}

function SprintOverview({ sprint, projectId, canEdit, canAct, onEdit, onActivate, onComplete, onOpenCard, onCardContextMenu }: SprintOverviewProps) {
  const { data: cards = [] } = useGetCardsBySprintQuery(sprint.id);
  const [expanded, setExpanded] = useState(false);

  const total = cards.reduce((s, c) => s + (c.storyPoints ?? 0), 0);
  const done = cards.reduce((s, c) => s + (c.completedAt ? c.storyPoints ?? 0 : 0), 0);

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
            {daysLeft && (
              <Typography variant="caption" color="text.secondary">
                {daysLeft}
              </Typography>
            )}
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
        <Stack direction="row" spacing={1} alignItems="center">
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
          <IconButton size="small" onClick={() => setExpanded(!expanded)} aria-label={expanded ? "Collapse" : "Expand"}>
            {expanded ? <ExpandLessIcon /> : <ExpandMoreIcon />}
          </IconButton>
        </Stack>
      </Stack>

      {cards.length > 0 && (
        <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mt: 1 }}>
          {[...byState].map(([state, count]) => (
            <Chip key={state} size="small" variant="outlined" label={`${count} ${state}`} />
          ))}
          <Box sx={{ flexGrow: 1 }} />
          {assignees.map((c) => (
            <UserAvatar key={c.assignedUserName} name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={26} />
          ))}
        </Stack>
      )}

      <Collapse in={expanded} timeout="auto" unmountOnExit>
        {cards.length === 0 ? (
          <Typography variant="body2" color="text.secondary" sx={{ mt: 1.5 }}>
            Nothing planned into this sprint yet.
          </Typography>
        ) : (
          <List dense disablePadding sx={{ mt: 1 }}>
            {cards.map((c) => (
              <ListItem key={c.id} disablePadding disableGutters>
                <ListItemButton
                  onClick={() => onOpenCard(c)}
                  onContextMenu={(e) => onCardContextMenu(e, c)}
                  {...cardMenuData(c)}
                  sx={{
                    borderRadius: 1,
                    bgcolor: c.isFlagged ? "#fff8e1" : undefined,
                    borderLeft: c.isBlocked ? "3px solid #d32f2f" : undefined,
                  }}
                >
                  <Chip
                    size="small"
                    color={cardTypeColor(c.type)}
                    label={cardTypeLabel(c.type)}
                    sx={{ mr: 1, minWidth: 64 }}
                  />
                  <ListItemText
                    primary={c.title}
                    secondary={cardRef(c)}
                    primaryTypographyProps={{ variant: "body2", noWrap: true }}
                    secondaryTypographyProps={{ variant: "caption" }}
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
            ))}
          </List>
        )}
      </Collapse>
    </Paper>
  );
}
