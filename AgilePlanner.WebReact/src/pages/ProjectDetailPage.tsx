import { useState, type ReactNode } from "react";
import { Link as RouterLink, useNavigate, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  Link,
  Paper,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import ViewKanbanIcon from "@mui/icons-material/ViewKanban";
import {
  useActivateSprintMutation,
  useAssignCardSprintMutation,
  useCompleteSprintMutation,
  useCreateCardMutation,
  useGetBacklogQuery,
  useGetBoardsByProjectQuery,
  useGetCardsBySprintQuery,
  useGetMembersQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
} from "../store/api";
import { CardType, ProjectRole, ProjectType, SprintStatus, type CardDto, type SprintDto } from "../types";
import { cardRef, cardTypeColor, cardTypeLabel, projectTypeLabel } from "../labels";
import { projectFeatures } from "../features";
import PriorityIcon from "../components/PriorityIcon";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import CardEditorDialog from "../components/CardEditorDialog";
import CompleteSprintDialog from "../components/CompleteSprintDialog";
import UserAvatar from "../components/UserAvatar";

export default function ProjectDetailPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId);
  const { data: members = [] } = useGetMembersQuery(projectId);
  const { data: boards = [] } = useGetBoardsByProjectQuery(projectId);

  const [assignCardSprint] = useAssignCardSprintMutation();
  const [activateSprint] = useActivateSprintMutation();
  const [completeSprint, { isLoading: completingBusy }] = useCompleteSprintMutation();

  const isAdmin = project?.myRole === ProjectRole.Admin;
  const canEdit = project != null && project.myRole !== ProjectRole.Observer;
  const features = projectFeatures(project?.type ?? ProjectType.Generic);
  const primaryBoard = boards[0];
  const planningSprints = features.sprints ? sprints.filter((s) => s.status !== SprintStatus.Completed) : [];

  const [dragged, setDragged] = useState<CardDto | null>(null);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [completing, setCompleting] = useState<SprintDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

  // Drop a dragged card into a bucket. Uses the dedicated sprint-assign endpoint so ONLY the
  // sprint changes — story points, assignee, etc. are preserved server-side.
  const assignTo = (sprintId: number | null) => {
    const card = dragged;
    setDragged(null);
    if (!card || (card.sprintId ?? null) === sprintId) return;
    assignCardSprint({ id: card.id, sprintId }).unwrap().catch(fail);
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

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  return (
    <Box>
      <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1} mb={2}>
        <Stack direction="row" alignItems="center" spacing={1}>
          <Typography variant="h4">{project.name}</Typography>
          <Chip label={projectTypeLabel(project.type)} />
        </Stack>
        {primaryBoard && (
          <Button variant="contained" startIcon={<ViewKanbanIcon />} component={RouterLink} to={`/boards/${primaryBoard.id}`}>
            Open board
          </Button>
        )}
      </Stack>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {/* Two columns with independent scrolling: backlog left, sprints right. Projects whose
          type has no sprints (Kanban/Waterfall/Issue tracker) show a single backlog column. */}
      <Box
        sx={{
          display: "grid",
          gridTemplateColumns: { xs: "1fr", md: features.sprints ? "1fr 1fr" : "1fr" },
          gap: 2,
          alignItems: "start",
        }}
      >
        <Box sx={{ maxHeight: { md: "calc(100vh - 200px)" }, overflowY: "auto", pr: 0.5 }}>
          <BacklogBucket
            projectId={projectId}
            canEdit={canEdit}
            defaultCardType={features.defaultCardType}
            dragged={dragged}
            setDragged={setDragged}
            onDrop={() => assignTo(null)}
            onCardClick={setSelected}
            onError={fail}
          />
        </Box>

        {features.sprints && (
          <Box sx={{ maxHeight: { md: "calc(100vh - 200px)" }, overflowY: "auto", pr: 0.5 }}>
            <Stack spacing={2}>
              {[...planningSprints]
                .sort((a, b) => Number(b.isActive) - Number(a.isActive))
                .map((s) => (
                  <SprintBucket
                    key={s.id}
                    sprint={s}
                    canEdit={canEdit}
                    dragged={dragged}
                    setDragged={setDragged}
                    onDrop={() => assignTo(s.id)}
                    onCardClick={setSelected}
                    onActivate={() => activateSprint(s.id).unwrap().catch(fail)}
                    onComplete={() => setCompleting(s)}
                  />
                ))}

              {planningSprints.length === 0 && (
                <Paper variant="outlined" sx={{ p: 2, textAlign: "center" }}>
                  <Typography variant="body2" color="text.secondary">
                    No open sprints.{" "}
                    {isAdmin ? (
                      <Link component={RouterLink} to={`/projects/${projectId}/sprints`}>
                        Create one on the Sprints page.
                      </Link>
                    ) : (
                      "Ask a project admin to create one."
                    )}
                  </Typography>
                </Paper>
              )}
            </Stack>
          </Box>
        )}
      </Box>

      <CardEditorDialog
        card={selected}
        members={members}
        sprints={planningSprints}
        readOnly={!canEdit}
        onClose={() => setSelected(null)}
      />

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
    </Box>
  );
}

// ---- Buckets (full-width, stacked vertically) ----

interface BucketShellProps {
  title: string;
  subtitle?: ReactNode;
  headerAction?: ReactNode;
  cards: CardDto[];
  canEdit: boolean;
  dragged: CardDto | null;
  setDragged: (c: CardDto | null) => void;
  onDrop: () => void;
  onCardClick: (c: CardDto) => void;
  footer?: ReactNode;
}

