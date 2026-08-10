import { useEffect, useState, type ReactNode } from "react";
import { useNavigate } from "react-router-dom";
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Checkbox,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  FormControlLabel,
  IconButton,
  LinearProgress,
  Link as MuiLink,
  MenuItem,
  Paper,
  Popover,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from "@mui/material";
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import CloseIcon from "@mui/icons-material/Close";
import EditIcon from "@mui/icons-material/Edit";
import OpenInFullIcon from "@mui/icons-material/OpenInFull";
import CloneCardButton from "./CloneCardButton";
import ConfirmCloseDialog from "./ConfirmCloseDialog";
import CardSubtasks from "./CardSubtasks";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import LinkOffIcon from "@mui/icons-material/LinkOff";
import SendIcon from "@mui/icons-material/Send";
import {
  useAddCardLinkMutation,
  useGetProjectQuery,
  useAddCommentMutation,
  useDeleteCardLinkMutation,
  useDeleteCardMutation,
  useGetCardLinksQuery,
  useGetCommentsQuery,
  useGetLinkTypesQuery,
  useGetWorkflowQuery,
  useGetCardTypesQuery,
  useLazyGetCardQuery,
  useGetCardFieldsQuery,
  useGetProjectCardsQuery,
  useGetMembersQuery,
  useGetSprintsQuery,
  useSearchCardsQuery,
  useUpdateCardMutation,
} from "../store/api";
import { CardType, SprintStatus, type CardDto, type CardLinkDto } from "../types";
import { cardPath, cardRef, cardTypeColor, cardTypeLabel, isBuiltInCardType } from "../labels";
import { projectFeatures } from "../features";
import { canEditProject } from "../permissions";
import { cardActions } from "../plugin-registry";
import { useDebounced } from "../hooks/useDebounced";
import MarkdownView from "./MarkdownView";
import ReferencesPanel from "./ReferencesPanel";
import PriorityIcon, { PRIORITIES } from "./PriorityIcon";
import UserAvatar from "./UserAvatar";
import { formatMinutes, parseDuration } from "../time";

/** Option shape for the searchable card pickers (epic, link target). */
interface CardOption {
  id: number;
  label: string;
}

/** The workflow state that means complete - stamping CompletedAt and driving reports. */
const CLOSED_STATE = "Closed";

const toCardOption = (c: CardDto): CardOption => ({ id: c.id, label: `${cardRef(c)} · ${c.title}` });

interface Props {
  card: CardDto | null;
  onClose: () => void;
  /** Forced read-only (host page context); the dialog ALSO derives read-only from the active
   * card's own project role, which matters when viewing cross-project linked cards. */
  readOnly?: boolean;
  /** Render inline (a bordered panel) instead of a modal - for placing the task view in a
   * column (the poker room) or on the card detail page. The close X is dropped; in-card
   * navigation (linked items) still works. */
  embedded?: boolean;
  /** "compact" (default) shows only the everyday fields plus an "Open full editor" jump;
   * "full" adds time tracking, priority, color, plugin fields, linked work, and references
   * (the /cards/:id page). Hidden fields still round-trip untouched on save. */
  variant?: "compact" | "full";
}

/** Flattens a card's plugin-state JSON into editable string values per plugin key. Complex
 * (object/array) hook data is skipped - only scalar field values are editor-managed. */
function parsePluginState(json?: string | null): Record<string, Record<string, string>> {
  if (!json) return {};
  try {
    const root = JSON.parse(json) as Record<string, unknown>;
    const out: Record<string, Record<string, string>> = {};
    for (const [provider, section] of Object.entries(root)) {
      if (section && typeof section === "object" && !Array.isArray(section)) {
        out[provider] = {};
        for (const [key, value] of Object.entries(section as Record<string, unknown>)) {
          if (typeof value === "string" || typeof value === "number" || typeof value === "boolean") {
            out[provider][key] = String(value);
          }
        }
      }
    }
    return out;
  } catch {
    return {};
  }
}

// Curated epic swatches, ordered around the hue wheel. All mid-tone so the white epic-chip
// text stays legible; a custom picker below covers anything not here.
const EPIC_COLORS = [
  "#C62828", // red
  "#AD1457", // pink
  "#6A1B9A", // purple
  "#7E57C2", // deep purple
  "#3949AB", // indigo
  "#1B6EC2", // blue
  "#0277BD", // light blue
  "#00838F", // cyan
  "#00695C", // teal
  "#2E7D32", // green
  "#558B2F", // light green
  "#9E9D24", // lime
  "#F9A825", // amber
  "#EF6C00", // orange
  "#D84315", // deep orange
  "#6D4C41", // brown
  "#546E7A", // blue grey
  "#757575", // grey
];

/** Types that carry their OWN color; everything else is colored by its type, so offering a
 * picker there would just break that consistency. */
const COLORABLE_TYPES: CardType[] = [CardType.Epic, CardType.ProgramEpic, CardType.Milestone];
export const isColorable = (t: CardType) => COLORABLE_TYPES.includes(t);

/** Container types whose CHANGE would strand the children hanging off them (an epic's tasks,
 * a Program Epic's epics), so their type is fixed once created - only the color is editable.
 * This also keeps ProgramEpic (which isn't in the type list) out of the select entirely. */
const TYPE_LOCKED_TYPES: CardType[] = [CardType.Epic, CardType.ProgramEpic];
const isTypeLocked = (t: CardType) => TYPE_LOCKED_TYPES.includes(t);

