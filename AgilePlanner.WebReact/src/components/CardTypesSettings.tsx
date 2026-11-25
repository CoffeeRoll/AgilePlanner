import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Box,
  Button,
  Divider,
  FormControlLabel,
  IconButton,
  List,
  ListItem,
  ListItemText,
  MenuItem,
  Stack,
  Switch,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import EditIcon from "@mui/icons-material/Edit";
import CheckIcon from "@mui/icons-material/Check";
import CloseIcon from "@mui/icons-material/Close";
import {
  useGetCardTypesQuery,
  useCreateCardTypeMutation,
  useUpdateCardTypeMutation,
  useDeleteCardTypeMutation,
} from "../store/api";
import type { UpsertCardTypeDto } from "../types";
import CardTypeChip from "./CardTypeChip";
import { apiErrorMessage } from "../apiError";

/** The base kinds. Each holds catalog keys, named labelKey and hintKey so that code still reading
 * `.label` stops compiling instead of showing a key. */
const KINDS = [
  { value: "WorkItem", labelKey: "projectSettings.cardTypes.kinds.workItem", hintKey: "projectSettings.cardTypes.kinds.workItemHint" },
  { value: "Container", labelKey: "projectSettings.cardTypes.kinds.container", hintKey: "projectSettings.cardTypes.kinds.containerHint" },
  { value: "Marker", labelKey: "projectSettings.cardTypes.kinds.marker", hintKey: "projectSettings.cardTypes.kinds.markerHint" },
] as const satisfies readonly { value: "WorkItem" | "Container" | "Marker"; labelKey: string; hintKey: string }[];

/** A small round swatch wrapping a native color input. */
function ColorSwatch({ value, onChange }: { value: string; onChange: (hex: string) => void }) {
  const { t } = useTranslation();
  return (
    <Box
      component="label"
      sx={{
        width: 28,
        height: 28,
        borderRadius: "50%",
        bgcolor: value,
        cursor: "pointer",
        flexShrink: 0,
        border: "2px solid rgba(0,0,0,0.2)",
        display: "block",
      }}
    >
      <input
        type="color"
        aria-label={t("projectSettings.cardTypes.color")}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        style={{ opacity: 0, width: "100%", height: "100%", cursor: "pointer", border: 0, padding: 0 }}
      />
    </Box>
  );
}

/**
 * Manage a project's custom card types (project admins). Built-ins are shown read-only; custom
 * types can be created (picking a base kind that presets capabilities), renamed/recolored, and
 * deleted when no card uses them. Custom types are inherited by projects under this one.
 */
