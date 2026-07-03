import { useState } from "react";
import { Link as RouterLink, useParams } from "react-router-dom";
import {
  Alert,
  Box,

  Button,
  Chip,
  LinearProgress,

  Paper,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import EditIcon from "@mui/icons-material/Edit";
import ListAltIcon from "@mui/icons-material/ListAlt";
import {
  useAssignCardEpicMutation,
  useCreateCardMutation,
  useGetMembersQuery,
  useGetProjectCardsQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
} from "../store/api";
import { CardType, ProjectRole, SprintStatus, type CardDto } from "../types";
import { cardRef, cardTypeColor, cardTypeLabel } from "../labels";
import CardEditorDialog from "../components/CardEditorDialog";
import UserAvatar from "../components/UserAvatar";

/**
 * Epic management: create epics, break work down into them, and move tasks between epics
 * by dragging. Vertical layout, one full-width bucket per epic.
 */
export default function EpicsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: cards = [] } = useGetProjectCardsQuery(projectId);
  const { data: members = [] } = useGetMembersQuery(projectId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId);

  const [createCard] = useCreateCardMutation();
  const [assignCardEpic] = useAssignCardEpicMutation();

  const canEdit = project != null && project.myRole !== ProjectRole.Observer;
  const planningSprints = sprints.filter((s) => s.status !== SprintStatus.Completed);
  const epics = cards.filter((c) => c.type === CardType.Epic);
  const unassigned = cards.filter((c) => c.type !== CardType.Epic && c.epicId == null);
  const childrenOf = (epicId: number) => cards.filter((c) => c.epicId === epicId);

  const [dragged, setDragged] = useState<CardDto | null>(null);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [epicTitle, setEpicTitle] = useState("");
  const [error, setError] = useState<string | null>(null);

  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

  const addEpic = () => {
    if (!epicTitle.trim()) return;
    createCard({ projectId, title: epicTitle.trim(), type: CardType.Epic })
      .unwrap()
      .then(() => setEpicTitle(""))
      .catch(fail);
  };

  // Drop a dragged card into an epic (null = remove from epic). Narrow endpoint: only the
  // epic membership changes.
  const assignTo = (epicId: number | null) => {
    const card = dragged;
    setDragged(null);
    if (!card || card.type === CardType.Epic || (card.epicId ?? null) === epicId) return;
    assignCardEpic({ id: card.id, epicId }).unwrap().catch(fail);
  };

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  return (
    <Box>
      <Stack direction="row" justifyContent="space-between" alignItems="center" mb={1} flexWrap="wrap" gap={1}>
        <Typography variant="h4">Epics</Typography>
        <Button startIcon={<ListAltIcon />} component={RouterLink} to={`/projects/${projectId}`}>
          Back to planning
        </Button>
      </Stack>
      <Typography variant="body2" color="text.secondary" mb={2}>
        Break work down by dragging tasks into epics. A task's epic shows on its card everywhere.
      </Typography>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {/* Two columns with independent scrolling: unassigned tasks left, epics right. */}
      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "1fr 1fr" }, gap: 2, alignItems: "start" }}>
        <Box sx={{ maxHeight: { md: "calc(100vh - 230px)" }, overflowY: "auto", pr: 0.5 }}>
          <EpicBucket
            epic={null}
            cards={unassigned}
            dragged={dragged}
            setDragged={setDragged}
            onDrop={() => assignTo(null)}
            onCardClick={setSelected}
            canEdit={canEdit}
          />
        </Box>

        <Box sx={{ maxHeight: { md: "calc(100vh - 230px)" }, overflowY: "auto", pr: 0.5 }}>
          <Stack spacing={2}>
            {/* New epic */}
            {canEdit && (
              <Paper variant="outlined" sx={{ p: 1.5 }}>
                <Stack direction="row" spacing={1}>
                  <TextField
                    size="small"
                    fullWidth
                    placeholder="New epic title"
                    value={epicTitle}
                    onChange={(e) => setEpicTitle(e.target.value)}
                    onKeyDown={(e) => {
                      if (e.key === "Enter") addEpic();
                    }}
                  />
                  <Button variant="contained" startIcon={<AddIcon />} disabled={!epicTitle.trim()} onClick={addEpic}>
                    Add epic
                  </Button>
                </Stack>
              </Paper>
            )}

            {epics.map((epic) => (
              <EpicBucket
                key={epic.id}
                epic={epic}
                cards={childrenOf(epic.id)}
                dragged={dragged}
                setDragged={setDragged}
                onDrop={() => assignTo(epic.id)}
                onCardClick={setSelected}
                canEdit={canEdit}
                onEditEpic={() => setSelected(epic)}
                onAddTask={(title) =>
                  createCard({ projectId, title, type: CardType.Task, epicId: epic.id }).unwrap().catch(fail)
                }
              />
            ))}

            {epics.length === 0 && (
              <Typography variant="body2" color="text.secondary">
                No epics yet — create one above to start breaking down work.
              </Typography>
            )}
          </Stack>
        </Box>
      </Box>

      <CardEditorDialog
        card={selected}
        members={members}
        sprints={planningSprints}
        onClose={() => setSelected(null)}
        readOnly={!canEdit}
      />
    </Box>
  );
}

