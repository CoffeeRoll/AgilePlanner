import { useState, type ReactNode, type SetStateAction } from "react";
import {
  cardToForm,
  formIsDirty,
  formToRequest,
  isColorable,
  type CardForm,
  type CardOption,
} from "../cardForm";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { useNavigate } from "react-router-dom";
import HubIcon from "@mui/icons-material/Hub";
import { DEFAULT_DEPTH, dependenciesPath } from "../dependencies/scope";
import { DependencyGraphGate } from "./dependencies/DependencyShortcuts";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Checkbox,
  Chip,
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
import DoneIcon from "@mui/icons-material/Done";
import EditIcon from "@mui/icons-material/Edit";
import OpenInFullIcon from "@mui/icons-material/OpenInFull";
import CloneCardButton from "./CloneCardButton";
import ConfirmCloseDialog from "./ConfirmCloseDialog";
import CardChecklist from "./CardChecklist";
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
  useGetChecklistQuery,
  useGetCommentsQuery,
  useGetLinkTypesQuery,
  useGetWorkflowQuery,
  useGetCardTypesQuery,
  useLazyGetCardQuery,
  useGetCardFieldsQuery,
  useGetProjectEpicsQuery,
  useGetMembersQuery,
  useGetSprintsQuery,
  useSearchCardsQuery,
  useUpdateCardMutation,
} from "../store/api";
import { CardType, ProjectType, SprintStatus, type CardDto, type CardLinkDto } from "../types";
import { TRIAGE_TAG, needsTriage, offeredTypes, withoutTriage } from "../quickAdd";
import { canParent, type ParentPlace } from "../hierarchy";
import { cardPath, cardRef, seededName } from "../labels";
import { cardColor, readableText } from "../cardColors";
import { projectFeatures } from "../features";
import { canEditProject } from "../permissions";
import { cardActions } from "../plugin-registry";
import { pluginOptionText, pluginText } from "../pluginText";
import { useDebounced } from "../hooks/useDebounced";
import MarkdownView from "./MarkdownView";
import ReferencesPanel from "./ReferencesPanel";
import PriorityIcon from "./PriorityIcon";
import { PRIORITIES, priorityLabel } from "../priorities";
import UserAvatar from "./UserAvatar";
import { formatMinutes, parseDuration } from "../time";
import ConfirmDeleteDialog from "./ConfirmDeleteDialog";
import { formatDate } from "../format";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "./ResponsiveDialog";


/** The workflow state that means complete - stamping CompletedAt and driving reports. */
const CLOSED_STATE = "Closed";

