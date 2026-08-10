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
import HelpOutlineIcon from "@mui/icons-material/HelpOutlined";
import ListAltIcon from "@mui/icons-material/ListAlt";
import ViewListIcon from "@mui/icons-material/ViewList";
import ViewModuleIcon from "@mui/icons-material/ViewModule";
import { useGetProjectEpicsQuery, useGetProjectQuery } from "../store/api";
import type { CardDto } from "../types";
import { cardRef } from "../labels";
import type { Measure } from "../reports";
import MeasureToggle from "../components/MeasureToggle";
import {
  defaultDescending,
  epicAmounts,
  epicHealth,
  epicProgress,
  filterSortEpics,
  isEpicOverdue,
  type EpicBrowseOptions,
  type EpicContentsFilter,
  type EpicSortKey,
  type EpicStatusFilter,
} from "../epicBrowse";

type ViewMode = "cards" | "table";

const fmtDate = (d?: string | null) =>
  d ? new Date(d).toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" }) : null;

export const epicDates = (e: CardDto) =>
  e.startDate || e.dueDate ? `${fmtDate(e.startDate) ?? "…"} – ${fmtDate(e.dueDate) ?? "…"}` : null;

/**
 * Epics browse hub: search, filter and sort over the project's containers, opening one at its own
 * route, plus the "no epic" bucket.
 *
 * Replaces a page that downloaded every card in the project to find the ~2% that were epics, then
 * recomputed each epic's children on every render - and that filtered on the built-in Epic enum, so
 * custom container types never appeared at all (Specs/EpicsPage.md).
 */
