import { useState } from "react";
import {
  Autocomplete,
  Box,
  Button,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  MenuItem,
  Stack,
  Switch,
  TextField,
  Typography,
} from "@mui/material";
import { useTranslation } from "react-i18next";
import type { CardTypeDefinitionDto, HierarchyLevelDto, UpsertCardTypeDto } from "../types";
import { seededName } from "../labels";
import ResponsiveDialog from "./ResponsiveDialog";

type Scope = "Project" | "Program" | "Both";

interface Props {
  /** The type to edit; omit to create one. */
  type?: CardTypeDefinitionDto;
  /** Every type that could be a container's child, for the list of what it may hold. */
  types: CardTypeDefinitionDto[];
  levels: HierarchyLevelDto[];
  onSave: (body: UpsertCardTypeDto) => Promise<unknown>;
  onClose: () => void;
}

/** The level a marker sits on: none. */
const MARKER = "marker";

/** What a new type starts as, before its admin picks a color of its own. */
const NEW_TYPE_COLOR = "#5C6BC0";

/**
 * Creates or edits a card type: its name and color, the level it sits on, where it can be created,
 * and the rules a container on a level above work follows (Specs/CardHierarchy.md, "Types"). Used
 * for a project's own types and, by system admins, for the built-ins.
 *
 * The server decides whether a change of level is safe for the cards that have the type, and says
 * why when it is not; this only offers what a type can be.
 */
