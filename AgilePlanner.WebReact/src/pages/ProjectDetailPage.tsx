import { Fragment, useEffect, useMemo, useState, type ReactNode } from "react";
import { Link as RouterLink, useNavigate, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  LinearProgress,
  Paper,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from "@mui/material";
import ViewKanbanIcon from "@mui/icons-material/ViewKanban";
import {
  useActivateSprintMutation,
  useAssignCardEpicMutation,
  useAssignCardSprintMutation,
  useCompleteSprintMutation,
  useCreateCardMutation,
  useCreateSprintMutation,
  useGetBacklogQuery,
  useReorderCardMutation,
  useGetBoardsByProjectQuery,
  useGetCardsBySprintQuery,
  useGetMembersQuery,
  useGetProjectCardsQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
} from "../store/api";
import { CardType, ProjectRole, SprintStatus, type CardDto, type SprintDto } from "../types";
import { cardRef, cardTypeColor, cardTypeLabel, projectTypeLabel } from "../labels";
import { projectFeatures } from "../features";
import { canEditProject } from "../permissions";
import PriorityIcon from "../components/PriorityIcon";
import AddIcon from "@mui/icons-material/Add";
import EditIcon from "@mui/icons-material/Edit";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import CardEditorDialog from "../components/CardEditorDialog";
import CardMarkers from "../components/CardMarkers";
import { cardMenuData, useCardFlagMenu } from "../components/useCardFlagMenu";
import DropSlot from "../components/DropSlot";
import CompleteSprintDialog from "../components/CompleteSprintDialog";
import { todayIso, twoWeeksIso } from "../components/EditSprintDialog";
import UserAvatar from "../components/UserAvatar";

/** The planning page's three configurable columns. */
type PanelId = "backlog" | "sprints" | "epics";

const PANEL_LABELS: Record<PanelId, string> = { backlog: "Backlog", sprints: "Sprints", epics: "Epics" };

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
  const canEdit = canEditProject(project);
  const features = projectFeatures(project);
  const primaryBoard = boards[0];
  const planningSprints = features.sprints ? sprints.filter((s) => s.status !== SprintStatus.Completed) : [];

  // ---- Configurable layout: pick two or three of backlog/sprints/epics, remembered per project.
  const available = useMemo<PanelId[]>(
    () => [
      "backlog" as PanelId,
      ...(features.sprints ? ["sprints" as PanelId] : []),
      ...(features.epics ? ["epics" as PanelId] : []),
    ],
    [features.sprints, features.epics],
  );

  const [panels, setPanels] = useState<PanelId[]>([]);
  useEffect(() => {
    let stored: PanelId[] = [];
    try {
      stored = (JSON.parse(localStorage.getItem(`agileplanner.planning.panels.${projectId}`) ?? "[]") as PanelId[])
        .filter((p) => available.includes(p));
    } catch {
      stored = [];
    }
    setPanels(stored.length >= Math.min(2, available.length) ? stored : available.slice(0, 2));
  }, [projectId, available]);

  const visible = panels.length > 0 ? panels : available.slice(0, 2);

  const changePanels = (_e: unknown, value: PanelId[]) => {
    // Keep at least two columns (one when the project type only offers one).
    if (value.length < Math.min(2, available.length)) return;
    const ordered = available.filter((p) => value.includes(p));
    setPanels(ordered);
    localStorage.setItem(`agileplanner.planning.panels.${projectId}`, JSON.stringify(ordered));
  };

  // Epics panel data: all project cards (epic children span backlog, sprints, and done work).
  const { data: projectCards = [] } = useGetProjectCardsQuery(projectId, {
    skip: !visible.includes("epics"),
  });
  const epics = projectCards.filter((c) => c.type === CardType.Epic);
  const childrenOfEpic = (epicId: number) => projectCards.filter((c) => c.epicId === epicId);

  const [createCard] = useCreateCardMutation();
  const [assignCardEpic] = useAssignCardEpicMutation();
  const [reorderCard] = useReorderCardMutation();
  const [createSprint, { isLoading: creatingSprint }] = useCreateSprintMutation();

  const [dragged, setDragged] = useState<CardDto | null>(null);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [completing, setCompleting] = useState<SprintDto | null>(null);
  const [sprintName, setSprintName] = useState("");
  const [epicTitle, setEpicTitle] = useState("");
  const [error, setError] = useState<string | null>(null);

  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

  const { openMenu: openCardMenu, menu: cardMenu } = useCardFlagMenu({
    canEdit,
    onOpen: setSelected,
    onError: fail,
  });

  const addSprint = () => {
    if (!sprintName.trim()) return;
    createSprint({
      projectId,
      name: sprintName.trim(),
      goal: null,
      // Sensible default window; dates are editable on the Sprints page.
      startDate: new Date(todayIso()).toISOString(),
      endDate: new Date(twoWeeksIso()).toISOString(),
    })
      .unwrap()
      .then(() => setSprintName(""))
      .catch(fail);
  };

  const addEpic = () => {
    if (!epicTitle.trim()) return;
    createCard({ projectId, title: epicTitle.trim(), type: CardType.Epic })
      .unwrap()
      .then(() => setEpicTitle(""))
      .catch(fail);
  };

  // Drop a dragged card into a bucket. Uses the dedicated sprint-assign endpoint so ONLY the
  // sprint changes — story points, assignee, etc. are preserved server-side.
  const assignTo = (sprintId: number | null) => {
    const card = dragged;
    setDragged(null);
    if (!card || (card.sprintId ?? null) === sprintId) return;
    assignCardSprint({ id: card.id, sprintId }).unwrap().catch(fail);
  };

  // Drop into an epic bucket: assign the epic, or reorder to the end when already inside it.
  const assignToEpic = (epicId: number) => {
    const card = dragged;
    setDragged(null);
    if (!card || card.type === CardType.Epic) return;
    if ((card.epicId ?? null) === epicId) {
      const last = childrenOfEpic(epicId).filter((c) => c.id !== card.id).at(-1);
      if (last) reorderCard({ id: card.id, body: { afterCardId: last.id } }).unwrap().catch(fail);
      return;
    }
    assignCardEpic({ id: card.id, epicId }).unwrap().catch(fail);
  };

  // Drop on a card inside an epic bucket: reorder when the drag stays in that bucket,
  // otherwise bubble to the bucket drop (epic assignment).
  const dropOnCardInEpic = (epicId: number) => (target: CardDto): boolean => {
    if (!dragged || dragged.type === CardType.Epic || (dragged.epicId ?? null) !== epicId) return false;
    if (dragged.id !== target.id) {
      reorderCard({ id: dragged.id, body: { beforeCardId: target.id } }).unwrap().catch(fail);
    }
    setDragged(null);
    return true;
  };

  const removeFromEpic = () => {
    const card = dragged;
    setDragged(null);
    if (!card || card.type === CardType.Epic || card.epicId == null) return;
    assignCardEpic({ id: card.id, epicId: null }).unwrap().catch(fail);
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
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
          {available.length > 1 && (
            <ToggleButtonGroup size="small" value={visible} onChange={changePanels} aria-label="Visible planning columns">
              {available.map((p) => (
                <ToggleButton key={p} value={p} sx={{ px: 1.5, textTransform: "none" }}>
                  {PANEL_LABELS[p]}
                </ToggleButton>
              ))}
            </ToggleButtonGroup>
          )}
          {primaryBoard && (
            <Button variant="contained" startIcon={<ViewKanbanIcon />} component={RouterLink} to={`/boards/${primaryBoard.id}`}>
              Open board
            </Button>
          )}
        </Stack>
      </Stack>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {/* Configurable columns with independent scrolling; the toggle above picks which
          two or three of backlog/sprints/epics are shown. */}
      <Box
        sx={{
          display: "grid",
          gridTemplateColumns: { xs: "1fr", md: `repeat(${visible.length}, 1fr)` },
          gap: 2,
          alignItems: "start",
        }}
      >
        {visible.includes("backlog") && (
          <BacklogBucket
            projectId={projectId}
            canEdit={canEdit}
            defaultCardType={features.defaultCardType}
            dragged={dragged}
            setDragged={setDragged}
            onDrop={() => assignTo(null)}
            onCardClick={setSelected}
            onCardContextMenu={openCardMenu}
            onError={fail}
          />
        )}

        {visible.includes("sprints") && (
          <Box sx={{ maxHeight: { md: "calc(100vh - 200px)" }, overflowY: "auto", pr: 0.5 }}>
            <Stack spacing={2}>
              {isAdmin && (
                <Paper variant="outlined" sx={{ p: 1.5 }}>
                  <Stack direction="row" spacing={1}>
                    <TextField
                      size="small"
                      fullWidth
                      placeholder="New sprint name"
                      value={sprintName}
                      onChange={(e) => setSprintName(e.target.value)}
                      onKeyDown={(e) => {
                        if (e.key === "Enter") addSprint();
                      }}
                    />
                    <Button
                      variant="contained"
                      startIcon={<AddIcon />}
                      disabled={creatingSprint || !sprintName.trim()}
                      onClick={addSprint}
                    >
                      Add
                    </Button>
                  </Stack>
                  <Typography variant="caption" color="text.secondary">
                    Starts today with a two-week window — adjust dates and goal on the Sprints page.
                  </Typography>
                </Paper>
              )}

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
                    onCardContextMenu={openCardMenu}
                    onActivate={() => activateSprint(s.id).unwrap().catch(fail)}
                    onComplete={() => setCompleting(s)}
                  />
                ))}

              {planningSprints.length === 0 && (
                <Paper variant="outlined" sx={{ p: 2, textAlign: "center" }}>
                  <Typography variant="body2" color="text.secondary">
                    No open sprints. {isAdmin ? "Create one above." : "Ask a project admin to create one."}
                  </Typography>
                </Paper>
              )}
            </Stack>
          </Box>
        )}

        {visible.includes("epics") && (
          <Box sx={{ maxHeight: { md: "calc(100vh - 200px)" }, overflowY: "auto", pr: 0.5 }}>
            <Stack spacing={2}>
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
                      Add
                    </Button>
                  </Stack>
                </Paper>
              )}

              {/* Appears while dragging a card that belongs to an epic. */}
              {canEdit && dragged != null && dragged.type !== CardType.Epic && dragged.epicId != null && (
                <RemoveFromEpicStrip onDropHere={removeFromEpic} />
              )}

              {epics.map((epic) => (
                <EpicBucket
                  key={epic.id}
                  epic={epic}
                  cards={childrenOfEpic(epic.id)}
                  dragged={dragged}
                  setDragged={setDragged}
                  onDrop={() => assignToEpic(epic.id)}
                  onDropOnCard={dropOnCardInEpic(epic.id)}
                  onCardClick={setSelected}
                  onCardContextMenu={openCardMenu}
                  canEdit={canEdit}
                  onEditEpic={() => setSelected(epic)}
                  onAddTask={(title) =>
                    createCard({ projectId, title, type: CardType.Task, epicId: epic.id }).unwrap().catch(fail)
                  }
                />
              ))}

              {epics.length === 0 && (
                <Typography variant="body2" color="text.secondary">
                  No epics yet{canEdit ? " — create one above to start breaking down work." : "."}
                </Typography>
              )}
            </Stack>
          </Box>
        )}
      </Box>

      {cardMenu}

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
  /** Caps the bucket's height; the card list scrolls inside the bordered Paper while the
   * header and footer stay pinned, so scrolled content never clips against the page background. */
  maxHeight?: string | Record<string, string>;
  /** Drop landed on a specific card. Return true when handled (e.g. a reorder) to stop the
   * drop from also triggering the bucket-level onDrop; return false to let it bubble. */
  onDropOnCard?: (target: CardDto) => boolean;
  /** Right-click on a card row (flag/blocked menu). */
  onCardContextMenu?: (e: React.MouseEvent, c: CardDto) => void;
}

