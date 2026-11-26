import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Box,
  Button,
  Chip,
  FormControlLabel,
  IconButton,
  List,
  ListItem,
  ListItemText,
  Stack,
  Switch,
  Tooltip,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import EditIcon from "@mui/icons-material/Edit";
import {
  useCreateCardTypeMutation,
  useDeleteCardTypeMutation,
  useGetCardLevelsQuery,
  useGetCardTypesQuery,
  useSetCardTypeHiddenMutation,
  useUpdateCardTypeMutation,
} from "../store/api";
import type { CardTypeDefinitionDto, UpsertCardTypeDto } from "../types";
import CardTypeChip from "./CardTypeChip";
import CardTypeEditorDialog from "./CardTypeEditorDialog";
import { apiErrorMessage } from "../apiError";
import { seededName } from "../labels";

/**
 * A project's card types (project admins): every type it can see, by level, with what each does.
 * The project's own types are created, edited and deleted here; a built-in or a type inherited
 * from a program above can be hidden from this project's pickers instead (Specs/CardHierarchy.md,
 * "Types that behave the same"). Custom types are inherited by projects under this one.
 */
export default function CardTypesSettings({
  projectId,
  onError,
}: {
  projectId: number;
  onError: (message: string) => void;
}) {
  const { data: types = [] } = useGetCardTypesQuery(projectId);
  const { data: levels = [] } = useGetCardLevelsQuery();
  const [createType] = useCreateCardTypeMutation();
  const [updateType] = useUpdateCardTypeMutation();
  const [deleteType] = useDeleteCardTypeMutation();
  const [setHidden] = useSetCardTypeHiddenMutation();
  const { t } = useTranslation();
  // The type being edited, "new" while creating one, or null with no dialog open.
  const [editing, setEditing] = useState<CardTypeDefinitionDto | "new" | null>(null);

  const run = async (fn: () => Promise<unknown>) => {
    try {
      await fn();
    } catch (e) {
      onError(apiErrorMessage(e));
      throw e;
    }
  };

  const levelName = (type: CardTypeDefinitionDto) => {
    if (type.levelId == null) return t("projectSettings.cardTypes.editor.marker");
    const level = levels.find((l) => l.id === type.levelId);
    return level ? seededName(level.name, level.nameKey) : type.levelName ?? "";
  };
  const own = (type: CardTypeDefinitionDto) => type.projectId === projectId;

  // By level, highest first, then markers; the server's order within a level.
  const ordered = [...types].sort((a, b) => (b.level ?? -1) - (a.level ?? -1));

  const save = (body: UpsertCardTypeDto) =>
    run(() =>
      editing === "new"
        ? createType({ projectId, body }).unwrap()
        : updateType({ projectId, typeId: (editing as CardTypeDefinitionDto).type, body }).unwrap(),
    );

  return (
    <Box sx={{ maxWidth: 720 }}>
      <Typography variant="body2" sx={{ color: "text.secondary", mb: 2 }}>
        {t("projectSettings.cardTypes.intro")}
      </Typography>

      <List dense disablePadding>
        {ordered.map((type) => (
          <ListItem
            key={type.type}
            disableGutters
            secondaryAction={
              own(type) ? (
                <Stack direction="row" spacing={0.5}>
                  <Tooltip title={t("projectSettings.cardTypes.edit")}>
                    <IconButton size="small" onClick={() => setEditing(type)} aria-label={t("projectSettings.cardTypes.editType")}>
                      <EditIcon fontSize="small" />
                    </IconButton>
                  </Tooltip>
                  <Tooltip title={t("common.delete")}>
                    <IconButton
                      size="small"
                      onClick={() => run(() => deleteType({ projectId, typeId: type.type }).unwrap()).catch(() => {})}
                      aria-label={t("projectSettings.cardTypes.deleteType")}
                    >
                      <DeleteOutlineIcon fontSize="small" />
                    </IconButton>
                  </Tooltip>
                </Stack>
              ) : (
                <Tooltip title={type.isHidden && !type.hiddenHere ? t("projectSettings.cardTypes.hiddenAbove") : ""}>
                  <span>
                    <FormControlLabel
                      sx={{ mr: 0 }}
                      control={
                        <Switch
                          size="small"
                          checked={!type.isHidden}
                          disabled={type.isHidden && !type.hiddenHere}
                          onChange={(e) =>
                            run(() => setHidden({ projectId, typeId: type.type, hidden: !e.target.checked }).unwrap()).catch(() => {})
                          }
                        />
                      }
                      label={<Typography variant="caption">{t("projectSettings.cardTypes.shown")}</Typography>}
                    />
                  </span>
                </Tooltip>
              )
            }
          >
            <CardTypeChip card={{ type: type.type, typeName: type.name, typeNameKey: type.nameKey, typeColor: type.color }} sx={{ mr: 1 }} />
            <ListItemText
              secondary={
                <Stack direction="row" spacing={0.5} component="span" sx={{ flexWrap: "wrap", alignItems: "center" }}>
                  <span>{levelName(type)}</span>
                  {type.plannable && <Chip size="small" variant="outlined" label={t("projectSettings.cardTypes.flags.plannable")} />}
                  {type.checklistBlocksClose && <Chip size="small" variant="outlined" label={t("projectSettings.cardTypes.flags.checklist")} />}
                  {type.isRetired && <Chip size="small" variant="outlined" label={t("projectSettings.cardTypes.flags.retired")} />}
                  {!own(type) && !type.isBuiltIn && <Chip size="small" variant="outlined" label={t("projectSettings.cardTypes.flags.inherited")} />}
                </Stack>
              }
            />
          </ListItem>
        ))}
      </List>

      <Button startIcon={<AddIcon />} onClick={() => setEditing("new")} sx={{ mt: 2 }}>
        {t("projectSettings.cardTypes.add")}
      </Button>

      {editing && (
        <CardTypeEditorDialog
          type={editing === "new" ? undefined : editing}
          types={types}
          levels={levels}
          onSave={save}
          onClose={() => setEditing(null)}
        />
      )}
    </Box>
  );
}
