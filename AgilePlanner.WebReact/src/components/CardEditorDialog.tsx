import { useEffect, useState } from "react";
import {
  Alert,
  Box,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  IconButton,
  Link as MuiLink,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import CloseIcon from "@mui/icons-material/Close";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import LinkOffIcon from "@mui/icons-material/LinkOff";
import {
  useAddCardLinkMutation,
  useAddCommentMutation,
  useDeleteCardLinkMutation,
  useDeleteCardMutation,
  useGetCardLinksQuery,
  useGetCommentsQuery,
  useGetLinkTypesQuery,
  useGetProjectCardsQuery,
  useUpdateCardMutation,
} from "../store/api";
import { CardType, type CardDto, type CardLinkDto, type ProjectMemberDto, type SprintDto } from "../types";
import { cardRef, cardTypeColor, cardTypeLabel } from "../labels";
import PriorityIcon, { PRIORITIES } from "./PriorityIcon";

interface Props {
  card: CardDto | null;
  members: ProjectMemberDto[];
  sprints: SprintDto[];
  onClose: () => void;
  /** Observer mode: the card can be viewed but nothing can be changed. */
  readOnly?: boolean;
}

const EPIC_COLORS = ["#7E57C2", "#1B6EC2", "#00838F", "#2E7D32", "#F9A825", "#EF6C00", "#C62828", "#546E7A"];

export default function CardEditorDialog({ card, members, sprints, onClose, readOnly = false }: Props) {
  const [updateCard, { isLoading: saving }] = useUpdateCardMutation();
  const [deleteCard] = useDeleteCardMutation();
  const [addComment] = useAddCommentMutation();
  const [addLink] = useAddCardLinkMutation();
  const [deleteLink] = useDeleteCardLinkMutation();

  // In-dialog navigation: clicking a linked item views that ticket; back returns to the
  // card the dialog was opened with.
  const [override, setOverride] = useState<CardDto | null>(null);
  useEffect(() => {
    setOverride(null);
  }, [card?.id]);
  const active = override ?? card;

  const { data: comments = [] } = useGetCommentsQuery(active?.id ?? 0, { skip: !active });
  const { data: links = [] } = useGetCardLinksQuery(active?.id ?? 0, { skip: !active });
  const { data: projectCards = [] } = useGetProjectCardsQuery(active?.projectId ?? 0, { skip: !active });
  const { data: linkTypes = [] } = useGetLinkTypesQuery(undefined, { skip: !active });

  const [title, setTitle] = useState("");
  const [description, setDescription] = useState("");
  const [type, setType] = useState<CardType>(CardType.Task);
  const [assignee, setAssignee] = useState("");
  const [sprint, setSprint] = useState("");
  const [epic, setEpic] = useState("");
  const [storyPoints, setStoryPoints] = useState("");
  const [color, setColor] = useState("");
  const [priority, setPriority] = useState("");
  const [creator, setCreator] = useState("");
  const [newComment, setNewComment] = useState("");
  const [relation, setRelation] = useState(""); // "{linkTypeId}:out" | "{linkTypeId}:in"
  const [linkTarget, setLinkTarget] = useState("");
  const [linkError, setLinkError] = useState<string | null>(null);

  // Unsaved-changes guard: a navigation (linked card, back, close) that would lose edits is
  // parked here until the user confirms discarding.
  const [pendingNav, setPendingNav] = useState<(() => void) | null>(null);

  useEffect(() => {
    if (active) {
      setTitle(active.title);
      setDescription(active.description ?? "");
      setType(active.type);
      setAssignee(active.assignedUserId ?? "");
      setSprint(active.sprintId != null ? String(active.sprintId) : "");
      setEpic(active.epicId != null ? String(active.epicId) : "");
      setStoryPoints(active.storyPoints != null ? String(active.storyPoints) : "");
      setColor(active.color ?? "");
      setPriority(active.priority != null ? String(active.priority) : "");
      setCreator(active.createdByName ?? "");
      setNewComment("");
      setRelation("");
      setLinkTarget("");
      setLinkError(null);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [active?.id]);

  if (!card || !active) return null;

  // Comments and links save immediately, so only the form fields count as unsaved edits.
  const dirty =
    title !== active.title ||
    description !== (active.description ?? "") ||
    type !== active.type ||
    assignee !== (active.assignedUserId ?? "") ||
    sprint !== (active.sprintId != null ? String(active.sprintId) : "") ||
    (type !== CardType.Epic && epic !== (active.epicId != null ? String(active.epicId) : "")) ||
    storyPoints !== (active.storyPoints != null ? String(active.storyPoints) : "") ||
    color !== (active.color ?? "") ||
    priority !== (active.priority != null ? String(active.priority) : "") ||
    creator !== (active.createdByName ?? "");

  /** Runs the navigation immediately when clean; otherwise asks to discard first. */
  const guard = (action: () => void) => {
    if (dirty) {
      setPendingNav(() => action);
    } else {
      action();
    }
  };

  const requestClose = () => guard(onClose);

  const epics = projectCards.filter((c) => c.type === CardType.Epic && c.id !== active.id);
  const linkableCards = projectCards.filter(
    (c) => c.id !== active.id && !links.some((l) => l.sourceCardId === c.id || l.targetCardId === c.id),
  );

  const save = async () => {
    await updateCard({
      id: active.id,
      body: {
        title: title.trim() || active.title,
        description: description || null,
        type,
        boardId: active.boardId,
        columnId: active.columnId,
        swimlaneId: active.swimlaneId,
        sprintId: sprint ? Number(sprint) : null,
        epicId: type === CardType.Epic ? null : epic ? Number(epic) : null,
        color: color || null,
        priority: priority === "" ? null : Number(priority),
        sortOrder: active.sortOrder,
        storyPoints: storyPoints === "" ? null : Number(storyPoints),
        assignedUserId: assignee || null,
        createdByName: creator || null,
      },
    }).unwrap();
    onClose();
  };

  const remove = async () => {
    await deleteCard(active.id).unwrap();
    onClose();
  };

  const postComment = async () => {
    if (!newComment.trim()) return;
    await addComment({ cardId: active.id, body: newComment.trim() }).unwrap();
    setNewComment("");
  };

  // One dropdown option per relation direction: forward reads source→target, and the reverse
  // label (when different) creates the link with source/target swapped.
  const relationOptions = linkTypes.flatMap((lt) => {
    const options = [{ key: `${lt.id}:out`, label: lt.forwardLabel }];
    if (lt.reverseLabel && lt.reverseLabel !== lt.forwardLabel) {
      options.push({ key: `${lt.id}:in`, label: lt.reverseLabel });
    }
    return options;
  });
  const effectiveRelation = relation || relationOptions[0]?.key || "";

  const createLink = async () => {
    if (!linkTarget || !effectiveRelation) return;
    setLinkError(null);
    const [typeIdRaw, direction] = effectiveRelation.split(":");
    const other = Number(linkTarget);
    const incoming = direction === "in";
    try {
      await addLink({
        sourceCardId: incoming ? other : active.id,
        targetCardId: incoming ? active.id : other,
        linkTypeId: Number(typeIdRaw),
      }).unwrap();
      setLinkTarget("");
    } catch (e) {
      setLinkError(e instanceof Error ? e.message : "Could not create the link.");
    }
  };

  /** Relation label + the "other" endpoint of a link, from this card's perspective. */
  const linkParts = (l: CardLinkDto) => {
    const isSource = l.sourceCardId === active.id;
    const other = isSource
      ? { id: l.targetCardId, ref: l.targetRef, title: l.targetTitle }
      : { id: l.sourceCardId, ref: l.sourceRef, title: l.sourceTitle };
    const lt = linkTypes.find((t) => t.id === l.linkTypeId);
    const relationLabel = lt ? (isSource ? lt.forwardLabel : lt.reverseLabel) : "Linked to";
    return { relationLabel, other };
  };

  const openLinked = (otherId: number) => {
    const target = projectCards.find((c) => c.id === otherId);
    if (target) guard(() => setOverride(target));
  };

  return (
    <Dialog open onClose={requestClose} fullWidth maxWidth="md">
      <DialogTitle>
        <Stack direction="row" alignItems="center" spacing={1}>
          {override && (
            <IconButton size="small" title="Back" onClick={() => guard(() => setOverride(null))}>
              <ArrowBackIcon />
            </IconButton>
          )}
          <Chip size="small" color={cardTypeColor(type)} label={cardTypeLabel(type)} />
          <Typography variant="h6" sx={{ flexGrow: 1 }}>
            {cardRef(active)}
          </Typography>
          <IconButton onClick={requestClose} size="small">
            <CloseIcon />
          </IconButton>
        </Stack>
      </DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2}>
          {readOnly && <Alert severity="info">Read-only — you are an Observer on this project.</Alert>}
          <TextField label="Title" value={title} onChange={(e) => setTitle(e.target.value)} fullWidth />
          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField
              select
              label="Type"
              value={type}
              onChange={(e) => setType(Number(e.target.value))}
              sx={{ flex: 1 }}
            >
              {[CardType.Task, CardType.Bug, CardType.Story, CardType.Epic, CardType.Feature].map((t) => (
                <MenuItem key={t} value={t}>
                  {cardTypeLabel(t)}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              select
              label="Assignee"
              value={assignee}
              onChange={(e) => setAssignee(e.target.value)}
              sx={{ flex: 1 }}
            >
              <MenuItem value="">Unassigned</MenuItem>
              {members.map((m) => (
                <MenuItem key={m.userId} value={m.userId}>
                  {m.displayName}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              select
              label="Sprint"
              value={sprint}
              onChange={(e) => setSprint(e.target.value)}
              sx={{ flex: 1 }}
            >
              <MenuItem value="">Backlog</MenuItem>
              {sprints.map((s) => (
                <MenuItem key={s.id} value={String(s.id)}>
                  {s.name}
                  {s.isActive ? " (active)" : ""}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              label="Story points"
              type="number"
              value={storyPoints}
              onChange={(e) => setStoryPoints(e.target.value)}
              inputProps={{ min: 0, step: 1 }}
              sx={{ width: { xs: "100%", sm: 130 } }}
            />
          </Stack>

          {type !== CardType.Epic && (
            <TextField
              select
              label="Epic"
              value={epic}
              onChange={(e) => setEpic(e.target.value)}
              helperText={epics.length === 0 ? "No epics in this project yet." : undefined}
            >
              <MenuItem value="">None</MenuItem>
              {epics.map((e2) => (
                <MenuItem key={e2.id} value={String(e2.id)}>
                  <Stack direction="row" spacing={1} alignItems="center" sx={{ minWidth: 0 }}>
                    <Chip
                      size="small"
                      color={e2.color ? undefined : "primary"}
                      label={cardRef(e2)}
                      sx={e2.color ? { bgcolor: e2.color, color: "#fff" } : undefined}
                    />
                    <Typography variant="body2" noWrap>
                      {e2.title}
                    </Typography>
                  </Stack>
                </MenuItem>
              ))}
            </TextField>
          )}

          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField
              select
              label="Priority"
              value={priority}
              onChange={(e) => setPriority(e.target.value)}
              sx={{ flex: 1 }}
            >
              <MenuItem value="">None</MenuItem>
              {PRIORITIES.map((p) => (
                <MenuItem key={p.value} value={String(p.value)}>
                  <Stack direction="row" spacing={1} alignItems="center">
                    <PriorityIcon value={p.value} />
                    <span>{p.label}</span>
                  </Stack>
                </MenuItem>
              ))}
            </TextField>
            <TextField
              select
              label="Created by"
              value={creator}
              onChange={(e) => setCreator(e.target.value)}
              sx={{ flex: 1 }}
              helperText={`Created ${new Date(active.createdAt).toLocaleDateString()}`}
            >
              {/* Keep the current value selectable even if the creator is no longer a member. */}
              {creator && !members.some((m) => m.displayName === creator) && (
                <MenuItem value={creator}>{creator}</MenuItem>
              )}
              {members.map((m) => (
                <MenuItem key={m.userId} value={m.displayName}>
                  {m.displayName}
                </MenuItem>
              ))}
            </TextField>
          </Stack>

          {type === CardType.Epic && (
            <Box>
              <Typography variant="caption" color="text.secondary" display="block" mb={0.5}>
                Epic color
              </Typography>
              <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
                {EPIC_COLORS.map((c) => (
                  <Box
                    key={c}
                    onClick={() => setColor(color === c ? "" : c)}
                    sx={{
                      width: 28,
                      height: 28,
                      borderRadius: "50%",
                      bgcolor: c,
                      cursor: "pointer",
                      border: color === c ? "3px solid #212121" : "3px solid transparent",
                    }}
                  />
                ))}
                <Button size="small" disabled={!color} onClick={() => setColor("")}>
                  Clear
                </Button>
              </Stack>
            </Box>
          )}

          <TextField
            label="Description"
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            multiline
            minRows={4}
            placeholder="Add a detailed description, acceptance criteria, links…"
          />

          <Divider />
          <Typography variant="subtitle1">Linked work</Typography>
          {links.length === 0 ? (
            <Typography variant="body2" color="text.secondary">
              No linked items.
            </Typography>
          ) : (
            <Stack spacing={0.75}>
              {links.map((l) => {
                const { relationLabel, other } = linkParts(l);
                const otherCard = projectCards.find((c) => c.id === other.id);
                return (
                  <Stack key={l.id} direction="row" alignItems="center" spacing={1}>
                    <Typography variant="body2" color="text.secondary" sx={{ minWidth: 140, flexShrink: 0 }}>
                      {relationLabel}
                    </Typography>
                    {otherCard && (
                      <Chip size="small" color={cardTypeColor(otherCard.type)} label={cardTypeLabel(otherCard.type)} />
                    )}
                    <MuiLink
                      component="button"
                      type="button"
                      variant="body2"
                      underline="hover"
                      onClick={() => openLinked(other.id)}
                      sx={{ textAlign: "left", flexGrow: 1, overflowWrap: "anywhere" }}
                    >
                      {other.ref} · {other.title}
                    </MuiLink>
                    <IconButton size="small" title="Remove link" onClick={() => void deleteLink(l.id)} disabled={readOnly}>
                      <LinkOffIcon fontSize="inherit" />
                    </IconButton>
                  </Stack>
                );
              })}
            </Stack>
          )}
          {linkError && (
            <Typography variant="caption" color="error">
              {linkError}
            </Typography>
          )}
          <Stack direction={{ xs: "column", sm: "row" }} spacing={1}>
            <TextField
              select
              size="small"
              value={effectiveRelation}
              onChange={(e) => setRelation(e.target.value)}
              sx={{ minWidth: 200 }}
            >
              {relationOptions.map((o) => (
                <MenuItem key={o.key} value={o.key}>
                  {o.label}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              select
              size="small"
              value={linkTarget}
              onChange={(e) => setLinkTarget(e.target.value)}
              sx={{ flex: 1 }}
              SelectProps={{ displayEmpty: true }}
            >
              <MenuItem value="">Select an item…</MenuItem>
              {linkableCards.map((c) => (
                <MenuItem key={c.id} value={String(c.id)}>
                  <Stack direction="row" spacing={1} alignItems="center" sx={{ minWidth: 0 }}>
                    <Chip size="small" color={cardTypeColor(c.type)} label={cardTypeLabel(c.type)} />
                    <Typography variant="body2" noWrap>
                      {cardRef(c)} · {c.title}
                    </Typography>
                  </Stack>
                </MenuItem>
              ))}
            </TextField>
            <Button size="small" variant="outlined" disabled={!linkTarget || readOnly} onClick={createLink}>
              Link
            </Button>
          </Stack>

          <Divider />
          <Typography variant="subtitle1">Comments</Typography>
          {comments.length === 0 ? (
            <Typography variant="body2" color="text.secondary">
              No comments yet.
            </Typography>
          ) : (
            <Stack spacing={1}>
              {comments.map((c) => (
                <Box key={c.id} sx={{ borderLeft: 3, borderColor: "primary.main", pl: 1 }}>
                  <Typography variant="caption" color="text.secondary">
                    <b>{c.authorName}</b> · {new Date(c.createdAt).toLocaleString()}
                  </Typography>
                  <Typography variant="body2">{c.body}</Typography>
                </Box>
              ))}
            </Stack>
          )}
          <Stack direction="row" spacing={1}>
            <TextField
              size="small"
              fullWidth
              placeholder="Write a comment…"
              value={newComment}
              onChange={(e) => setNewComment(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === "Enter" && !e.shiftKey) {
                  e.preventDefault();
                  void postComment();
                }
              }}
            />
            <Button onClick={postComment} disabled={!newComment.trim() || readOnly}>
              Comment
            </Button>
          </Stack>
        </Stack>
      </DialogContent>
      <DialogActions sx={{ justifyContent: "space-between" }}>
        <Button color="error" startIcon={<DeleteOutlineIcon />} onClick={remove} disabled={readOnly}>
          Delete
        </Button>
        <Box>
          <Button onClick={requestClose}>Cancel</Button>
          <Button variant="contained" onClick={save} disabled={saving || readOnly}>
            Save
          </Button>
        </Box>
      </DialogActions>

      {/* Discard-unsaved-changes confirmation */}
      <Dialog open={pendingNav != null} onClose={() => setPendingNav(null)} maxWidth="xs" fullWidth>
        <DialogTitle>Discard unsaved changes?</DialogTitle>
        <DialogContent>
          <Typography variant="body2" color="text.secondary">
            You have unsaved edits on {cardRef(active)}. They'll be lost if you continue.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setPendingNav(null)}>Keep editing</Button>
          <Button
            color="error"
            variant="contained"
            onClick={() => {
              const go = pendingNav;
              setPendingNav(null);
              go?.();
            }}
          >
            Discard
          </Button>
        </DialogActions>
      </Dialog>
    </Dialog>
  );
}
