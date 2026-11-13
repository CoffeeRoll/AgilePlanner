import { Fragment, useState } from "react";
import { useTranslation } from "react-i18next";
import { Box, Button, Chip, IconButton, Stack, Tooltip, Typography } from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import CancelIcon from "@mui/icons-material/Cancel";
import CloseIcon from "@mui/icons-material/Close";
import ClauseEditor from "./ClauseEditor";
import {
  addAlternative,
  addClause,
  addGroup,
  addToAlternative,
  clauseAt,
  removeClause,
  removeNode,
  replaceClause,
  type ClausePath,
} from "../../searchQuery";
import { chipLabel, sortLabel } from "../../searchLabels";
import type { SearchFieldDto, SearchFilterDto, SearchNodeDto } from "../../types";

interface Props {
  filter: SearchFilterDto;
  fields: SearchFieldDto[];
  onChange: (filter: SearchFilterDto) => void;
}

/** What the open editor will do when applied. */
type Editing =
  | { kind: "edit"; path: ClausePath; anchor: HTMLElement }
  | { kind: "add"; anchor: HTMLElement }
  | { kind: "group"; anchor: HTMLElement }
  | { kind: "alternative"; group: number; anchor: HTMLElement }
  | { kind: "addTo"; group: number; alternative: number; anchor: HTMLElement };

/**
 * The search as chips (Specs/AdvancedSearch.md D3): one per clause, and an "any of" group as a
 * bordered box of alternative rows joined by "or". Every chip is a button that opens its editor,
 * and Backspace or Delete on a focused chip removes it.
 */
export default function SearchChips({ filter, fields, onChange }: Props) {
  const { t } = useTranslation();
  const [editing, setEditing] = useState<Editing | null>(null);

  const apply = (clause: SearchNodeDto) => {
    if (!editing) return;
    switch (editing.kind) {
      case "edit":
        onChange(replaceClause(filter, editing.path, clause));
        break;
      case "add":
        onChange(addClause(filter, clause));
        break;
      case "group":
        onChange(addGroup(filter, clause));
        break;
      case "alternative":
        onChange(addAlternative(filter, editing.group, clause));
        break;
      case "addTo":
        onChange(addToAlternative(filter, editing.group, editing.alternative, clause));
        break;
    }
    setEditing(null);
  };

  const clause = (node: SearchNodeDto, path: ClausePath) => {
    const label = chipLabel(node, fields);
    return (
      <Chip
        key={`${path.index}.${path.alternative ?? ""}.${path.inner ?? ""}`}
        label={label}
        variant="outlined"
        color={node.negate ? "warning" : "default"}
        onClick={(e) => setEditing({ kind: "edit", path, anchor: e.currentTarget })}
        onDelete={() => onChange(removeClause(filter, path))}
        aria-label={t("search.chip.edit", { label })}
      />
    );
  };

  return (
    <Stack spacing={1}>
      <Stack direction="row" useFlexGap spacing={1} sx={{ flexWrap: "wrap", alignItems: "center" }}>
        {filter.all.map((node, index) =>
          node.any ? (
            <Box
              key={`group.${index}`}
              role="group"
              aria-label={t("search.chips.anyOf")}
              sx={{ border: 1, borderColor: "divider", borderRadius: 1, px: 1, py: 0.5, display: "flex", flexDirection: "column", gap: 0.5 }}
            >
              <Stack direction="row" sx={{ alignItems: "center", justifyContent: "space-between" }}>
                <Typography variant="caption" sx={{ color: "text.secondary" }}>
                  {t("search.chips.anyOf")}
                </Typography>
                <Tooltip title={t("search.chips.removeGroup")}>
                  <IconButton size="small" aria-label={t("search.chips.removeGroup")} onClick={() => onChange(removeNode(filter, index))}>
                    <CloseIcon fontSize="small" />
                  </IconButton>
                </Tooltip>
              </Stack>
              {node.any.map((alternative, a) => (
                <Fragment key={a}>
                  {a > 0 && (
                    <Typography variant="caption" sx={{ fontWeight: 600, textTransform: "uppercase" }}>
                      {t("search.chips.or")}
                    </Typography>
                  )}
                  <Stack direction="row" useFlexGap spacing={0.5} sx={{ flexWrap: "wrap", alignItems: "center" }}>
                    {alternative.all.map((inner, i) => clause(inner, { index, alternative: a, inner: i }))}
                    <Tooltip title={t("search.chips.addToAlternative")}>
                      <IconButton
                        size="small"
                        aria-label={t("search.chips.addToAlternative")}
                        onClick={(e) => setEditing({ kind: "addTo", group: index, alternative: a, anchor: e.currentTarget })}
                      >
                        <AddIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  </Stack>
                </Fragment>
              ))}
              <Box>
                <Button size="small" onClick={(e) => setEditing({ kind: "alternative", group: index, anchor: e.currentTarget })}>
                  {t("search.chips.addAlternative")}
                </Button>
              </Box>
            </Box>
          ) : (
            clause(node, { index })
          ),
        )}
        <Button size="small" startIcon={<AddIcon />} onClick={(e) => setEditing({ kind: "add", anchor: e.currentTarget })}>
          {t("search.chips.addFilter")}
        </Button>
        <Button size="small" onClick={(e) => setEditing({ kind: "group", anchor: e.currentTarget })}>
          {t("search.chips.addGroup")}
        </Button>
      </Stack>
      {filter.all.length === 0 && (
        <Typography variant="body2" sx={{ color: "text.secondary" }}>
          {t("search.chips.empty")}
        </Typography>
      )}
      {filter.sort.length > 0 && (
        <Box>
          <Chip
            size="small"
            label={sortLabel(filter.sort, fields)}
            onDelete={() => onChange({ ...filter, sort: [] })}
            deleteIcon={<CancelIcon titleAccess={t("search.chips.removeSort")} />}
          />
        </Box>
      )}
      {editing && (
        <ClauseEditor
          anchor={editing.anchor}
          fields={fields}
          initial={editing.kind === "edit" ? clauseAt(filter, editing.path) : undefined}
          onApply={apply}
          onRemove={
            editing.kind === "edit"
              ? () => {
                  onChange(removeClause(filter, editing.path));
                  setEditing(null);
                }
              : undefined
          }
          onClose={() => setEditing(null)}
        />
      )}
    </Stack>
  );
}