/** Type + color pop-out anchored to the title chip - set both without the full editor.
 * Containers (epics/Program Epics) show their type read-only; color is offered for the
 * types that carry one. */
function TypeColorPopover({
  anchorEl,
  onClose,
  type,
  onType,
  typeOptions,
  typeName,
  typeLocked,
  color,
  onColor,
}: {
  anchorEl: HTMLElement | null;
  onClose: () => void;
  type: CardType;
  onType: (t: CardType) => void;
  /** Pickable types for this project (built-ins + inherited customs). */
  typeOptions: { value: number; label: string }[];
  /** The current type's display name (for the locked-container view). */
  typeName: string;
  typeLocked: boolean;
  color: string;
  onColor: (c: string) => void;
}) {
  const isCustom = !!color && !EPIC_COLORS.includes(color);
  const colorable = isColorable(type);
  return (
    <Popover
      open={Boolean(anchorEl)}
      anchorEl={anchorEl}
      onClose={onClose}
      anchorOrigin={{ vertical: "bottom", horizontal: "left" }}
    >
      <Box sx={{ p: 1.5, width: 252 }}>
        {typeLocked ? (
          // A container's type is fixed: switching it would strand everything parented to it.
          <Box sx={{ mb: 1.5 }}>
            <Typography
              variant="caption"
              sx={{
                color: "text.secondary",
                display: "block"
              }}>
              Type
            </Typography>
            <Typography variant="body2">{typeName}</Typography>
            <Typography variant="caption" sx={{
              color: "text.secondary"
            }}>
              A {typeName.toLowerCase()} groups other items, so its type can't be changed.
            </Typography>
          </Box>
        ) : (
          <TextField
            select
            fullWidth
            size="small"
            label="Type"
            value={type}
            onChange={(e) => onType(Number(e.target.value))}
            sx={{ mb: 1.5 }}
          >
            {typeOptions.map((t) => (
              <MenuItem key={t.value} value={t.value}>
                {t.label}
              </MenuItem>
            ))}
          </TextField>
        )}
        {/* Only epics and milestones carry their own color - every other type is colored by
            its type, and a picker there would break that consistency. */}
        {colorable && (
          <>
            <Typography
              variant="caption"
              sx={{
                color: "text.secondary",
                display: "block",
                mb: 0.5
              }}>
              Color
            </Typography>
            <Stack
              direction="row"
              spacing={1}
              useFlexGap
              sx={{
                alignItems: "center",
                flexWrap: "wrap"
              }}>
              {EPIC_COLORS.map((c) => (
                <Box
                  key={c}
                  onClick={() => onColor(color === c ? "" : c)}
                  sx={{
                    width: 26,
                    height: 26,
                    borderRadius: "50%",
                    bgcolor: c,
                    cursor: "pointer",
                    border: color === c ? "3px solid #212121" : "3px solid transparent",
                  }}
                />
              ))}
              {/* Custom color via the native picker; shows the chosen hex when off-palette. */}
              <Tooltip title="Custom color">
                <Box
                  component="label"
                  sx={{
                    position: "relative",
                    width: 26,
                    height: 26,
                    borderRadius: "50%",
                    cursor: "pointer",
                    display: "block",
                    background: isCustom
                      ? color
                      : "conic-gradient(#f44336,#ff9800,#ffeb3b,#4caf50,#00bcd4,#3f51b5,#9c27b0,#f44336)",
                    border: isCustom ? "3px solid #212121" : "3px solid transparent",
                  }}
                >
                  <input
                    type="color"
                    aria-label="Custom color"
                    value={color || "#7E57C2"}
                    onChange={(e) => onColor(e.target.value)}
                    style={{ position: "absolute", inset: 0, width: "100%", height: "100%", opacity: 0, cursor: "pointer", border: 0, padding: 0 }}
                  />
                </Box>
              </Tooltip>
            </Stack>
            <Divider sx={{ my: 1 }} />
            <Button size="small" fullWidth disabled={!color} onClick={() => onColor("")}>
              Clear color
            </Button>
          </>
        )}
      </Box>
    </Popover>
  );
}

/** Modal by default; an inline bordered panel when embedded. */
function Shell({ embedded, onClose, children }: { embedded: boolean; onClose: () => void; children: ReactNode }) {
  return embedded ? (
    <Paper
      variant="outlined"
      sx={{ display: "flex", flexDirection: "column", minHeight: 0, maxHeight: { md: "calc(100vh - 190px)" } }}
    >
      {children}
    </Paper>
  ) : (
    <Dialog open onClose={onClose} fullWidth maxWidth="md">
      {children}
    </Dialog>
  );
}

