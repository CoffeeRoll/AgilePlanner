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
import EditIcon from "@mui/icons-material/Edit";
import ListAltIcon from "@mui/icons-material/ListAlt";
import {
  useGetProjectCardsQuery,
  useGetProjectQuery,
} from "../store/api";
import { CardType, type CardDto } from "../types";
import { canEditProject } from "../permissions";
import { cardRef, cardTypeColor, cardTypeLabel } from "../labels";
import { completedAmount, type Measure } from "../reports";
import CardEditorDialog from "../components/CardEditorDialog";
import CardMarkers from "../components/CardMarkers";
import MeasureToggle from "../components/MeasureToggle";
import { cardMenuData, useCardFlagMenu } from "../components/useCardFlagMenu";
import UserAvatar from "../components/UserAvatar";

/** Roll-up stats for an epic's child cards, measured in points or tasks. */
function epicStats(cards: CardDto[], measure: Measure) {
  const total = measure === "tasks" ? cards.length : cards.reduce((s, c) => s + (c.storyPoints ?? 0), 0);
  const done = completedAmount(cards, measure);
  const pct = total > 0 ? (done / total) * 100 : 0;
  return { total, done, pct };
}

const fmtDate = (d: string) => new Date(d).toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" });

/**
 * Epic overview as a master-detail view: the left column lists every epic, the right column
 * shows the selected epic's progress, breakdown, and contents. Creating epics and assigning
 * work to them happens on the Planning page — this page is for reviewing.
 */