export default function EpicsPage() {
  const projectId = Number(useParams().projectId);
  const navigate = useNavigate();
  const { data: project } = useGetProjectQuery(projectId);
  const { data, isLoading } = useGetProjectEpicsQuery(projectId);

  const epics = data?.epics ?? [];

  const [measure, setMeasure] = useState<Measure>("points");
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<EpicStatusFilter>("open");
  const [contents, setContents] = useState<EpicContentsFilter>("any");
  const [overdueOnly, setOverdueOnly] = useState(false);
  const [sort, setSort] = useState<EpicSortKey>("due");
  const [descending, setDescending] = useState(false);
  const [view, setView] = useState<ViewMode>(
    () => (localStorage.getItem("epics.view") as ViewMode) || "cards",
  );

  const setViewMode = (v: ViewMode) => {
    setView(v);
    localStorage.setItem("epics.view", v);
  };

  const chooseSort = (key: EpicSortKey) => {
    setSort(key);
    setDescending(defaultDescending(key));
  };
  const toggleSort = (key: EpicSortKey) => {
    if (sort === key) setDescending((d) => !d);
    else chooseSort(key);
  };

  const options: EpicBrowseOptions = { search, status, contents, sort, descending, overdueOnly };
  const shown = useMemo(
    () => filterSortEpics(epics, options),
    [epics, search, status, contents, sort, descending, overdueOnly],
  );
  const health = useMemo(() => epicHealth(epics), [epics]);

  const narrowed = search.trim() !== "" || status !== "open" || contents !== "any" || overdueOnly;
  const clearFilters = () => {
    setSearch("");
    setStatus("open");
    setContents("any");
    setOverdueOnly(false);
  };

  const open = (id: number) => navigate(`/projects/${projectId}/epics/${id}`);

  const sortHeader = (field: EpicSortKey, label: string, align: "left" | "right" = "left") => {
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

  const hasUnassigned = (data?.unassignedItemCount ?? 0) > 0;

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
        <Typography variant="h4">Epics</Typography>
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
        Themes of work. Create epics and assign work to them on the planning page.
      </Typography>

      {isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>Loading…</Typography>
      ) : epics.length === 0 && !hasUnassigned ? (
        <Typography sx={{
          color: "text.secondary"
        }}>No epics yet — create one on the planning page.</Typography>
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
              placeholder="Search epics…"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              sx={{ minWidth: 200, flexGrow: 1 }}
            />
            <TextField
              select
              size="small"
              label="Status"
              value={status}
              onChange={(e) => setStatus(e.target.value as EpicStatusFilter)}
              sx={{ minWidth: 130 }}
            >
              <MenuItem value="open">Open</MenuItem>
              <MenuItem value="any">Any status</MenuItem>
            </TextField>
            <TextField
              select
              size="small"
              label="Contents"
              value={contents}
              onChange={(e) => setContents(e.target.value as EpicContentsFilter)}
              sx={{ minWidth: 150 }}
            >
              <MenuItem value="any">Any contents</MenuItem>
              <MenuItem value="work">Has open work</MenuItem>
              <MenuItem value="empty">Empty</MenuItem>
            </TextField>
            <TextField
              select
              size="small"
              label="Sort"
              value={sort}
              onChange={(e) => chooseSort(e.target.value as EpicSortKey)}
              sx={{ minWidth: 150 }}
            >
              <MenuItem value="due">Due date</MenuItem>
              <MenuItem value="ref">Ref</MenuItem>
              <MenuItem value="title">Title</MenuItem>
              <MenuItem value="progress">Progress</MenuItem>
              <MenuItem value="items">Items</MenuItem>
              <MenuItem value="updated">Recently updated</MenuItem>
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
              {health.total} epic{health.total === 1 ? "" : "s"}
            </Typography>
            <Typography
              variant="body2"
              onClick={() => setStatus(status === "open" ? "any" : "open")}
              sx={{
                color: "text.secondary",
                cursor: "pointer"
              }}>
              {health.open} open
            </Typography>
            <Typography
              variant="body2"
              color={health.overdue ? "error.main" : "text.secondary"}
              sx={{ cursor: "pointer" }}
              onClick={() => setOverdueOnly((v) => !v)}
            >
              {health.overdue} overdue
            </Typography>
            <Typography
              variant="body2"
              color={health.empty ? "warning.main" : "text.secondary"}
              sx={{ cursor: "pointer" }}
              onClick={() => setContents(contents === "empty" ? "any" : "empty")}
            >
              {health.empty} empty
            </Typography>
          </Stack>

          {shown.length === 0 && !hasUnassigned ? (
            <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
              <Typography gutterBottom sx={{
                color: "text.secondary"
              }}>
                {narrowed ? "No epics match these filters." : "No epics to show."}
              </Typography>
              {narrowed && (
                <Button size="small" onClick={clearFilters}>
                  Clear filters
                </Button>
              )}
            </Paper>
          ) : view === "cards" ? (
            <Box sx={{ display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(280px, 1fr))", gap: 2, alignItems: "stretch" }}>
              {shown.map((e) => (
                <EpicCard key={e.id} epic={e} measure={measure} onOpen={() => open(e.id)} />
              ))}
              {/* Pinned last, and only when there is something in it: work that belongs to no theme
                  is exactly the work that goes missing, and it had nowhere to be seen before. */}
              {hasUnassigned && data && (
                <NoEpicCard
                  itemCount={data.unassignedItemCount}
                  done={measure === "tasks" ? data.unassignedDoneItemCount : data.unassignedDonePoints}
                  total={measure === "tasks" ? data.unassignedItemCount : data.unassignedTotalPoints}
                  unit={measure === "tasks" ? "tasks" : "pts"}
                  onOpen={() => navigate(`/projects/${projectId}/epics/none`)}
                />
              )}
            </Box>
          ) : (
            <Paper variant="outlined" sx={{ overflowX: "auto" }}>
              <Table size="small">
                <TableHead>
                  <TableRow>
                    {sortHeader("ref", "Ref")}
                    {sortHeader("title", "Epic")}
                    <TableCell>Status</TableCell>
                    {sortHeader("due", "Dates")}
                    {sortHeader("items", "Items", "right")}
                    {sortHeader("progress", "Progress")}
                  </TableRow>
                </TableHead>
                <TableBody>
                  {shown.map((e) => {
                    const { done, total, unit } = epicAmounts(e, measure);
                    const late = isEpicOverdue(e);
                    return (
                      <TableRow key={e.id} hover sx={{ cursor: "pointer" }} onClick={() => open(e.id)}>
                        <TableCell sx={{ whiteSpace: "nowrap" }}>
                          <Chip
                            size="small"
                            color={e.color ? undefined : "primary"}
                            label={cardRef(e)}
                            sx={e.color ? { bgcolor: e.color, color: "#fff" } : undefined}
                          />
                        </TableCell>
                        <TableCell sx={{ fontWeight: 600 }}>{e.title}</TableCell>
                        <TableCell>
                          <Chip size="small" variant="outlined" label={e.state} />
                        </TableCell>
                        <TableCell sx={{ whiteSpace: "nowrap", color: late ? "error.main" : undefined }}>
                          {epicDates(e) ?? "—"}
                          {late && " · overdue"}
                        </TableCell>
                        <TableCell align="right">{e.itemCount}</TableCell>
                        <TableCell sx={{ minWidth: 140 }}>
                          <Stack direction="row" spacing={1} sx={{
                            alignItems: "center"
                          }}>
                            <LinearProgress
                              variant="determinate"
                              value={epicProgress(e, measure) * 100}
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
                      </TableRow>
                    );
                  })}
                  {hasUnassigned && data && (
                    <TableRow hover sx={{ cursor: "pointer" }} onClick={() => navigate(`/projects/${projectId}/epics/none`)}>
                      <TableCell>
                        <Chip size="small" variant="outlined" label="—" />
                      </TableCell>
                      <TableCell sx={{ fontStyle: "italic" }}>No epic</TableCell>
                      <TableCell />
                      <TableCell />
                      <TableCell align="right">{data.unassignedItemCount}</TableCell>
                      <TableCell sx={{ color: "text.secondary" }}>
                        {measure === "tasks"
                          ? `${data.unassignedDoneItemCount}/${data.unassignedItemCount} tasks`
                          : `${data.unassignedDonePoints}/${data.unassignedTotalPoints} pts`}
                      </TableCell>
                    </TableRow>
                  )}
                </TableBody>
              </Table>
            </Paper>
          )}
        </>
      )}
    </Box>
  );
}

