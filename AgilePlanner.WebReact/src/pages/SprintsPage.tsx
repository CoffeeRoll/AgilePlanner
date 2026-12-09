import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useParams } from "react-router-dom";
import {
  Box,
  Button,
  ButtonGroup,
  IconButton,
  LinearProgress,
  Menu,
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
import AddIcon from "@mui/icons-material/Add";
import ArrowDropDownIcon from "@mui/icons-material/ArrowDropDown";
import ViewListIcon from "@mui/icons-material/ViewList";
import ViewModuleIcon from "@mui/icons-material/ViewModule";
import EditIcon from "@mui/icons-material/Edit";
import { useGetProjectQuery, useGetSprintsQuery } from "../store/api";
import { canEditProject, isProjectAdmin } from "../permissions";
import NewSprintDialog from "../components/NewSprintDialog";
import EditSprintDialog from "../components/EditSprintDialog";
import PlanSprintsDialog from "../components/PlanSprintsDialog";
import { useIsPhone } from "../hooks/useIsPhone";
import { SprintStatus, type SprintDto } from "../types";
import type { Measure } from "../reports";
import MeasureToggle from "../components/MeasureToggle";
import TitleRow from "../components/TitleRow";
import SprintStatusChip from "../components/SprintStatusChip";
import {
  defaultDescending,
  filterSortSprints,
  isCompleted,
  sprintAmounts,
  sprintProgress,
  endsInMonth,
  daysLeftLabel,
  type SprintBrowseOptions,
  type SprintSortKey,
  type SprintStatusFilter,
} from "../sprintBrowse";
import { useListView } from "../hooks/useListView";
import { formatDate } from "../format";
import { parseDay } from "../components/timeline/dates";
import { i18n } from "../i18n";
import FilterBar from "../components/FilterBar";


const fmtDate = (d?: string | null) => (d ? formatDate(parseDay(d)) : null);

const dateRange = (s: SprintDto) =>
  s.startDate || s.endDate
    ? i18n.t("sprints.dates", { start: fmtDate(s.startDate) ?? "-", end: fmtDate(s.endDate) ?? "-" })
    : i18n.t("sprints.noDates");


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
  const { t } = useTranslation();

  const [measure, setMeasure] = useState<Measure>("points");
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<SprintStatusFilter>("live");
  const [endingThisMonth, setEndingThisMonth] = useState(false);
  const [sort, setSort] = useState<SprintSortKey>("start");
  const [descending, setDescending] = useState(true);
  const { view, setViewMode, choosable } = useListView("sprints");
  const isPhone = useIsPhone();
  // Which way of creating is open: one sprint, or several back to back.
  const [creating, setCreating] = useState<"one" | "several" | null>(null);
  const [createMenu, setCreateMenu] = useState<HTMLElement | null>(null);
  // A row's pencil edits the sprint in place, as its own page's Edit does, without opening it.
  const [editing, setEditing] = useState<SprintDto | null>(null);
  const chooseCreate = (how: "one" | "several") => {
    setCreateMenu(null);
    setCreating(how);
  };

  const chooseSort = (key: SprintSortKey) => {
    setSort(key);
    setDescending(defaultDescending(key));
  };
  const toggleSort = (key: SprintSortKey) => {
    if (sort === key) setDescending((d) => !d);
    else chooseSort(key);
  };

  const options = useMemo<SprintBrowseOptions>(
    () => ({ search, status, sort, descending, endingThisMonth }),
    [search, status, sort, descending, endingThisMonth],
  );
  const shown = useMemo(() => filterSortSprints(sprints, options), [sprints, options]);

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
    }}>{t("common.loading")}</Typography>
  );

  return (
    <Box sx={{ maxWidth: 1100 }}>
      <TitleRow title={t("sprints.title")}>
        <Stack direction="row" spacing={1} sx={{ alignItems: "center", flexShrink: 0 }}>
          <MeasureToggle value={measure} onChange={setMeasure} />
          {/* Creating a sprint is a project admin's, as on the planning page and the server. A
              project with sprints off has boards, which stay on the planning page. */}
          {isProjectAdmin(project) && project.enableSprints &&
            (isPhone ? (
              // A phone has room for one button here, so both ways are in its menu.
              <IconButton color="primary" aria-label={t("sprints.new.button")} onClick={(e) => setCreateMenu(e.currentTarget)}>
                <AddIcon />
              </IconButton>
            ) : (
              <ButtonGroup variant="contained">
                <Button startIcon={<AddIcon />} onClick={() => chooseCreate("one")}>
                  {t("sprints.new.button")}
                </Button>
                <Button size="small" aria-label={t("sprints.plan.menu")} onClick={(e) => setCreateMenu(e.currentTarget)}>
                  <ArrowDropDownIcon />
                </Button>
              </ButtonGroup>
            ))}
          <Menu anchorEl={createMenu} open={createMenu != null} onClose={() => setCreateMenu(null)}>
            {isPhone && <MenuItem onClick={() => chooseCreate("one")}>{t("sprints.new.button")}</MenuItem>}
            <MenuItem onClick={() => chooseCreate("several")}>{t("sprints.plan.item")}</MenuItem>
          </Menu>
        </Stack>
      </TitleRow>
      {creating === "one" && <NewSprintDialog projectId={projectId} sprints={sprints} onClose={() => setCreating(null)} />}
      {creating === "several" && <PlanSprintsDialog projectId={projectId} sprints={sprints} onClose={() => setCreating(null)} />}
      {editing && <EditSprintDialog sprint={editing} requireDates={project?.enableSprints !== false} onClose={() => setEditing(null)} />}
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        {t("sprints.intro")}
      </Typography>

      {isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("common.loading")}</Typography>
      ) : sprints.length === 0 ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("sprints.none")}</Typography>
      ) : (
        <>
          <FilterBar
            active={status !== "live"}
            primary={
              <TextField
                size="small"
                placeholder={t("sprints.search")}
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                sx={{ minWidth: 200, flexGrow: 1 }}
              />
            }>
            <TextField
              select
              size="small"
              label={t("sprints.status.label")}
              value={status}
              onChange={(e) => setStatus(e.target.value as SprintStatusFilter)}
              sx={{ minWidth: 160 }}
            >
              <MenuItem value="live">{t("sprints.status.live")}</MenuItem>
              <MenuItem value="any">{t("sprints.status.any")}</MenuItem>
              <MenuItem value="active">{t("sprints.status.active")}</MenuItem>
              <MenuItem value="planned">{t("sprints.status.planned")}</MenuItem>
              <MenuItem value="completed">{t("sprints.status.completed")}</MenuItem>
            </TextField>
            <TextField
              select
              size="small"
              label={t("sprints.sort.label")}
              value={sort}
              onChange={(e) => chooseSort(e.target.value as SprintSortKey)}
              sx={{ minWidth: 150 }}
            >
              <MenuItem value="start">{t("sprints.sort.start")}</MenuItem>
              <MenuItem value="end">{t("sprints.sort.end")}</MenuItem>
              <MenuItem value="name">{t("sprints.sort.name")}</MenuItem>
              <MenuItem value="progress">{t("sprints.sort.progress")}</MenuItem>
              <MenuItem value="items">{t("sprints.sort.items")}</MenuItem>
            </TextField>
            <Box sx={{ flexGrow: 1 }} />
            {choosable && (
              <ToggleButtonGroup
                size="small"
                exclusive
                value={view}
                onChange={(_, v) => v && setViewMode(v)}
                aria-label={t("sprints.view.label")}
              >
                <ToggleButton value="table" aria-label={t("sprints.view.table")}>
                  <Tooltip title={t("sprints.view.table")}>
                    <ViewListIcon fontSize="small" />
                  </Tooltip>
                </ToggleButton>
                <ToggleButton value="cards" aria-label={t("sprints.view.cards")}>
                  <Tooltip title={t("sprints.view.cards")}>
                    <ViewModuleIcon fontSize="small" />
                  </Tooltip>
                </ToggleButton>
              </ToggleButtonGroup>
            )}
          </FilterBar>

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
              {t("sprints.count", { count: sprints.length })}
              {status === "live" && health.hidden > 0 && ` · ${t("sprints.showing", { count: shown.length })}`}
            </Typography>
            <Typography
              variant="body2"
              onClick={() => setStatus(status === "active" ? "live" : "active")}
              sx={{
                color: "text.secondary",
                cursor: "pointer"
              }}>
              {t("sprints.health.active", { count: health.active })}
            </Typography>
            <Typography
              variant="body2"
              onClick={() => setStatus(status === "planned" ? "live" : "planned")}
              sx={{
                color: "text.secondary",
                cursor: "pointer"
              }}>
              {t("sprints.health.planned", { count: health.planned })}
            </Typography>
            <Typography
              variant="body2"
              color={health.ending ? "warning.main" : "text.secondary"}
              sx={{ cursor: "pointer" }}
              onClick={() => setEndingThisMonth((v) => !v)}
            >
              {t("sprints.health.ending", { count: health.ending })}
            </Typography>
          </Stack>

          {shown.length === 0 ? (
            <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
              <Typography gutterBottom sx={{
                color: "text.secondary"
              }}>
                {narrowed ? t("sprints.noMatch") : t("sprints.noneToShow")}
              </Typography>
              {narrowed && (
                <Button size="small" onClick={clearFilters}>
                  {t("sprints.clearFilters")}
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
                    {sortHeader("name", t("sprints.columns.sprint"))}
                    <TableCell>{t("sprints.columns.status")}</TableCell>
                    {sortHeader("start", t("sprints.columns.dates"))}
                    {sortHeader("items", t("sprints.columns.items"), "right")}
                    {sortHeader("progress", t("sprints.columns.progress"))}
                    <TableCell>{t("sprints.columns.goal")}</TableCell>
                    {canEditProject(project) && <TableCell padding="checkbox" />}
                  </TableRow>
                </TableHead>
                <TableBody>
                  {shown.map((s) => {
                    const { done, total } = sprintAmounts(s, measure);
                    return (
                      <TableRow key={s.id} hover sx={{ cursor: "pointer" }} onClick={() => open(s.id)}>
                        <TableCell sx={{ fontWeight: 600 }}>{s.name}</TableCell>
                        <TableCell><SprintStatusChip sprint={s} /></TableCell>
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
                              {t(measure === "tasks" ? "sprints.progressTasks" : "sprints.progressPoints", { done, total })}
                            </Typography>
                          </Stack>
                        </TableCell>
                        <TableCell sx={{ color: "text.secondary" }}>{s.goal || "-"}</TableCell>
                        {canEditProject(project) && (
                          <TableCell padding="checkbox" sx={{ pr: 1 }}>
                            <Tooltip title={t("sprints.detail.edit")}>
                              <IconButton
                                size="small"
                                aria-label={t("sprints.editRow", { name: s.name })}
                                onClick={(e) => {
                                  e.stopPropagation();
                                  setEditing(s);
                                }}
                              >
                                <EditIcon fontSize="small" />
                              </IconButton>
                            </Tooltip>
                          </TableCell>
                        )}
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
  const { t } = useTranslation();
  const { done, total } = sprintAmounts(sprint, measure);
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
        <SprintStatusChip sprint={sprint} />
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
          {sprint.itemCount === 0 ? t("sprints.empty") : t(measure === "tasks" ? "sprints.progressTasks" : "sprints.progressPoints", { done, total })}
        </Typography>
      </Stack>

      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {t("sprints.items", { count: sprint.itemCount })}
      </Typography>
    </Paper>
  );
}

/** Re-exported so the detail page shares one definition of "completed". */
export { SprintStatus };
