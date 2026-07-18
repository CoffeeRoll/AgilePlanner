import { useState } from "react";
import { useSearchParams } from "react-router-dom";
import {
  Autocomplete,
  Box,
  Button,
  Chip,
  IconButton,
  InputAdornment,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import ArrowDownwardIcon from "@mui/icons-material/ArrowDownward";
import ArrowUpwardIcon from "@mui/icons-material/ArrowUpward";
import SearchIcon from "@mui/icons-material/Search";
import { useGetProjectsQuery, useGetUsersQuery, useQueryCardsQuery } from "../store/api";
import { CardType, type CardDto, type UserDto } from "../types";
import { cardRef, cardTypeColor, cardTypeLabel } from "../labels";
import { fmtCalendarDay } from "../components/timeline/dates";
import { useDebounced } from "../hooks/useDebounced";
import CardEditorDialog from "../components/CardEditorDialog";
import UserAvatar from "../components/UserAvatar";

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

const SORT_OPTIONS = [
  { value: "updated", label: "Last updated" },
  { value: "created", label: "Created" },
  { value: "due", label: "Due date" },
  { value: "priority", label: "Priority" },
  { value: "title", label: "Title" },
];

const userLabel = (u: UserDto) =>
  u.firstName || u.lastName ? `${u.firstName ?? ""} ${u.lastName ?? ""}`.trim() : u.username;

/**
 * The dedicated search page: everything the caller can access, filterable Jira-style
 * (project, type, state, assignee, tag) with sorting and load-more paging. The quick
 * search in the top bar hands off here via ?q=.
 */
export default function SearchPage() {
  const [params] = useSearchParams();
  const [term, setTerm] = useState(params.get("q") ?? "");
  const [projectId, setProjectId] = useState("");
  const [type, setType] = useState("");
  const [state, setState] = useState("");
  const [tag, setTag] = useState("");
  const [assignee, setAssignee] = useState<UserDto | null>(null);
  const [assigneeSearch, setAssigneeSearch] = useState("");
  const [sort, setSort] = useState("updated");
  const [descending, setDescending] = useState(true);
  const [limit, setLimit] = useState(PAGE);
  const [selected, setSelected] = useState<CardDto | null>(null);

  const { data: projects = [] } = useGetProjectsQuery();

  // Server-side user typeahead (same pattern as the member picker).
  const assigneeTerm = useDebounced(assignee && assigneeSearch === userLabel(assignee) ? "" : assigneeSearch);
  const { data: users = [] } = useGetUsersQuery(assigneeTerm);

  const debouncedTerm = useDebounced(term);
  const debouncedState = useDebounced(state);
  const debouncedTag = useDebounced(tag);

  const { data, isFetching } = useQueryCardsQuery({
    projectId: projectId ? Number(projectId) : undefined,
    search: debouncedTerm.trim() || undefined,
    type: type === "" ? undefined : (Number(type) as CardType),
    state: debouncedState.trim() || undefined,
    assignedUserId: assignee?.id,
    tag: debouncedTag.trim() || undefined,
    sort,
    order: descending ? "desc" : "asc",
    limit,
  });

  const results = data?.items ?? [];
  const total = data?.total ?? 0;

  return (
    <Box>
      <Typography variant="h4" mb={1}>
        Search
      </Typography>
      <Typography variant="body2" color="text.secondary" mb={2}>
        Everything you have access to. Combine the text search (title or a ref like AGP-42)
        with filters, and sort the results.
      </Typography>

      <Paper variant="outlined" sx={{ p: 2, mb: 2 }}>
        <Stack spacing={1.5}>
          <TextField
            autoFocus
            fullWidth
            placeholder="Search by title or ref…"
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
          <Stack direction="row" spacing={1.5} flexWrap="wrap" useFlexGap alignItems="center">
            <TextField select size="small" label="Project" value={projectId} onChange={(e) => setProjectId(e.target.value)} sx={{ minWidth: 180 }}>
              <MenuItem value="">All projects</MenuItem>
              {projects.map((p) => (
                <MenuItem key={p.id} value={String(p.id)}>
                  {p.key} · {p.name}
                </MenuItem>
              ))}
            </TextField>
            <TextField select size="small" label="Type" value={type} onChange={(e) => setType(e.target.value)} sx={{ minWidth: 140 }}>
              <MenuItem value="">Any type</MenuItem>
              {TYPE_OPTIONS.map((t) => (
                <MenuItem key={t} value={String(t)}>
                  {cardTypeLabel(t)}
                </MenuItem>
              ))}
            </TextField>
            <TextField size="small" label="State" placeholder="e.g. New, Closed" value={state} onChange={(e) => setState(e.target.value)} sx={{ width: 150 }} />
            <TextField size="small" label="Tag" value={tag} onChange={(e) => setTag(e.target.value)} sx={{ width: 150 }} />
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
              renderInput={(p) => <TextField {...p} label="Assignee" />}
            />
            <Box sx={{ flexGrow: 1 }} />
            <TextField select size="small" label="Sort by" value={sort} onChange={(e) => setSort(e.target.value)} sx={{ minWidth: 150 }}>
              {SORT_OPTIONS.map((s) => (
                <MenuItem key={s.value} value={s.value}>
                  {s.label}
                </MenuItem>
              ))}
            </TextField>
            <Tooltip title={descending ? "Descending" : "Ascending"}>
              <IconButton size="small" onClick={() => setDescending((v) => !v)} aria-label={descending ? "Sort descending" : "Sort ascending"}>
                {descending ? <ArrowDownwardIcon fontSize="small" /> : <ArrowUpwardIcon fontSize="small" />}
              </IconButton>
            </Tooltip>
          </Stack>
        </Stack>
      </Paper>

      <Typography variant="body2" color="text.secondary" mb={1}>
        {isFetching ? "Searching…" : `${total} result${total === 1 ? "" : "s"}`}
      </Typography>

      <Paper variant="outlined" sx={{ overflowX: "auto" }}>
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>Ref</TableCell>
              <TableCell>Type</TableCell>
              <TableCell sx={{ minWidth: 260 }}>Title</TableCell>
              <TableCell>State</TableCell>
              <TableCell>Assignee</TableCell>
              <TableCell>Due</TableCell>
              <TableCell>Updated</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {results.map((c) => (
              <TableRow key={c.id} hover sx={{ cursor: "pointer" }} onClick={() => setSelected(c)}>
                <TableCell sx={{ whiteSpace: "nowrap" }}>{cardRef(c)}</TableCell>
                <TableCell>
                  <Chip size="small" color={cardTypeColor(c.type)} label={cardTypeLabel(c.type)} />
                </TableCell>
                <TableCell>
                  <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap" useFlexGap>
                    <Typography variant="body2">{c.title}</Typography>
                    {(c.tags ?? []).map((t) => (
                      <Chip key={t} size="small" variant="outlined" label={t} sx={{ height: 18, fontSize: 11 }} />
                    ))}
                  </Stack>
                </TableCell>
                <TableCell>{c.state}</TableCell>
                <TableCell>
                  {c.assignedUserName ? (
                    <Stack direction="row" spacing={0.75} alignItems="center">
                      <UserAvatar name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={22} tooltip={false} />
                      <Typography variant="body2" noWrap>
                        {c.assignedUserName}
                      </Typography>
                    </Stack>
                  ) : (
                    <Typography variant="caption" color="text.secondary">
                      —
                    </Typography>
                  )}
                </TableCell>
                <TableCell sx={{ whiteSpace: "nowrap" }}>{fmtCalendarDay(c.dueDate)}</TableCell>
                <TableCell sx={{ whiteSpace: "nowrap" }}>{fmtCalendarDay(c.updatedAt)}</TableCell>
              </TableRow>
            ))}
            {results.length === 0 && !isFetching && (
              <TableRow>
                <TableCell colSpan={7}>
                  <Typography variant="body2" color="text.secondary" sx={{ py: 2, textAlign: "center" }}>
                    No matching items.
                  </Typography>
                </TableCell>
              </TableRow>
            )}
          </TableBody>
        </Table>
      </Paper>

      {results.length < total && (
        <Box sx={{ textAlign: "center", mt: 2 }}>
          <Button onClick={() => setLimit((l) => l + PAGE)} disabled={isFetching}>
            Show more ({results.length} of {total})
          </Button>
        </Box>
      )}

      <CardEditorDialog card={selected} onClose={() => setSelected(null)} />
    </Box>
  );
}