function EpicCard({ epic, measure, onOpen }: { epic: CardDto; measure: Measure; onOpen: () => void }) {
  const { done, total, unit } = epicAmounts(epic, measure);
  const late = isEpicOverdue(epic);
  const dates = epicDates(epic);

  return (
    <Paper
      variant="outlined"
      onClick={onOpen}
      sx={{
        p: 1.75,
        cursor: "pointer",
        display: "flex",
        flexDirection: "column",
        gap: 0.75,
        // The epic's own colour, as on the board and timeline - it was only a chip background here.
        borderLeft: epic.color ? `4px solid ${epic.color}` : undefined,
        "&:hover": { borderColor: "primary.main" },
      }}
    >
      <Stack
        direction="row"
        spacing={1}
        sx={{
          alignItems: "center",
          minWidth: 0
        }}>
        <Chip
          size="small"
          color={epic.color ? undefined : "primary"}
          label={cardRef(epic)}
          sx={epic.color ? { bgcolor: epic.color, color: "#fff" } : undefined}
        />
        <Box sx={{ flexGrow: 1 }} />
        <Chip size="small" variant="outlined" label={epic.state} />
      </Stack>

      <Typography noWrap sx={{
        fontWeight: 600
      }}>
        {epic.title}
      </Typography>

      {dates && (
        <Typography variant="caption" color={late ? "error.main" : "text.secondary"}>
          {dates}
          {late && " · overdue"}
        </Typography>
      )}

      <Box sx={{ flexGrow: 1 }} />

      <Stack direction="row" spacing={1} sx={{
        alignItems: "center"
      }}>
        <LinearProgress
          variant="determinate"
          value={epicProgress(epic, measure) * 100}
          sx={{ flexGrow: 1, height: 6, borderRadius: 3 }}
        />
        <Typography
          variant="caption"
          sx={{
            color: "text.secondary",
            whiteSpace: "nowrap"
          }}>
          {epic.itemCount === 0 ? "empty" : `${done}/${total} ${unit}`}
        </Typography>
      </Stack>

      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {epic.itemCount} item{epic.itemCount === 1 ? "" : "s"}
      </Typography>
    </Paper>
  );
}

function NoEpicCard({
  itemCount,
  done,
  total,
  unit,
  onOpen,
}: {
  itemCount: number;
  done: number;
  total: number;
  unit: string;
  onOpen: () => void;
}) {
  return (
    <Paper
      variant="outlined"
      onClick={onOpen}
      sx={{
        p: 1.75,
        cursor: "pointer",
        display: "flex",
        flexDirection: "column",
        gap: 0.75,
        borderStyle: "dashed",
        "&:hover": { borderColor: "primary.main" },
      }}
    >
      <Stack direction="row" spacing={1} sx={{
        alignItems: "center"
      }}>
        <HelpOutlineIcon fontSize="small" color="disabled" />
        <Typography sx={{
          fontWeight: 600
        }}>No epic</Typography>
      </Stack>
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        Work not assigned to any epic
      </Typography>

      <Box sx={{ flexGrow: 1 }} />

      <Stack direction="row" spacing={1} sx={{
        alignItems: "center"
      }}>
        <LinearProgress
          variant="determinate"
          value={total > 0 ? (done / total) * 100 : 0}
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

      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {itemCount} item{itemCount === 1 ? "" : "s"}
      </Typography>
    </Paper>
  );
}
