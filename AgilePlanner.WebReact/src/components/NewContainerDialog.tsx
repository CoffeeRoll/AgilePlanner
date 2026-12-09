import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Button,
  DialogActions,
  DialogContent,
  DialogTitle,
  MenuItem,
  Stack,
  TextField,
} from "@mui/material";
import { useCreateCardMutation } from "../store/api";
import type { CardDto, CardTypeDefinitionDto } from "../types";
import { canParent } from "../hierarchy";
import { cardRef, seededName } from "../labels";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "./ResponsiveDialog";

interface Props {
  projectId: number;
  /** The level's name, for the title: "New Epic". */
  levelName: string;
  /** The container types on that level the project offers. */
  types: readonly CardTypeDefinitionDto[];
  /** Every type of the project, to read what each possible parent may hold. */
  allTypes: readonly CardTypeDefinitionDto[];
  /** The project's containers, the possible parents. */
  containers: readonly CardDto[];
  onCreated: (card: CardDto) => void;
  onClose: () => void;
}

/**
 * A new container from the Containers page's "New" button (Specs/SprintAndContainerPages.md,
 * "The \"New\" button"): its title, its type when the level has several, and the container it goes
 * in, from those the one rule lets hold it (hierarchy.ts).
 *
 * The spec names the quick-add dialog. That dialog places a card in a sprint, a board cell or an
 * epic, and its rules take a container out of an epic, as the server once did, so it cannot put a
 * feature in an epic. A parent picker in its place would change every quick add in the product,
 * so a container gets this smaller form instead.
 */
export default function NewContainerDialog({ projectId, levelName, types, allTypes, containers, onCreated, onClose }: Props) {
  const { t } = useTranslation();
  const [createCard, { isLoading: saving }] = useCreateCardMutation();
  const [title, setTitle] = useState("");
  const [typeChoice, setTypeChoice] = useState<number | null>(null);
  const [parent, setParent] = useState<number | "none">("none");
  const [error, setError] = useState<string | null>(null);

  const type = types.find((x) => x.type === typeChoice) ?? types[0];
  const typeOf = (c: CardDto) => allTypes.find((x) => x.type === c.type);
  // Higher levels first, then by number, as the outline lists them.
  const parents = !type
    ? []
    : containers
        .filter((c) => {
          const holder = typeOf(c);
          return !!holder && canParent(type, holder, "SameProject");
        })
        .sort((a, b) => (b.levelRank ?? 0) - (a.levelRank ?? 0) || a.number - b.number);
  // A parent the chosen type may not go in is dropped rather than sent to be refused.
  const parentId = parent !== "none" && parents.some((p) => p.id === parent) ? parent : null;

  const create = async () => {
    if (!title.trim() || !type) return;
    setError(null);
    try {
      const created = await createCard({ projectId, title: title.trim(), type: type.type, parentId }).unwrap();
      onCreated(created);
      onClose();
    } catch (e) {
      setError(apiErrorMessage(e, t("epics.new.failed")));
    }
  };

  return (
    <ResponsiveDialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t("epics.new.level", { level: levelName })}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2} sx={{ mt: 0.5 }}>
          {error && <Alert severity="error">{error}</Alert>}
          <TextField
            label={t("epics.new.title")}
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter") {
                e.preventDefault();
                void create();
              }
            }}
            autoFocus
            required
            fullWidth
          />
          {types.length > 1 && (
            <TextField
              select
              label={t("epics.containers.type")}
              value={type?.type ?? ""}
              onChange={(e) => setTypeChoice(Number(e.target.value))}
            >
              {types.map((x) => (
                <MenuItem key={x.type} value={x.type}>
                  {seededName(x.name, x.nameKey)}
                </MenuItem>
              ))}
            </TextField>
          )}
          {parents.length > 0 && (
            <TextField
              select
              label={t("epics.new.parent")}
              value={parentId ?? "none"}
              onChange={(e) => setParent(e.target.value === "none" ? "none" : Number(e.target.value))}
            >
              <MenuItem value="none">{t("epics.containers.noContainer")}</MenuItem>
              {parents.map((p) => (
                <MenuItem key={p.id} value={p.id}>
                  {cardRef(p)} · {p.title}
                </MenuItem>
              ))}
            </TextField>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t("common.cancel")}</Button>
        <Button variant="contained" onClick={create} disabled={saving || !title.trim() || !type}>
          {saving ? t("epics.new.creating") : t("epics.new.create")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
