import { useMemo, useRef, useState } from "react";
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
  useGetSprintsQuery,
} from "../store/api";
import { CardType, ProjectType, type CardDto } from "../types";
import { cardTypeColor, isBuiltInCardType } from "../labels";
import { prefKeys } from "../prefs";
import {
  BACKLOG,
  adjustDestination,
  buildCreate,
  offeredTypes,
  preselectedType,
  type Destination,
} from "../quickAdd";
import { readPref, writePref } from "../storage";
import { useTranslation } from "react-i18next";
import { apiErrorMessage } from "../apiError";

/** Readable text over a hex background, by perceived luminance (mirrors CardTypeChip). */
function readableText(hex: string): string {
  const m = /^#?([0-9a-f]{6})$/i.exec((hex ?? "").trim());
  if (!m) return "#fff";
  const n = parseInt(m[1], 16);
  const [r, g, b] = [(n >> 16) & 255, (n >> 8) & 255, n & 255];
  return 0.299 * r + 0.587 * g + 0.114 * b > 150 ? "rgba(0,0,0,0.87)" : "#fff";
}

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
 * This replaces the title-only add boxes that used to sit in every bucket footer, and with them
 * the per-project default card type (Specs/QuickAdd.md). The setting could never be right: a
 * project has one default and a planning session produces bugs, stories and spikes in the same
 * five minutes, so every card it guessed wrong became an edit somebody had to remember to make.
 *
 * What it is replaced by is a memory rather than a configuration - the type you last created here
 * is the one preselected next time, which costs nobody a decision and is right from the second
 * card onwards.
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

function QuickAddForm({
  projectId,
  projectType,
  usesSprints = true,
  destination: initialDestination,
  onClose,
  onOpenCard,
}: QuickAddProps) {
  const [createCard, { isLoading: saving }] = useCreateCardMutation();
  const { t } = useTranslation();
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
        buildCreate(projectId, title, type as CardType, destination, description),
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
      <DialogTitle sx={{ pb: 1 }}>{t("cards.quickAdd.title")}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2} sx={{ mt: 0.5 }}>
          {error && <Alert severity="error">{error}</Alert>}

          {/* Chips rather than a select: one tap, and the colors match the cards they create. */}
          <Box>
            <Typography variant="caption" sx={{ color: "text.secondary", display: "block", mb: 0.75 }}>
              {t("cards.quickAdd.type")}
            </Typography>
            <Stack direction="row" spacing={0.75} sx={{ flexWrap: "wrap", gap: 0.75 }}>
              {types.map((ct) => {
                const active = ct.type === type;
                const builtIn = isBuiltInCardType(ct.type);
                return (
                  <Chip
                    key={ct.type}
                    label={ct.name}
                    size="small"
                    clickable
                    onClick={() => setTypeChoice(ct.type)}
                    color={builtIn && active ? cardTypeColor(ct.type) : "default"}
                    variant={active ? "filled" : "outlined"}
                    sx={
                      !builtIn && active
                        ? { bgcolor: ct.color, color: readableText(ct.color) }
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
        </Stack>
      </DialogContent>
      <DialogActions sx={{ justifyContent: "space-between", px: 3 }}>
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