function BucketShell({ title, subtitle, headerAction, cards, canEdit, dragged, setDragged, onDrop, onCardClick, footer, maxHeight, onDropOnCard, onCardContextMenu }: BucketShellProps) {
  const [over, setOver] = useState(false);
  // Insertion slot: card id to land before, or "end". Only meaningful for reorders within
  // this bucket — cross-bucket drops keep their rank, so previewing a position would lie.
  const [slot, setSlot] = useState<number | "end" | null>(null);
  const isReorder =
    canEdit && onDropOnCard != null && dragged != null && cards.some((c) => c.id === dragged.id);
  const navigate = useNavigate();
  return (
    <Paper
      variant="outlined"
      onDragOver={(e) => {
        e.preventDefault();
        setOver(true);
      }}
      onDragLeave={(e) => {
        // dragleave fires when crossing into children too — only clear on real exits,
        // otherwise the open gap flickers shut while moving inside the bucket.
        if (!e.currentTarget.contains(e.relatedTarget as Node | null)) {
          setOver(false);
          setSlot(null);
        }
      }}
      onDrop={() => {
        const landing = slot;
        setOver(false);
        setSlot(null);
        if (isReorder) {
          // The drop always lands where the gap was shown — regardless of which element
          // the cursor was physically over.
          if (landing === "end") {
            onDrop();
            return;
          }
          const target = landing != null ? cards.find((c) => c.id === landing) : undefined;
          if (target) {
            onDropOnCard?.(target);
            return;
          }
          setDragged(null); // no gap shown (e.g. over the card's own spot) → no-op
          return;
        }
        onDrop();
      }}
      sx={{
        p: 1.5,
        bgcolor: over ? "#e7f1ff" : "grey.50",
        border: over ? "2px solid #1b6ec2" : undefined,
        display: "flex",
        flexDirection: "column",
        maxHeight,
      }}
    >
      <Stack direction="row" justifyContent="space-between" alignItems="flex-start" flexWrap="wrap" gap={1} mb={1} sx={{ flexShrink: 0 }}>
        <Box sx={{ minWidth: 0 }}>
          <Typography fontWeight={600}>{title}</Typography>
          {subtitle}
        </Box>
        {headerAction}
      </Stack>

      <Box
        onDragOver={(e) => {
          if (!isReorder) return; // cross-bucket drags keep the plain bucket highlight
          e.preventDefault();
          e.stopPropagation();
          setOver(true);
          // Resolve the insertion point from the cursor position against card midpoints,
          // so hovering gaps or background never bounces the slot around.
          const els = Array.from(e.currentTarget.querySelectorAll<HTMLElement>("[data-card-id]"));
          let next: number | "end" = "end";
          for (const el of els) {
            const r = el.getBoundingClientRect();
            if (e.clientY < r.top + r.height / 2) {
              next = Number(el.dataset.cardId);
              break;
            }
          }
          setSlot(next === dragged?.id ? null : next);
        }}
        sx={{ overflowY: "auto", minHeight: 0, pr: 0.5, mr: -0.5 }}
      >
        <Stack spacing={0.75}>
          {cards.map((c) => (
            <Fragment key={c.id}>
            {isReorder && slot === c.id && (
              <DropSlot
                onDropHere={() => {
                  setSlot(null);
                  setOver(false);
                  onDropOnCard?.(c);
                }}
              />
            )}
            <Paper
              data-card-id={c.id}
              draggable={canEdit}
              onDragStart={() => canEdit && setDragged(c)}
              onDragEnd={() => setDragged(null)}
              onClick={() => onCardClick(c)}
              onContextMenu={(e) => onCardContextMenu?.(e, c)}
              {...cardMenuData(c)}
              sx={{
                p: 1,
                display: "flex",
                alignItems: "center",
                gap: 1,
                flexWrap: "wrap",
                cursor: "pointer",
                opacity: dragged?.id === c.id ? 0.4 : 1,
                // Match the board's marker styling: flagged → amber, blocked → red left stripe.
                bgcolor: c.isFlagged ? "#fff8e1" : undefined,
                borderLeft: c.isBlocked ? "3px solid #d32f2f" : undefined,
                "&:hover": { boxShadow: 2 },
              }}
            >
              <PriorityIcon value={c.priority} />
              <Chip size="small" color={cardTypeColor(c.type)} label={cardTypeLabel(c.type)} />
              <Typography variant="caption" color="text.secondary">
                {cardRef(c)}
              </Typography>
              <CardMarkers card={c} />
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
            </Fragment>
          ))}
          {isReorder && slot === "end" && (
            <DropSlot
              onDropHere={() => {
                setSlot(null);
                setOver(false);
                onDrop();
              }}
            />
          )}
        </Stack>

        {cards.length === 0 && (
          <Typography variant="caption" color="text.secondary" sx={{ display: "block", px: 0.5, py: 1.5 }}>
            Drop items here
          </Typography>
        )}
      </Box>

      {footer && <Box sx={{ flexShrink: 0 }}>{footer}</Box>}
    </Paper>
  );
}

