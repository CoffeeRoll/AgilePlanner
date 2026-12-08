import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Autocomplete, Button, InputAdornment, MenuItem, Paper, Stack, TextField, Tooltip } from "@mui/material";
import SearchIcon from "@mui/icons-material/Search";
import {
  useGetBuiltInCardTypesQuery,
  useGetProjectsQuery,
  useGetSearchFieldsQuery,
  useGetUsersQuery,
  useQueryCardsQuery,
} from "../../store/api";
import type { CardDto, CardType, UserDto } from "../../types";
import { seededName } from "../../labels";
import { useDebounced } from "../../hooks/useDebounced";
import { useSearchPages } from "../../hooks/useSearchPages";
import type { SearchColumn } from "../../searchColumns";
import ExportTasksDialog from "../transfer/ExportTasksDialog";
import SearchResults from "./SearchResults";
import { PhoneFilters } from "../FilterBar";
import { useIsPhone } from "../../hooks/useIsPhone";

const PAGE = 50;


/** The sorts GET cards/query takes. Its other columns show, but cannot be sorted here. */
const SORTS = new Set(["ref", "type", "title", "state", "priority", "assignee", "due", "created", "updated"]);

const userLabel = (u: UserDto) =>
  u.firstName || u.lastName ? `${u.firstName ?? ""} ${u.lastName ?? ""}`.trim() : u.username;

interface Props {
  /** Words to start with, from the top bar's quick search. */
  initialTerm: string;
  onOpen: (card: CardDto) => void;
}

/**
 * The basic search: a term (title or ref) and a filter each for project, type, state, assignee and
 * tag, with one sort. The advanced search is the other way in, for everything these do not reach.
 */
export default function BasicSearch({ initialTerm, onOpen }: Props) {
  const { t } = useTranslation();
  const isPhone = useIsPhone();
  const [term, setTerm] = useState(initialTerm);
  const [projectId, setProjectId] = useState("");
  const [type, setType] = useState("");
  const [state, setState] = useState("");
  const [tag, setTag] = useState("");
  const [assignee, setAssignee] = useState<UserDto | null>(null);
  const [assigneeSearch, setAssigneeSearch] = useState("");
  const [sort, setSort] = useState("updated");
  const [descending, setDescending] = useState(true);
  const [exporting, setExporting] = useState(false);

  const { data: projects = [] } = useGetProjectsQuery();
  // Across projects, the types every project shares: the built-ins still in use. A project's own
  // types are searched from its own pages.
  const { data: builtIns = [] } = useGetBuiltInCardTypesQuery();
  const typeOptions = builtIns.filter((ct) => !ct.isRetired);
  // For the plugin fields' columns, which this search shows but cannot filter or sort by.
  const { data: fields = [] } = useGetSearchFieldsQuery();

  // Server-side user typeahead (same pattern as the member picker).
  const assigneeTerm = useDebounced(assignee && assigneeSearch === userLabel(assignee) ? "" : assigneeSearch);
  const { data: users = [] } = useGetUsersQuery(assigneeTerm);

  const debouncedTerm = useDebounced(term);
  const debouncedState = useDebounced(state);
  const debouncedTag = useDebounced(tag);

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
  const pages = useSearchPages(queryKey);

  // `currentData`, not `data`: RTK Query keeps `data` holding the PREVIOUS arguments' result while
  // new ones load, which would put old rows under the new filters.
  const { currentData, isFetching } = useQueryCardsQuery({
    projectId: projectId ? Number(projectId) : undefined,
    search: debouncedTerm.trim() || undefined,
    type: type === "" ? undefined : (Number(type) as CardType),
    state: debouncedState.trim() || undefined,
    assignedUserId: assignee?.id,
    tag: debouncedTag.trim() || undefined,
    sort,
    order: descending ? "desc" : "asc",
    offset: pages.offset,
    limit: PAGE,
  });
  const { receive } = pages;
  useEffect(() => {
    if (currentData) receive(currentData);
  }, [currentData, receive]);

  // Clicking the active column flips direction; a new column starts in whichever direction is most
  // useful for that field.
  const toggleSort = (column: SearchColumn) => {
    if (!column.sort) return;
    if (column.sort === sort) {
      setDescending((d) => !d);
    } else {
      setSort(column.sort);
      setDescending(column.firstClickDescending);
    }
  };

  const termField = (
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
  );
  const filters = (
    <>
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
        {typeOptions.map((option) => (
          <MenuItem key={option.type} value={String(option.type)}>
            {seededName(option.name, option.nameKey)}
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
    </>
  );
  // Narrowed by a filter that a phone has tucked away.
  const filtered = projectId !== "" || type !== "" || state !== "" || tag !== "" || assignee != null;

  return (
    <>
      <Paper variant="outlined" sx={{ p: 2, mb: 2 }}>
        {isPhone ? (
          <PhoneFilters primary={termField} active={filtered}>
            {filters}
          </PhoneFilters>
        ) : (
          <Stack spacing={1.5}>
            {termField}
            <Stack direction="row" spacing={1.5} useFlexGap sx={{ flexWrap: "wrap", alignItems: "center" }}>
              {filters}
            </Stack>
          </Stack>
        )}
      </Paper>

      <SearchResults
        results={pages.results}
        total={pages.total}
        fields={fields}
        loading={isFetching}
        sort={{ field: sort, desc: descending }}
        canSort={(column) => !!column.sort && SORTS.has(column.sort)}
        onSort={toggleSort}
        onOpen={onOpen}
        onShowMore={pages.showMore}
        actions={
          // Every match, not the rows on screen: the page is paged, so exporting what is shown
          // would depend on how far someone had scrolled. Disabled rather than hidden while the
          // search spans every project, so the feature is visible on the search everybody runs
          // first. A file resolves its refs, sprint names and type vocabulary against one project.
          pages.total > 0 && (
            <Tooltip title={projectId ? "" : t("search.exportNeedsProject")}>
              <span>
                <Button size="small" variant="outlined" disabled={!projectId} onClick={() => setExporting(true)}>
                  {t("search.export", { count: pages.total })}
                </Button>
              </span>
            </Tooltip>
          )
        }
      />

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
    </>
  );
}
