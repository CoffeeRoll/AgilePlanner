import { useState } from "react";
import {
  Box,
  Button,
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

const KINDS: { value: "WorkItem" | "Container" | "Marker"; label: string; hint: string }[] = [
  { value: "WorkItem", label: "Work item", hint: "Real work - schedulable onto sprints and the board (like Task or Bug)." },
  { value: "Container", label: "Container", hint: "Groups other cards and rolls up their completion (like Epic). Not scheduled." },
  { value: "Marker", label: "Marker", hint: "A single-date marker on the timeline (like Milestone). Never on the board." },
];

/** A small round swatch wrapping a native color input. */
function ColorSwatch({ value, onChange }: { value: string; onChange: (hex: string) => void }) {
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
        aria-label="Type color"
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

  const [name, setName] = useState("");
  const [kind, setKind] = useState<"WorkItem" | "Container" | "Marker">("WorkItem");
  const [color, setColor] = useState("#5C6BC0");

  const [editing, setEditing] = useState<{ id: number; name: string; color: string } | null>(null);

  const builtins = types.filter((t) => t.isBuiltIn);
  const customs = types.filter((t) => !t.isBuiltIn);

  const run = async (fn: () => Promise<unknown>) => {
    try {
      await fn();
    } catch (e) {
      const detail = (e as { data?: unknown })?.data;
      onError(typeof detail === "string" ? detail : "Something went wrong.");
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
        The card types available in this project. Custom types are inherited by every project under
        this one in the program hierarchy.
      </Typography>

      <Typography variant="subtitle2" gutterBottom>
        Built-in types
      </Typography>
      <Stack
        direction="row"
        spacing={1}
        useFlexGap
        sx={{
          flexWrap: "wrap",
          mb: 3
        }}>
        {builtins.map((t) => (
          <CardTypeChip key={t.type} card={{ type: t.type, typeName: t.name, typeColor: t.color }} />
        ))}
      </Stack>

      <Typography variant="subtitle2" gutterBottom>
        Custom types
      </Typography>
      {customs.length === 0 ? (
        <Typography variant="body2" sx={{
          color: "text.secondary"
        }}>
          No custom types yet.
        </Typography>
      ) : (
        <List dense disablePadding>
          {customs.map((t) =>
            editing?.id === t.type ? (
              <ListItem key={t.type} disableGutters sx={{ gap: 1 }}>
                <ColorSwatch value={editing.color} onChange={(c) => setEditing({ ...editing, color: c })} />
                <TextField
                  size="small"
                  value={editing.name}
                  onChange={(e) => setEditing({ ...editing, name: e.target.value })}
                  onKeyDown={(e) => e.key === "Enter" && saveEdit()}
                  sx={{ flexGrow: 1 }}
                />
                <Tooltip title="Save">
                  <IconButton size="small" onClick={saveEdit} aria-label="Save type">
                    <CheckIcon fontSize="small" />
                  </IconButton>
                </Tooltip>
                <Tooltip title="Cancel">
                  <IconButton size="small" onClick={() => setEditing(null)} aria-label="Cancel">
                    <CloseIcon fontSize="small" />
                  </IconButton>
                </Tooltip>
              </ListItem>
            ) : (
              <ListItem
                key={t.type}
                disableGutters
                secondaryAction={
                  <Stack direction="row" spacing={0.5}>
                    <Tooltip title="Edit">
                      <IconButton size="small" onClick={() => setEditing({ id: t.type, name: t.name, color: t.color })} aria-label="Edit type">
                        <EditIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                    <Tooltip title="Delete">
                      <IconButton
                        size="small"
                        onClick={() => run(() => deleteType({ projectId, typeId: t.type }).unwrap())}
                        aria-label="Delete type"
                      >
                        <DeleteOutlineIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  </Stack>
                }
              >
                <CardTypeChip card={{ type: t.type, typeName: t.name, typeColor: t.color }} sx={{ mr: 1 }} />
                <ListItemText secondary={KINDS.find((k) => k.value === t.kind)?.label ?? t.kind} />
              </ListItem>
            ),
          )}
        </List>
      )}

      <Divider sx={{ my: 2 }} />

      <Typography variant="subtitle2" gutterBottom>
        Add a type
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
          label="Name"
          placeholder="e.g. Spike"
          value={name}
          onChange={(e) => setName(e.target.value)}
          onKeyDown={(e) => e.key === "Enter" && create()}
        />
        <TextField
          select
          size="small"
          label="Base kind"
          value={kind}
          onChange={(e) => setKind(e.target.value as typeof kind)}
          sx={{ minWidth: 150 }}
        >
          {KINDS.map((k) => (
            <MenuItem key={k.value} value={k.value}>
              {k.label}
            </MenuItem>
          ))}
        </TextField>
        <Button variant="contained" disabled={!name.trim()} onClick={create}>
          Add
        </Button>
      </Stack>
      <Typography
        variant="caption"
        sx={{
          color: "text.secondary",
          display: "block",
          mt: 0.5
        }}>
        {KINDS.find((k) => k.value === kind)?.hint}
      </Typography>
    </Box>
  );
}