interface BucketProps {
  canEdit: boolean;
  dragged: CardDto | null;
  setDragged: (c: CardDto | null) => void;
  onDrop: () => void;
  onCardClick: (c: CardDto) => void;
  onCardContextMenu?: (e: React.MouseEvent, c: CardDto) => void;
}

function BacklogBucket({
  projectId,
  defaultCardType,
  onError,
  ...rest
}: BucketProps & { projectId: number; defaultCardType: CardType; onError: (e: unknown) => void }) {
  const { data: cards = [] } = useGetBacklogQuery(projectId);
  const [createCard] = useCreateCardMutation();
  const [reorderCard] = useReorderCardMutation();
  const [title, setTitle] = useState("");

  const add = () => {
    if (!title.trim()) return;
    createCard({ projectId, title: title.trim(), type: defaultCardType })
      .unwrap()
      .then(() => setTitle(""))
      .catch(onError);
  };

  const inBacklog = (c: CardDto) => (c.sprintId ?? null) === null;

  // Dropping a backlog card onto another backlog card reorders it there; drags coming
  // from a sprint bubble to the bucket-level drop (assign to backlog) instead.
  const dropOnCard = (target: CardDto): boolean => {
    const d = rest.dragged;
    if (!d || !inBacklog(d)) return false;
    if (d.id !== target.id) {
      reorderCard({ id: d.id, body: { beforeCardId: target.id } }).unwrap().catch(onError);
    }
    rest.setDragged(null);
    return true;
  };

  // Dropping a backlog card on the bucket's empty space sends it to the end of the list.
  const dropOnBucket = () => {
    const d = rest.dragged;
    if (d && inBacklog(d)) {
      const last = cards.filter((c) => c.id !== d.id).at(-1);
      if (last) {
        reorderCard({ id: d.id, body: { afterCardId: last.id } }).unwrap().catch(onError);
      }
      rest.setDragged(null);
      return;
    }
    rest.onDrop();
  };

  return (
    <BucketShell
      title="Backlog"
      cards={cards}
      maxHeight={{ md: "calc(100vh - 200px)" }}
      {...rest}
      onDrop={dropOnBucket}
      onDropOnCard={dropOnCard}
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
      maxHeight={{ md: "calc(100vh - 200px)" }}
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


/** Drop target shown while dragging an epic member: releases the card from its epic. */
function RemoveFromEpicStrip({ onDropHere }: { onDropHere: () => void }) {
  const [over, setOver] = useState(false);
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
        onDropHere();
      }}
      sx={{
        p: 1,
        textAlign: "center",
        borderStyle: "dashed",
        borderWidth: 2,
        borderColor: over ? "#1b6ec2" : "divider",
        bgcolor: over ? "#e7f1ff" : "transparent",
      }}
    >
      <Typography variant="caption" color="text.secondary">
        Drop here to remove the task from its epic
      </Typography>
    </Paper>
  );
}

