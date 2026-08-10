import { useMemo, useState } from "react";
import { Link as RouterLink, useNavigate, useParams } from "react-router-dom";
import {
  Box,
  Button,
  Chip,
  LinearProgress,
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
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from "@mui/material";
import ListAltIcon from "@mui/icons-material/ListAlt";
import ViewListIcon from "@mui/icons-material/ViewList";
import ViewModuleIcon from "@mui/icons-material/ViewModule";
import { useGetProjectQuery, useGetSprintsQuery } from "../store/api";
import { SprintStatus, type SprintDto } from "../types";
import type { Measure } from "../reports";
import MeasureToggle from "../components/MeasureToggle";
import {
  defaultDescending,
  filterSortSprints,
  isCompleted,
  sprintAmounts,
  sprintProgress,
  endsInMonth,
  type SprintBrowseOptions,
  type SprintSortKey,
  type SprintStatusFilter,
} from "../sprintBrowse";

type ViewMode = "cards" | "table";

const fmtDate = (d?: string | null) => (d ? new Date(d).toLocaleDateString() : null);

const dateRange = (s: SprintDto) =>
  s.startDate || s.endDate ? `${fmtDate(s.startDate) ?? "—"} – ${fmtDate(s.endDate) ?? "—"}` : "No dates";

export function daysLeftLabel(endDate?: string | null): string | null {
  if (!endDate) return null;
  const days = Math.ceil((new Date(endDate).getTime() - Date.now()) / 86_400_000);
  if (days > 1) return `${days} days left`;
  if (days === 1) return "1 day left";
  if (days === 0) return "ends today";
  return `${-days} day${days === -1 ? "" : "s"} overdue`;
}

export function statusChip(sprint: SprintDto) {
  if (sprint.isActive) return <Chip size="small" color="warning" label="Active" />;
  if (isCompleted(sprint)) return <Chip size="small" label="Completed" />;
  return <Chip size="small" variant="outlined" label="Planned" />;
}

/**
 * Sprints browse hub: search, filter and sort over every sprint, opening one at its own route.
 *
 * Replaces a master-detail page whose list was every sprint the project had ever run, in bucket
 * order with no secondary sort, each row fetching its own cards to draw a progress bar. The counts
 * now arrive with the list (Specs/SprintsPage.md), so this page makes one request.
 */
export default function SprintsPage() {
  const projectId = Number(useParams().projectId);
  const navigate = useNavigate();
  const { data: project } = useGetProjectQuery(projectId);
  const { data: sprints = [], isLoading } = useGetSprintsQuery(projectId);

  const [measure, setMeasure] = useState<Measure>("points");
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<SprintStatusFilter>("live");
  const [endingThisMonth, setEndingThisMonth] = useState(false);
  const [sort, setSort] = useState<SprintSortKey>("start");
  const [descending, setDescending] = useState(true);
  const [view, setView] = useState<ViewMode>(
    () => (localStorage.getItem("sprints.view") as ViewMode) || "cards",
  );

  const setViewMode = (v: ViewMode) => {
    setView(v);
    localStorage.setItem("sprints.view", v);
  };

  const chooseSort = (key: SprintSortKey) => {
    setSort(key);
    setDescending(defaultDescending(key));
  };
  const toggleSort = (key: SprintSortKey) => {
    if (sort === key) setDescending((d) => !d);
    else chooseSort(key);
  };

  const options: SprintBrowseOptions = { search, status, sort, descending, endingThisMonth };
  const shown = useMemo(() => filterSortSprints(sprints, options), [sprints, search, status, sort, descending, endingThisMonth]);

  // Health counts come from the FULL set: the strip is how you reach a filter, so it has to keep
  // telling the truth once one is applied.
  const health = useMemo(
    () => ({
      active: sprints.filter((s) => s.isActive).length,
      planned: sprints.filter((s) => !s.isActive && !isCompleted(s)).length,
      ending: sprints.filter((s) => endsInMonth(s)).length,
      hidden: sprints.length - sprints.filter((s) => !isCompleted(s)).length,
    }),
    [sprints],
  );

  const narrowed = search.trim() !== "" || status !== "live" || endingThisMonth;
  const clearFilters = () => {
    setSearch("");
    setStatus("live");
    setEndingThisMonth(false);
  };

  const open = (id: number) => navigate(`/projects/${projectId}/sprints/${id}`);

  const sortHeader = (field: SprintSortKey, label: string, align: "left" | "right" = "left") => {
    const active = sort === field;
    const direction = active ? (descending ? "desc" : "asc") : "asc";
    return (
      <TableCell sortDirection={active ? direction : false} align={align} sx={{ whiteSpace: "nowrap" }}>
        <TableSortLabel active={active} direction={direction} onClick={() => toggleSort(field)}>
          {label}
        </TableSortLabel>
      </TableCell>
    );
  };

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>Loading…</Typography>
  );

  return (
    <Box sx={{ maxWidth: 1100 }}>
      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "center",
          mb: 1,
          flexWrap: "wrap",
          gap: 1
        }}>
        <Typography variant="h4">Sprints</Typography>
        <Stack direction="row" spacing={1.5} sx={{
          alignItems: "center"
        }}>
          <MeasureToggle value={measure} onChange={setMeasure} />
          <Button startIcon={<ListAltIcon />} component={RouterLink} to={`/projects/${projectId}`}>
            Plan work
          </Button>
        </Stack>
      </Stack>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        Time-boxed batches of work. Create sprints and plan work into them on the planning page.
      </Typography>

      {isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>Loading…</Typography>
      ) : sprints.length === 0 ? (
        <Typography sx={{
          color: "text.secondary"
        }}>No sprints yet — create one on the planning page.</Typography>
      ) : (
        <>
          <Stack
            direction="row"
            spacing={1}
            useFlexGap
            sx={{
              flexWrap: "wrap",
              mb: 1.5,
              alignItems: "center"
            }}>
            <TextField
              size="small"
              placeholder="Search sprints…"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              sx={{ minWidth: 200, flexGrow: 1 }}
            />
            <TextField
              select
              size="small"
              label="Status"
              value={status}
              onChange={(e) => setStatus(e.target.value as SprintStatusFilter)}
              sx={{ minWidth: 160 }}
            >
              <MenuItem value="live">Active &amp; planned</MenuItem>
              <MenuItem value="any">Any status</MenuItem>
              <MenuItem value="active">Active</MenuItem>
              <MenuItem value="planned">Planned</MenuItem>
              <MenuItem value="completed">Completed</MenuItem>
            </TextField>
            <TextField
              select
              size="small"
              label="Sort"
              value={sort}
              onChange={(e) => chooseSort(e.target.value as SprintSortKey)}
              sx={{ minWidth: 150 }}
            >
              <MenuItem value="start">Start date</MenuItem>
              <MenuItem value="end">End date</MenuItem>
              <MenuItem value="name">Name</MenuItem>
              <MenuItem value="progress">Progress</MenuItem>
              <MenuItem value="items">Items</MenuItem>
            </TextField>
            <Box sx={{ flexGrow: 1 }} />
            <ToggleButtonGroup
              size="small"
              exclusive
              value={view}
              onChange={(_, v) => v && setViewMode(v)}
              aria-label="View mode"
            >
              <ToggleButton value="table" aria-label="Table view">
                <Tooltip title="Table view">
                  <ViewListIcon fontSize="small" />
                </Tooltip>
              </ToggleButton>
              <ToggleButton value="cards" aria-label="Card view">
                <Tooltip title="Card view">
                  <ViewModuleIcon fontSize="small" />
                </Tooltip>
              </ToggleButton>
            </ToggleButtonGroup>
          </Stack>

          {/* Health strip - clickable quick-filters. */}
          <Stack
            direction="row"
            spacing={2}
            useFlexGap
            sx={{
              flexWrap: "wrap",
              mb: 2,
              alignItems: "baseline"
            }}>
            <Typography variant="body2" sx={{
              color: "text.secondary"
            }}>
              {sprints.length} sprint{sprints.length === 1 ? "" : "s"}
              {status === "live" && health.hidden > 0 && ` · showing ${shown.length}`}
            </Typography>
            <Typography
              variant="body2"
              onClick={() => setStatus(status === "active" ? "live" : "active")}
              sx={{
                color: "text.secondary",
                cursor: "pointer"
              }}>
              {health.active} active
            </Typography>
            <Typography
              variant="body2"
              onClick={() => setStatus(status === "planned" ? "live" : "planned")}
              sx={{
                color: "text.secondary",
                cursor: "pointer"
              }}>
              {health.planned} planned
            </Typography>
            <Typography
              variant="body2"
              color={health.ending ? "warning.main" : "text.secondary"}
              sx={{ cursor: "pointer" }}
              onClick={() => setEndingThisMonth((v) => !v)}
            >
              {health.ending} ending this month
            </Typography>
          </Stack>

          {shown.length === 0 ? (
            <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
              <Typography gutterBottom sx={{
                color: "text.secondary"
              }}>
                {narrowed
                  ? "No sprints match these filters."
                  : "No sprints to show."}
              </Typography>
              {narrowed && (
                <Button size="small" onClick={clearFilters}>
                  Clear filters
                </Button>
              )}
            </Paper>
          ) : view === "cards" ? (
            <Box sx={{ display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(280px, 1fr))", gap: 2, alignItems: "stretch" }}>
              {shown.map((s) => (
                <SprintCard key={s.id} sprint={s} measure={measure} onOpen={() => open(s.id)} />
              ))}
            </Box>
          ) : (
            <Paper variant="outlined" sx={{ overflowX: "auto" }}>
              <Table size="small">
                <TableHead>
                  <TableRow>
                    {sortHeader("name", "Sprint")}
                    <TableCell>Status</TableCell>
                    {sortHeader("start", "Dates")}
                    {sortHeader("items", "Items", "right")}
                    {sortHeader("progress", "Progress")}
                    <TableCell>Goal</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {shown.map((s) => {
                    const { done, total, unit } = sprintAmounts(s, measure);
                    return (
                      <TableRow key={s.id} hover sx={{ cursor: "pointer" }} onClick={() => open(s.id)}>
                        <TableCell sx={{ fontWeight: 600 }}>{s.name}</TableCell>
                        <TableCell>{statusChip(s)}</TableCell>
                        <TableCell sx={{ whiteSpace: "nowrap" }}>{dateRange(s)}</TableCell>
                        <TableCell align="right">{s.itemCount}</TableCell>
                        <TableCell sx={{ minWidth: 140 }}>
                          <Stack direction="row" spacing={1} sx={{
                            alignItems: "center"
                          }}>
                            <LinearProgress
                              variant="determinate"
                              value={sprintProgress(s, measure) * 100}
                              sx={{ flexGrow: 1, height: 6, borderRadius: 3 }}
                            />
                            <Typography
                              variant="caption"
                              sx={{
                                color: "text.secondary",
                                whiteSpace: "nowrap"
                              }}>
                              {done}/{total} {unit}
                            </Typography>
                          </Stack>
                        </TableCell>
                        <TableCell sx={{ color: "text.secondary" }}>{s.goal || "—"}</TableCell>
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            </Paper>
          )}
        </>
      )}
    </Box>
  );
}

function SprintCard({ sprint, measure, onOpen }: { sprint: SprintDto; measure: Measure; onOpen: () => void }) {
  const { done, total, unit } = sprintAmounts(sprint, measure);
  const daysLeft = sprint.isActive ? daysLeftLabel(sprint.endDate) : null;

  return (
    <Paper
      variant="outlined"
      onClick={onOpen}
      sx={{ p: 1.75, cursor: "pointer", display: "flex", flexDirection: "column", gap: 0.75, "&:hover": { borderColor: "primary.main" } }}
    >
      <Stack
        direction="row"
        spacing={1}
        sx={{
          alignItems: "center",
          minWidth: 0
        }}>
        <Typography
          noWrap
          sx={{
            fontWeight: 600,
            flexGrow: 1,
            minWidth: 0
          }}>
          {sprint.name}
        </Typography>
        {statusChip(sprint)}
      </Stack>

      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {dateRange(sprint)}
        {daysLeft && ` · ${daysLeft}`}
      </Typography>

      {sprint.goal && (
        <Typography variant="body2" noWrap sx={{
          color: "text.secondary"
        }}>
          {sprint.goal}
        </Typography>
      )}

      <Box sx={{ flexGrow: 1 }} />

      <Stack direction="row" spacing={1} sx={{
        alignItems: "center"
      }}>
        <LinearProgress
          variant="determinate"
          value={sprintProgress(sprint, measure) * 100}
          sx={{ flexGrow: 1, height: 6, borderRadius: 3 }}
        />
        <Typography
          variant="caption"
          sx={{
            color: "text.secondary",
            whiteSpace: "nowrap"
          }}>
          {sprint.itemCount === 0 ? "empty" : `${done}/${total} ${unit}`}
        </Typography>
      </Stack>

      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {sprint.itemCount} item{sprint.itemCount === 1 ? "" : "s"}
      </Typography>
    </Paper>
  );
}

/** Re-exported so the detail page shares one definition of "completed". */
export { SprintStatus };
