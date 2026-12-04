import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Autocomplete, Box, TextField, Typography } from "@mui/material";
import { useSearchCardsQuery } from "../../store/api";
import { useDebounced } from "../../hooks/useDebounced";
import { SprintStatus, type CardDto, type SprintDto } from "../../types";
import { cardRef } from "../../labels";
import { DEFAULT_DEPTH, sameScope, type DependencyScope } from "../../dependencies/scope";

interface Option {
  key: string;
  group: string;
  label: string;
  hint?: string;
  scope: DependencyScope;
}

interface Props {
  projectId: number;
  value: DependencyScope;
  /** The scope's own title, from the graph, for a card the lists here do not hold. */
  title: string;
  sprints: readonly SprintDto[];
  containers: readonly CardDto[];
  showSprints: boolean;
  showContainers: boolean;
  onChange: (scope: DependencyScope) => void;
}

const STATUS_KEYS = {
  [SprintStatus.Active]: "dependencies.scope.status.active",
  [SprintStatus.Planned]: "dependencies.scope.status.planned",
  [SprintStatus.Completed]: "dependencies.scope.status.completed",
} as const;

/**
 * What the graph shows (Specs/DependencyGraph.md, "Picking a scope"): everything at once, then
 * sprints, each container level, the backlog, and any card by search.
 */
export default function ScopePicker({ projectId, value, title, sprints, containers, showSprints, showContainers, onChange }: Props) {
  const { t } = useTranslation();
  const [input, setInput] = useState("");
  const term = useDebounced(input.trim());
  const { data: found = [] } = useSearchCardsQuery({ projectId, search: term, limit: 15 }, { skip: term.length < 2 });

  const options = useMemo(() => {
    const list: Option[] = [
      {
        key: "all",
        group: t("dependencies.scope.all"),
        label: t("dependencies.scope.all"),
        hint: t("dependencies.scope.allHint"),
        scope: { kind: "all" },
      },
    ];
    if (showSprints) {
      const rank = (s: SprintDto) => (s.status === SprintStatus.Active ? 0 : s.status === SprintStatus.Planned ? 1 : 2);
      const ordered = [...sprints].sort(
        (a, b) => rank(a) - rank(b) || (a.startDate ?? "").localeCompare(b.startDate ?? "") * (rank(a) === 2 ? -1 : 1),
      );
      const searching = term.length > 0;
      let completed = 0;
      for (const sprint of ordered) {
        if (sprint.status === SprintStatus.Completed && !searching && ++completed > 3) continue;
        list.push({
          key: `sprint:${sprint.id}`,
          group: t("dependencies.scope.sprints"),
          label: sprint.name,
          hint: t(STATUS_KEYS[sprint.status]),
          scope: { kind: "sprint", id: sprint.id },
        });
      }
    }
    if (showContainers) {
      const byLevel = [...containers].sort((a, b) => (b.levelRank ?? 0) - (a.levelRank ?? 0) || a.number - b.number);
      for (const container of byLevel) {
        list.push({
          key: `container:${container.id}`,
          group: container.levelName ?? container.typeName,
          label: `${cardRef(container)} ${container.title}`,
          scope: { kind: "container", id: container.id },
        });
      }
    }
    list.push({
      key: "backlog",
      group: t("dependencies.scope.backlog"),
      label: t("dependencies.scope.backlog"),
      hint: t("dependencies.scope.backlogHint"),
      scope: { kind: "backlog" },
    });
    for (const card of found) {
      list.push({
        key: `card:${card.id}`,
        group: t("dependencies.scope.card"),
        label: `${cardRef(card)} ${card.title}`,
        scope: { kind: "card", id: card.id, depth: DEFAULT_DEPTH },
      });
    }
    return list;
  }, [showSprints, showContainers, sprints, containers, found, term, t]);

  const selected =
    options.find((o) => sameScope(o.scope, value) || (o.scope.kind === "card" && value.kind === "card" && o.scope.id === value.id)) ??
    ({ key: "current", group: "", label: title, scope: value } satisfies Option);

  return (
    <Autocomplete
      size="small"
      disableClearable
      options={options}
      value={selected}
      groupBy={(o) => o.group}
      getOptionLabel={(o) => o.label}
      isOptionEqualToValue={(a, b) => a.key === b.key}
      filterOptions={(all, state) => {
        const needle = state.inputValue.trim().toLowerCase();
        if (!needle || needle === selected.label.toLowerCase()) return all;
        return all.filter((o) => o.scope.kind === "card" || o.label.toLowerCase().includes(needle));
      }}
      onInputChange={(_, text, reason) => setInput(reason === "input" ? text : "")}
      onChange={(_, option) => option && onChange(option.scope)}
      renderOption={(props, option) => {
        const { key, ...rest } = props as typeof props & { key: string };
        return (
          <Box component="li" key={key} {...rest}>
            <Box>
              <Typography variant="body2">{option.label}</Typography>
              {option.hint && (
                <Typography variant="caption" sx={{ color: "text.secondary" }}>
                  {option.hint}
                </Typography>
              )}
            </Box>
          </Box>
        );
      }}
      renderInput={(params) => (
        <TextField {...params} label={t("dependencies.show")} placeholder={t("dependencies.scope.search")} />
      )}
      noOptionsText={t("dependencies.scope.cardHint")}
      sx={{ minWidth: 280, flex: 1, maxWidth: 420 }}
    />
  );
}