function BucketShell({ title, subtitle, headerAction, cards, canEdit, dragged, setDragged, onDrop, onCardClick, footer }: BucketShellProps) {
  const [over, setOver] = useState(false);
  const navigate = useNavigate();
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
        bgcolor: over ? "#e7f1ff" : "grey.50",
        border: over ? "2px solid #1b6ec2" : undefined,
      }}
    >
      <Stack direction="row" justifyContent="space-between" alignItems="flex-start" flexWrap="wrap" gap={1} mb={1}>
        <Box sx={{ minWidth: 0 }}>
          <Typography fontWeight={600}>{title}</Typography>
          {subtitle}
        </Box>
        {headerAction}
      </Stack>

      <Stack spacing={0.75}>
        {cards.map((c) => (
          <Paper
            key={c.id}
            draggable={canEdit}
            onDragStart={() => canEdit && setDragged(c)}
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
            <PriorityIcon value={c.priority} />
            <Chip size="small" color={cardTypeColor(c.type)} label={cardTypeLabel(c.type)} />
            <Typography variant="caption" color="text.secondary">
              {cardRef(c)}
            </Typography>
            <Typography variant="body2" fontWeight={500} sx={{ flexGrow: 1, minWidth: 200, overflowWrap: "anywhere" }}>
              {c.title}
            </Typography>
            {c.epicTitle && (
              <Chip
                size="small"
                variant="outlined"
                color={c.epicColor ? undefined : "primary"}
                label={c.epicTitle}
                sx={{ maxWidth: 180, ...(c.epicColor ? { borderColor: c.epicColor, color: c.epicColor } : {}) }}
                clickable
                onClick={(e) => {
                  e.stopPropagation();
                  navigate(`/projects/${c.projectId}/epics`);
                }}
              />
            )}
            {c.commentCount > 0 && (
              <Typography variant="caption" color="text.secondary">
                💬 {c.commentCount}
              </Typography>
            )}
            {c.storyPoints != null && <Chip size="small" variant="outlined" label={`${c.storyPoints} pt`} />}
            {c.assignedUserName && (
              <UserAvatar name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={24} />
            )}
          </Paper>
        ))}
      </Stack>

      {cards.length === 0 && (
        <Typography variant="caption" color="text.secondary" sx={{ display: "block", px: 0.5, py: 1.5 }}>
          Drop items here
        </Typography>
      )}

      {footer}
    </Paper>
  );
}

interface BucketProps {
  canEdit: boolean;
  dragged: CardDto | null;
  setDragged: (c: CardDto | null) => void;
  onDrop: () => void;
  onCardClick: (c: CardDto) => void;
}

function BacklogBucket({
  projectId,
  defaultCardType,
  onError,
  ...rest
}: BucketProps & { projectId: number; defaultCardType: CardType; onError: (e: unknown) => void }) {
  const { data: cards = [] } = useGetBacklogQuery(projectId);
  const [createCard] = useCreateCardMutation();
  const [title, setTitle] = useState("");

  const add = () => {
    if (!title.trim()) return;
    createCard({ projectId, title: title.trim(), type: defaultCardType })
      .unwrap()
      .then(() => setTitle(""))
      .catch(onError);
  };

  return (
    <BucketShell
      title="Backlog"
      cards={cards}
      {...rest}
      footer={
        rest.canEdit ? (
          <Stack direction="row" spacing={1} mt={1.5}>
            <TextField
              size="small"
              fullWidth
              placeholder="Add a backlog item"
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === "Enter") add();
              }}
            />
            <Button variant="contained" disabled={!title.trim()} onClick={add}>
              Add
            </Button>
          </Stack>
        ) : undefined
      }
    />
  );
}

function SprintBucket({
  sprint,
  onActivate,
  onComplete,
  ...rest
}: BucketProps & { sprint: SprintDto; onActivate: () => void; onComplete: () => void }) {
  const { data: cards = [] } = useGetCardsBySprintQuery(sprint.id);
  const totalPoints = cards.reduce((sum, c) => sum + (c.storyPoints ?? 0), 0);
  const donePoints = cards.reduce((sum, c) => sum + (c.completedAt ? c.storyPoints ?? 0 : 0), 0);

  const dates =
    sprint.startDate || sprint.endDate
      ? `${sprint.startDate ? new Date(sprint.startDate).toLocaleDateString() : "—"} → ${
          sprint.endDate ? new Date(sprint.endDate).toLocaleDateString() : "—"
        }`
      : null;

  return (
    <BucketShell
      title={sprint.name}
      cards={cards}
      {...rest}
      subtitle={
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
          {sprint.isActive && <Chip size="small" color="warning" label="Active" />}
          <Typography variant="caption" color="text.secondary">
            {dates ? `${dates} · ` : ""}
            {donePoints}/{totalPoints} pts done
          </Typography>
        </Stack>
      }
      headerAction={
        rest.canEdit ? (
          <Stack direction="row" spacing={1}>
            {!sprint.isActive && (
              <Button size="small" variant="outlined" startIcon={<PlayArrowIcon />} onClick={onActivate}>
                Activate
              </Button>
            )}
            {sprint.isActive && (
              <Button size="small" variant="outlined" color="success" startIcon={<CheckCircleIcon />} onClick={onComplete}>
                Complete
              </Button>
            )}
          </Stack>
        ) : undefined
      }
    />
  );
}