interface EpicBucketProps {
  epic: CardDto;
  cards: CardDto[];
  dragged: CardDto | null;
  setDragged: (c: CardDto | null) => void;
  onDrop: () => void;
  /** Drop landed on a card. Return true when handled (reorder) to stop the bucket drop. */
  onDropOnCard?: (target: CardDto) => boolean;
  onCardClick: (c: CardDto) => void;
  onCardContextMenu?: (e: React.MouseEvent, c: CardDto) => void;
  canEdit: boolean;
  onEditEpic?: () => void;
  onAddTask?: (title: string) => void;
}

function EpicBucket({ epic, cards, dragged, setDragged, onDrop, onDropOnCard, onCardClick, onCardContextMenu, canEdit, onEditEpic, onAddTask }: EpicBucketProps) {
  const [over, setOver] = useState(false);
  // Insertion slot for reorders within this bucket; cross-bucket drops keep their rank.
  const [slot, setSlot] = useState<number | "end" | null>(null);
  const isReorder =
    canEdit && onDropOnCard != null && dragged != null && cards.some((c) => c.id === dragged.id);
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
      onDragLeave={(e) => {
        // dragleave fires when crossing into children too — only clear on real exits.
        if (!e.currentTarget.contains(e.relatedTarget as Node | null)) {
          setOver(false);
          setSlot(null);
        }
      }}
      onDrop={() => {
        const landing = slot;
        setOver(false);
        setSlot(null);
        if (isReorder) {
          // The drop lands where the gap was shown.
          if (landing === "end") {
            onDrop();
            return;
          }
          const target = landing != null ? cards.find((c) => c.id === landing) : undefined;
          if (target) {
            onDropOnCard?.(target);
            return;
          }
          setDragged(null); // no gap shown → no-op
          return;
        }
        onDrop();
      }}
      sx={{
        p: 1.5,
        bgcolor: over ? "#e7f1ff" : "grey.50",
        border: over ? "2px solid #1b6ec2" : undefined,
      }}
    >
      <Stack direction="row" justifyContent="space-between" alignItems="flex-start" flexWrap="wrap" gap={1} mb={1}>
        <Box sx={{ minWidth: 0, flexGrow: 1 }}>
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
        </Box>
      </Stack>

      <Stack
        spacing={0.75}
        onDragOver={(e) => {
          if (!isReorder) return;
          e.preventDefault();
          e.stopPropagation();
          setOver(true);
          // Cursor-position math keeps the slot stable over gaps and backgrounds.
          const els = Array.from(e.currentTarget.querySelectorAll<HTMLElement>("[data-card-id]"));
          let next: number | "end" = "end";
          for (const el of els) {
            const r = el.getBoundingClientRect();
            if (e.clientY < r.top + r.height / 2) {
              next = Number(el.dataset.cardId);
              break;
            }
          }
          setSlot(next === dragged?.id ? null : next);
        }}
      >
        {cards.map((c) => (
          <Fragment key={c.id}>
          {isReorder && slot === c.id && (
            <DropSlot
              onDropHere={() => {
                setSlot(null);
                setOver(false);
                onDropOnCard?.(c);
              }}
            />
          )}
          <Paper
            data-card-id={c.id}
            draggable={canEdit}
            onDragStart={() => setDragged(c)}
            onDragEnd={() => setDragged(null)}
            onClick={() => onCardClick(c)}
            onContextMenu={(e) => onCardContextMenu?.(e, c)}
            {...cardMenuData(c)}
            sx={{
              p: 1,
              display: "flex",
              alignItems: "center",
              gap: 1,
              flexWrap: "wrap",
              cursor: "pointer",
              opacity: dragged?.id === c.id ? 0.4 : 1,
              // Match the board's marker styling: flagged → amber, blocked → red left stripe.
              bgcolor: c.isFlagged ? "#fff8e1" : undefined,
              borderLeft: c.isBlocked ? "3px solid #d32f2f" : undefined,
              "&:hover": { boxShadow: 2 },
            }}
          >
            <Chip size="small" color={cardTypeColor(c.type)} label={cardTypeLabel(c.type)} />
            <Typography variant="caption" color="text.secondary">
              {cardRef(c)}
            </Typography>
            <CardMarkers card={c} />
            <Typography variant="body2" fontWeight={500} sx={{ flexGrow: 1, minWidth: 120, overflowWrap: "anywhere" }}>
              {c.title}
            </Typography>
            {c.completedAt && <Chip size="small" color="success" variant="outlined" label="Done" />}
            {c.storyPoints != null && <Chip size="small" variant="outlined" label={`${c.storyPoints} pt`} />}
            {c.assignedUserName && <UserAvatar name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={24} />}
          </Paper>
          </Fragment>
        ))}
        {isReorder && slot === "end" && (
          <DropSlot
            onDropHere={() => {
              setSlot(null);
              setOver(false);
              onDrop();
            }}
          />
        )}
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
