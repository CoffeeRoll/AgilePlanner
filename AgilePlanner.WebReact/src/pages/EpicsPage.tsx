import { useState } from "react";
import { Link as RouterLink, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  Collapse,
  IconButton,
  LinearProgress,
  List,
  ListItem,
  ListItemButton,
  ListItemText,
  Paper,
  Stack,
  Typography,
} from "@mui/material";
import EditIcon from "@mui/icons-material/Edit";
import ExpandLessIcon from "@mui/icons-material/ExpandLess";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import ListAltIcon from "@mui/icons-material/ListAlt";
import {
  useGetMembersQuery,
  useGetProjectCardsQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
} from "../store/api";
import { CardType, SprintStatus, type CardDto } from "../types";
import { canEditProject } from "../permissions";
import { cardRef, cardTypeColor, cardTypeLabel } from "../labels";
import CardEditorDialog from "../components/CardEditorDialog";
import CardMarkers from "../components/CardMarkers";
import { cardMenuData, useCardFlagMenu } from "../components/useCardFlagMenu";
import UserAvatar from "../components/UserAvatar";

/**
 * Epic overview: progress, state breakdown, and contents of each epic. Creating epics and
 * assigning work to them happens on the Planning page — this page is for reviewing.
 */
export default function EpicsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: cards = [] } = useGetProjectCardsQuery(projectId);
  const { data: members = [] } = useGetMembersQuery(projectId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId);

  const canEdit = canEditProject(project);
  const planningSprints = sprints.filter((s) => s.status !== SprintStatus.Completed);
  const epics = cards.filter((c) => c.type === CardType.Epic);
  const childrenOf = (epicId: number) => cards.filter((c) => c.epicId === epicId);

  const [selected, setSelected] = useState<CardDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const { openMenu, menu } = useCardFlagMenu({
    canEdit,
    onOpen: setSelected,
    onError: (e) => setError(e instanceof Error ? e.message : "Something went wrong."),
  });

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  return (
    <Box sx={{ maxWidth: 860 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="center" mb={1} flexWrap="wrap" gap={1}>
        <Typography variant="h4">Epics</Typography>
        <Button startIcon={<ListAltIcon />} component={RouterLink} to={`/projects/${projectId}`}>
          Plan work
        </Button>
      </Stack>
      <Typography variant="body2" color="text.secondary" mb={2}>
        Progress overview of each epic. Create epics and assign tasks to them on the planning page.
      </Typography>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {epics.length === 0 ? (
        <Typography color="text.secondary">No epics yet — create one on the planning page.</Typography>
      ) : (
        <Stack spacing={2}>
          {epics.map((epic) => (
            <EpicOverview
              key={epic.id}
              epic={epic}
              cards={childrenOf(epic.id)}
              onOpen={setSelected}
              onCardContextMenu={openMenu}
            />
          ))}
        </Stack>
      )}

      {menu}

      <CardEditorDialog
        card={selected}
        members={members}
        sprints={planningSprints}
        readOnly={!canEdit}
        onClose={() => setSelected(null)}
      />
    </Box>
  );
}

function EpicOverview({
  epic,
  cards,
  onOpen,
  onCardContextMenu,
}: {
  epic: CardDto;
  cards: CardDto[];
  onOpen: (c: CardDto) => void;
  onCardContextMenu: (e: React.MouseEvent, c: CardDto) => void;
}) {
  const [expanded, setExpanded] = useState(false);

  const totalPoints = cards.reduce((s, c) => s + (c.storyPoints ?? 0), 0);
  const donePoints = cards.reduce((s, c) => s + (c.completedAt ? c.storyPoints ?? 0 : 0), 0);
  const pct = totalPoints > 0 ? (donePoints / totalPoints) * 100 : 0;
  const doneCount = cards.filter((c) => c.completedAt).length;

  // Items per workflow state, and the unique people involved.
  const byState = new Map<string, number>();
  for (const c of cards) byState.set(c.state, (byState.get(c.state) ?? 0) + 1);
  const assignees = [
    ...new Map(cards.filter((c) => c.assignedUserName != null).map((c) => [c.assignedUserName as string, c])).values(),
  ];

  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="flex-start" gap={1}>
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" sx={{ minWidth: 0 }}>
          <Chip
            size="small"
            color={epic.color ? undefined : "primary"}
            label={cardRef(epic)}
            sx={epic.color ? { bgcolor: epic.color, color: "#fff" } : undefined}
          />
          <Typography variant="h6" sx={{ overflowWrap: "anywhere" }}>
            {epic.title}
          </Typography>
          <IconButton size="small" onClick={() => onOpen(epic)} title="Open epic">
            <EditIcon fontSize="small" />
          </IconButton>
        </Stack>
        <IconButton size="small" onClick={() => setExpanded(!expanded)} aria-label={expanded ? "Collapse" : "Expand"}>
          {expanded ? <ExpandLessIcon /> : <ExpandMoreIcon />}
        </IconButton>
      </Stack>

      {epic.description && (
        <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5, overflowWrap: "anywhere" }}>
          {epic.description}
        </Typography>
      )}

      <Stack direction="row" spacing={1} alignItems="center" sx={{ mt: 1 }}>
        <LinearProgress variant="determinate" value={pct} sx={{ flexGrow: 1, height: 8, borderRadius: 4 }} />
        <Typography variant="caption" color="text.secondary" sx={{ whiteSpace: "nowrap" }}>
          {donePoints}/{totalPoints} pts · {doneCount}/{cards.length} items done
        </Typography>
      </Stack>

      <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mt: 1 }}>
        {[...byState].map(([state, count]) => (
          <Chip key={state} size="small" variant="outlined" label={`${count} ${state}`} />
        ))}
        <Box sx={{ flexGrow: 1 }} />
        {assignees.map((c) => (
          <UserAvatar key={c.assignedUserName} name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={26} />
        ))}
      </Stack>

      <Collapse in={expanded} timeout="auto" unmountOnExit>
        {cards.length === 0 ? (
          <Typography variant="body2" color="text.secondary" sx={{ mt: 1.5 }}>
            Nothing in this epic yet.
          </Typography>
        ) : (
          <List dense disablePadding sx={{ mt: 1 }}>
            {cards.map((c) => (
              <ListItem key={c.id} disablePadding disableGutters>
                <ListItemButton
                  onClick={() => onOpen(c)}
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
