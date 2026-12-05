import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Box,
  Button,
  Chip,
  Divider,
  IconButton,
  List,
  ListItem,
  ListItemText,
  MenuItem,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import CheckIcon from "@mui/icons-material/Check";
import CloseIcon from "@mui/icons-material/Close";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import EditIcon from "@mui/icons-material/Edit";
import {
  useAddCardLevelMutation,
  useDeleteCardLevelMutation,
  useGetBuiltInCardTypesQuery,
  useGetCardLevelsQuery,
  useRenameCardLevelMutation,
  useUpdateBuiltInCardTypeMutation,
} from "../store/api";
import type { CardTypeDefinitionDto, UpsertCardTypeDto } from "../types";
import CardTypeChip from "./CardTypeChip";
import CardTypeEditorDialog from "./CardTypeEditorDialog";
import { apiErrorMessage } from "../apiError";
import { levelPlural, seededName } from "../labels";

/** Where a new level goes: on top, or at a rank, pushing that level and the ones above it up. */
const ON_TOP = "top";

/**
 * The card hierarchy, application-wide (system admins): its levels, from work up, and the built-in
 * types (Specs/CardHierarchy.md). A level is added anywhere above work and renamed, but never
 * reordered; work stays at the bottom. The built-ins are edited like any type.
 */