/** The form before any card has filled it. */
const BLANK_FORM: CardForm = {
  title: "",
  description: "",
  // No type until the form is filled from a card, which happens before it shows.
  type: 0 as CardType,
  state: "New",
  assignee: "",
  sprint: "",
  parent: null,
  storyPoints: "",
  tags: [],
  allocated: "",
  spent: "",
  pluginFields: {},
  startDate: "",
  dueDate: "",
  color: "",
  priority: "",
};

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
  colorable,
  color,
  typeColor,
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
  /** Whether the type keeps a color of its own. */
  colorable: boolean;
  color: string;
  /** The type's color: where the custom picker starts while the card has none of its own. */
  typeColor: string;
  onColor: (c: string) => void;
}) {
  const { t } = useTranslation();
  const isCustom = !!color && !EPIC_COLORS.includes(color);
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
              {t("cards.editor.type")}
            </Typography>
            <Typography variant="body2">{typeName}</Typography>
            <Typography variant="caption" sx={{
              color: "text.secondary"
            }}>
              {t("cards.editor.typeLocked", { type: typeName })}
            </Typography>
          </Box>
        ) : (
          <TextField
            select
            fullWidth
            size="small"
            label={t("cards.editor.type")}
            value={type}
            onChange={(e) => onType(Number(e.target.value))}
            sx={{ mb: 1.5 }}
          >
            {typeOptions.map((option) => (
              <MenuItem key={option.value} value={option.value}>
                {option.label}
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
              {t("cards.editor.color")}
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
              <Tooltip title={t("cards.editor.customColor")}>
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
                    aria-label={t("cards.editor.customColor")}
                    value={color || typeColor}
                    onChange={(e) => onColor(e.target.value)}
                    style={{ position: "absolute", inset: 0, width: "100%", height: "100%", opacity: 0, cursor: "pointer", border: 0, padding: 0 }}
                  />
                </Box>
              </Tooltip>
            </Stack>
            <Divider sx={{ my: 1 }} />
            <Button size="small" fullWidth disabled={!color} onClick={() => onColor("")}>
              {t("cards.editor.clearColor")}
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
    <ResponsiveDialog open onClose={onClose} fullWidth maxWidth="md">
      {children}
    </ResponsiveDialog>
  );
}

export default function CardEditorDialog({ card, onClose, readOnly: readOnlyProp = false, embedded = false, variant = "compact" }: Props) {
  const full = variant === "full";
  const navigate = useNavigate();
  const { t } = useTranslation();
  const [updateCard, { isLoading: saving }] = useUpdateCardMutation();
  const [deleteCard] = useDeleteCardMutation();
  const [addComment] = useAddCommentMutation();
  const [addLink] = useAddCardLinkMutation();
  const [deleteLink] = useDeleteCardLinkMutation();

  // In-dialog navigation: clicking a linked item views that ticket; back returns to the
  // card the dialog was opened with.
  const [override, setOverride] = useState<CardDto | null>(null);
  useAdjustOnChange([card?.id], () => {
    setOverride(null);
  });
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
  // The containers a card may sit in: its own project's, and those of the program above it, when
  // it has one (cardProject carries the link). Each list is a project's containers only, which is
  // short, so the picker filters them here rather than asking the server per keystroke.
  const programParentId = cardProject?.parentProjectId ?? 0;
  const { data: projectContainers } = useGetProjectEpicsQuery(active?.projectId ?? 0, { skip: !active });
  const { data: programContainers } = useGetProjectEpicsQuery(programParentId, { skip: !programParentId });

  // The effective type list for this project (built-ins + inherited customs): what this project
  // can create, plus the card's own type when that is one it no longer offers (a retired type), so
  // the picker still shows what the card is.
  const { data: cardTypes = [] } = useGetCardTypesQuery(active?.projectId ?? 0, { skip: !active });
  const offered = offeredTypes(cardTypes, cardProject?.type ?? ProjectType.Kanban);
  const typeOptions = cardTypes
    .filter((ct) => offered.includes(ct) || ct.type === active?.type)
    .map((ct) => ({ value: ct.type, label: seededName(ct.name, ct.nameKey) }));

  // Read-only when the host says so OR the caller can't edit the active card's project.
  const readOnly = readOnlyProp || (cardProject != null && !canEditProject(cardProject));
  const [fetchCard] = useLazyGetCardQuery();

  // The form: what is being edited, and the copy of the card it was filled from. Filling,
  // comparing and saving it are cardForm.ts, so a field is added there and nowhere else.
  const [form, setForm] = useState<CardForm>(BLANK_FORM);
  const [loaded, setLoaded] = useState<CardDto | null>(null);
  const setField =
    <K extends keyof CardForm>(key: K) =>
    (value: SetStateAction<CardForm[K]>) =>
      setForm((f) => ({
        ...f,
        [key]: typeof value === "function" ? (value as (prev: CardForm[K]) => CardForm[K])(f[key]) : value,
      }));
  const {
    title, description, type, state, assignee, sprint, parent, storyPoints, tags,
    allocated, spent, pluginFields: pluginFieldValues, startDate, dueDate, color, priority,
  } = form;
  const setTitle = setField("title");
  const setDescription = setField("description");
  const setType = setField("type");
  const setState = setField("state");
  const setAssignee = setField("assignee");
  const setSprint = setField("sprint");
  const setParent = setField("parent");
  const setStoryPoints = setField("storyPoints");
  const setTags = setField("tags");
  const setAllocated = setField("allocated");
  const setSpent = setField("spent");
  const setPluginFieldValues = setField("pluginFields");
  const setStartDate = setField("startDate");
  const setDueDate = setField("dueDate");
  const setColor = setField("color");
  const setPriority = setField("priority");
  const [descMode, setDescMode] = useState<"write" | "preview">("write");
  /** Which confirmation is pending, if any (see save). */
  const [confirming, setConfirming] = useState<"close" | "reopen" | null>(null);
  // The type + color pop-out anchored to the title chip.
  const [chipAnchor, setChipAnchor] = useState<HTMLElement | null>(null);
  const currentType = cardTypes.find((ct) => ct.type === type);
  // A type that requires the checklist done keeps Closed out of reach until it is. The list is
  // read live, so ticking the last item here frees Closed without reopening the card.
  const { data: checklist = [] } = useGetChecklistQuery(active?.id ?? 0, { skip: !active || active.id <= 0 });
  const openItems = checklist.filter((i) => !i.isDone).length;
  const closeBlocked = !!currentType?.checklistBlocksClose && openItems > 0 && active?.state !== CLOSED_STATE;
  const typeName = currentType ? seededName(currentType.name, currentType.nameKey) : active?.typeName ?? "";
  const colorable = isColorable(currentType);
  // The type as picked here, which may not be the saved one yet; the saved card's while the
  // type list loads.
  const typeColor = currentType?.color ?? active?.typeColor ?? "";
  const chipColor = cardColor({ color: colorable ? color : null, typeColor });
  // A container's type can't be switched here - doing so could strand everything under it.
  const typeLocked = currentType?.kind === "Container";
  // Only schedulable types can be put in a sprint (enforced server-side too), so the sprint field
  // is hidden for epics/program-epics/milestones and non-schedulable custom types. Falls back to
  // the saved card's flag while the type list loads, to avoid a flash.
  const typeSchedulable = currentType?.schedulable ?? active?.schedulable ?? true;
  const [newComment, setNewComment] = useState("");
  const [commentMode, setCommentMode] = useState<"write" | "preview">("write");
  const [relation, setRelation] = useState(""); // "{linkTypeId}:out" | "{linkTypeId}:in"
  const [linkSel, setLinkSel] = useState<CardOption | null>(null);
  const [linkSearch, setLinkSearch] = useState("");
  const [linkAllProjects, setLinkAllProjects] = useState(false);
  const [linkError, setLinkError] = useState<string | null>(null);
  // Why the last save was refused: most often that somebody else changed the card meanwhile.
  const [saveError, setSaveError] = useState<string | null>(null);

  // Unsaved-changes guard: a navigation (linked card, back, close) that would lose edits is
  // parked here until the user confirms discarding.
  const [pendingNav, setPendingNav] = useState<(() => void) | null>(null);

  // Deleting a task always asks first.
  const [confirmingDelete, setConfirmingDelete] = useState(false);


  useAdjustOnChange([active], () => {
    if (!active) return;
    if (loaded && active.id === loaded.id) {
      // The same card, read again: after a save, or a change made elsewhere. The form follows
      // it unless it holds unsaved edits. Those are kept, and saving them is refused as made
      // over a newer card, which says so, rather than quietly undoing the other change.
      if (!formIsDirty(form, loaded)) {
        setForm(cardToForm(active));
        setLoaded(active);
      }
      return;
    }
    // Another card: the form, and everything else the dialog was in the middle of.
    setForm(cardToForm(active));
    setLoaded(active);
    // Descriptions with content open rendered (like requirement docs); empty ones open
    // ready to write.
    setDescMode((active.description ?? "").trim() && !readOnly ? "preview" : readOnly ? "preview" : "write");
    setNewComment("");
    setRelation("");
    setConfirmingDelete(false);
    setLinkSel(null);
    setLinkSearch("");
    setLinkError(null);
    setSaveError(null);
  });

  // The state dropdown offers the workflow for this card's (possibly re-selected) type.
  const { data: workflow = [] } = useGetWorkflowQuery(
    { projectId: card?.projectId ?? 0, cardType: type },
    { skip: !card },
  );

  // Server-side typeahead for the link picker - filtered and capped on the API, never the whole
  // card table. When the input still shows the selected label, search with "" so reopening the
  // dropdown lists the first matches instead of an over-specific query.
  const linkTerm = useDebounced(linkSel && linkSearch === linkSel.label ? "" : linkSearch);
  // Dependencies may cross projects: "all projects" searches every project the caller can
  // access (the server enforces visibility); refs like "AGP-42" disambiguate the results.
  const { data: linkResults = [], isFetching: linkSearching } = useSearchCardsQuery(
    { projectId: linkAllProjects ? undefined : active?.projectId ?? 0, search: linkTerm },
    { skip: !active },
  );

  if (!card || !active) return null;

  // The parents this card's type may have, by the one rule (hierarchy.ts): its own project's
  // containers, then those of the program above. The current one stays listed even when the rule
  // has changed under it, since what a container already holds is kept.
  const childType = cardTypes.find((ct) => ct.type === type);
  const typeOf = (c: CardDto) => cardTypes.find((ct) => ct.type === c.type);
  const fits = (c: CardDto, place: ParentPlace) => {
    const parentType = typeOf(c);
    return c.id !== active.id && !!childType && !!parentType && canParent(childType, parentType, place);
  };
  const parentOptions: CardOption[] = [
    ...(projectContainers?.epics ?? []).filter((c) => fits(c, "SameProject")),
    ...(programContainers?.epics ?? []).filter((c) => fits(c, "ParentProgram")),
  ].map(toCardOption);
  if (parent && !parentOptions.some((o) => o.id === parent.id)) parentOptions.unshift(parent);

  // Comments and links save immediately, so only the form fields count as unsaved edits.
  const dirty = formIsDirty(form, loaded ?? active);

  /** Runs the navigation immediately when clean; otherwise asks to discard first. */
  const guard = (action: () => void) => {
    if (dirty) {
      setPendingNav(() => action);
    } else {
      action();
    }
  };

  const requestClose = () => guard(onClose);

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
    setSaveError(null);
    try {
      await sendSave();
    } catch (e) {
      // The edits stay in the form. A refusal for a card changed meanwhile says to reopen it,
      // which shows the other person's change before this one is made again.
      setSaveError(apiErrorMessage(e, t("cards.editor.saveFailed")));
      return;
    }
    onClose();
  };

  const sendSave = async () => {
    const saved = await updateCard({
      id: active.id,
      body: formToRequest(form, loaded ?? active, { cardFields, colorable }),
    }).unwrap();
    // What was saved is now what the form was filled from, so a second save from an editor
    // that stays open is made over this one and not refused.
    setForm(cardToForm(saved));
    setLoaded(saved);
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
      setLinkError(apiErrorMessage(e, t("cards.editor.linkFailed")));
    }
  };

  /** Relation label + the "other" endpoint of a link, from this card's perspective. */
  const linkParts = (l: CardLinkDto) => {
    const isSource = l.sourceCardId === active.id;
    const other = isSource
      ? { id: l.targetCardId, ref: l.targetRef, title: l.targetTitle }
      : { id: l.sourceCardId, ref: l.sourceRef, title: l.sourceTitle };
    const lt = linkTypes.find((linkType) => linkType.id === l.linkTypeId);
    const relationLabel = lt ? (isSource ? lt.forwardLabel : lt.reverseLabel) : t("cards.editor.linkedTo");
    return { relationLabel, other };
  };

  const openLinked = (otherId: number) => {
    void fetchCard(otherId)
      .unwrap()
      .then((target) => guard(() => setOverride(target)))
      .catch(() => setLinkError(t("cards.editor.openLinkedFailed")));
  };

  return (
    <Shell embedded={embedded} onClose={requestClose}>
      <DialogTitle>
        <Stack direction="row" spacing={1} sx={{
          alignItems: "center"
        }}>
          {override && (
            <IconButton size="small" title={t("common.back")} onClick={() => guard(() => setOverride(null))}>
              <ArrowBackIcon />
            </IconButton>
          )}
          {/* The type chip doubles as the entry to the type + color pop-out. Epics, program
              epics and milestones may carry their own color; everything else shows its type's. */}
          <Chip size="small" label={typeName} sx={{ bgcolor: chipColor, color: readableText(chipColor) }} />
          {!readOnly && (
            <Tooltip title={t("cards.editor.changeTypeColor")}>
              <IconButton size="small" aria-label={t("cards.editor.changeTypeColorLabel")} onClick={(e) => setChipAnchor(e.currentTarget)}>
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
            colorable={colorable}
            color={color}
            typeColor={typeColor}
            onColor={setColor}
          />
          <Typography variant="h6" sx={{ flexGrow: 1 }}>
            {cardRef(active)}
          </Typography>
          {!embedded && !full && (
            <Tooltip title={t("cards.editor.openFull")}>
              <IconButton
                size="small"
                aria-label={t("cards.editor.openFull")}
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
          {readOnly && !embedded && <Alert severity="info">{t("cards.editor.readOnly")}</Alert>}
          <TextField label={t("cards.editor.title")} value={title} onChange={(e) => setTitle(e.target.value)} fullWidth />
          {/* Type moved to the title-chip pop-out; this row is State / Assignee / Sprint. */}
          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField
              select
              label={t("cards.editor.state")}
              value={state}
              onChange={(e) => setState(e.target.value)}
              helperText={
                closeBlocked
                  ? t("cards.checklist.closeBlocked", { count: openItems })
                  : state === "Closed" ? t("cards.editor.closedHelp") : undefined
              }
              sx={{ flex: 1 }}
            >
              {/* Current value stays selectable even if it left the workflow (orphan state). */}
              {!workflow.some((s) => s.name === state) && <MenuItem value={state}>{t("cards.editor.retired", { state })}</MenuItem>}
              {workflow.map((s) => (
                <MenuItem key={s.id} value={s.name} disabled={closeBlocked && s.name === CLOSED_STATE}>
                  {s.name}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              select
              label={t("cards.editor.assignee")}
              value={assignee}
              onChange={(e) => setAssignee(e.target.value)}
              sx={{ flex: 1 }}
            >
              <MenuItem value="">{t("cards.editor.unassigned")}</MenuItem>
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
                label={features.sprints ? t("cards.editor.sprint") : t("cards.editor.board")}
                value={sprint}
                onChange={(e) => setSprint(e.target.value)}
                sx={{ flex: 1 }}
              >
                <MenuItem value="">{t("cards.editor.backlog")}</MenuItem>
                {sprints.map((s) => (
                  <MenuItem key={s.id} value={String(s.id)}>
                    {s.name}
                    {s.isActive ? ` ${t("cards.editor.activeSuffix")}` : ""}
                  </MenuItem>
                ))}
              </TextField>
            )}
            {features.storyPoints && !currentType?.timelineMarker && (
              <TextField
                label={t("cards.editor.storyPoints")}
                type="number"
                value={storyPoints}
                onChange={(e) => setStoryPoints(e.target.value)}
                slotProps={{ htmlInput: { min: 0, step: 1 } }}
                sx={{ width: { xs: "100%", sm: 130 } }}
              />
            )}
          </Stack>

          {/* A milestone is a single point in time - one date, mirrored onto both bounds. */}
          {currentType?.timelineMarker ? (
            <TextField
              label={t("cards.editor.date")}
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
                label={t("cards.editor.startDate")}
                type="date"
                slotProps={{ inputLabel: { shrink: true } }}
                value={startDate}
                onChange={(e) => setStartDate(e.target.value)}
                sx={{ flex: 1 }}
              />
              <TextField
                label={t("cards.editor.dueDate")}
                type="date"
                slotProps={{ inputLabel: { shrink: true } }}
                value={dueDate}
                onChange={(e) => setDueDate(e.target.value)}
                sx={{ flex: 1 }}
                helperText={
                  startDate && dueDate && dueDate < startDate ? t("cards.editor.dueBeforeStart") : undefined
                }
                error={Boolean(startDate && dueDate && dueDate < startDate)}
              />
            </Stack>
          )}

          {/* Optional time tracking: allocation vs. time spent, with a budget bar. */}
          {full && (
          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField
              label={t("cards.editor.allocated")}
              value={allocated}
              onChange={(e) => setAllocated(e.target.value)}
              placeholder={t("cards.editor.allocatedPlaceholder")}
              error={parseDuration(allocated) === undefined}
              helperText={parseDuration(allocated) === undefined ? t("cards.editor.allocatedHelp") : undefined}
              sx={{ flex: 1 }}
            />
            <TextField
              label={t("cards.editor.spent")}
              value={spent}
              onChange={(e) => setSpent(e.target.value)}
              placeholder={t("cards.editor.spentPlaceholder")}
              error={parseDuration(spent) === undefined}
              helperText={parseDuration(spent) === undefined ? t("cards.editor.spentHelp") : undefined}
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
                    {t("cards.editor.timeUsage", { used: formatMinutes(used ?? 0), allocated: formatMinutes(alloc), pct })}
                  </Typography>
                </Stack>
                {over && (
                  <Typography variant="caption" color="error">
                    {t("cards.editor.overBy", { amount: formatMinutes((used ?? 0) - alloc) })}
                  </Typography>
                )}
              </Box>
            );
          })()}

          {/* The one parent: shown when there is a container this card may sit in, or it
              already sits in one. A parent whose type sets its children's dates (a program epic)
              holds this card's dates inside its own, enforced server-side. */}
          {parentOptions.length > 0 && (
            <Autocomplete
              options={parentOptions}
              value={parent}
              onChange={(_, v) => setParent(v)}
              disabled={readOnly}
              isOptionEqualToValue={(o, v) => o.id === v.id}
              renderInput={(params) => (
                <TextField {...params} label={t("cards.editor.parent")} placeholder={t("cards.editor.parentSearch")} />
              )}
            />
          )}

          {/* Explicit generics because options is empty: MUI infers Value from it, and from an
              empty array that is never. Order is Value, Multiple, DisableClearable, FreeSolo. */}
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
              <TextField {...params} label={t("cards.editor.tags")} placeholder={readOnly ? undefined : t("cards.editor.tagsPlaceholder")} />
            )}
          />

          {/* Capture tags a card for triage (Specs/MobileLayout.md D10); this is how it leaves the
              queue. Explicit rather than on any save, because fixing a typo is not triage. It only
              changes the form, like every other field here, and the tag goes with Save. Shown only
              on a card that carries the tag, so every other card looks as it did. */}
          {!readOnly && needsTriage(tags) && (
            <Box>
              <Tooltip title={t("cards.editor.triagedHelp", { tag: TRIAGE_TAG })}>
                <Button size="small" variant="outlined" startIcon={<DoneIcon />} onClick={() => setTags(withoutTriage(tags))}>
                  {t("cards.editor.triaged")}
                </Button>
              </Tooltip>
            </Box>
          )}

          {/* The checklist, on any saved card. */}
          {active && active.id > 0 && <CardChecklist cardId={active.id} canEdit={!readOnly} />}

          {full && (
          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField
              select
              label={t("cards.editor.priority")}
              value={priority}
              onChange={(e) => setPriority(e.target.value)}
              sx={{ flex: 1 }}
            >
              <MenuItem value="">{t("common.none")}</MenuItem>
              {PRIORITIES.map((p) => (
                <MenuItem key={p.value} value={String(p.value)}>
                  <Stack direction="row" spacing={1} sx={{
                    alignItems: "center"
                  }}>
                    <PriorityIcon value={p.value} />
                    <span>{priorityLabel(p.value)}</span>
                  </Stack>
                </MenuItem>
              ))}
            </TextField>
            {/* Read-only, not a disabled input: who raised an item is a fact about the past, and
                a greyed-out control would suggest it is editable under some other condition. The
                server no longer accepts a change to it either. */}
            <Box sx={{ flex: 1 }}>
              <Typography variant="caption" sx={{ color: "text.secondary", display: "block" }}>
                {t("cards.editor.createdBy")}
              </Typography>
              <Stack direction="row" spacing={1} sx={{ alignItems: "center", minHeight: 40 }}>
                <UserAvatar
                  name={active.createdByName}
                  imageUrl={members.find((m) => m.displayName === active.createdByName)?.profileImageUrl}
                  size={22}
                  tooltip={false}
                />
                <Typography noWrap title={active.createdByName}>
                  {active.createdByName || t("cards.editor.unknown")}
                </Typography>
              </Stack>
              <Typography variant="caption" sx={{ color: "text.secondary" }}>
                {t("cards.editor.created", { date: formatDate(active.createdAt) })}
              </Typography>
            </Box>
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
                {pluginText(contributor.package, "fields.title", contributor.providerName)}
              </Typography>
              <Stack direction={{ xs: "column", sm: "row" }} spacing={2} useFlexGap sx={{
                flexWrap: "wrap"
              }}>
                {contributor.fields.map((f) =>
                  f.type === "select" ? (
                    <TextField
                      key={f.key}
                      select
                      label={pluginText(contributor.package, `fields.${f.key}.label`, f.label)}
                      value={pluginFieldValues[contributor.provider]?.[f.key] ?? ""}
                      onChange={(e) =>
                        setPluginFieldValues((prev) => ({
                          ...prev,
                          [contributor.provider]: { ...prev[contributor.provider], [f.key]: e.target.value },
                        }))
                      }
                      sx={{ minWidth: 200, flex: 1 }}
                    >
                      <MenuItem value="">{t("common.none")}</MenuItem>
                      {(f.options ?? []).map((o) => (
                        <MenuItem key={o} value={o}>
                          {pluginOptionText(contributor.package, `fields.${f.key}.options`, o)}
                        </MenuItem>
                      ))}
                    </TextField>
                  ) : (
                    <TextField
                      key={f.key}
                      type={f.type === "number" ? "number" : f.type === "date" ? "date" : "text"}
                      label={pluginText(contributor.package, `fields.${f.key}.label`, f.label)}
                      placeholder={
                        f.placeholder ? pluginText(contributor.package, `fields.${f.key}.placeholder`, f.placeholder) : undefined
                      }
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
                {t("cards.editor.description")}
              </Typography>
              <ToggleButtonGroup
                size="small"
                exclusive
                value={descMode}
                onChange={(_, v: "write" | "preview" | null) => {
                  if (v) setDescMode(v);
                }}
                aria-label={t("cards.editor.descriptionMode")}
              >
                <ToggleButton value="write" disabled={readOnly} sx={{ px: 1.5, py: 0.25, textTransform: "none" }}>
                  {t("cards.editor.write")}
                </ToggleButton>
                <ToggleButton value="preview" sx={{ px: 1.5, py: 0.25, textTransform: "none" }}>
                  {t("cards.editor.preview")}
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
                placeholder={t("cards.editor.descriptionPlaceholder")}
              />
            ) : (
              <Paper variant="outlined" sx={{ p: 1.5, minHeight: 96, bgcolor: "action.hover" }}>
                {description.trim() ? (
                  <MarkdownView>{description}</MarkdownView>
                ) : (
                  <Typography variant="body2" sx={{
                    color: "text.secondary"
                  }}>
                    {t("cards.editor.noDescription")}
                  </Typography>
                )}
              </Paper>
            )}
          </Box>

          {full && (
          <>
          <Divider />
          <Stack direction="row" sx={{ alignItems: "center", justifyContent: "space-between" }}>
            <Typography variant="subtitle1">{t("cards.editor.linkedWork")}</Typography>
            <DependencyGraphGate projectId={active.projectId}>
              <Button
                size="small"
                startIcon={<HubIcon fontSize="small" />}
                onClick={() => {
                  navigate(dependenciesPath(active.projectId, { kind: "card", id: active.id, depth: DEFAULT_DEPTH }));
                  onClose();
                }}
              >
                {t("dependencies.showInGraph")}
              </Button>
            </DependencyGraphGate>
          </Stack>
          {links.length === 0 ? (
            <Typography variant="body2" sx={{
              color: "text.secondary"
            }}>
              {t("cards.editor.noLinks")}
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
                    <IconButton size="small" title={t("cards.editor.removeLink")} onClick={() => void deleteLink(l.id)} disabled={readOnly}>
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
              // It shows no label, so it is named: otherwise a screen reader hears the relation
              // ("Blocks") with nothing to say what is being chosen.
              slotProps={{ htmlInput: { "aria-label": t("cards.editor.linkType") } }}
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
              renderInput={(params) => <TextField {...params} placeholder={t("cards.editor.linkSearch")} />}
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
              label={<Typography variant="body2">{t("cards.editor.allProjects")}</Typography>}
            />
            <Button size="small" variant="outlined" disabled={!linkSel || readOnly} onClick={createLink}>
              {t("cards.editor.link")}
            </Button>
          </Stack>

          <Divider />
          {/* The reference graph: external resources (Gitea, Wiki.js, URLs) and cross-item refs. */}
          <Typography variant="subtitle1">{t("cards.editor.references")}</Typography>
          <ReferencesPanel subject="cards" subjectId={active.id} projectId={active.projectId} readOnly={readOnly} />
          </>
          )}

          <Divider />
          <Typography variant="subtitle1">{t("cards.editor.comments")}</Typography>
          {comments.length === 0 ? (
            <Typography variant="body2" sx={{
              color: "text.secondary"
            }}>
              {t("cards.editor.noComments")}
            </Typography>
          ) : (
            <Stack spacing={1}>
              {comments.map((c) => (
                <Box key={c.id} sx={{ borderLeft: 3, borderColor: "primary.main", pl: 1 }}>
                  <Typography variant="caption" sx={{
                    color: "text.secondary"
                  }}>
                    <b>{c.authorName}</b> · {formatDate(c.createdAt, "dateTime")}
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
                {t("cards.editor.commentHint")}
              </Typography>
              <ToggleButtonGroup
                size="small"
                exclusive
                value={commentMode}
                onChange={(_, v: "write" | "preview" | null) => {
                  if (v) setCommentMode(v);
                }}
                aria-label={t("cards.editor.commentMode")}
              >
                <ToggleButton value="write" sx={{ px: 1.5, py: 0.25, textTransform: "none" }}>
                  {t("cards.editor.write")}
                </ToggleButton>
                <ToggleButton value="preview" disabled={!newComment.trim()} sx={{ px: 1.5, py: 0.25, textTransform: "none" }}>
                  {t("cards.editor.preview")}
                </ToggleButton>
              </ToggleButtonGroup>
            </Stack>
            {commentMode === "write" || !newComment.trim() ? (
              <TextField
                size="small"
                fullWidth
                multiline
                minRows={2}
                placeholder={t("cards.editor.commentPlaceholder")}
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
                {t("cards.editor.postComment")}
              </Button>
            </Stack>
          </Box>
        </Stack>
      </DialogContent>
      {(!embedded || full) && (
        <DialogActions sx={{ justifyContent: "space-between" }}>
          <Box>
            <Button color="error" startIcon={<DeleteOutlineIcon />} onClick={() => setConfirmingDelete(true)} disabled={readOnly}>
              {t("common.delete")}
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
                {t("cards.editor.fullEditor")}
              </Button>
            )}
          </Box>
          <Box sx={{ display: "flex", alignItems: "center", gap: 1 }}>
            {saveError && (
              <Alert severity="error" sx={{ py: 0 }}>
                {saveError}
              </Alert>
            )}
            <Button onClick={requestClose}>{t("common.cancel")}</Button>
            <Button variant="contained" onClick={save} disabled={!dirty || saving || readOnly}>
              {saving ? t("cards.editor.saving") : t("common.save")}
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
      <ConfirmDeleteDialog
        open={confirmingDelete}
        title={t("cards.editor.deleteTitle", { ref: cardRef(active) })}
        onCancel={() => setConfirmingDelete(false)}
        onConfirm={() => {
          setConfirmingDelete(false);
          void remove();
        }}
      >
        {t("cards.editor.deleteBody", { title: active.title })}
      </ConfirmDeleteDialog>

      {/* Discard-unsaved-changes confirmation */}
      <ResponsiveDialog open={pendingNav != null} onClose={() => setPendingNav(null)} maxWidth="xs" fullWidth>
        <DialogTitle>{t("cards.editor.discardTitle")}</DialogTitle>
        <DialogContent>
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
            {t("cards.editor.discardBody", { ref: cardRef(active) })}
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setPendingNav(null)}>{t("cards.editor.keepEditing")}</Button>
          <Button
            color="error"
            variant="contained"
            onClick={() => {
              const go = pendingNav;
              setPendingNav(null);
              go?.();
            }}
          >
            {t("cards.editor.discard")}
          </Button>
        </DialogActions>
      </ResponsiveDialog>

    </Shell>
  );
}
