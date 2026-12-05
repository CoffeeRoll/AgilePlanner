import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, useNavigate, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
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
import HelpOutlineIcon from "@mui/icons-material/HelpOutlined";
import ListAltIcon from "@mui/icons-material/ListAlt";
import ViewListIcon from "@mui/icons-material/ViewList";
import ViewModuleIcon from "@mui/icons-material/ViewModule";
import {
  useAssignCardParentMutation,
  useGetCardLevelsQuery,
  useGetCardTypesQuery,
  useGetProjectEpicsQuery,
  useGetProjectQuery,
} from "../store/api";
import { canParent } from "../hierarchy";
import { canEditProject } from "../permissions";
import { apiErrorMessage } from "../apiError";
import type { CardDto } from "../types";
import { cardRef, levelPlural, seededName } from "../labels";
import { cardColor, readableText } from "../cardColors";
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
import { useListView } from "../hooks/useListView";
import { epicDates } from "../epicDates";
import { inContainerOn, isInside, useProjectLevels } from "../projectLevels";

/**
 * One level's browse page: search, filter and sort over the project's containers on that level
 * ("Features", "Epics", or a level of the project's own), opening one at its own route, plus the
 * "No {level}" bucket (Specs/PlanningLayouts.md, "A browse page for every level").
 *
 * It grew from the Epics page (Specs/EpicsPage.md), which asks the server for every container
 * with its contents rolled up rather than downloading every card in the project.
 */
