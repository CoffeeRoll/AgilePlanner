import { useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Box, Button, Paper, Stack, ToggleButton, ToggleButtonGroup, Tooltip } from "@mui/material";
import { useGetProjectsQuery, useGetSearchFieldsQuery, useRunCardSearchQuery } from "../../store/api";
import type { CardDto, SearchFilterDto } from "../../types";
import { readerTimeZone } from "../../format";
import { apiErrorArgs, apiErrorMessage } from "../../apiError";
import { prefKeys } from "../../prefs";
import { readPref, writePref } from "../../storage";
import { emptyFilter, formatSearch, problemSpan, singleProject, sortBy } from "../../searchQuery";
import { useSearchPages } from "../../hooks/useSearchPages";
import type { SearchColumn } from "../../searchColumns";
import ExportTasksDialog from "../transfer/ExportTasksDialog";
import SearchChips from "./SearchChips";
import SearchTextInput from "./SearchTextInput";
import SearchProblem from "./SearchProblem";
import SearchResults from "./SearchResults";

const PAGE = 50;

type View = "chips" | "text";

/** What the server sorts by when a search names no sort. */
const DEFAULT_SORT = { field: "updated", desc: true };

interface Props {
  /** The search text, which the URL carries. */
  query: string;
  onQueryChange: (query: string) => void;
  onOpen: (card: CardDto) => void;
}

/**
 * The advanced search (Specs/AdvancedSearch.md D3): any field, with "any of" groups, shown as a
 * builder of filter chips or as text.
 *
 * The search text is the search, so a link and the Back button carry it. The builder edits a
 * filter, which is written back as text; text is sent as typed. Either way the server reads the
 * text and says back what it understood, as a filter for the builder, so both views always show
 * the same search.
 */
export default function AdvancedSearch({ query, onQueryChange, onOpen }: Props) {
  const { t } = useTranslation();
  const timeZone = useMemo(() => readerTimeZone(), []);
  const { data: fields = [] } = useGetSearchFieldsQuery();
  const { data: projects = [] } = useGetProjectsQuery();

  const [view, setView] = useState<View>(() => (readPref(prefKeys.searchMode) === "text" ? "text" : "chips"));
  const [text, setText] = useState(query);
  const [exporting, setExporting] = useState(false);

  // A new search, from the builder, Back or a link: the text box shows it.
  const [shown, setShown] = useState(query);
  if (shown !== query) {
    setShown(query);
    setText(query);
  }

  const pages = useSearchPages(query);
  // `currentData`, not `data`: RTK Query keeps `data` holding the PREVIOUS search's result while a
  // new one loads or after it fails, which would present the old results as the answer to it.
  const { currentData, error, isFetching } = useRunCardSearchQuery({ query, timeZone, offset: pages.offset, limit: PAGE });
  const { receive } = pages;
  useEffect(() => {
    if (currentData) receive(currentData);
  }, [currentData, receive]);

  // The builder shows the server's reading of the search, except right after the builder wrote it:
  // its own shape is kept then, because a group of one alternative, say, reads back without its
  // box and would vanish while someone was still adding to it.
  const [draft, setDraft] = useState<SearchFilterDto>(emptyFilter);
  const written = useRef<string | null>(null);
  useEffect(() => {
    if (!currentData) return;
    if (written.current === query) return;
    written.current = null;
    setDraft(currentData.filter);
  }, [currentData, query]);

  const commit = (filter: SearchFilterDto) => {
    setDraft(filter);
    const next = formatSearch(filter);
    written.current = next;
    onQueryChange(next);
  };

  const switchView = (next: View) => {
    if (next === "chips" && text.trim() !== query) onQueryChange(text.trim());
    setView(next);
    writePref(prefKeys.searchMode, next);
  };

  const problem = error ? { message: apiErrorMessage(error), span: problemSpan(apiErrorArgs(error)) } : null;
  const total = problem ? 0 : pages.total;

  const activeSort = draft.sort[0] ?? DEFAULT_SORT;
  const toggleSort = (column: SearchColumn) => {
    if (!column.sort) return;
    const desc = activeSort.field === column.sort ? !activeSort.desc : column.firstClickDescending;
    commit(sortBy(draft, column.sort, desc));
  };

  // An export file belongs to one project, so the search has to name exactly one.
  const projectKey = singleProject(currentData?.filter);
  const exportProject = projectKey ? projects.find((p) => p.key.toLowerCase() === projectKey.toLowerCase()) : undefined;

  return (
    <>
      <Paper variant="outlined" sx={{ p: 2, mb: 2 }}>
        <Stack spacing={1.5}>
          <Box>
            <ToggleButtonGroup
              size="small"
              exclusive
              value={view}
              onChange={(_, next: View | null) => next && switchView(next)}
              aria-label={t("search.view.label")}
            >
              {/* The builder shows what the server understood, which a refused search has none of. */}
              <ToggleButton value="chips" disabled={!!problem && view === "text"}>
                {t("search.view.chips")}
              </ToggleButton>
              <ToggleButton value="text">{t("search.view.text")}</ToggleButton>
            </ToggleButtonGroup>
          </Box>
          {view === "chips" ? (
            <SearchChips filter={draft} fields={fields} onChange={commit} />
          ) : (
            <SearchTextInput value={text} onChange={setText} onSubmit={() => onQueryChange(text.trim())} fields={fields} invalid={!!problem} />
          )}
          {problem && <SearchProblem query={query} message={problem.message} span={problem.span} />}
        </Stack>
      </Paper>

      <SearchResults
        results={problem ? [] : pages.results}
        total={total}
        fields={fields}
        loading={isFetching}
        refused={!!problem}
        sort={activeSort}
        canSort={(column) => !!column.sort && fields.some((f) => f.key === column.sort && f.sortable)}
        onSort={toggleSort}
        onOpen={onOpen}
        onShowMore={pages.showMore}
        actions={
          // Every match, not the rows on screen, as the basic search's export is. Disabled rather
          // than hidden while the search spans projects, so the feature stays visible.
          total > 0 && (
            <Tooltip title={exportProject ? "" : t("search.advanced.exportNeedsProject")}>
              <span>
                <Button size="small" variant="outlined" disabled={!exportProject} onClick={() => setExporting(true)}>
                  {t("search.export", { count: total })}
                </Button>
              </span>
            </Tooltip>
          )
        }
      />

      {exporting && exportProject && (
        <ExportTasksDialog
          projectId={exportProject.id}
          label={t("search.exportScope")}
          // The search travels, not the page: the server runs it again and takes all of it.
          scope={{ kind: "advancedSearch", query, timeZone }}
          onClose={() => setExporting(false)}
        />
      )}
    </>
  );
}