export default function CardTypeEditorDialog({ type, types, levels, onSave, onClose }: Props) {
  const { t } = useTranslation();
  const editing = type != null;
  const workLevel = levels.find((l) => l.rank === 0);
  const [name, setName] = useState(type ? seededName(type.name, type.nameKey) : "");
  const [color, setColor] = useState(type ? type.color : NEW_TYPE_COLOR);
  const [level, setLevel] = useState<string>(
    type ? (type.levelId != null ? String(type.levelId) : MARKER) : String(workLevel?.id ?? MARKER),
  );
  const [scope, setScope] = useState<Scope>(type?.scope ?? "Project");
  const [plannable, setPlannable] = useState(type?.plannable ?? false);
  const [rollUp, setRollUp] = useState(type?.rollUpCompletion ?? true);
  const [withinDates, setWithinDates] = useState(type?.childrenWithinDates ?? false);
  const [checklist, setChecklist] = useState(type?.checklistBlocksClose ?? false);
  const [retired, setRetired] = useState(type?.isRetired ?? false);
  const [allowed, setAllowed] = useState<number[]>(type?.allowedChildTypeIds ?? []);
  const [saving, setSaving] = useState(false);

  const rank = level === MARKER ? null : levels.find((l) => String(l.id) === level)?.rank ?? null;
  const container = rank != null && rank > 0;
  // What a container on this level could hold: types on lower levels, and its own level across a
  // program boundary when it reaches programs.
  const childOptions = types.filter(
    (ct) => ct.type !== type?.type && ct.level != null && rank != null && (ct.level < rank || (scope !== "Project" && ct.level === rank)),
  );
  const levelLabel = (l: HierarchyLevelDto) => seededName(l.name, l.nameKey);
  const typeLabel = (ct: CardTypeDefinitionDto) => seededName(ct.name, ct.nameKey);

  const save = async () => {
    setSaving(true);
    try {
      await onSave({
        name: name.trim(),
        color,
        kind: level === MARKER ? "Marker" : container ? "Container" : "WorkItem",
        levelId: level === MARKER ? null : Number(level),
        scope,
        plannable: container && plannable,
        rollUpCompletion: container && rollUp,
        childrenWithinDates: container && withinDates,
        checklistBlocksClose: checklist,
        allowedChildTypeIds: container ? allowed : [],
        isRetired: editing ? retired : null,
      });
      onClose();
    } catch {
      // The caller has shown why; the dialog stays open so nothing typed is lost.
    } finally {
      setSaving(false);
    }
  };

  return (
    <ResponsiveDialog open onClose={saving ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>{editing ? t("projectSettings.cardTypes.editor.editTitle", { name }) : t("projectSettings.cardTypes.editor.createTitle")}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2}>
          <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
            <TextField label={t("projectSettings.cardTypes.editor.name")} value={name} onChange={(e) => setName(e.target.value)} fullWidth autoFocus />
            <Box component="label" sx={{ width: 36, height: 36, borderRadius: "50%", bgcolor: color, flexShrink: 0, cursor: "pointer", border: "2px solid rgba(0,0,0,0.2)" }}>
              <input
                type="color"
                aria-label={t("projectSettings.cardTypes.editor.color")}
                value={color}
                onChange={(e) => setColor(e.target.value)}
                style={{ opacity: 0, width: "100%", height: "100%", cursor: "pointer", border: 0, padding: 0 }}
              />
            </Box>
          </Stack>
          <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
            <TextField select label={t("projectSettings.cardTypes.editor.level")} value={level} onChange={(e) => setLevel(e.target.value)} fullWidth>
              {levels.map((l) => (
                <MenuItem key={l.id} value={String(l.id)}>
                  {levelLabel(l)}
                </MenuItem>
              ))}
              {(!editing || level === MARKER) && <MenuItem value={MARKER}>{t("projectSettings.cardTypes.editor.marker")}</MenuItem>}
            </TextField>
            <TextField select label={t("projectSettings.cardTypes.editor.scope")} value={scope} onChange={(e) => setScope(e.target.value as Scope)} fullWidth>
              <MenuItem value="Project">{t("projectSettings.cardTypes.editor.scopes.project")}</MenuItem>
              <MenuItem value="Program">{t("projectSettings.cardTypes.editor.scopes.program")}</MenuItem>
              <MenuItem value="Both">{t("projectSettings.cardTypes.editor.scopes.both")}</MenuItem>
            </TextField>
          </Stack>
          <Typography variant="caption" sx={{ color: "text.secondary", mt: -1 }}>
            {rank === 0 ? t("projectSettings.cardTypes.editor.workHint") : container ? t("projectSettings.cardTypes.editor.containerHint") : t("projectSettings.cardTypes.editor.markerHint")}
          </Typography>

          {container && (
            <>
              <FormControlLabel
                control={<Switch checked={plannable} onChange={(e) => setPlannable(e.target.checked)} />}
                label={t("projectSettings.cardTypes.editor.plannable")}
              />
              <FormControlLabel
                control={<Switch checked={rollUp} onChange={(e) => setRollUp(e.target.checked)} />}
                label={t("projectSettings.cardTypes.editor.rollUp")}
              />
              <FormControlLabel
                control={<Switch checked={withinDates} onChange={(e) => setWithinDates(e.target.checked)} />}
                label={t("projectSettings.cardTypes.editor.withinDates")}
              />
              <Autocomplete
                multiple
                options={childOptions.map((ct) => ct.type as number)}
                value={allowed.filter((id) => childOptions.some((ct) => ct.type === id))}
                onChange={(_, v) => setAllowed(v)}
                getOptionLabel={(id) => {
                  const ct = types.find((x) => x.type === id);
                  return ct ? typeLabel(ct) : String(id);
                }}
                renderInput={(params) => (
                  <TextField {...params} label={t("projectSettings.cardTypes.editor.allowed")} helperText={t("projectSettings.cardTypes.editor.allowedHint")} />
                )}
              />
            </>
          )}

          <FormControlLabel
            control={<Switch checked={checklist} onChange={(e) => setChecklist(e.target.checked)} />}
            label={t("projectSettings.cardTypes.checklistBlocksClose")}
          />
          {editing && (
            <FormControlLabel
              control={<Switch checked={retired} onChange={(e) => setRetired(e.target.checked)} />}
              label={t("projectSettings.cardTypes.editor.retired")}
            />
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={saving}>
          {t("common.cancel")}
        </Button>
        <Button variant="contained" onClick={save} disabled={saving || !name.trim()}>
          {t("common.save")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