export default function CardTypesSettings({
  projectId,
  onError,
}: {
  projectId: number;
  onError: (message: string) => void;
}) {
  const { data: types = [] } = useGetCardTypesQuery(projectId);
  const [createType] = useCreateCardTypeMutation();
  const [updateType] = useUpdateCardTypeMutation();
  const [deleteType] = useDeleteCardTypeMutation();
  const { t } = useTranslation();

  const [name, setName] = useState("");
  const [kind, setKind] = useState<"WorkItem" | "Container" | "Marker">("WorkItem");
  const [color, setColor] = useState("#5C6BC0");

  const [editing, setEditing] = useState<{ id: number; name: string; color: string } | null>(null);

  const builtins = types.filter((type) => type.isBuiltIn);
  const customs = types.filter((type) => !type.isBuiltIn);

  const kindLabel = (value: string) => {
    const known = KINDS.find((k) => k.value === value);
    return known ? t(known.labelKey) : value;
  };
  const kindHint = (value: string) => {
    const known = KINDS.find((k) => k.value === value);
    return known ? t(known.hintKey) : null;
  };

  const run = async (fn: () => Promise<unknown>) => {
    try {
      await fn();
    } catch (e) {
      onError(apiErrorMessage(e));
    }
  };

  const create = () =>
    run(async () => {
      if (!name.trim()) return;
      const body: UpsertCardTypeDto = { name: name.trim(), kind, color };
      await createType({ projectId, body }).unwrap();
      setName("");
      setColor("#5C6BC0");
      setKind("WorkItem");
    });

  const saveEdit = () =>
    run(async () => {
      if (!editing || !editing.name.trim()) return;
      await updateType({ projectId, typeId: editing.id, body: { name: editing.name.trim(), color: editing.color } }).unwrap();
      setEditing(null);
    });

  return (
    <Box sx={{ maxWidth: 560 }}>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        {t("projectSettings.cardTypes.intro")}
      </Typography>

      <Typography variant="subtitle2" gutterBottom>
        {t("projectSettings.cardTypes.builtIn")}
      </Typography>
      <Stack
        direction="row"
        spacing={1}
        useFlexGap
        sx={{
          flexWrap: "wrap",
          mb: 3
        }}>
        {builtins.map((type) => (
          <CardTypeChip key={type.type} card={{ type: type.type, typeName: type.name, typeNameKey: type.nameKey, typeColor: type.color }} />
        ))}
      </Stack>

      <Typography variant="subtitle2" gutterBottom>
        {t("projectSettings.cardTypes.custom")}
      </Typography>
      {customs.length === 0 ? (
        <Typography variant="body2" sx={{
          color: "text.secondary"
        }}>
          {t("projectSettings.cardTypes.noCustom")}
        </Typography>
      ) : (
        <List dense disablePadding>
          {customs.map((type) =>
            editing?.id === type.type ? (
              <ListItem key={type.type} disableGutters sx={{ gap: 1 }}>
                <ColorSwatch value={editing.color} onChange={(c) => setEditing({ ...editing, color: c })} />
                <TextField
                  size="small"
                  value={editing.name}
                  onChange={(e) => setEditing({ ...editing, name: e.target.value })}
                  onKeyDown={(e) => e.key === "Enter" && saveEdit()}
                  sx={{ flexGrow: 1 }}
                />
                <Tooltip title={t("common.save")}>
                  <IconButton size="small" onClick={saveEdit} aria-label={t("projectSettings.cardTypes.saveType")}>
                    <CheckIcon fontSize="small" />
                  </IconButton>
                </Tooltip>
                <Tooltip title={t("common.cancel")}>
                  <IconButton size="small" onClick={() => setEditing(null)} aria-label={t("common.cancel")}>
                    <CloseIcon fontSize="small" />
                  </IconButton>
                </Tooltip>
              </ListItem>
            ) : (
              <ListItem
                key={type.type}
                disableGutters
                secondaryAction={
                  <Stack direction="row" spacing={0.5}>
                    <Tooltip title={t("projectSettings.cardTypes.edit")}>
                      <IconButton size="small" onClick={() => setEditing({ id: type.type, name: type.name, color: type.color })} aria-label={t("projectSettings.cardTypes.editType")}>
                        <EditIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                    <Tooltip title={t("common.delete")}>
                      <IconButton
                        size="small"
                        onClick={() => run(() => deleteType({ projectId, typeId: type.type }).unwrap())}
                        aria-label={t("projectSettings.cardTypes.deleteType")}
                      >
                        <DeleteOutlineIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  </Stack>
                }
              >
                <CardTypeChip card={{ type: type.type, typeName: type.name, typeColor: type.color }} sx={{ mr: 1 }} />
                <ListItemText secondary={kindLabel(type.kind)} />
                <FormControlLabel
                  sx={{ mr: 10 }}
                  control={
                    <Switch
                      size="small"
                      checked={type.checklistBlocksClose}
                      onChange={(e) =>
                        run(() =>
                          updateType({
                            projectId,
                            typeId: type.type,
                            body: { name: type.name, color: type.color, checklistBlocksClose: e.target.checked },
                          }).unwrap(),
                        )
                      }
                    />
                  }
                  label={<Typography variant="caption">{t("projectSettings.cardTypes.checklistBlocksClose")}</Typography>}
                />
              </ListItem>
            ),
          )}
        </List>
      )}

      <Divider sx={{ my: 2 }} />

      <Typography variant="subtitle2" gutterBottom>
        {t("projectSettings.cardTypes.add")}
      </Typography>
      <Stack
        direction="row"
        spacing={1}
        useFlexGap
        sx={{
          alignItems: "center",
          flexWrap: "wrap"
        }}>
        <ColorSwatch value={color} onChange={setColor} />
        <TextField
          size="small"
          label={t("projectSettings.cardTypes.name")}
          placeholder={t("projectSettings.cardTypes.namePlaceholder")}
          value={name}
          onChange={(e) => setName(e.target.value)}
          onKeyDown={(e) => e.key === "Enter" && create()}
        />
        <TextField
          select
          size="small"
          label={t("projectSettings.cardTypes.kind")}
          value={kind}
          onChange={(e) => setKind(e.target.value as typeof kind)}
          sx={{ minWidth: 150 }}
        >
          {KINDS.map((k) => (
            <MenuItem key={k.value} value={k.value}>
              {t(k.labelKey)}
            </MenuItem>
          ))}
        </TextField>
        <Button variant="contained" disabled={!name.trim()} onClick={create}>
          {t("common.add")}
        </Button>
      </Stack>
      <Typography
        variant="caption"
        sx={{
          color: "text.secondary",
          display: "block",
          mt: 0.5
        }}>
        {kindHint(kind)}
      </Typography>
    </Box>
  );
}
