import { useState, type KeyboardEvent } from "react";
import { useTranslation } from "react-i18next";
import { MenuItem, Stack, TableCell, TableRow, TextField } from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import { useCreateCardMutation } from "../store/api";
import type { CardDto, CardTypeDefinitionDto } from "../types";
import { apiErrorMessage } from "../apiError";
import { seededName } from "../labels";

interface Props {
  projectId: number;
  /** The open container it adds to. */
  container: CardDto;
  /** The types the container may hold, work types included. */
  types: readonly CardTypeDefinitionDto[];
  /** The table's columns, which the row spans. */
  columns: number;
  /** Its left padding, at the depth of what it adds. */
  indent: number;
  /** The outline row props: its level, focus and keys. */
  rowProps: Record<string, unknown>;
}

/**
 * "+ Add to {name}", the last row of an open container in the outline
 * (Specs/SprintAndContainerPages.md, "Adding inside a container"): a title and a type, which
 * Enter creates in the container. The box stays open for the next one, as the planning page's add
 * box does, so an epic is broken into features, and a feature into stories, in one place.
 *
 * The type offered first is a container when the container may hold one, since breaking down is
 * what this row is for, and otherwise the first type of work.
 */
export default function OutlineAddRow({ projectId, container, types, columns, indent, rowProps }: Props) {
  const { t } = useTranslation();
  const [createCard, { isLoading: saving }] = useCreateCardMutation();
  const [title, setTitle] = useState("");
  const [typeChoice, setTypeChoice] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const offered = types.find((x) => x.kind === "Container") ?? types.find((x) => x.schedulable) ?? types[0];
  const type = types.find((x) => x.type === typeChoice) ?? offered;

  const add = () => {
    if (!title.trim() || !type || saving) return;
    setError(null);
    createCard({ projectId, title: title.trim(), type: type.type, parentId: container.id })
      .unwrap()
      .then(() => setTitle(""))
      .catch((e: unknown) => setError(apiErrorMessage(e, t("epics.add.failed"))));
  };
  const onKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key !== "Enter") return;
    e.preventDefault();
    add();
  };

  if (!type) return null;
  return (
    <TableRow {...rowProps}>
      <TableCell colSpan={columns} sx={{ pl: indent, py: 0.5 }}>
        <Stack direction="row" spacing={1} sx={{ alignItems: "flex-start" }}>
          <AddIcon fontSize="small" sx={{ color: "text.secondary", mt: 0.75 }} />
          <TextField
            size="small"
            variant="standard"
            placeholder={t("epics.add.placeholder", { name: container.title })}
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            onKeyDown={onKeyDown}
            error={error != null}
            helperText={error}
            slotProps={{ htmlInput: { "aria-label": t("epics.add.label", { name: container.title }) } }}
            sx={{ flexGrow: 1, minWidth: 120 }}
          />
          {types.length > 1 && (
            <TextField
              select
              size="small"
              variant="standard"
              value={type.type}
              onChange={(e) => setTypeChoice(Number(e.target.value))}
              // The name goes on the element that has the combobox role, not on the hidden input.
              slotProps={{ select: { SelectDisplayProps: { "aria-label": t("epics.add.type", { name: container.title }) } as object } }}
              sx={{ minWidth: 110 }}
            >
              {types.map((x) => (
                <MenuItem key={x.type} value={x.type}>
                  {seededName(x.name, x.nameKey)}
                </MenuItem>
              ))}
            </TextField>
          )}
        </Stack>
      </TableCell>
    </TableRow>
  );
}