export default function EpicsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: cards = [] } = useGetProjectCardsQuery(projectId);

  const canEdit = canEditProject(project);
  const epics = cards.filter((c) => c.type === CardType.Epic);
  const childrenOf = (epicId: number) => cards.filter((c) => c.epicId === epicId);

  const [measure, setMeasure] = useState<Measure>("points");
  const [selectedEpicId, setSelectedEpicId] = useState<number | null>(null);
  const [editorCard, setEditorCard] = useState<CardDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const { openMenu, menu } = useCardFlagMenu({
    canEdit,
    onOpen: setEditorCard,
    onError: (e) => setError(e instanceof Error ? e.message : "Something went wrong."),
  });

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  // Derived selection: falls back to the first epic, and survives the list changing.
  const activeEpic = epics.find((e) => e.id === selectedEpicId) ?? epics[0] ?? null;

  return (
    <Box sx={{ maxWidth: 1100 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="center" mb={1} flexWrap="wrap" gap={1}>
        <Typography variant="h4">Epics</Typography>
        <Stack direction="row" spacing={1.5} alignItems="center">
          <MeasureToggle value={measure} onChange={setMeasure} />
          <Button startIcon={<ListAltIcon />} component={RouterLink} to={`/projects/${projectId}`}>
            Plan work
          </Button>
        </Stack>
      </Stack>
      <Typography variant="body2" color="text.secondary" mb={2}>
        Select an epic to see its progress and contents. Create epics and assign tasks to them on the planning page.
      </Typography>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {epics.length === 0 ? (
        <Typography color="text.secondary">No epics yet — create one on the planning page.</Typography>
      ) : (
        <Box
          sx={{
            display: "grid",
            gridTemplateColumns: { xs: "1fr", md: "320px minmax(0, 1fr)" },
            gap: 2,
            alignItems: "start",
          }}
        >
          <Paper
            variant="outlined"
            sx={{ overflow: "hidden", position: { md: "sticky" }, top: { md: 16 } }}
          >
            <List disablePadding>
              {epics.map((epic, i) => (
                <EpicListItem
                  key={epic.id}
                  epic={epic}
                  cards={childrenOf(epic.id)}
                  measure={measure}
                  selected={epic.id === activeEpic?.id}
                  onSelect={() => setSelectedEpicId(epic.id)}
                  divider={i < epics.length - 1}
                />
              ))}
            </List>
          </Paper>

          {activeEpic && (
            <EpicDetail
              epic={activeEpic}
              cards={childrenOf(activeEpic.id)}
              measure={measure}
              onOpen={setEditorCard}
              onCardContextMenu={openMenu}
            />
          )}
        </Box>
      )}

      {menu}

      <CardEditorDialog card={editorCard} readOnly={!canEdit} onClose={() => setEditorCard(null)} />
    </Box>
  );
}

function EpicListItem({
  epic,
  cards,
  measure,
  selected,
  onSelect,
  divider,
}: {
  epic: CardDto;
  cards: CardDto[];
  measure: Measure;
  selected: boolean;
  onSelect: () => void;
  divider: boolean;
}) {
  const { total, done, pct } = epicStats(cards, measure);
  const unit = measure === "points" ? "pts" : "tasks";

  return (
    <ListItemButton selected={selected} onClick={onSelect} divider={divider} sx={{ alignItems: "flex-start", py: 1.25 }}>
      <Box sx={{ width: "100%", minWidth: 0 }}>
        <Stack direction="row" spacing={1} alignItems="center" sx={{ minWidth: 0 }}>
          <Chip
            size="small"
            color={epic.color ? undefined : "primary"}
            label={cardRef(epic)}
            sx={epic.color ? { bgcolor: epic.color, color: "#fff" } : undefined}
          />
          <Typography variant="body2" fontWeight={600} noWrap sx={{ flexGrow: 1, minWidth: 0 }}>
            {epic.title}
          </Typography>
        </Stack>
        <Stack direction="row" spacing={1} alignItems="center" sx={{ mt: 0.75 }}>
          <LinearProgress
            variant="determinate"
            value={pct}
            sx={{ flexGrow: 1, height: 6, borderRadius: 3 }}
          />
          <Typography variant="caption" color="text.secondary" sx={{ whiteSpace: "nowrap" }}>
            {cards.length === 0 ? "empty" : `${done}/${total} ${unit}`}
          </Typography>
        </Stack>
      </Box>
    </ListItemButton>
  );
}

function EpicDetail({
  epic,
  cards,
  measure,
  onOpen,
  onCardContextMenu,
}: {
  epic: CardDto;
  cards: CardDto[];
  measure: Measure;
  onOpen: (c: CardDto) => void;
  onCardContextMenu: (e: React.MouseEvent, c: CardDto) => void;
}) {
  const { total, done, pct } = epicStats(cards, measure);
  const unit = measure === "points" ? "pts" : "tasks";

  // Items per workflow state, and the unique people involved.
  const byState = new Map<string, number>();
  for (const c of cards) byState.set(c.state, (byState.get(c.state) ?? 0) + 1);
  const assignees = [
    ...new Map(cards.filter((c) => c.assignedUserName != null).map((c) => [c.assignedUserName as string, c])).values(),
  ];

  return (
    <Paper variant="outlined" sx={{ p: 2.5 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="flex-start" gap={1}>
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" sx={{ minWidth: 0 }}>
          <Chip
            size="small"
            color={epic.color ? undefined : "primary"}
            label={cardRef(epic)}
            sx={epic.color ? { bgcolor: epic.color, color: "#fff" } : undefined}
          />
          <Typography variant="h5" sx={{ overflowWrap: "anywhere" }}>
            {epic.title}
          </Typography>
        </Stack>
        <Button size="small" startIcon={<EditIcon fontSize="small" />} onClick={() => onOpen(epic)} sx={{ flexShrink: 0 }}>
          Open
        </Button>
      </Stack>

      {(epic.startDate || epic.dueDate) && (
        <Typography variant="caption" color="text.secondary" sx={{ display: "block", mt: 0.5 }}>
          {epic.startDate ? fmtDate(epic.startDate) : "…"} – {epic.dueDate ? fmtDate(epic.dueDate) : "…"}
        </Typography>
      )}

      {epic.description && (
        <Typography variant="body2" color="text.secondary" sx={{ mt: 1, overflowWrap: "anywhere", whiteSpace: "pre-wrap" }}>
          {epic.description}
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
          Nothing in this epic yet. Assign tasks to it on the planning page.
        </Typography>
      ) : (
        <List dense disablePadding>
          {cards.map((c) => (
            <ListItem key={c.id} disablePadding disableGutters>
              <ListItemButton
                onClick={() => onOpen(c)}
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
                      sx: c.completedAt ? { textDecoration: "line-through", color: "text.secondary" } : undefined,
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
          ))}
        </List>
      )}
    </Paper>
  );
}