export default function CardEditorDialog({ card, onClose, readOnly: readOnlyProp = false, embedded = false, variant = "compact" }: Props) {
  const full = variant === "full";
  const navigate = useNavigate();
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
  // Links, link types, and plugin fields only render in the full editor.
  const { data: links = [] } = useGetCardLinksQuery(active?.id ?? 0, { skip: !active || !full });
  const { data: linkTypes = [] } = useGetLinkTypesQuery(undefined, { skip: !active || !full });
  const { data: cardProject } = useGetProjectQuery(active?.projectId ?? 0, { skip: !active });
  const features = projectFeatures(cardProject);

  // Members/sprints belong to the ACTIVE card's project (which changes when opening a
  // cross-project linked card), so the dialog fetches its own instead of taking props.
  const { data: members = [] } = useGetMembersQuery(active?.projectId ?? 0, { skip: !active });
  const { data: allSprints = [] } = useGetSprintsQuery(active?.projectId ?? 0, { skip: !active });
  const sprints = allSprints.filter((s) => s.status !== SprintStatus.Completed);
  // Plugin-contributed fields for this project, rendered generically below.
  const { data: cardFields = [] } = useGetCardFieldsQuery(active?.projectId ?? 0, { skip: !active || !full });
  // A project under a program: its epics must be parented to one of the parent program's
  // Program Epics (cardProject fetched above carries the parent link).
  const programParentId = cardProject?.parentProjectId ?? 0;
  const { data: parentProgramCards = [] } = useGetProjectCardsQuery(programParentId, { skip: !programParentId });
  const programEpicOptions = parentProgramCards.filter((c) => c.type === CardType.ProgramEpic);

  // The effective type list for this project (built-ins + inherited customs). ProgramEpic and
  // Subtask are created contextually, never picked here, so they're kept out of the picker.
  const { data: cardTypes = [] } = useGetCardTypesQuery(active?.projectId ?? 0, { skip: !active });
  const pickableBuiltins = [CardType.Task, CardType.Bug, CardType.Story, CardType.Epic, CardType.Feature, CardType.Milestone];
  const typeOptions = cardTypes
    .filter((t) => !t.isBuiltIn || pickableBuiltins.includes(t.type))
    .map((t) => ({ value: t.type, label: t.name }));

  // Read-only when the host says so OR the caller can't edit the active card's project.
  const readOnly = readOnlyProp || (cardProject != null && !canEditProject(cardProject));
  const [fetchCard] = useLazyGetCardQuery();

  const [title, setTitle] = useState("");
  const [description, setDescription] = useState("");
  const [descMode, setDescMode] = useState<"write" | "preview">("write");
  const [type, setType] = useState<CardType>(CardType.Task);
  const [state, setState] = useState("New");
  /** Which confirmation is pending, if any (see save). */
  const [confirming, setConfirming] = useState<"close" | "reopen" | null>(null);
  const [assignee, setAssignee] = useState("");
  const [sprint, setSprint] = useState("");
  const [epicSel, setEpicSel] = useState<CardOption | null>(null);
  const [epicSearch, setEpicSearch] = useState("");
  const [storyPoints, setStoryPoints] = useState("");
  const [programEpicId, setProgramEpicId] = useState("");
  const [tags, setTags] = useState<string[]>([]);
  const [allocated, setAllocated] = useState(""); // human duration, e.g. "2h 30m"
  const [spent, setSpent] = useState("");
  const [pluginFieldValues, setPluginFieldValues] = useState<Record<string, Record<string, string>>>({});
  const [startDate, setStartDate] = useState(""); // yyyy-MM-dd
  const [dueDate, setDueDate] = useState("");
  const [color, setColor] = useState("");
  // The type + color pop-out anchored to the title chip.
  const [chipAnchor, setChipAnchor] = useState<HTMLElement | null>(null);
  const currentType = cardTypes.find((t) => t.type === type);
  const typeName = currentType?.name ?? cardTypeLabel(type);
  // A container type (a built-in epic or a custom Container) can't be switched - doing so would
  // strand everything parented to it.
  const typeLocked = isTypeLocked(type) || currentType?.kind === "Container";
  // Only schedulable types can be put in a sprint (enforced server-side too), so the sprint field
  // is hidden for epics/program-epics/milestones and non-schedulable custom types. Falls back to
  // the saved card's flag while the type list loads, to avoid a flash.
  const typeSchedulable = currentType?.schedulable ?? active?.schedulable ?? true;
  const [priority, setPriority] = useState("");
  const [creator, setCreator] = useState("");
  const [newComment, setNewComment] = useState("");
  const [commentMode, setCommentMode] = useState<"write" | "preview">("write");
  const [relation, setRelation] = useState(""); // "{linkTypeId}:out" | "{linkTypeId}:in"
  const [linkSel, setLinkSel] = useState<CardOption | null>(null);
  const [linkSearch, setLinkSearch] = useState("");
  const [linkAllProjects, setLinkAllProjects] = useState(false);
  const [linkError, setLinkError] = useState<string | null>(null);

  // Unsaved-changes guard: a navigation (linked card, back, close) that would lose edits is
  // parked here until the user confirms discarding.
  const [pendingNav, setPendingNav] = useState<(() => void) | null>(null);

  // Deleting a task always asks first.
  const [confirmingDelete, setConfirmingDelete] = useState(false);


  useEffect(() => {
    if (active) {
      setTitle(active.title);
      setDescription(active.description ?? "");
      // Descriptions with content open rendered (like requirement docs); empty ones open
      // ready to write.
      setDescMode((active.description ?? "").trim() && !readOnly ? "preview" : readOnly ? "preview" : "write");
      setType(active.type);
      setState(active.state);
      setAssignee(active.assignedUserId ?? "");
      setSprint(active.sprintId != null ? String(active.sprintId) : "");
      setEpicSel(active.epicId != null ? { id: active.epicId, label: active.epicTitle ?? `#${active.epicId}` } : null);
      setEpicSearch("");
      setStoryPoints(active.storyPoints != null ? String(active.storyPoints) : "");
      setProgramEpicId(active.programEpicId != null ? String(active.programEpicId) : "");
      setTags(active.tags ?? []);
      setAllocated(formatMinutes(active.allocatedMinutes));
      setSpent(formatMinutes(active.spentMinutes));
      setPluginFieldValues(parsePluginState(active.pluginState));
      setStartDate(active.startDate ? active.startDate.slice(0, 10) : "");
      setDueDate(active.dueDate ? active.dueDate.slice(0, 10) : "");
      setColor(active.color ?? "");
      setPriority(active.priority != null ? String(active.priority) : "");
      setCreator(active.createdByName ?? "");
      setNewComment("");
      setRelation("");
      setConfirmingDelete(false);
      setLinkSel(null);
      setLinkSearch("");
      setLinkError(null);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [active?.id]);

  // The state dropdown offers the workflow for this card's (possibly re-selected) type.
  const { data: workflow = [] } = useGetWorkflowQuery(
    { projectId: card?.projectId ?? 0, cardType: type },
    { skip: !card },
  );

  // Server-side typeahead for the epic and link pickers - filtered and capped on the API,
  // never the whole card table. When the input still shows the selected label, search with
  // "" so reopening the dropdown lists the first matches instead of an over-specific query.
  const epicTerm = useDebounced(epicSel && epicSearch === epicSel.label ? "" : epicSearch);
  const { data: epicResults = [], isFetching: epicSearching } = useSearchCardsQuery(
    { projectId: active?.projectId ?? 0, search: epicTerm, type: CardType.Epic },
    { skip: !active || type === CardType.Epic || !features.epics },
  );
  const linkTerm = useDebounced(linkSel && linkSearch === linkSel.label ? "" : linkSearch);
  // Dependencies may cross projects: "all projects" searches every project the caller can
  // access (the server enforces visibility); refs like "AGP-42" disambiguate the results.
  const { data: linkResults = [], isFetching: linkSearching } = useSearchCardsQuery(
    { projectId: linkAllProjects ? undefined : active?.projectId ?? 0, search: linkTerm },
    { skip: !active },
  );

  if (!card || !active) return null;

  // Epics in a project under a program MAY carry a Program Epic parent; when set, the
  // epic's dates are constrained to the parent's range (enforced server-side).
  const showProgramEpic = type === CardType.Epic && programParentId > 0;

  // Comments and links save immediately, so only the form fields count as unsaved edits.
  const dirty =
    title !== active.title ||
    description !== (active.description ?? "") ||
    type !== active.type ||
    state !== active.state ||
    assignee !== (active.assignedUserId ?? "") ||
    sprint !== (active.sprintId != null ? String(active.sprintId) : "") ||
    (type !== CardType.Epic && (epicSel?.id ?? null) !== (active.epicId ?? null)) ||
    storyPoints !== (active.storyPoints != null ? String(active.storyPoints) : "") ||
    programEpicId !== (active.programEpicId != null ? String(active.programEpicId) : "") ||
    JSON.stringify(tags) !== JSON.stringify(active.tags ?? []) ||
    (parseDuration(allocated) ?? null) !== (active.allocatedMinutes ?? null) ||
    (parseDuration(spent) ?? null) !== (active.spentMinutes ?? null) ||
    JSON.stringify(pluginFieldValues) !== JSON.stringify(parsePluginState(active.pluginState)) ||
    startDate !== (active.startDate ? active.startDate.slice(0, 10) : "") ||
    dueDate !== (active.dueDate ? active.dueDate.slice(0, 10) : "") ||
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

  // Epics only (also guard client-side: the picker must never offer a non-epic parent).
  const epicOptions = epicResults.filter((c) => c.id !== active.id && c.type === CardType.Epic).map(toCardOption);
  const linkOptions = linkResults
    .filter((c) => c.id !== active.id && !links.some((l) => l.sourceCardId === c.id || l.targetCardId === c.id))
    .map(toCardOption);

  /**
   * Closing from here is the "without using the board" path (Specs/ArchivePage.md): one click in a
   * select, next to eight other fields, that stamps CompletedAt and moves burndown, velocity and
   * epic roll-up. Confirmed on SAVE rather than on the dropdown, because until then nothing has
   * happened - the dropdown is local editing.
   */
  const closing = state === CLOSED_STATE && active.state !== CLOSED_STATE;
  /** Reopening discards CompletedAt, so the original completion date is lost. Warned about
   * regardless of the project setting: that is data loss, not a speed bump. */
  const reopening = active.state === CLOSED_STATE && state !== CLOSED_STATE && active.completedAt != null;

  const save = async () => {
    if (closing && cardProject?.effectiveConfirmDirectClose) {
      setConfirming("close");
      return;
    }
    if (reopening) {
      setConfirming("reopen");
      return;
    }
    await commitSave();
  };

  const commitSave = async () => {
    setConfirming(null);
    await updateCard({
      id: active.id,
      body: {
        title: title.trim() || active.title,
        description: description || null,
        type,
        state,
        boardId: active.boardId,
        columnId: active.columnId,
        swimlaneId: active.swimlaneId,
        sprintId: sprint ? Number(sprint) : null,
        epicId: type === CardType.Epic ? null : epicSel?.id ?? null,
        // Only epics/milestones keep a color; converting to another type drops it so the
        // card falls back to its type color.
        color: (isColorable(type) && color) || null,
        priority: priority === "" ? null : Number(priority),
        sortOrder: active.sortOrder,
        storyPoints: storyPoints === "" ? null : Number(storyPoints),
        programEpicId: showProgramEpic && programEpicId ? Number(programEpicId) : null,
        tags,
        // An unparseable duration falls back to the stored value rather than clearing it.
        allocatedMinutes: parseDuration(allocated) === undefined ? active.allocatedMinutes ?? null : parseDuration(allocated),
        spentMinutes: parseDuration(spent) === undefined ? active.spentMinutes ?? null : parseDuration(spent),
        pluginFields:
          cardFields.length === 0
            ? undefined
            : Object.fromEntries(
                cardFields.map((c) => [
                  c.provider,
                  Object.fromEntries(c.fields.map((f) => [f.key, pluginFieldValues[c.provider]?.[f.key] || null])),
                ]),
              ),
        startDate: startDate ? `${startDate}T00:00:00Z` : null,
        dueDate: dueDate ? `${dueDate}T00:00:00Z` : null,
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
    setCommentMode("write");
  };

  // One dropdown option per relation direction: forward reads source->target, and the reverse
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
    if (!linkSel || !effectiveRelation) return;
    setLinkError(null);
    const [typeIdRaw, direction] = effectiveRelation.split(":");
    const other = linkSel.id;
    const incoming = direction === "in";
    try {
      await addLink({
        sourceCardId: incoming ? other : active.id,
        targetCardId: incoming ? active.id : other,
        linkTypeId: Number(typeIdRaw),
      }).unwrap();
      setLinkSel(null);
      setLinkSearch("");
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
    void fetchCard(otherId)
      .unwrap()
      .then((target) => guard(() => setOverride(target)))
      .catch(() => setLinkError("Couldn't open the linked item."));
  };

  return (
    <Shell embedded={embedded} onClose={requestClose}>
      <DialogTitle>
        <Stack direction="row" spacing={1} sx={{
          alignItems: "center"
        }}>
          {override && (
            <IconButton size="small" title="Back" onClick={() => guard(() => setOverride(null))}>
              <ArrowBackIcon />
            </IconButton>
          )}
          {/* The type chip doubles as the entry to the type + color pop-out. Only epics and
              milestones carry their own tint; everything else shows its type color. */}
          <Chip
            size="small"
            label={typeName}
            color={isBuiltInCardType(type) && !(isColorable(type) && color) ? cardTypeColor(type) : undefined}
            sx={
              isColorable(type) && color
                ? { bgcolor: color, color: "#fff" }
                : !isBuiltInCardType(type)
                  ? { bgcolor: currentType?.color ?? "#757575", color: "#fff" }
                  : undefined
            }
          />
          {!readOnly && (
            <Tooltip title="Change type & color">
              <IconButton size="small" aria-label="Change type and color" onClick={(e) => setChipAnchor(e.currentTarget)}>
                <EditIcon fontSize="small" />
              </IconButton>
            </Tooltip>
          )}
          <TypeColorPopover
            anchorEl={chipAnchor}
            onClose={() => setChipAnchor(null)}
            type={type}
            onType={setType}
            typeOptions={typeOptions}
            typeName={typeName}
            typeLocked={typeLocked}
            color={color}
            onColor={setColor}
          />
          <Typography variant="h6" sx={{ flexGrow: 1 }}>
            {cardRef(active)}
          </Typography>
          {!embedded && !full && (
            <Tooltip title="Open full editor">
              <IconButton
                size="small"
                aria-label="Open full editor"
                onClick={() => guard(() => { onClose(); navigate(cardPath(active)); })}
              >
                <OpenInFullIcon fontSize="small" />
              </IconButton>
            </Tooltip>
          )}
          {!embedded && (
            <IconButton onClick={requestClose} size="small">
              <CloseIcon />
            </IconButton>
          )}
        </Stack>
      </DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2}>
          {readOnly && !embedded && <Alert severity="info">Read-only — only project members can make changes here.</Alert>}
          <TextField label="Title" value={title} onChange={(e) => setTitle(e.target.value)} fullWidth />
          {/* Type moved to the title-chip pop-out; this row is State / Assignee / Sprint. */}
          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField
              select
              label="State"
              value={state}
              onChange={(e) => setState(e.target.value)}
              helperText={state === "Closed" ? "Closed = complete" : undefined}
              sx={{ flex: 1 }}
            >
              {/* Current value stays selectable even if it left the workflow (orphan state). */}
              {!workflow.some((s) => s.name === state) && <MenuItem value={state}>{state} (retired)</MenuItem>}
              {workflow.map((s) => (
                <MenuItem key={s.id} value={s.name}>
                  {s.name}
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
                  <Stack direction="row" spacing={1} sx={{
                    alignItems: "center"
                  }}>
                    <UserAvatar name={m.displayName} imageUrl={m.profileImageUrl} size={22} tooltip={false} />
                    <span>{m.displayName}</span>
                  </Stack>
                </MenuItem>
              ))}
            </TextField>
            {/* A "board" on a non-sprint project is just a dateless sprint, so this is the same
                field relabeled. Only schedulable types belong in a sprint - epics/milestones and
                non-schedulable custom types plan their children instead. */}
            {typeSchedulable && (
              <TextField
                select
                label={features.sprints ? "Sprint" : "Board"}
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
            )}
            {features.storyPoints && type !== CardType.Milestone && (
              <TextField
                label="Story points"
                type="number"
                value={storyPoints}
                onChange={(e) => setStoryPoints(e.target.value)}
                slotProps={{ htmlInput: { min: 0, step: 1 } }}
                sx={{ width: { xs: "100%", sm: 130 } }}
              />
            )}
          </Stack>

          {/* A milestone is a single point in time - one date, mirrored onto both bounds. */}
          {type === CardType.Milestone ? (
            <TextField
              label="Date"
              type="date"
              slotProps={{ inputLabel: { shrink: true } }}
              value={dueDate || startDate}
              onChange={(e) => {
                setStartDate(e.target.value);
                setDueDate(e.target.value);
              }}
              sx={{ maxWidth: { sm: 240 } }}
            />
          ) : (
            <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
              <TextField
                label="Start date"
                type="date"
                slotProps={{ inputLabel: { shrink: true } }}
                value={startDate}
                onChange={(e) => setStartDate(e.target.value)}
                sx={{ flex: 1 }}
              />
              <TextField
                label="Due date"
                type="date"
                slotProps={{ inputLabel: { shrink: true } }}
                value={dueDate}
                onChange={(e) => setDueDate(e.target.value)}
                sx={{ flex: 1 }}
                helperText={
                  startDate && dueDate && dueDate < startDate ? "Due date is before the start date." : undefined
                }
                error={Boolean(startDate && dueDate && dueDate < startDate)}
              />
            </Stack>
          )}

          {/* Optional time tracking: allocation vs. time spent, with a budget bar. */}
          {full && (
          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField
              label="Time allocated"
              value={allocated}
              onChange={(e) => setAllocated(e.target.value)}
              placeholder="e.g. 2h 30m"
              error={parseDuration(allocated) === undefined}
              helperText={parseDuration(allocated) === undefined ? "Use hours/minutes, e.g. 2h 30m" : undefined}
              sx={{ flex: 1 }}
            />
            <TextField
              label="Time spent"
              value={spent}
              onChange={(e) => setSpent(e.target.value)}
              placeholder="e.g. 45m"
              error={parseDuration(spent) === undefined}
              helperText={parseDuration(spent) === undefined ? "Use hours/minutes, e.g. 45m" : undefined}
              sx={{ flex: 1 }}
            />
          </Stack>
          )}
          {full && (() => {
            const alloc = parseDuration(allocated);
            const used = parseDuration(spent);
            if (alloc == null || alloc <= 0) return null;
            const pct = Math.round(((used ?? 0) / alloc) * 100);
            const over = (used ?? 0) > alloc;
            return (
              <Box>
                <Stack direction="row" spacing={1} sx={{
                  alignItems: "center"
                }}>
                  <LinearProgress
                    variant="determinate"
                    value={Math.min(pct, 100)}
                    color={over ? "error" : "primary"}
                    sx={{ flexGrow: 1, height: 8, borderRadius: 4 }}
                  />
                  <Typography variant="caption" color={over ? "error" : "text.secondary"} sx={{ whiteSpace: "nowrap" }}>
                    {formatMinutes(used ?? 0)} / {formatMinutes(alloc)} ({pct}%)
                  </Typography>
                </Stack>
                {over && (
                  <Typography variant="caption" color="error">
                    Over allocation by {formatMinutes((used ?? 0) - alloc)}.
                  </Typography>
                )}
              </Box>
            );
          })()}

          {/* Hidden when the project has epics off (programs always do - a program milestone
              has no epics to link to). */}
          {features.epics && type !== CardType.Epic && (
            <Autocomplete
              options={epicOptions}
              value={epicSel}
              onChange={(_, v) => setEpicSel(v)}
              inputValue={epicSearch}
              onInputChange={(_, v) => setEpicSearch(v)}
              filterOptions={(x) => x} // options are already filtered server-side
              loading={epicSearching}
              isOptionEqualToValue={(o, v) => o.id === v.id}
              renderInput={(params) => <TextField {...params} label="Epic" placeholder="Search epics by title or ref…" />}
            />
          )}

          {/* This project is under a program: its epics may roll up to a Program Epic.
              When one is set, dates are constrained to its range (enforced server-side). */}
          {showProgramEpic && (
            <TextField
              select
              label="Program Epic"
              value={programEpicId}
              onChange={(e) => setProgramEpicId(e.target.value)}
              disabled={readOnly}
              helperText="Optional — when set, this epic rolls up to the program and its dates must fall within the Program Epic's range."
            >
              <MenuItem value="">None</MenuItem>
              {programEpicOptions.map((pe) => (
                <MenuItem key={pe.id} value={String(pe.id)}>
                  {pe.projectKey}-{pe.number} · {pe.title}
                </MenuItem>
              ))}
            </TextField>
          )}

          {/* Explicit generics because options is empty: MUI infers Value from it, which used to
              fall back to the value prop and now infers never. Order is Value, Multiple,
              DisableClearable, FreeSolo. renderTags/getTagProps are now renderValue/getItemProps. */}
          <Autocomplete<string, true, false, true>
            multiple
            freeSolo
            options={[]}
            value={tags}
            onChange={(_, v) => setTags(v as string[])}
            disabled={readOnly}
            renderValue={(value, getItemProps) =>
              value.map((tag, index) => <Chip size="small" label={tag} {...getItemProps({ index })} />)
            }
            renderInput={(params) => (
              <TextField {...params} label="Tags" placeholder={readOnly ? undefined : "Type a tag and press Enter"} />
            )}
          />

          {/* Subtasks: only on a saved container card (a Task). */}
          {active && active.id > 0 && active.canContainChildren && (
            <CardSubtasks parentId={active.id} projectId={active.projectId} canEdit={!readOnly} />
          )}

          {full && (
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
                  <Stack direction="row" spacing={1} sx={{
                    alignItems: "center"
                  }}>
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
                  <Stack direction="row" spacing={1} sx={{
                    alignItems: "center"
                  }}>
                    <UserAvatar name={m.displayName} imageUrl={m.profileImageUrl} size={22} tooltip={false} />
                    <span>{m.displayName}</span>
                  </Stack>
                </MenuItem>
              ))}
            </TextField>
          </Stack>
          )}

          {/* Plugin-contributed fields (ICardFieldContributor), rendered generically and
              stored in the card's plugin state namespaced by contributor. */}
          {cardFields.map((contributor) => (
            <Box key={contributor.provider}>
              <Typography
                variant="subtitle2"
                sx={{
                  color: "text.secondary",
                  mb: 1
                }}>
                {contributor.providerName}
              </Typography>
              <Stack direction={{ xs: "column", sm: "row" }} spacing={2} useFlexGap sx={{
                flexWrap: "wrap"
              }}>
                {contributor.fields.map((f) =>
                  f.type === "select" ? (
                    <TextField
                      key={f.key}
                      select
                      label={f.label}
                      value={pluginFieldValues[contributor.provider]?.[f.key] ?? ""}
                      onChange={(e) =>
                        setPluginFieldValues((prev) => ({
                          ...prev,
                          [contributor.provider]: { ...prev[contributor.provider], [f.key]: e.target.value },
                        }))
                      }
                      sx={{ minWidth: 200, flex: 1 }}
                    >
                      <MenuItem value="">None</MenuItem>
                      {(f.options ?? []).map((o) => (
                        <MenuItem key={o} value={o}>
                          {o}
                        </MenuItem>
                      ))}
                    </TextField>
                  ) : (
                    <TextField
                      key={f.key}
                      type={f.type === "number" ? "number" : f.type === "date" ? "date" : "text"}
                      label={f.label}
                      placeholder={f.placeholder ?? undefined}
                      slotProps={f.type === "date" ? { inputLabel: { shrink: true } } : undefined}
                      value={pluginFieldValues[contributor.provider]?.[f.key] ?? ""}
                      onChange={(e) =>
                        setPluginFieldValues((prev) => ({
                          ...prev,
                          [contributor.provider]: { ...prev[contributor.provider], [f.key]: e.target.value },
                        }))
                      }
                      sx={{ minWidth: 200, flex: 1 }}
                    />
                  ),
                )}
              </Stack>
            </Box>
          ))}

          <Box>
            <Stack
              direction="row"
              sx={{
                justifyContent: "space-between",
                alignItems: "center",
                mb: 0.75
              }}>
              <Typography variant="subtitle2" sx={{
                color: "text.secondary"
              }}>
                Description
              </Typography>
              <ToggleButtonGroup
                size="small"
                exclusive
                value={descMode}
                onChange={(_, v: "write" | "preview" | null) => {
                  if (v) setDescMode(v);
                }}
                aria-label="Description view mode"
              >
                <ToggleButton value="write" disabled={readOnly} sx={{ px: 1.5, py: 0.25, textTransform: "none" }}>
                  Write
                </ToggleButton>
                <ToggleButton value="preview" sx={{ px: 1.5, py: 0.25, textTransform: "none" }}>
                  Preview
                </ToggleButton>
              </ToggleButtonGroup>
            </Stack>
            {descMode === "write" && !readOnly ? (
              <TextField
                fullWidth
                value={description}
                onChange={(e) => setDescription(e.target.value)}
                multiline
                minRows={4}
                placeholder={"Add a detailed description, acceptance criteria, links…\nMarkdown, ```mermaid diagrams, and $LaTeX$ supported."}
              />
            ) : (
              <Paper variant="outlined" sx={{ p: 1.5, minHeight: 96, bgcolor: "action.hover" }}>
                {description.trim() ? (
                  <MarkdownView>{description}</MarkdownView>
                ) : (
                  <Typography variant="body2" sx={{
                    color: "text.secondary"
                  }}>
                    No description yet.
                  </Typography>
                )}
              </Paper>
            )}
          </Box>

          {full && (
          <>
          <Divider />
          <Typography variant="subtitle1">Linked work</Typography>
          {links.length === 0 ? (
            <Typography variant="body2" sx={{
              color: "text.secondary"
            }}>
              No linked items.
            </Typography>
          ) : (
            <Stack spacing={0.75}>
              {links.map((l) => {
                const { relationLabel, other } = linkParts(l);
                return (
                  <Stack key={l.id} direction="row" spacing={1} sx={{
                    alignItems: "center"
                  }}>
                    <Typography
                      variant="body2"
                      sx={{
                        color: "text.secondary",
                        minWidth: 140,
                        flexShrink: 0
                      }}>
                      {relationLabel}
                    </Typography>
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
            <Autocomplete
              size="small"
              sx={{ flex: 1 }}
              options={linkOptions}
              value={linkSel}
              onChange={(_, v) => setLinkSel(v)}
              inputValue={linkSearch}
              onInputChange={(_, v) => setLinkSearch(v)}
              filterOptions={(x) => x} // options are already filtered server-side
              loading={linkSearching}
              isOptionEqualToValue={(o, v) => o.id === v.id}
              renderInput={(params) => <TextField {...params} placeholder="Search items by title or ref…" />}
            />
            <FormControlLabel
              sx={{ whiteSpace: "nowrap", mr: 0 }}
              control={
                <Checkbox
                  size="small"
                  checked={linkAllProjects}
                  onChange={(e) => setLinkAllProjects(e.target.checked)}
                />
              }
              label={<Typography variant="body2">All projects</Typography>}
            />
            <Button size="small" variant="outlined" disabled={!linkSel || readOnly} onClick={createLink}>
              Link
            </Button>
          </Stack>

          <Divider />
          {/* The reference graph: external resources (Gitea, Wiki.js, URLs) and cross-item refs. */}
          <Typography variant="subtitle1">References</Typography>
          <ReferencesPanel subject="cards" subjectId={active.id} projectId={active.projectId} readOnly={readOnly} />
          </>
          )}

          <Divider />
          <Typography variant="subtitle1">Comments</Typography>
          {comments.length === 0 ? (
            <Typography variant="body2" sx={{
              color: "text.secondary"
            }}>
              No comments yet.
            </Typography>
          ) : (
            <Stack spacing={1}>
              {comments.map((c) => (
                <Box key={c.id} sx={{ borderLeft: 3, borderColor: "primary.main", pl: 1 }}>
                  <Typography variant="caption" sx={{
                    color: "text.secondary"
                  }}>
                    <b>{c.authorName}</b> · {new Date(c.createdAt).toLocaleString()}
                  </Typography>
                  {/* Comments render markdown, same as descriptions. */}
                  <MarkdownView>{c.body}</MarkdownView>
                </Box>
              ))}
            </Stack>
          )}
          <Box>
            <Stack
              direction="row"
              sx={{
                justifyContent: "space-between",
                alignItems: "center",
                mb: 0.5
              }}>
              <Typography variant="caption" sx={{
                color: "text.secondary"
              }}>
                Markdown supported · Ctrl+Enter to post
              </Typography>
              <ToggleButtonGroup
                size="small"
                exclusive
                value={commentMode}
                onChange={(_, v: "write" | "preview" | null) => {
                  if (v) setCommentMode(v);
                }}
                aria-label="Comment view mode"
              >
                <ToggleButton value="write" sx={{ px: 1.5, py: 0.25, textTransform: "none" }}>
                  Write
                </ToggleButton>
                <ToggleButton value="preview" disabled={!newComment.trim()} sx={{ px: 1.5, py: 0.25, textTransform: "none" }}>
                  Preview
                </ToggleButton>
              </ToggleButtonGroup>
            </Stack>
            {commentMode === "write" || !newComment.trim() ? (
              <TextField
                size="small"
                fullWidth
                multiline
                minRows={2}
                placeholder="Write a comment… Markdown, ```mermaid diagrams, and $LaTeX$ supported."
                value={newComment}
                onChange={(e) => setNewComment(e.target.value)}
                onKeyDown={(e) => {
                  // Enter adds a newline (markdown needs it); Ctrl/Cmd+Enter posts.
                  if (e.key === "Enter" && (e.ctrlKey || e.metaKey)) {
                    e.preventDefault();
                    void postComment();
                  }
                }}
              />
            ) : (
              <Paper variant="outlined" sx={{ p: 1.5, minHeight: 64, bgcolor: "action.hover" }}>
                <MarkdownView>{newComment}</MarkdownView>
              </Paper>
            )}
            {/* The explicit action sits under the composer (the multiline field needs the
                full width); Ctrl/Cmd+Enter does the same thing. */}
            <Stack
              direction="row"
              sx={{
                justifyContent: "flex-end",
                mt: 1
              }}>
              <Button
                variant="contained"
                size="small"
                startIcon={<SendIcon />}
                onClick={postComment}
                disabled={!newComment.trim() || readOnly}
              >
                Post comment
              </Button>
            </Stack>
          </Box>
        </Stack>
      </DialogContent>
      {(!embedded || full) && (
        <DialogActions sx={{ justifyContent: "space-between" }}>
          <Box>
            <Button color="error" startIcon={<DeleteOutlineIcon />} onClick={() => setConfirmingDelete(true)} disabled={readOnly}>
              Delete
            </Button>
            {full && <CloneCardButton card={active} />}
            {/* Plugin-contributed actions (e.g. gitea's "Create branch"); each decides its own
                visibility from the active card's project. */}
            {full &&
              cardActions.map(({ key, Action }) => (
                <Action key={key} card={active} canEdit={!readOnly} />
              ))}
            {!full && (
              <Button
                startIcon={<OpenInFullIcon />}
                onClick={() => guard(() => { onClose(); navigate(cardPath(active)); })}
              >
                Full editor
              </Button>
            )}
          </Box>
          <Box>
            <Button onClick={requestClose}>Cancel</Button>
            <Button variant="contained" onClick={save} disabled={!dirty || saving || readOnly}>
              {saving ? "Saving…" : "Save"}
            </Button>
          </Box>
        </DialogActions>
      )}

      {/* Closing outside the board, and reopening - see ConfirmCloseDialog for why. */}
      {confirming && (
        <ConfirmCloseDialog
          card={active}
          mode={confirming}
          sprintName={allSprints.find((s) => s.id === (sprint ? Number(sprint) : active.sprintId))?.name}
          onConfirm={commitSave}
          onCancel={() => setConfirming(null)}
        />
      )}

      {/* Delete confirmation */}
      <Dialog open={confirmingDelete} onClose={() => setConfirmingDelete(false)} maxWidth="xs" fullWidth>
        <DialogTitle>Delete {cardRef(active)}?</DialogTitle>
        <DialogContent>
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
            “{active.title}” will be deleted — depending on the project's settings it is archived
            (recoverable from the Archive page) or removed permanently along with its comments and
            links.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirmingDelete(false)}>Cancel</Button>
          <Button
            color="error"
            variant="contained"
            onClick={() => {
              setConfirmingDelete(false);
              void remove();
            }}
          >
            Delete
          </Button>
        </DialogActions>
      </Dialog>

      {/* Discard-unsaved-changes confirmation */}
      <Dialog open={pendingNav != null} onClose={() => setPendingNav(null)} maxWidth="xs" fullWidth>
        <DialogTitle>Discard unsaved changes?</DialogTitle>
        <DialogContent>
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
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

    </Shell>
  );
}