export default function LevelPage() {
  const { projectId: projectIdParam, levelId: levelIdParam } = useParams();
  const projectId = Number(projectIdParam);
  const levelId = Number(levelIdParam);
  const navigate = useNavigate();
  const { data: project } = useGetProjectQuery(projectId);
  const { data, isLoading } = useGetProjectEpicsQuery(projectId);
  const { data: hierarchyLevels = [] } = useGetCardLevelsQuery();
  const { t } = useTranslation();

  const level = useMemo(() => hierarchyLevels.find((l) => l.id === levelId), [hierarchyLevels, levelId]);
  const rank = level?.rank ?? -1;
  // Every container comes back; this page is the ones on its level.
  const all = useMemo(() => data?.epics ?? [], [data]);
  const epics = useMemo(() => all.filter((e) => e.levelRank === rank), [all, rank]);
  const names = { level: level ? seededName(level.name, level.nameKey) : "", levels: level ? levelPlural(level) : "" };
  // The "No {level}" bucket: the work in no container on this level, as the server counts it,
  // and the containers below it that sit in none.
  const outside = data?.outsideLevels?.find((o) => o.levelId === levelId);
  const outsideContainers = all.filter((e) => (e.levelRank ?? 0) < rank && !inContainerOn(e, rank, all));
  // The level above, which holds these: a column and a filter named for it ("Epic" on Features).
  const { levels: projectLevels } = useProjectLevels(projectId);
  const parentLevel = projectLevels.find((l) => l.rank > rank);
  const parentRank = parentLevel?.rank ?? null;
  const parentName = parentLevel ? seededName(parentLevel.name, parentLevel.nameKey) : "";
  const parents = parentLevel ? all.filter((e) => e.levelRank === parentLevel.rank) : [];
  const holderOf = (e: CardDto) => all.find((p) => p.id === e.parentId);
  const [parentFilter, setParentFilter] = useState<"any" | "none" | number>("any");

  // Moving many at once: rows picked in the table go into one container, or out of theirs. Only
  // the containers every picked row may go in are offered, by the rule the server applies.
  const canEdit = canEditProject(project);
  const { data: cardTypes = [] } = useGetCardTypesQuery(projectId);
  const [assignCardParent] = useAssignCardParentMutation();
  const [picked, setPicked] = useState<Set<number>>(new Set());
  const [moveMenu, setMoveMenu] = useState<HTMLElement | null>(null);
  const [moveError, setMoveError] = useState<string | null>(null);
  const typeOf = (c: CardDto) => cardTypes.find((ct) => ct.type === c.type);
  const pickedCards = epics.filter((e) => picked.has(e.id));
  const destinations = all.filter(
    (c) =>
      (c.levelRank ?? 0) > rank &&
      pickedCards.every((p) => {
        const child = typeOf(p);
        const parent = typeOf(c);
        return !!child && !!parent && canParent(child, parent, "SameProject");
      }),
  );
  const togglePicked = (id: number) =>
    setPicked((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  const moveTo = (parentId: number | null) => {
    setMoveMenu(null);
    setMoveError(null);
    Promise.all(pickedCards.map((c) => assignCardParent({ id: c.id, parentId }).unwrap()))
      .then(() => setPicked(new Set()))
      .catch((e) => setMoveError(apiErrorMessage(e)));
  };

  const [measure, setMeasure] = useState<Measure>("points");
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<EpicStatusFilter>("open");
  const [contents, setContents] = useState<EpicContentsFilter>("any");
  const [overdueOnly, setOverdueOnly] = useState(false);
  const [sort, setSort] = useState<EpicSortKey>("due");
  const [descending, setDescending] = useState(false);
  const { view, setViewMode, choosable } = useListView("epics");

  const chooseSort = (key: EpicSortKey) => {
    setSort(key);
    setDescending(defaultDescending(key));
  };
  const toggleSort = (key: EpicSortKey) => {
    if (sort === key) setDescending((d) => !d);
    else chooseSort(key);
  };

  const options = useMemo<EpicBrowseOptions>(
    () => ({ search, status, contents, sort, descending, overdueOnly }),
    [search, status, contents, sort, descending, overdueOnly],
  );
  // Left to the compiler to memoize: the level above comes from queries of its own.
  const inParent = (e: CardDto) =>
    parentFilter === "any" ||
    (parentFilter === "none"
      ? parentRank == null || !inContainerOn(e, parentRank, all)
      : isInside(e, parentFilter, all));
  const shown = filterSortEpics(epics.filter(inParent), options);
  const health = useMemo(() => epicHealth(epics), [epics]);

  const narrowed = search.trim() !== "" || status !== "open" || contents !== "any" || overdueOnly || parentFilter !== "any";
  const clearFilters = () => {
    setSearch("");
    setStatus("open");
    setContents("any");
    setOverdueOnly(false);
    setParentFilter("any");
  };

  const open = (id: number) => navigate(`/projects/${projectId}/containers/${id}`);
  const openNone = () => navigate(`/projects/${projectId}/levels/${levelId}/none`);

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

  if (!project || (hierarchyLevels.length === 0 && !level)) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );
  if (!level || level.rank === 0) {
    return <Alert severity="info">{t("epics.levelNotFound")}</Alert>;
  }

  const hasUnassigned = (outside?.itemCount ?? 0) > 0 || outsideContainers.length > 0;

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
        <Typography variant="h4">{names.levels}</Typography>
        <Stack direction="row" spacing={1.5} sx={{
          alignItems: "center"
        }}>
          <MeasureToggle value={measure} onChange={setMeasure} />
          <Button startIcon={<ListAltIcon />} component={RouterLink} to={`/projects/${projectId}`}>
            {t("epics.planWork")}
          </Button>
        </Stack>
      </Stack>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        {t("epics.intro", names)}
      </Typography>

      {isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("common.loading")}</Typography>
      ) : epics.length === 0 && !hasUnassigned ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("epics.none", names)}</Typography>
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
              placeholder={t("epics.search", names)}
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              sx={{ minWidth: 200, flexGrow: 1 }}
            />
            <TextField
              select
              size="small"
              label={t("epics.status.label")}
              value={status}
              onChange={(e) => setStatus(e.target.value as EpicStatusFilter)}
              sx={{ minWidth: 130 }}
            >
              <MenuItem value="open">{t("epics.status.open")}</MenuItem>
              <MenuItem value="any">{t("epics.status.any")}</MenuItem>
            </TextField>
            <TextField
              select
              size="small"
              label={t("epics.contents.label")}
              value={contents}
              onChange={(e) => setContents(e.target.value as EpicContentsFilter)}
              sx={{ minWidth: 150 }}
            >
              <MenuItem value="any">{t("epics.contents.any")}</MenuItem>
              <MenuItem value="work">{t("epics.contents.work")}</MenuItem>
              <MenuItem value="empty">{t("epics.contents.empty")}</MenuItem>
            </TextField>
            {parentLevel && (
              <TextField
                select
                size="small"
                label={parentName}
                value={String(parentFilter)}
                onChange={(e) => {
                  const v = e.target.value;
                  setParentFilter(v === "any" || v === "none" ? v : Number(v));
                }}
                sx={{ minWidth: 150 }}
              >
                <MenuItem value="any">{t("epics.parent.any")}</MenuItem>
                <MenuItem value="none">{t("epics.parent.none", { level: parentName })}</MenuItem>
                {parents.map((p) => (
                  <MenuItem key={p.id} value={String(p.id)}>
                    {cardRef(p)} · {p.title}
                  </MenuItem>
                ))}
              </TextField>
            )}
            <TextField
              select
              size="small"
              label={t("epics.sort.label")}
              value={sort}
              onChange={(e) => chooseSort(e.target.value as EpicSortKey)}
              sx={{ minWidth: 150 }}
            >
              <MenuItem value="due">{t("epics.sort.due")}</MenuItem>
              <MenuItem value="ref">{t("epics.sort.ref")}</MenuItem>
              <MenuItem value="title">{t("epics.sort.title")}</MenuItem>
              <MenuItem value="progress">{t("epics.sort.progress")}</MenuItem>
              <MenuItem value="items">{t("epics.sort.items")}</MenuItem>
              <MenuItem value="updated">{t("epics.sort.updated")}</MenuItem>
            </TextField>
            <Box sx={{ flexGrow: 1 }} />
            {choosable && (
              <ToggleButtonGroup
                size="small"
                exclusive
                value={view}
                onChange={(_, v) => v && setViewMode(v)}
                aria-label={t("epics.view.label")}
              >
                <ToggleButton value="table" aria-label={t("epics.view.table")}>
                  <Tooltip title={t("epics.view.table")}>
                    <ViewListIcon fontSize="small" />
                  </Tooltip>
                </ToggleButton>
                <ToggleButton value="cards" aria-label={t("epics.view.cards")}>
                  <Tooltip title={t("epics.view.cards")}>
                    <ViewModuleIcon fontSize="small" />
                  </Tooltip>
                </ToggleButton>
              </ToggleButtonGroup>
            )}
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
              {t("epics.count", { count: health.total, ...names })}
            </Typography>
            <Typography
              variant="body2"
              onClick={() => setStatus(status === "open" ? "any" : "open")}
              sx={{
                color: "text.secondary",
                cursor: "pointer"
              }}>
              {t("epics.health.open", { count: health.open })}
            </Typography>
            <Typography
              variant="body2"
              color={health.overdue ? "error.main" : "text.secondary"}
              sx={{ cursor: "pointer" }}
              onClick={() => setOverdueOnly((v) => !v)}
            >
              {t("epics.health.overdue", { count: health.overdue })}
            </Typography>
            <Typography
              variant="body2"
              color={health.empty ? "warning.main" : "text.secondary"}
              sx={{ cursor: "pointer" }}
              onClick={() => setContents(contents === "empty" ? "any" : "empty")}
            >
              {t("epics.health.empty", { count: health.empty })}
            </Typography>
          </Stack>

          {shown.length === 0 && !hasUnassigned ? (
            <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
              <Typography gutterBottom sx={{
                color: "text.secondary"
              }}>
                {narrowed ? t("epics.noMatch", names) : t("epics.noneToShow", names)}
              </Typography>
              {narrowed && (
                <Button size="small" onClick={clearFilters}>
                  {t("epics.clearFilters")}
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
              {hasUnassigned && (
                <NoEpicCard
                  levelName={names.level}
                  itemCount={outside?.itemCount ?? 0}
                  done={measure === "tasks" ? outside?.doneItemCount ?? 0 : outside?.donePoints ?? 0}
                  total={measure === "tasks" ? outside?.itemCount ?? 0 : outside?.totalPoints ?? 0}
                  measure={measure}
                  onOpen={openNone}
                />
              )}
            </Box>
          ) : (
            <Paper variant="outlined" sx={{ overflowX: "auto" }}>
              {moveError && (
                <Alert severity="error" onClose={() => setMoveError(null)} sx={{ m: 1 }}>
                  {moveError}
                </Alert>
              )}
              {picked.size > 0 && (
                <Stack direction="row" spacing={1} sx={{ alignItems: "center", px: 2, py: 1, bgcolor: "action.selected" }}>
                  <Typography variant="body2">{t("epics.selection.picked", { n: picked.size })}</Typography>
                  <Button size="small" variant="contained" onClick={(e) => setMoveMenu(e.currentTarget)}>
                    {t("epics.selection.moveTo")}
                  </Button>
                  <Button size="small" onClick={() => setPicked(new Set())}>
                    {t("epics.selection.clear")}
                  </Button>
                  <Menu anchorEl={moveMenu} open={moveMenu != null} onClose={() => setMoveMenu(null)} slotProps={{ paper: { sx: { maxHeight: 360 } } }}>
                    {parentLevel && (
                      <MenuItem onClick={() => moveTo(null)}>{t("epics.parent.none", { level: parentName })}</MenuItem>
                    )}
                    {destinations.map((c) => (
                      <MenuItem key={c.id} onClick={() => moveTo(c.id)}>
                        {cardRef(c)} · {c.title}
                      </MenuItem>
                    ))}
                  </Menu>
                </Stack>
              )}
              <Table size="small">
                <TableHead>
                  <TableRow>
                    {canEdit && (
                      <TableCell padding="checkbox">
                        <Checkbox
                          size="small"
                          checked={shown.length > 0 && shown.every((e) => picked.has(e.id))}
                          indeterminate={picked.size > 0 && !shown.every((e) => picked.has(e.id))}
                          onChange={(e) => setPicked(e.target.checked ? new Set(shown.map((s) => s.id)) : new Set())}
                          slotProps={{ input: { "aria-label": t("epics.selection.all") } }}
                        />
                      </TableCell>
                    )}
                    {sortHeader("ref", t("epics.columns.ref"))}
                    {sortHeader("title", names.level)}
                    {parentLevel && <TableCell>{parentName}</TableCell>}
                    <TableCell>{t("epics.columns.status")}</TableCell>
                    {sortHeader("due", t("epics.columns.dates"))}
                    {sortHeader("items", t("epics.columns.items"), "right")}
                    {sortHeader("progress", t("epics.columns.progress"))}
                  </TableRow>
                </TableHead>
                <TableBody>
                  {shown.map((e) => {
                    const { done, total } = epicAmounts(e, measure);
                    const late = isEpicOverdue(e);
                    return (
                      <TableRow key={e.id} hover selected={picked.has(e.id)} sx={{ cursor: "pointer" }} onClick={() => open(e.id)}>
                        {canEdit && (
                          <TableCell padding="checkbox" onClick={(ev) => ev.stopPropagation()}>
                            <Checkbox
                              size="small"
                              checked={picked.has(e.id)}
                              onChange={() => togglePicked(e.id)}
                              slotProps={{ input: { "aria-label": t("epics.selection.one", { title: e.title }) } }}
                            />
                          </TableCell>
                        )}
                        <TableCell sx={{ whiteSpace: "nowrap" }}>
                          <Chip
                            size="small"
                            label={cardRef(e)}
                            sx={{ bgcolor: cardColor(e), color: readableText(cardColor(e)) }}
                          />
                        </TableCell>
                        <TableCell sx={{ fontWeight: 600 }}>{e.title}</TableCell>
                        {parentLevel && (
                          <TableCell sx={{ color: "text.secondary" }}>{holderOf(e)?.title ?? "-"}</TableCell>
                        )}
                        <TableCell>
                          <Chip size="small" variant="outlined" label={e.state} />
                        </TableCell>
                        <TableCell sx={{ whiteSpace: "nowrap", color: late ? "error.main" : undefined }}>
                          {epicDates(e) ?? "-"}
                          {late && ` · ${t("epics.overdue")}`}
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
                              {t(measure === "tasks" ? "epics.progressTasks" : "epics.progressPoints", { done, total })}
                            </Typography>
                          </Stack>
                        </TableCell>
                      </TableRow>
                    );
                  })}
                  {hasUnassigned && (
                    <TableRow hover sx={{ cursor: "pointer" }} onClick={openNone}>
                      {canEdit && <TableCell padding="checkbox" />}
                      <TableCell>
                        <Chip size="small" variant="outlined" label="-" />
                      </TableCell>
                      <TableCell sx={{ fontStyle: "italic" }}>{t("epics.noEpic.title", names)}</TableCell>
                      {parentLevel && <TableCell />}
                      <TableCell />
                      <TableCell />
                      <TableCell align="right">{outside?.itemCount ?? 0}</TableCell>
                      <TableCell sx={{ color: "text.secondary" }}>
                        {measure === "tasks"
                          ? t("epics.progressTasks", { done: outside?.doneItemCount ?? 0, total: outside?.itemCount ?? 0 })
                          : t("epics.progressPoints", { done: outside?.donePoints ?? 0, total: outside?.totalPoints ?? 0 })}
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
  const { t } = useTranslation();
  const { done, total } = epicAmounts(epic, measure);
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
        // The epic's color, its own or its type's, as on the board and timeline.
        borderLeft: `4px solid ${cardColor(epic)}`,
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
          label={cardRef(epic)}
          sx={{ bgcolor: cardColor(epic), color: readableText(cardColor(epic)) }}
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
          {late && ` · ${t("epics.overdue")}`}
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
          {epic.itemCount === 0 ? t("epics.empty") : t(measure === "tasks" ? "epics.progressTasks" : "epics.progressPoints", { done, total })}
        </Typography>
      </Stack>

      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {t("epics.items", { count: epic.itemCount })}
      </Typography>
    </Paper>
  );
}

function NoEpicCard({
  levelName,
  itemCount,
  done,
  total,
  measure,
  onOpen,
}: {
  levelName: string;
  itemCount: number;
  done: number;
  total: number;
  measure: Measure;
  onOpen: () => void;
}) {
  const { t } = useTranslation();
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
        }}>{t("epics.noEpic.title", { level: levelName })}</Typography>
      </Stack>
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {t("epics.noEpic.description", { level: levelName })}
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
          {t(measure === "tasks" ? "epics.progressTasks" : "epics.progressPoints", { done, total })}
        </Typography>
      </Stack>

      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {t("epics.items", { count: itemCount })}
      </Typography>
    </Paper>
  );
}