export default function CardHierarchySettings() {
  const { t } = useTranslation();
  const { data: levels = [] } = useGetCardLevelsQuery();
  const { data: builtIns = [] } = useGetBuiltInCardTypesQuery();
  const [addLevel] = useAddCardLevelMutation();
  const [renameLevel] = useRenameCardLevelMutation();
  const [deleteLevel] = useDeleteCardLevelMutation();
  const [updateBuiltIn] = useUpdateBuiltInCardTypeMutation();
  const [error, setError] = useState<string | null>(null);
  const [newName, setNewName] = useState("");
  const [newPlural, setNewPlural] = useState("");
  const [newAt, setNewAt] = useState<string>(ON_TOP);
  const [renaming, setRenaming] = useState<{ id: number; name: string; plural: string } | null>(null);
  const [editing, setEditing] = useState<CardTypeDefinitionDto | null>(null);

  const run = async (fn: () => Promise<unknown>) => {
    try {
      setError(null);
      await fn();
    } catch (e) {
      setError(apiErrorMessage(e));
      throw e;
    }
  };

  const topFirst = [...levels].sort((a, b) => b.rank - a.rank);
  const add = () =>
    run(async () => {
      if (!newName.trim()) return;
      await addLevel({ name: newName.trim(), pluralName: newPlural.trim() || null, rank: newAt === ON_TOP ? null : Number(newAt) }).unwrap();
      setNewName("");
      setNewPlural("");
      setNewAt(ON_TOP);
    }).catch(() => {});

  return (
    <Box sx={{ maxWidth: 720 }}>
      <Typography variant="body2" sx={{ color: "text.secondary", mb: 2 }}>
        {t("systemSettings.hierarchy.intro")}
      </Typography>
      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      <Typography variant="subtitle2" gutterBottom>
        {t("systemSettings.hierarchy.levels")}
      </Typography>
      <List dense disablePadding>
        {topFirst.map((level) => (
          <ListItem
            key={level.id}
            disableGutters
            secondaryAction={
              renaming?.id === level.id ? (
                <Stack direction="row" spacing={0.5}>
                  <IconButton
                    size="small"
                    aria-label={t("common.save")}
                    onClick={() =>
                      run(() => renameLevel({ id: level.id, name: renaming.name, pluralName: renaming.plural }).unwrap())
                        .then(() => setRenaming(null))
                        .catch(() => {})
                    }
                  >
                    <CheckIcon fontSize="small" />
                  </IconButton>
                  <IconButton size="small" aria-label={t("common.cancel")} onClick={() => setRenaming(null)}>
                    <CloseIcon fontSize="small" />
                  </IconButton>
                </Stack>
              ) : (
                <Stack direction="row" spacing={0.5}>
                  <Tooltip title={t("systemSettings.hierarchy.rename")}>
                    <IconButton
                      size="small"
                      aria-label={t("systemSettings.hierarchy.rename")}
                      onClick={() => setRenaming({ id: level.id, name: seededName(level.name, level.nameKey), plural: levelPlural(level) })}
                    >
                      <EditIcon fontSize="small" />
                    </IconButton>
                  </Tooltip>
                  {level.rank > 0 && (
                    <Tooltip title={t("common.delete")}>
                      <IconButton
                        size="small"
                        aria-label={t("systemSettings.hierarchy.delete")}
                        onClick={() => run(() => deleteLevel(level.id).unwrap()).catch(() => {})}
                      >
                        <DeleteOutlineIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  )}
                </Stack>
              )
            }
          >
            {renaming?.id === level.id ? (
              <Stack direction="row" spacing={1} sx={{ mr: 10 }}>
                <TextField
                  size="small"
                  autoFocus
                  value={renaming.name}
                  onChange={(e) => setRenaming({ ...renaming, name: e.target.value })}
                  slotProps={{ htmlInput: { "aria-label": t("systemSettings.hierarchy.rename") } }}
                />
                <TextField
                  size="small"
                  value={renaming.plural}
                  onChange={(e) => setRenaming({ ...renaming, plural: e.target.value })}
                  slotProps={{ htmlInput: { "aria-label": t("systemSettings.hierarchy.plural") } }}
                />
              </Stack>
            ) : (
              <ListItemText
                primary={seededName(level.name, level.nameKey)}
                secondary={
                  level.rank === 0
                    ? t("systemSettings.hierarchy.workLevel")
                    : t("systemSettings.hierarchy.rankAndPlural", { rank: t("systemSettings.hierarchy.rank", { rank: level.rank }), plural: levelPlural(level) })
                }
              />
            )}
          </ListItem>
        ))}
      </List>
      <Stack direction="row" spacing={1} useFlexGap sx={{ mt: 1, flexWrap: "wrap", alignItems: "center" }}>
        <TextField size="small" label={t("systemSettings.hierarchy.newLevel")} value={newName} onChange={(e) => setNewName(e.target.value)} />
        <TextField size="small" label={t("systemSettings.hierarchy.plural")} value={newPlural} onChange={(e) => setNewPlural(e.target.value)} placeholder={newName.trim()} />
        <TextField select size="small" label={t("systemSettings.hierarchy.where")} value={newAt} onChange={(e) => setNewAt(e.target.value)} sx={{ minWidth: 180 }}>
          <MenuItem value={ON_TOP}>{t("systemSettings.hierarchy.onTop")}</MenuItem>
          {topFirst.filter((l) => l.rank > 0).map((l) => (
            <MenuItem key={l.id} value={String(l.rank)}>
              {t("systemSettings.hierarchy.below", { name: seededName(l.name, l.nameKey) })}
            </MenuItem>
          ))}
        </TextField>
        <Button variant="contained" onClick={add} disabled={!newName.trim()}>
          {t("common.add")}
        </Button>
      </Stack>

      <Divider sx={{ my: 3 }} />

      <Typography variant="subtitle2" gutterBottom>
        {t("systemSettings.hierarchy.builtIns")}
      </Typography>
      <List dense disablePadding>
        {builtIns.map((type) => (
          <ListItem
            key={type.type}
            disableGutters
            secondaryAction={
              <Tooltip title={t("projectSettings.cardTypes.edit")}>
                <IconButton size="small" aria-label={t("projectSettings.cardTypes.editType")} onClick={() => setEditing(type)}>
                  <EditIcon fontSize="small" />
                </IconButton>
              </Tooltip>
            }
          >
            <CardTypeChip card={{ type: type.type, typeName: type.name, typeNameKey: type.nameKey, typeColor: type.color }} sx={{ mr: 1 }} />
            <ListItemText
              secondary={
                <Stack direction="row" spacing={0.5} component="span" sx={{ flexWrap: "wrap", alignItems: "center" }}>
                  <span>
                    {type.levelId == null
                      ? t("projectSettings.cardTypes.editor.marker")
                      : seededName(type.levelName ?? "", type.levelNameKey)}
                  </span>
                  {type.plannable && <Chip size="small" variant="outlined" label={t("projectSettings.cardTypes.flags.plannable")} />}
                  {type.isRetired && <Chip size="small" variant="outlined" label={t("projectSettings.cardTypes.flags.retired")} />}
                </Stack>
              }
            />
          </ListItem>
        ))}
      </List>

      {editing && (
        <CardTypeEditorDialog
          type={editing}
          types={builtIns}
          levels={levels}
          onSave={(body: UpsertCardTypeDto) => run(() => updateBuiltIn({ typeId: editing.type, body }).unwrap())}
          onClose={() => setEditing(null)}
        />
      )}
    </Box>
  );
}
