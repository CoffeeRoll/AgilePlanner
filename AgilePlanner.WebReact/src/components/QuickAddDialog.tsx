import { useId, useMemo, useRef, useState } from "react";
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  Link,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import {
  useCreateCardMutation,
  useGetCardTypesQuery,
  useGetProjectEpicsQuery,
  useGetProjectsQuery,
  useGetSprintsQuery,
} from "../store/api";
import { CardType, ProjectType, type CardDto, type ProjectDto } from "../types";
import { readableText } from "../cardColors";
import { prefKeys } from "../prefs";
import {
  BACKLOG,
  TRIAGE_TAG,
  adjustDestination,
  buildCapture,
  buildCreate,
  captureProjects,
  offeredTypes,
  preselectedType,
  type Destination,
} from "../quickAdd";
import { readPref, writePref } from "../storage";
import { useTranslation } from "react-i18next";
import { apiErrorMessage } from "../apiError";
import { useIsPhone } from "../hooks/useIsPhone";

function readLastType(projectId: number): number | null {
  try {
    const raw = readPref(prefKeys.lastCardType(projectId));
    const n = raw === null ? NaN : Number(raw);
    return Number.isFinite(n) ? n : null;
  } catch {
    // Private windows and blocked site data both throw here. A missing preference is not an
    // error; preselectedType falls back on its own.
    return null;
  }
}

function writeLastType(projectId: number, type: number) {
  try {
    writePref(prefKeys.lastCardType(projectId), String(type));
  } catch {
    // Nothing to do: the preference is a convenience, not data.
  }
}

export interface QuickAddProps {
  projectId: number;
  projectType: ProjectType;
  /** Whether the project uses sprints, so the destination list uses the right noun. */
  usesSprints?: boolean;
  /** Where the "+" that opened this sat. */
  destination: Destination;
  open: boolean;
  onClose: () => void;
  /** Opens the created card in the full editor ("Create and open"). */
  onOpenCard?: (card: CardDto) => void;
}

/**
 * Creating a card: type, title, destination, and an optional description.
 *
 * The preselected type is a memory rather than a configuration (Specs/QuickAdd.md): the type you
 * last created here is the one preselected next time. A per-project default could never be right:
 * a planning session produces bugs, stories and spikes in the same five minutes, so every card it
 * guessed wrong would become an edit somebody had to remember to make. The memory costs nobody a
 * decision and is right from the second card onwards.
 *
 * The rules live in quickAdd.ts as pure functions; this is the form around them.
 */
export default function QuickAddDialog(props: QuickAddProps) {
  const { open, onClose, destination } = props;
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      {/* Keyed remount rather than an effect that resets state on open: each "+" gets a form whose
          initial state is already correct, so there is no render showing the previous one. */}
      {open && <QuickAddForm key={destinationKey(destination)} {...props} />}
    </Dialog>
  );
}

/** Identifies a destination well enough to remount the form when a different "+" is pressed. */
function destinationKey(d: Destination): string {
  switch (d.kind) {
    case "sprint":
      return `sprint:${d.sprintId}`;
    case "epic":
      return `epic:${d.epicId}`;
    case "boardCell":
      return `cell:${d.columnId}:${d.swimlaneId ?? ""}:${d.assignedUserId ?? ""}`;
    default:
      return d.kind;
  }
}

export interface CaptureProps {
  /** The project the form opens on (`captureProject` in quickAdd.ts). */
  projectId: number;
  open: boolean;
  onClose: () => void;
  /** Opens the created card ("Create and open"). */
  onOpenCard?: (card: CardDto) => void;
}

/**
 * Capture (Specs/MobileLayout.md D9): the quick-add form with a project picker in place of a
 * destination. The card goes to the backlog tagged `needs-triage`, to be sorted at a desk later.
 *
 * The same form as quick add rather than a second one (Specs/QuickAdd.md D7): two create paths
 * would drift into disagreeing about what a new card gets. Full screen on a phone, where it is
 * opened from.
 */
export function CaptureDialog({ projectId: initialProjectId, open, onClose, onOpenCard }: CaptureProps) {
  const isPhone = useIsPhone();
  const { data: projects = [] } = useGetProjectsQuery(undefined, { skip: !open });
  const editable = useMemo(() => captureProjects(projects), [projects]);
  // Another project picked in the form, until it closes; each opening starts from the caller's.
  const [chosen, setChosen] = useState<number | null>(null);
  const project = editable.find((p) => p.id === (chosen ?? initialProjectId));
  const close = () => {
    setChosen(null);
    onClose();
  };
  return (
    <Dialog open={open} onClose={close} fullWidth maxWidth="sm" fullScreen={isPhone}>
      {open && project && (
        <QuickAddForm
          projectId={project.id}
          projectType={project.type}
          destination={BACKLOG}
          open
          onClose={close}
          onOpenCard={onOpenCard}
          capture={{ projects: editable, onProject: setChosen }}
        />
      )}
    </Dialog>
  );
}

interface FormProps extends QuickAddProps {
  /** Set for capture: the projects to pick from. The destination is then always the backlog. */
  capture?: { projects: ProjectDto[]; onProject: (projectId: number) => void };
}

