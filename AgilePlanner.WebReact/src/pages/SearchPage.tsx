import { useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useSearchParams } from "react-router-dom";
import {
  Autocomplete,
  Box,
  Button,
  Chip,
  InputAdornment,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TableSortLabel,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import SearchIcon from "@mui/icons-material/Search";
import { useGetProjectsQuery, useGetUsersQuery, useQueryCardsQuery } from "../store/api";
import { CardType, type CardDto, type UserDto } from "../types";
import { cardRef, cardTypeLabel } from "../labels";
import CardTypeChip from "../components/CardTypeChip";
import { fmtCalendarDay } from "../components/timeline/dates";
import { formatDate } from "../format";
import { useDebounced } from "../hooks/useDebounced";
import CardEditorDialog from "../components/CardEditorDialog";
import UserAvatar from "../components/UserAvatar";
import PriorityIcon, { priorityLabel } from "../components/PriorityIcon";
import ExportTasksDialog from "../components/transfer/ExportTasksDialog";

const PAGE = 50;

const TYPE_OPTIONS = [
  CardType.Task,
  CardType.Bug,
  CardType.Story,
  CardType.Feature,
  CardType.Epic,
  CardType.ProgramEpic,
  CardType.Milestone,
];

/** Every column is sortable; these are the widths that keep them from jumping around as the
 * data changes (the table is fixed-layout and scrolls horizontally instead of squeezing). Each
 * label is a catalog key, named labelKey so that code still reading `.label` stops compiling. */
const COLUMNS = [
  { field: "ref", labelKey: "search.columns.ref", width: 110, firstClickDescending: false },
  { field: "type", labelKey: "search.columns.type", width: 120, firstClickDescending: false },
  { field: "title", labelKey: "search.columns.title", width: 340, firstClickDescending: false },
  { field: "state", labelKey: "search.columns.state", width: 120, firstClickDescending: false },
  { field: "priority", labelKey: "search.columns.priority", width: 130, firstClickDescending: true },
  { field: "assignee", labelKey: "search.columns.assignee", width: 180, firstClickDescending: false },
  { field: "due", labelKey: "search.columns.due", width: 120, firstClickDescending: false },
  { field: "created", labelKey: "search.columns.created", width: 120, firstClickDescending: true },
  { field: "updated", labelKey: "search.columns.updated", width: 120, firstClickDescending: true },
] as const satisfies readonly { field: string; labelKey: string; width: number; firstClickDescending: boolean }[];

const TABLE_WIDTH = COLUMNS.reduce((sum, c) => sum + c.width, 0);

const userLabel = (u: UserDto) =>
  u.firstName || u.lastName ? `${u.firstName ?? ""} ${u.lastName ?? ""}`.trim() : u.username;

/**
 * The dedicated search page: everything the caller can access, filterable Jira-style
 * (project, type, state, assignee, tag) with sorting and load-more paging. The quick
 * search in the top bar hands off here via ?q=.
 */
export default function SearchPage() {
  const [params] = useSearchParams();
  const { t } = useTranslation();
  const [term, setTerm] = useState(params.get("q") ?? "");
  const [projectId, setProjectId] = useState("");
  const [type, setType] = useState("");
  const [state, setState] = useState("");
  const [tag, setTag] = useState("");
  const [assignee, setAssignee] = useState<UserDto | null>(null);
  const [assigneeSearch, setAssigneeSearch] = useState("");
  const [sort, setSort] = useState("updated");
  const [descending, setDescending] = useState(true);
  const [offset, setOffset] = useState(0);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [exporting, setExporting] = useState(false);

  const { data: projects = [] } = useGetProjectsQuery();

  // Server-side user typeahead (same pattern as the member picker).
  const assigneeTerm = useDebounced(assignee && assigneeSearch === userLabel(assignee) ? "" : assigneeSearch);
  const { data: users = [] } = useGetUsersQuery(assigneeTerm);

  const debouncedTerm = useDebounced(term);
  const debouncedState = useDebounced(state);
  const debouncedTag = useDebounced(tag);

  // One page per request (the endpoint caps a single page), accumulated client-side so
  // "Show more" keeps appending until every match is loaded.
  // `currentData` (not `data`) is what we page with: RTK Query keeps `data` populated with the
  // PREVIOUS arg's result while a new one loads, so when a filter/sort change flips the query
  // key, `data` briefly still holds the old rows. Paired with an as-yet-unreset `offset` (left
  // large by "Show more"), that stale result would get written at the old offset under the new
  // key - mixing prior rows into the new results. `currentData` is undefined during that
  // transition, so nothing stale is stored.
  const { data, currentData, isFetching } = useQueryCardsQuery({
    projectId: projectId ? Number(projectId) : undefined,
    search: debouncedTerm.trim() || undefined,
    type: type === "" ? undefined : (Number(type) as CardType),
    state: debouncedState.trim() || undefined,
    assignedUserId: assignee?.id,
    tag: debouncedTag.trim() || undefined,
    sort,
    order: descending ? "desc" : "asc",
    offset,
    limit: PAGE,
  });

  // Identifies the current query; when it changes, the pages already loaded are stale.
  const queryKey = JSON.stringify([
    projectId,
    debouncedTerm.trim(),
    type,
    debouncedState.trim(),
    assignee?.id ?? "",
    debouncedTag.trim(),
    sort,
    descending,
  ]);

  // Pages keyed BY OFFSET (not appended blindly): re-fetching a page it already holds -
  // which RTK Query does whenever a card mutation invalidates the cache - overwrites that
  // page instead of duplicating its rows.
  const [loaded, setLoaded] = useState<{ key: string; pages: Record<number, CardDto[]> }>({ key: queryKey, pages: {} });

  useEffect(() => {
    setOffset(0);
    setLoaded({ key: queryKey, pages: {} });
  }, [queryKey]);

  useEffect(() => {
    if (!currentData) return;
    setLoaded((prev) =>
      prev.key === queryKey
        ? { key: queryKey, pages: { ...prev.pages, [offset]: currentData.items } }
        : { key: queryKey, pages: { [offset]: currentData.items } },
    );
  }, [currentData, offset, queryKey]);

  const results = useMemo(
    () =>
      Object.keys(loaded.pages)
        .map(Number)
        .sort((a, b) => a - b)
        .flatMap((o) => loaded.pages[o]),
    [loaded],
  );
  const total = data?.total ?? 0;

  // Clicking the active column flips direction; a new column starts in whichever direction
  // is most useful for that field. (Re-sorting resets paging via the queryKey effect.)
  const toggleSort = (field: string) => {
    if (field === sort) {
      setDescending((d) => !d);
    } else {
      setSort(field);
      setDescending(COLUMNS.find((c) => c.field === field)?.firstClickDescending ?? true);
    }
  };

  return (
    <Box>
      <Typography variant="h4" sx={{
        mb: 1
      }}>
        {t("search.title")}
      </Typography>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        {t("search.intro")}
      </Typography>

      <Paper variant="outlined" sx={{ p: 2, mb: 2 }}>
        <Stack spacing={1.5}>
          <TextField
            autoFocus
            fullWidth
            placeholder={t("search.placeholder")}
            value={term}
            onChange={(e) => setTerm(e.target.value)}
            slotProps={{
              input: {
                startAdornment: (
                  <InputAdornment position="start">
                    <SearchIcon />
                  </InputAdornment>
                ),
              },
            }}
          />
          <Stack
            direction="row"
            spacing={1.5}
            useFlexGap
            sx={{
              flexWrap: "wrap",
              alignItems: "center"
            }}>
            <TextField select size="small" label={t("search.filter.project")} value={projectId} onChange={(e) => setProjectId(e.target.value)} sx={{ minWidth: 180 }}>
              <MenuItem value="">{t("search.filter.allProjects")}</MenuItem>
              {projects.map((p) => (
                <MenuItem key={p.id} value={String(p.id)}>
                  {p.key} · {p.name}
                </MenuItem>
              ))}
            </TextField>
            <TextField select size="small" label={t("search.filter.type")} value={type} onChange={(e) => setType(e.target.value)} sx={{ minWidth: 140 }}>
              <MenuItem value="">{t("search.filter.anyType")}</MenuItem>
              {TYPE_OPTIONS.map((option) => (
                <MenuItem key={option} value={String(option)}>
                  {cardTypeLabel(option)}
                </MenuItem>
              ))}
            </TextField>
            <TextField size="small" label={t("search.filter.state")} placeholder={t("search.filter.statePlaceholder")} value={state} onChange={(e) => setState(e.target.value)} sx={{ width: 150 }} />
            <TextField size="small" label={t("search.filter.tag")} value={tag} onChange={(e) => setTag(e.target.value)} sx={{ width: 150 }} />
            <Autocomplete
              size="small"
              sx={{ minWidth: 200 }}
              options={users}
              value={assignee}
              onChange={(_, v) => setAssignee(v)}
              inputValue={assigneeSearch}
              onInputChange={(_, v) => setAssigneeSearch(v)}
              getOptionLabel={userLabel}
              isOptionEqualToValue={(o, v) => o.id === v.id}
              renderInput={(p) => <TextField {...p} label={t("search.filter.assignee")} />}
            />
          </Stack>
        </Stack>
      </Paper>

      <Stack
        direction="row"
        spacing={1}
        sx={{ alignItems: "center", justifyContent: "space-between", mb: 1 }}
      >
        <Typography variant="body2" sx={{ color: "text.secondary" }}>
          {isFetching ? t("search.searching") : t("search.results", { count: total })}
        </Typography>
        {/* Exports EVERY match, not the rows on screen: this page is paged, so exporting what is
            displayed would produce a file that silently depended on how far someone had scrolled.
            Shown DISABLED rather than hidden while the search spans every project - the filter
            starts on "All projects", so hiding it made the feature look absent on the search
            everybody runs first. A file resolves its refs, sprint names and type vocabulary
            against one project, so that is the one thing it needs chosen. */}
        {total > 0 && (
          <Tooltip
            title={projectId ? "" : t("search.exportNeedsProject")}
          >
            <span>
              <Button
                size="small"
                variant="outlined"
                disabled={!projectId}
                onClick={() => setExporting(true)}
              >
                {t("search.export", { count: total })}
              </Button>
            </span>
          </Tooltip>
        )}
      </Stack>

      <Paper variant="outlined" sx={{ overflowX: "auto" }}>
        {/* Fixed layout + explicit widths: columns stay put as the data changes. */}
        <Table size="small" sx={{ tableLayout: "fixed", minWidth: TABLE_WIDTH }}>
          <TableHead>
            <TableRow>
              {COLUMNS.map((col) => {
                const active = sort === col.field;
                const direction = active ? (descending ? "desc" : "asc") : "asc";
                return (
                  <TableCell
                    key={col.field}
                    width={col.width}
                    sortDirection={active ? direction : false}
                    sx={{ whiteSpace: "nowrap" }}
                  >
                    <TableSortLabel
                      active={active}
                      direction={direction}
                      onClick={() => toggleSort(col.field)}
                      // Every header is sortable, so show a dimmed arrow even when inactive -
                      // otherwise the affordance is invisible until you happen to hover.
                      sx={{ "& .MuiTableSortLabel-icon": { opacity: active ? 1 : 0.35 } }}
                    >
                      {t(col.labelKey)}
                    </TableSortLabel>
                  </TableCell>
                );
              })}
            </TableRow>
          </TableHead>
          <TableBody>
            {results.map((c) => (
              <TableRow key={c.id} hover sx={{ cursor: "pointer" }} onClick={() => setSelected(c)}>
                <TableCell sx={{ whiteSpace: "nowrap" }}>{cardRef(c)}</TableCell>
                <TableCell>
                  <CardTypeChip card={c} />
                </TableCell>
                <TableCell>
                  <Stack
                    direction="row"
                    spacing={0.75}
                    useFlexGap
                    sx={{
                      alignItems: "center",
                      flexWrap: "wrap"
                    }}>
                    <Typography variant="body2">{c.title}</Typography>
                    {(c.tags ?? []).map((name) => (
                      <Chip key={name} size="small" variant="outlined" label={name} sx={{ height: 18, fontSize: 11 }} />
                    ))}
                  </Stack>
                </TableCell>
                <TableCell sx={{ whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" }}>{c.state}</TableCell>
                <TableCell sx={{ whiteSpace: "nowrap" }}>
                  {c.priority != null ? (
                    <Stack direction="row" spacing={0.5} sx={{
                      alignItems: "center"
                    }}>
                      <PriorityIcon value={c.priority} />
                      <Typography variant="body2">{priorityLabel(c.priority)}</Typography>
                    </Stack>
                  ) : (
                    <Typography variant="caption" sx={{
                      color: "text.secondary"
                    }}>
                      -
                    </Typography>
                  )}
                </TableCell>
                <TableCell>
                  {c.assignedUserName ? (
                    <Stack
                      direction="row"
                      spacing={0.75}
                      sx={{
                        alignItems: "center",
                        minWidth: 0
                      }}>
                      <UserAvatar name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={22} tooltip={false} />
                      <Typography variant="body2" noWrap>
                        {c.assignedUserName}
                      </Typography>
                    </Stack>
                  ) : (
                    <Typography variant="caption" sx={{
                      color: "text.secondary"
                    }}>
                      -
                    </Typography>
                  )}
                </TableCell>
                <TableCell sx={{ whiteSpace: "nowrap" }}>{fmtCalendarDay(c.dueDate)}</TableCell>
                <TableCell sx={{ whiteSpace: "nowrap" }}>{formatDate(c.createdAt, "monthDayYear")}</TableCell>
                <TableCell sx={{ whiteSpace: "nowrap" }}>{formatDate(c.updatedAt, "monthDayYear")}</TableCell>
              </TableRow>
            ))}
            {results.length === 0 && !isFetching && (
              <TableRow>
                <TableCell colSpan={COLUMNS.length}>
                  <Typography
                    variant="body2"
                    sx={{
                      color: "text.secondary",
                      py: 2,
                      textAlign: "center"
                    }}>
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
          {/* Fetch the next page from where the loaded rows end (not a bigger single page). */}
          <Button onClick={() => setOffset(results.length)} disabled={isFetching}>
            {isFetching ? t("common.loading") : t("search.showMore", { shown: results.length, total })}
          </Button>
        </Box>
      )}

      <CardEditorDialog card={selected} onClose={() => setSelected(null)} />

      {exporting && projectId && (
        <ExportTasksDialog
          projectId={Number(projectId)}
          label={t("search.exportScope")}
          scope={{
            kind: "search",
            // The QUERY travels, not the page: the server re-runs it and takes all of it.
            query: {
              search: debouncedTerm.trim(),
              type,
              state: debouncedState.trim(),
              assignedUserId: assignee?.id,
              tag: debouncedTag.trim(),
              sort,
              order: descending ? "desc" : "asc",
            },
          }}
          onClose={() => setExporting(false)}
        />
      )}
    </Box>
  );
}