interface EpicBucketProps {
  epic: CardDto | null; // null = the "no epic" bucket
  cards: CardDto[];
  dragged: CardDto | null;
  setDragged: (c: CardDto | null) => void;
  onDrop: () => void;
  onCardClick: (c: CardDto) => void;
  canEdit: boolean;
  onEditEpic?: () => void;
  onAddTask?: (title: string) => void;
}

function EpicBucket({ epic, cards, dragged, setDragged, onDrop, onCardClick, canEdit, onEditEpic, onAddTask }: EpicBucketProps) {
  const [over, setOver] = useState(false);
  const [newTitle, setNewTitle] = useState("");

  const totalPoints = cards.reduce((s, c) => s + (c.storyPoints ?? 0), 0);
  const donePoints = cards.reduce((s, c) => s + (c.completedAt ? c.storyPoints ?? 0 : 0), 0);
  const pct = totalPoints > 0 ? (donePoints / totalPoints) * 100 : 0;

  const add = () => {
    if (!newTitle.trim() || !onAddTask) return;
    onAddTask(newTitle.trim());
    setNewTitle("");
  };

  return (
    <Paper
      variant="outlined"
      onDragOver={(e) => {
        e.preventDefault();
        setOver(true);
      }}
      onDragLeave={() => setOver(false)}
      onDrop={() => {
        setOver(false);
        onDrop();
      }}
      sx={{
        p: 1.5,
        bgcolor: over ? "#e7f1ff" : epic ? "grey.50" : "grey.100",
        border: over ? "2px solid #1b6ec2" : undefined,
      }}
    >
      <Stack direction="row" justifyContent="space-between" alignItems="flex-start" flexWrap="wrap" gap={1} mb={1}>
        <Box sx={{ minWidth: 0, flexGrow: 1 }}>
          {epic ? (
            <>
              <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
                <Chip
                  size="small"
                  color={epic.color ? undefined : "primary"}
                  label={cardRef(epic)}
                  sx={epic.color ? { bgcolor: epic.color, color: "#fff" } : undefined}
                />
                <Typography fontWeight={600} sx={{ overflowWrap: "anywhere" }}>
                  {epic.title}
                </Typography>
                {onEditEpic && (
                  <Button size="small" startIcon={<EditIcon />} onClick={onEditEpic}>
                    Edit
                  </Button>
                )}
              </Stack>
              <Stack direction="row" spacing={1} alignItems="center" sx={{ maxWidth: 420 }}>
                <LinearProgress variant="determinate" value={pct} sx={{ flexGrow: 1, height: 6, borderRadius: 3 }} />
                <Typography variant="caption" color="text.secondary" sx={{ whiteSpace: "nowrap" }}>
                  {donePoints}/{totalPoints} pts · {cards.length} item{cards.length === 1 ? "" : "s"}
                </Typography>
              </Stack>
            </>
          ) : (
            <Typography fontWeight={600} color="text.secondary">
              Not in an epic
            </Typography>
          )}
        </Box>
      </Stack>

      <Stack spacing={0.75}>
        {cards.map((c) => (
          <Paper
            key={c.id}
            draggable={canEdit}
            onDragStart={() => setDragged(c)}
            onDragEnd={() => setDragged(null)}
            onClick={() => onCardClick(c)}
            sx={{
              p: 1,
              display: "flex",
              alignItems: "center",
              gap: 1,
              flexWrap: "wrap",
              cursor: "pointer",
              opacity: dragged?.id === c.id ? 0.4 : 1,
              "&:hover": { boxShadow: 2 },
            }}
          >
            <Chip size="small" color={cardTypeColor(c.type)} label={cardTypeLabel(c.type)} />
            <Typography variant="caption" color="text.secondary">
              {cardRef(c)}
            </Typography>
            <Typography variant="body2" fontWeight={500} sx={{ flexGrow: 1, minWidth: 200, overflowWrap: "anywhere" }}>
              {c.title}
            </Typography>
            {c.completedAt && <Chip size="small" color="success" variant="outlined" label="Done" />}
            {c.storyPoints != null && <Chip size="small" variant="outlined" label={`${c.storyPoints} pt`} />}
            {c.assignedUserName && <UserAvatar name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={24} />}
          </Paper>
        ))}
      </Stack>

      {cards.length === 0 && (
        <Typography variant="caption" color="text.secondary" sx={{ display: "block", px: 0.5, py: 1.5 }}>
          Drop tasks here
        </Typography>
      )}

      {canEdit && onAddTask && (
        <Stack direction="row" spacing={1} mt={1.5}>
          <TextField
            size="small"
            fullWidth
            placeholder="Add a task to this epic"
            value={newTitle}
            onChange={(e) => setNewTitle(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter") add();
            }}
          />
          <Button variant="outlined" disabled={!newTitle.trim()} onClick={add}>
            Add
          </Button>
        </Stack>
      )}
    </Paper>
  );
}