function QuickAddForm({
  projectId,
  projectType,
  usesSprints = true,
  destination: initialDestination,
  onClose,
  onOpenCard,
  capture,
}: FormProps) {
  const [createCard, { isLoading: saving }] = useCreateCardMutation();
  const { t } = useTranslation();
  const typeLabelId = useId();
  const { data: allTypes = [] } = useGetCardTypesQuery(projectId, { skip: !projectId });
  // A program plans only program-level types, none of which is scheduled into a sprint or an
  // epic, so neither list is worth fetching there.
  const inProgram = projectType === ProjectType.Program;
  const { data: sprints = [] } = useGetSprintsQuery(projectId, { skip: !projectId || inProgram });
  const { data: epicsResult } = useGetProjectEpicsQuery(projectId, { skip: !projectId || inProgram });
  const epics = epicsResult?.epics ?? [];

  const types = useMemo(() => offeredTypes(allTypes, projectType), [allTypes, projectType]);

  // Type and destination are DERIVED, with an override recording what the user chose. The type
  // list arrives asynchronously, so syncing it into state would mean an effect firing on every
  // load; deriving means the preselection is simply correct once the list is there.
  const [typeChoice, setTypeChoice] = useState<number | null>(null);
  const [destinationChoice, setDestinationChoice] = useState<Destination | null>(null);

  const [title, setTitle] = useState("");
  const [description, setDescription] = useState("");
  const [showDescription, setShowDescription] = useState(false);
  const [again, setAgain] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const titleRef = useRef<HTMLInputElement>(null);

  // An override the project no longer offers falls back, which also covers a stored type that
  // was deleted between sessions.
  const type =
    typeChoice !== null && types.some((t) => t.type === typeChoice)
      ? typeChoice
      : preselectedType(readLastType(projectId), types);

  const selected = types.find((t) => t.type === type);

  // Applied at render rather than on change, so a preselected type that disagrees with the bucket
  // that was clicked (last created an Epic, pressed "+" on a sprint) is corrected immediately
  // rather than on the user's first interaction.
  const { destination, note } = adjustDestination(selected, destinationChoice ?? initialDestination);

  const chooseDestination = (value: string) => {
    if (value === "backlog") {
      setDestinationChoice(BACKLOG);
      return;
    }
    const [kind, rawId] = value.split(":");
    const id = Number(rawId);
    if (kind === "sprint") {
      const sprint = sprints.find((s) => s.id === id);
      setDestinationChoice({ kind: "sprint", sprintId: id, label: sprint?.name ?? t("cards.quickAdd.sprintFallback") });
    } else if (kind === "epic") {
      const epic = epics.find((e) => e.id === id);
      setDestinationChoice({ kind: "epic", epicId: id, label: epic?.title ?? t("cards.quickAdd.epicFallback") });
    }
  };

  /** The select's current value, and whether the destination is one it can represent. */
  const destinationValue =
    destination.kind === "backlog"
      ? "backlog"
      : destination.kind === "sprint"
        ? `sprint:${destination.sprintId}`
        : destination.kind === "epic"
          ? `epic:${destination.epicId}`
          : "";

  // A board cell and a marker are both fixed: one came from a specific cell that the select
  // cannot express, the other is deliberately unplaced.
  const destinationFixed = destination.kind === "boardCell" || destination.kind === "project";

  const submit = async (thenOpen: boolean) => {
    if (!title.trim() || type === null) return;
    setError(null);
    try {
      const created = await createCard(
        capture
          ? buildCapture(projectId, title, type as CardType, description)
          : buildCreate(projectId, title, type as CardType, destination, description),
      ).unwrap();
      writeLastType(projectId, type);
      if (thenOpen) {
        onOpenCard?.(created);
        onClose();
        return;
      }
      if (again) {
        // Keep the type and destination: entering ten backlog items should not mean choosing them
        // ten times. This is what stops the dialog being slower than the box it replaced.
        setTypeChoice(type);
        setDestinationChoice(destination);
        setTitle("");
        setDescription("");
        setShowDescription(false);
        titleRef.current?.focus();
        return;
      }
      onClose();
    } catch (e) {
      setError(apiErrorMessage(e, t("cards.quickAdd.failed")));
    }
  };

  const canSubmit = title.trim().length > 0 && type !== null && !saving;

  return (
    <>
      <DialogTitle sx={{ pb: 1 }}>{capture ? t("cards.quickAdd.captureTitle") : t("cards.quickAdd.title")}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2} sx={{ mt: 0.5 }}>
          {error && <Alert severity="error">{error}</Alert>}

          {capture && (
            <TextField
              select
              label={t("cards.quickAdd.project")}
              size="small"
              value={projectId}
              onChange={(e) => capture.onProject(Number(e.target.value))}
              fullWidth
            >
              {capture.projects.map((p) => (
                <MenuItem key={p.id} value={p.id}>
                  {p.name}
                </MenuItem>
              ))}
            </TextField>
          )}

          {/* Chips rather than a select: one tap, and the colors match the cards they create. */}
          <Box>
            <Typography id={typeLabelId} variant="caption" sx={{ color: "text.secondary", display: "block", mb: 0.75 }}>
              {t("cards.quickAdd.type")}
            </Typography>
            {/* A named group of toggles, each saying whether it is the chosen one: the fill that
                shows it on screen is color alone. */}
            <Stack
              direction="row"
              spacing={0.75}
              role="group"
              aria-labelledby={typeLabelId}
              sx={{ flexWrap: "wrap", gap: 0.75 }}
            >
              {types.map((ct) => {
                const active = ct.type === type;
                return (
                  <Chip
                    key={ct.type}
                    label={ct.name}
                    size="small"
                    clickable
                    aria-pressed={active}
                    onClick={() => setTypeChoice(ct.type)}
                    variant={active ? "filled" : "outlined"}
                    sx={
                      active
                        ? { bgcolor: ct.color, color: readableText(ct.color), "&:hover": { bgcolor: ct.color } }
                        : undefined
                    }
                  />
                );
              })}
              {types.length === 0 && (
                <Typography variant="body2" sx={{ color: "text.secondary" }}>
                  {t("cards.quickAdd.noTypes")}
                </Typography>
              )}
            </Stack>
          </Box>

          <TextField
            inputRef={titleRef}
            label={t("cards.quickAdd.titleLabel")}
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter" && !e.shiftKey) {
                e.preventDefault();
                void submit(false);
              }
            }}
            fullWidth
            required
            autoFocus
          />

          {!capture && (
            <Box>
              <TextField
                select
                label={destination.kind === "boardCell" ? t("cards.quickAdd.column") : t("cards.quickAdd.addTo")}
                size="small"
                value={destinationValue}
                onChange={(e) => chooseDestination(e.target.value)}
                disabled={destinationFixed}
                helperText={
                  destination.kind === "boardCell"
                    ? t("cards.quickAdd.addedTo", { place: destination.label })
                    : destination.kind === "project"
                      ? t("cards.quickAdd.fromTimeline")
                      : undefined
                }
                sx={{ minWidth: 240 }}
              >
                {destinationFixed ? (
                  <MenuItem value="">
                    {destination.kind === "boardCell" ? destination.label : t("cards.quickAdd.timeline")}
                  </MenuItem>
                ) : (
                  [
                    <MenuItem key="backlog" value="backlog">
                      {t("cards.quickAdd.backlog")}
                    </MenuItem>,
                    ...sprints
                      .filter((s) => !s.completedAt)
                      .map((s) => (
                        <MenuItem key={`sprint:${s.id}`} value={`sprint:${s.id}`}>
                          {usesSprints ? t("cards.quickAdd.sprintOption", { name: s.name }) : t("cards.quickAdd.boardOption", { name: s.name })}
                        </MenuItem>
                      )),
                    ...epics.map((e) => (
                      <MenuItem key={`epic:${e.id}`} value={`epic:${e.id}`}>
                        {t("cards.quickAdd.epicOption", { name: e.title })}
                      </MenuItem>
                    )),
                  ]
                )}
              </TextField>
              {/* Why the destination moved under them. The rule is learnable this way; a filtered
                  list that silently omits the option is not. */}
              {note && (
                <Typography variant="caption" sx={{ color: "text.secondary", display: "block", mt: 0.5 }}>
                  {note}
                </Typography>
              )}
            </Box>
          )}

          {showDescription ? (
            <TextField
              label={t("cards.quickAdd.description")}
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              fullWidth
              multiline
              minRows={3}
            />
          ) : (
            <Box>
              <Link component="button" type="button" variant="body2" onClick={() => setShowDescription(true)}>
                {t("cards.quickAdd.addDescription")}
              </Link>
            </Box>
          )}

          {/* Says where the card goes, since capture has no destination field to show it. */}
          {capture && (
            <Typography variant="caption" sx={{ color: "text.secondary" }}>
              {t("cards.quickAdd.captureNote", { tag: TRIAGE_TAG })}
            </Typography>
          )}
        </Stack>
      </DialogContent>
      {/* Wraps only when the row does not fit, which is a phone: at the desktop width it does. */}
      <DialogActions sx={{ justifyContent: "space-between", px: 3, flexWrap: "wrap", rowGap: 1 }}>
        <FormControlLabel
          control={<Checkbox size="small" checked={again} onChange={(e) => setAgain(e.target.checked)} />}
          label={<Typography variant="body2">{t("cards.quickAdd.again")}</Typography>}
        />
        <Stack direction="row" spacing={1}>
          <Button onClick={onClose}>{t("common.cancel")}</Button>
          {onOpenCard && (
            <Button onClick={() => void submit(true)} disabled={!canSubmit}>
              {t("cards.quickAdd.createAndOpen")}
            </Button>
          )}
          <Button variant="contained" onClick={() => void submit(false)} disabled={!canSubmit}>
            {saving ? t("cards.quickAdd.adding") : t("common.add")}
          </Button>
        </Stack>
      </DialogActions>
    </>
  );
}
