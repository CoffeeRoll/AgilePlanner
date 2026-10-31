import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { useSearchParams } from "react-router-dom";
import {
  Box,
  Button,
  Chip,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TableSortLabel,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from "@mui/material";
import { useGetProjectsQuery, useGetSearchFieldsQuery, useRunCardSearchQuery } from "../store/api";
import type { CardDto, SearchFilterDto } from "../types";
import { cardRef } from "../labels";
import CardTypeChip from "../components/CardTypeChip";
import { fmtCalendarDay } from "../components/timeline/dates";
import { formatDate, readerTimeZone } from "../format";
import { formatMinutes } from "../time";
import { apiErrorArgs, apiErrorMessage } from "../apiError";
import { prefKeys } from "../prefs";
import { readPref, writePref } from "../storage";
import { emptyFilter, formatSearch, problemSpan, singleProject, sortBy } from "../searchQuery";
import { readSearchColumns, resetSearchColumns, columnsFor, writeSearchColumns, type SearchColumn } from "../searchColumns";
import CardEditorDialog from "../components/CardEditorDialog";
import UserAvatar from "../components/UserAvatar";
import PriorityIcon, { priorityLabel } from "../components/PriorityIcon";
import ExportTasksDialog from "../components/transfer/ExportTasksDialog";
import SearchChips from "../components/search/SearchChips";
import SearchTextInput from "../components/search/SearchTextInput";
import SearchProblem from "../components/search/SearchProblem";
import SearchColumnsMenu from "../components/search/SearchColumnsMenu";

const PAGE = 50;

type Mode = "chips" | "text";

/** What the server sorts by when a search names no sort. */
const DEFAULT_SORT = { field: "updated", desc: true };

/**
 * The search page (Specs/AdvancedSearch.md D3): one search over everything the caller can read,
 * shown as filter chips or as text, with the columns the reader chose.
 *
 * The search text in the URL (`?q=`) is the search: a link, the Back button and the top bar's
 * quick search all go through it. Chips edit a filter, which is written back as text; text is sent
 * as typed. Either way the server reads the text and says back what it understood, as a filter for
 * the chips, so both views always show the same search.
 */
export default function SearchPage() {
  const { t } = useTranslation();
  const [params, setParams] = useSearchParams();
  const q = params.get("q") ?? "";
  const timeZone = useMemo(() => readerTimeZone(), []);

  const { data: fields = [] } = useGetSearchFieldsQuery();
  const { data: projects = [] } = useGetProjectsQuery();

  const [mode, setMode] = useState<Mode>(() => (readPref(prefKeys.searchMode) === "text" ? "text" : "chips"));
  const [text, setText] = useState(q);
  const [offset, setOffset] = useState(0);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [exporting, setExporting] = useState(false);
  const [columns, setColumns] = useState<SearchColumn[]>(readSearchColumns);

  // `currentData` (not `data`) is what the page reads: RTK Query keeps `data` holding the PREVIOUS
  // search's result while a new one loads or after it fails, and showing that under a new search
  // would present the old results as the answer to it.
  const { currentData, error, isFetching } = useRunCardSearchQuery({ query: q, timeZone, offset, limit: PAGE });

  // The chips show the server's reading of the search, except right after the chips wrote it:
  // their own shape is kept then, because a group of one alternative, say, reads back without
  // its box and would vanish while someone was still adding to it.
  const [draft, setDraft] = useState<SearchFilterDto>(emptyFilter);
  const written = useRef<string | null>(null);
  useEffect(() => {
    if (!currentData) return;
    if (written.current === q) return;
    written.current = null;
    setDraft(currentData.filter);
  }, [currentData, q]);

  const run = (next: string) => setParams(next ? { q: next } : {});

  const commit = (filter: SearchFilterDto) => {
    setDraft(filter);
    const next = formatSearch(filter);
    written.current = next;
    run(next);
  };

  const switchMode = (next: Mode) => {
    if (next === "chips" && text.trim() !== q) run(text.trim());
    setMode(next);
    writePref(prefKeys.searchMode, next);
  };

  // Pages keyed by offset rather than appended: a refetch of a page already held, which a card
  // change triggers, overwrites it instead of duplicating its rows. The total is kept with them,
  // so it stays on screen while the next page loads.
  const [loaded, setLoaded] = useState<{ key: string; total: number; pages: Record<number, CardDto[]> }>({
    key: q,
    total: 0,
    pages: {},
  });

  // A new search, from the bar, the chips, Back or a link: the bar shows it, and the pages loaded
  // belong to the old one. Adjusted while rendering, so no frame shows the old rows under it.
  const [shownQuery, setShownQuery] = useState(q);
  if (shownQuery !== q) {
    setShownQuery(q);
    setText(q);
    setOffset(0);
    setLoaded({ key: q, total: 0, pages: {} });
  }
  useEffect(() => {
    if (!currentData) return;
    setLoaded((prev) =>
      prev.key === q
        ? { key: q, total: currentData.total, pages: { ...prev.pages, [offset]: currentData.items } }
        : { key: q, total: currentData.total, pages: { [offset]: currentData.items } },
    );
  }, [currentData, offset, q]);
  const results = useMemo(
    () =>
      Object.keys(loaded.pages)
        .map(Number)
        .sort((a, b) => a - b)
        .flatMap((o) => loaded.pages[o]),
    [loaded],
  );
  const total = error ? 0 : loaded.total;

  const problem = error ? { message: apiErrorMessage(error), span: problemSpan(apiErrorArgs(error)) } : null;

  const sortable = (column: SearchColumn) =>
    !!column.sort && fields.some((f) => f.key === column.sort && f.sortable);
  const activeSort = draft.sort[0] ?? DEFAULT_SORT;
  const toggleSort = (column: SearchColumn) => {
    if (!column.sort) return;
    const desc = activeSort.field === column.sort ? !activeSort.desc : column.firstClickDescending;
    commit(sortBy(draft, column.sort, desc));
  };

  const chooseColumns = (keys: string[]) => {
    writeSearchColumns(keys);
    setColumns(columnsFor(keys));
  };

  // An export file belongs to one project, so the search has to name exactly one.
  const projectKey = singleProject(currentData?.filter);
  const exportProject = projectKey ? projects.find((p) => p.key.toLowerCase() === projectKey.toLowerCase()) : undefined;

  const tableWidth = columns.reduce((sum, c) => sum + c.width, 0);

  return (
    <Box>
      <Typography variant="h4" sx={{ mb: 1 }}>
        {t("search.title")}
      </Typography>
      <Typography variant="body2" sx={{ color: "text.secondary", mb: 2 }}>
        {t("search.intro")}
      </Typography>

      <Paper variant="outlined" sx={{ p: 2, mb: 2 }}>
        <Stack spacing={1.5}>
          <Box>
            <ToggleButtonGroup
              size="small"
              exclusive
              value={mode}
              onChange={(_, next: Mode | null) => next && switchMode(next)}
              aria-label={t("search.mode.label")}
            >
              {/* Filters show what the server understood, which a refused search has none of. */}
              <ToggleButton value="chips" disabled={!!problem && mode === "text"}>
                {t("search.mode.chips")}
              </ToggleButton>
              <ToggleButton value="text">{t("search.mode.text")}</ToggleButton>
            </ToggleButtonGroup>
          </Box>
          {mode === "chips" ? (
            <SearchChips filter={draft} fields={fields} onChange={commit} />
          ) : (
            <SearchTextInput value={text} onChange={setText} onSubmit={() => run(text.trim())} fields={fields} invalid={!!problem} />
          )}
          {problem && <SearchProblem query={q} message={problem.message} span={problem.span} />}
        </Stack>
      </Paper>

      <Stack direction="row" spacing={1} sx={{ alignItems: "center", justifyContent: "space-between", mb: 1, flexWrap: "wrap" }}>
        <Typography variant="body2" role="status" aria-live="polite" sx={{ color: "text.secondary" }}>
          {isFetching ? t("search.searching") : problem ? "" : t("search.results", { count: total })}
        </Typography>
        <Stack direction="row" spacing={1} sx={{ alignItems: "center" }}>
          <SearchColumnsMenu
            shown={columns}
            onChange={chooseColumns}
            onReset={() => {
              resetSearchColumns();
              setColumns(readSearchColumns());
            }}
          />
          {/* Every match, not the rows on screen: the page is paged, so exporting what is shown
              would depend on how far someone had scrolled. Disabled rather than hidden while the
              search spans projects, so the feature is visible on the search everybody runs first. */}
          {total > 0 && (
            <Tooltip title={exportProject ? "" : t("search.exportNeedsProject")}>
              <span>
                <Button size="small" variant="outlined" disabled={!exportProject} onClick={() => setExporting(true)}>
                  {t("search.export", { count: total })}
                </Button>
              </span>
            </Tooltip>
          )}
        </Stack>
      </Stack>

      <Paper variant="outlined" sx={{ overflowX: "auto" }}>
        <Table size="small" sx={{ tableLayout: "fixed", minWidth: tableWidth }}>
          <TableHead>
            <TableRow>
              {columns.map((column) => {
                const active = activeSort.field === column.sort;
                const direction = active && activeSort.desc ? "desc" : "asc";
                return (
                  <TableCell
                    key={column.key}
                    width={column.width}
                    sortDirection={active ? direction : false}
                    sx={{ whiteSpace: "nowrap" }}
                  >
                    {sortable(column) ? (
                      <TableSortLabel
                        active={active}
                        direction={direction}
                        disabled={!!problem}
                        onClick={() => toggleSort(column)}
                        // A dimmed arrow on every sortable header, so the affordance is visible
                        // before anyone happens to hover.
                        sx={{ "& .MuiTableSortLabel-icon": { opacity: active ? 1 : 0.35 } }}
                      >
                        {t(column.labelKey)}
                      </TableSortLabel>
                    ) : (
                      t(column.labelKey)
                    )}
                  </TableCell>
                );
              })}
            </TableRow>
          </TableHead>
          <TableBody>
            {results.map((card) => (
              <TableRow key={card.id} hover sx={{ cursor: "pointer" }} onClick={() => setSelected(card)}>
                {columns.map((column) => (
                  <TableCell key={column.key} sx={cellStyle(column.key)}>
                    {cell(column.key, card)}
                  </TableCell>
                ))}
              </TableRow>
            ))}
            {results.length === 0 && !isFetching && !problem && (
              <TableRow>
                <TableCell colSpan={columns.length}>
                  <Typography variant="body2" sx={{ color: "text.secondary", py: 2, textAlign: "center" }}>
                    {t("search.none")}
                  </Typography>
                </TableCell>
              </TableRow>
            )}
          </TableBody>
        </Table>
      </Paper>

      {results.length < total && (
        <Box sx={{ textAlign: "center", mt: 2 }}>
          <Button onClick={() => setOffset(results.length)} disabled={isFetching}>
            {isFetching ? t("common.loading") : t("search.showMore", { shown: results.length, total })}
          </Button>
        </Box>
      )}

      <CardEditorDialog card={selected} onClose={() => setSelected(null)} />

      {exporting && exportProject && (
        <ExportTasksDialog
          projectId={exportProject.id}
          label={t("search.exportScope")}
          // The search travels, not the page: the server runs it again and takes all of it.
          scope={{ kind: "search", query: q, timeZone }}
          onClose={() => setExporting(false)}
        />
      )}
    </Box>
  );
}

/** Cells that hold one short value stay on one line; the title wraps with its tags. */
const cellStyle = (key: string) =>
  key === "title" || key === "type" || key === "assignee" ? undefined : { whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" };

const empty = (
  <Typography variant="caption" sx={{ color: "text.secondary" }}>
    -
  </Typography>
);

const orEmpty = (value: ReactNode) => (value === null || value === undefined || value === "" ? empty : value);

function cell(key: string, card: CardDto): ReactNode {
  switch (key) {
    case "ref":
      return cardRef(card);
    case "type":
      return <CardTypeChip card={card} />;
    case "title":
      return (
        <Stack direction="row" spacing={0.75} useFlexGap sx={{ alignItems: "center", flexWrap: "wrap" }}>
          <Typography variant="body2">{card.title}</Typography>
          {(card.tags ?? []).map((name) => (
            <Chip key={name} size="small" variant="outlined" label={name} sx={{ height: 18, fontSize: 11 }} />
          ))}
        </Stack>
      );
    case "state":
      return card.state;
    case "priority":
      return card.priority != null ? (
        <Stack direction="row" spacing={0.5} sx={{ alignItems: "center" }}>
          <PriorityIcon value={card.priority} />
          <Typography variant="body2">{priorityLabel(card.priority)}</Typography>
        </Stack>
      ) : (
        empty
      );
    case "assignee":
      return card.assignedUserName ? (
        <Stack direction="row" spacing={0.75} sx={{ alignItems: "center", minWidth: 0 }}>
          <UserAvatar name={card.assignedUserName} imageUrl={card.assignedUserImageUrl} size={22} tooltip={false} />
          <Typography variant="body2" noWrap>
            {card.assignedUserName}
          </Typography>
        </Stack>
      ) : (
        empty
      );
    case "creator":
      return orEmpty(card.createdByName);
    case "points":
      return orEmpty(card.storyPoints);
    case "estimate":
      return orEmpty(formatMinutes(card.allocatedMinutes));
    case "spent":
      return orEmpty(formatMinutes(card.spentMinutes));
    case "epic":
      return orEmpty(card.epicTitle);
    case "start":
      return orEmpty(fmtCalendarDay(card.startDate));
    case "due":
      return orEmpty(fmtCalendarDay(card.dueDate));
    case "created":
      return formatDate(card.createdAt, "monthDayYear");
    case "updated":
      return formatDate(card.updatedAt, "monthDayYear");
    case "completed":
      return card.completedAt ? formatDate(card.completedAt, "monthDayYear") : empty;
    default:
      return null;
  }
}
