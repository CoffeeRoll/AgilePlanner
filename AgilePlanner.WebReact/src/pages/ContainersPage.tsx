import { useMemo, useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useParams, useSearchParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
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
import HelpOutlineIcon from "@mui/icons-material/HelpOutlined";
import ArrowDropDownIcon from "@mui/icons-material/ArrowDropDown";
import ViewListIcon from "@mui/icons-material/ViewList";
import ViewModuleIcon from "@mui/icons-material/ViewModule";
import {
  useAssignCardParentMutation,
  useGetCardLevelsQuery,
  useGetCardTypesQuery,
  useGetProjectEpicsQuery,
  useGetProjectQuery,
} from "../store/api";
import { canEditProject } from "../permissions";
import { apiErrorMessage } from "../apiError";
import type { CardDto } from "../types";
import { cardPath, cardRef, levelPlural, seededName } from "../labels";
import { cardColor, readableText } from "../cardColors";
import type { Measure } from "../reports";
import MeasureToggle from "../components/MeasureToggle";
import TitleRow from "../components/TitleRow";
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
import { chosenLevel, levelAbove, moveDestinations, unassignedBuckets } from "../containerBrowse";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { useListView } from "../hooks/useListView";
import { epicDates } from "../epicDates";
import { inContainerOn, isInside, useProjectLevels } from "../projectLevels";
import FilterBar from "../components/FilterBar";
import ContainerOutline from "../components/ContainerOutline";
import NewContainerDialog from "../components/NewContainerDialog";
import { useIsPhone } from "../hooks/useIsPhone";
import { useOutlineOpen } from "../hooks/useOutlineOpen";
import { ancestorsOf } from "../containerOutline";
import { offeredTypes } from "../quickAdd";
import AddIcon from "@mui/icons-material/Add";
import type { HierarchyLevelDto } from "../types";

/**
 * The project's containers on one page (Specs/PlanningLayouts.md, "One page for every level"):
 * its epics, features and containers on levels of its own, searched, filtered and sorted, each
 * opening at its own route. A type filter, kept in the address as `?level=`, narrows it to one
 * level, which brings back what only a level has: its "No {level}" bucket alone, and a column and
 * filter named for the level above.
 *
 * It grew from the Epics page (Specs/EpicsPage.md), which asks the server for every container
 * with its contents rolled up rather than downloading every card in the project.
 *
 * With every level shown, the table is an outline (Specs/SprintAndContainerPages.md section 3):
 * containers nested in the ones that hold them, opening to their work. One level chosen is the
 * flat table, with what only a level has.
 */
export default function ContainersPage() {
  const { projectId: projectIdParam } = useParams();
  const projectId = Number(projectIdParam);
  const [searchParams, setSearchParams] = useSearchParams();
  const navigate = useNavigate();
  const { data: project } = useGetProjectQuery(projectId);
  const { data, isLoading } = useGetProjectEpicsQuery(projectId);
  const { data: hierarchyLevels = [] } = useGetCardLevelsQuery();
  const { levels: projectLevels, isLoading: levelsLoading } = useProjectLevels(projectId);
  const { t } = useTranslation();

  // One level, every level (null), or one the address names that is no container level.
  const choice = chosenLevel(searchParams.get("level"), projectLevels, hierarchyLevels);
  const level = choice === "unknown" ? null : choice;
  const rank = level?.rank ?? null;
  // Every container comes back; with a level chosen, this page is the ones on it. Left to the
  // compiler to memoize.
  const all = data?.epics ?? [];
  const epics = rank == null ? all : all.filter((e) => e.levelRank === rank);
  const names = level
    ? { level: seededName(level.name, level.nameKey), levels: levelPlural(level) }
    : { level: t("epics.containers.one"), levels: t("epics.containers.other") };
  const levelNameOf = (e: CardDto) => {
    const l = hierarchyLevels.find((x) => x.rank === e.levelRank);
    return l ? seededName(l.name, l.nameKey) : "";
  };
  // The "No {level}" buckets: the chosen level's, or every level's that has something in it.
  const buckets = unassignedBuckets(level ? [level] : projectLevels, data?.outsideLevels, all);
  // The level above the chosen one, which holds these: a column and a filter named for it ("Epic"
  // on Features).
  const parentLevel = rank == null ? undefined : projectLevels.find((l) => l.rank > rank);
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
  const pickedCards = epics.filter((e) => picked.has(e.id));
  const destinations = moveDestinations(pickedCards, all, cardTypes);
  // Out of their containers: named for the level they leave when the picks share one.
  const leaving = levelAbove(pickedCards, projectLevels);
  const moveOutLabel = !leaving
    ? null
    : new Set(pickedCards.map((p) => p.levelRank)).size === 1
      ? t("epics.parent.none", { level: seededName(leaving.name, leaving.nameKey) })
      : t("epics.containers.noContainer");
  // A new pick starts over from any failed move's message.
  const pick = (next: Set<number>) => {
    setMoveError(null);
    setPicked(next);
  };
  const togglePicked = (id: number) => {
    const next = new Set(picked);
    if (next.has(id)) next.delete(id);
    else next.add(id);
    pick(next);
  };
  const moveTo = (parentId: number | null) => {
    setMoveMenu(null);
    setMoveError(null);
    Promise.all(pickedCards.map((c) => assignCardParent({ id: c.id, parentId }).unwrap()))
      .then(() => setPicked(new Set()))
      .catch((e) => setMoveError(apiErrorMessage(e)));
  };
  // Another level shows other rows and another level above: the picks and that filter start over.
  useAdjustOnChange([rank], () => {
    setPicked(new Set());
    setParentFilter("any");
  });

  const [measure, setMeasure] = useState<Measure>("points");
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<EpicStatusFilter>("open");
  const [contents, setContents] = useState<EpicContentsFilter>("any");
  const [overdueOnly, setOverdueOnly] = useState(false);
  const [sort, setSort] = useState<EpicSortKey>("due");
  const [descending, setDescending] = useState(false);
  // The outline is the one table a phone can show, as an indented list (decision S6).
  const { view, setViewMode, choosable } = useListView("epics", { phoneChoosable: level == null });
  const isPhone = useIsPhone();
  const outlined = view === "table" && level == null;
  const openState = useOutlineOpen(projectId);

  // "New": one item per container level the project can create on, top first, or one button when
  // there is only one (Specs/SprintAndContainerPages.md, "The \"New\" button").
  const containerTypes = project ? offeredTypes(cardTypes, project.type).filter((x) => x.kind === "Container") : [];
  const typesOn = (l: HierarchyLevelDto) => containerTypes.filter((x) => x.level === l.rank);
  const creatable = [...projectLevels].filter((l) => typesOn(l).length > 0).sort((a, b) => b.rank - a.rank);
  const [newMenu, setNewMenu] = useState<HTMLElement | null>(null);
  const [creating, setCreating] = useState<HierarchyLevelDto | null>(null);
  const chooseNew = (l: HierarchyLevelDto) => {
    setNewMenu(null);
    setCreating(l);
  };
  const newLabel = (l: HierarchyLevelDto) => t("epics.new.level", { level: seededName(l.name, l.nameKey) });
  // A container made inside another shows in the outline: the way down to it opens.
  const created = (c: CardDto) => {
    if (c.parentId == null) return;
    openState.setOpen(new Set([...openState.open, c.parentId, ...ancestorsOf([c.parentId], all)]));
  };

  const chooseSort = (key: EpicSortKey) => {
    setSort(key);
    setDescending(defaultDescending(key));
  };
  const toggleSort = (key: EpicSortKey) => {
    if (sort === key) setDescending((d) => !d);
    else chooseSort(key);
  };
  // The level is kept in the address, so a link or a reload lands on the same list.
  const chooseLevel = (value: string) =>
    setSearchParams(
      (prev) => {
        const next = new URLSearchParams(prev);
        if (value === "all") next.delete("level");
        else next.set("level", value);
        return next;
      },
      { replace: true },
    );
  // A level the address names that the project's types no longer use stays choosable while shown.
  const levelOptions = level && !projectLevels.some((l) => l.id === level.id) ? [...projectLevels, level] : projectLevels;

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
  const health = epicHealth(epics);
  // The outline's order is the sort's, over every container, so a muted row sorts as it would match.
  const sortedAll = filterSortEpics(all, { search: "", status: "any", contents: "any", sort, descending });
  const matched = new Set(shown.map((e) => e.id));
  // A filter that narrows the list opens the path to every match. "Open", the default, does not,
  // or every first visit would open every container.
  const reveal = search.trim() !== "" || contents !== "any" || overdueOnly || (status !== "open" && status !== "any");
  // A card's type by name in the outline: "Story" on work, the container's own type above it.
  const typeNameOf = (c: CardDto) => {
    const type = cardTypes.find((x) => x.type === c.type);
    return type ? seededName(type.name, type.nameKey) : levelNameOf(c);
  };

  const narrowed = search.trim() !== "" || status !== "open" || contents !== "any" || overdueOnly || parentFilter !== "any";
  const clearFilters = () => {
    setSearch("");
    setStatus("open");
    setContents("any");
    setOverdueOnly(false);
    setParentFilter("any");
  };

  const open = (id: number) => navigate(`/projects/${projectId}/containers/${id}`);
  // An outline row opens its container's page, or a work card's own.
  const openCard = (c: CardDto) => ((c.levelRank ?? 0) > 0 ? open(c.id) : navigate(cardPath(c)));
  const openNone = (levelId: number) => navigate(`/projects/${projectId}/levels/${levelId}/none`);

  // `lead` is a control put before the label, such as the outline's "Expand all".
  const sortHeader = (field: EpicSortKey, label: string, align: "left" | "right" = "left", lead?: { node: ReactNode; pl: number }) => {
    const active = sort === field;
    const direction = active ? (descending ? "desc" : "asc") : "asc";
    return (
      <TableCell sortDirection={active ? direction : false} align={align} sx={{ whiteSpace: "nowrap", ...(lead && { pl: lead.pl }) }}>
        {lead?.node}
        <TableSortLabel active={active} direction={direction} onClick={() => toggleSort(field)}>
          {label}
        </TableSortLabel>
      </TableCell>
    );
  };

  if (!project || levelsLoading) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );
  if (choice === "unknown") {
    return <Alert severity="info">{t("epics.levelNotFound")}</Alert>;
  }

  const bucketName = (b: (typeof buckets)[number]) => seededName(b.level.name, b.level.nameKey);

  // Picks that include the top level have nowhere to go, and the strip says so.
  const nowhere = picked.size > 0 && !moveOutLabel && destinations.length === 0;
  const topPicked = projectLevels.find((l) => l.rank === Math.max(...pickedCards.map((p) => p.levelRank ?? 0)));

  // What to do with the picked rows. It takes the health strip's place, at the same height, so
  // picking a row moves nothing below it.
  const selectionBar = (
    <Stack
      direction="row"
      spacing={1}
      useFlexGap
      sx={{ alignItems: "center", flexWrap: "wrap", width: "100%", px: 1, py: 0.25, borderRadius: 1, bgcolor: "action.selected" }}
    >
      <Typography variant="body2" sx={{ fontWeight: 600 }}>
        {t("epics.selection.picked", { n: picked.size })}
      </Typography>
      <Button
        size="small"
        variant="contained"
        disabled={nowhere}
        aria-describedby={nowhere ? "containers-move-nowhere" : undefined}
        onClick={(e) => setMoveMenu(e.currentTarget)}
      >
        {t("epics.selection.moveTo")}
      </Button>
      <Button size="small" onClick={() => pick(new Set())}>
        {t("epics.selection.clear")}
      </Button>
      {moveError ? (
        <Typography variant="body2" role="alert" sx={{ color: "error.main" }}>
          {moveError}
        </Typography>
      ) : (
        nowhere && (
          <Typography id="containers-move-nowhere" variant="body2" sx={{ color: "text.secondary" }}>
            {topPicked ? t("epics.selection.nowhereTop", { level: levelPlural(topPicked) }) : t("epics.selection.nowhere")}
          </Typography>
        )
      )}
      <Menu anchorEl={moveMenu} open={moveMenu != null} onClose={() => setMoveMenu(null)} slotProps={{ paper: { sx: { maxHeight: 360 } } }}>
        {moveOutLabel && <MenuItem onClick={() => moveTo(null)}>{moveOutLabel}</MenuItem>}
        {destinations.map((c) => (
          <MenuItem key={c.id} onClick={() => moveTo(c.id)}>
            {cardRef(c)} · {c.title}
          </MenuItem>
        ))}
      </Menu>
    </Stack>
  );

  return (
    <Box sx={{ maxWidth: 1100 }}>
      <TitleRow title={t("epics.containers.title")}>
        <Stack direction="row" spacing={1}>
          <MeasureToggle value={measure} onChange={setMeasure} />
          {canEdit && creatable.length > 0 &&
            (isPhone ? (
              <IconButton
                color="primary"
                aria-label={creatable.length === 1 ? newLabel(creatable[0]) : t("epics.new.button")}
                onClick={(e) => (creatable.length === 1 ? chooseNew(creatable[0]) : setNewMenu(e.currentTarget))}
              >
                <AddIcon />
              </IconButton>
            ) : (
              <Button
                variant="contained"
                startIcon={<AddIcon />}
                endIcon={creatable.length > 1 ? <ArrowDropDownIcon /> : undefined}
                onClick={(e) => (creatable.length === 1 ? chooseNew(creatable[0]) : setNewMenu(e.currentTarget))}
              >
                {creatable.length === 1 ? newLabel(creatable[0]) : t("epics.new.button")}
              </Button>
            ))}
          <Menu anchorEl={newMenu} open={newMenu != null} onClose={() => setNewMenu(null)}>
            {creatable.map((l) => (
              <MenuItem key={l.id} onClick={() => chooseNew(l)}>
                {newLabel(l)}
              </MenuItem>
            ))}
          </Menu>
        </Stack>
      </TitleRow>
      {creating && (
        <NewContainerDialog
          projectId={projectId}
          levelName={seededName(creating.name, creating.nameKey)}
          types={typesOn(creating)}
          allTypes={cardTypes}
          containers={all}
          onCreated={created}
          onClose={() => setCreating(null)}
        />
      )}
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
      ) : epics.length === 0 && buckets.length === 0 ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("epics.none", names)}</Typography>
      ) : (
        <>
          <FilterBar
            active={status !== "open" || contents !== "any" || parentFilter !== "any" || (levelOptions.length > 1 && level != null)}
            primary={
              <TextField
                size="small"
                placeholder={t("epics.search", names)}
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                sx={{ minWidth: 200, flexGrow: 1 }}
              />
            }>
            {levelOptions.length > 1 && (
              <TextField
                select
                size="small"
                label={t("epics.containers.type")}
                value={level ? String(level.id) : "all"}
                onChange={(e) => chooseLevel(e.target.value)}
                sx={{ minWidth: 130 }}
              >
                <MenuItem value="all">{t("epics.containers.allTypes")}</MenuItem>
                {levelOptions.map((l) => (
                  <MenuItem key={l.id} value={String(l.id)}>
                    {levelPlural(l)}
                  </MenuItem>
                ))}
              </TextField>
            )}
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
                <ToggleButton value="table" aria-label={t(level ? "epics.view.table" : "epics.view.outline")}>
                  <Tooltip title={t(level ? "epics.view.table" : "epics.view.outline")}>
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
          </FilterBar>

          {/* The health strip, clickable quick-filters, or what to do with the picked rows. */}
          <Box sx={{ display: "flex", alignItems: "center", minHeight: 36, mb: 1 }}>
            {picked.size > 0 ? (
              selectionBar
            ) : (
              <Stack
                direction="row"
                spacing={2}
                useFlexGap
                sx={{
                  flexWrap: "wrap",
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
            )}
          </Box>

          {shown.length === 0 && (outlined || buckets.length === 0) ? (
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
          ) : outlined ? (
            <ContainerOutline
              projectId={projectId}
              projectType={project.type}
              openState={openState}
              containers={all}
              sorted={sortedAll}
              matched={matched}
              reveal={reveal}
              measure={measure}
              typeNameOf={typeNameOf}
              sortHeader={sortHeader}
              onOpenCard={openCard}
              compact={isPhone}
              canEdit={canEdit}
              cardTypes={cardTypes}
              selection={
                canEdit
                  ? {
                      picked,
                      toggle: togglePicked,
                      setAll: (on) => pick(on ? new Set(shown.map((s) => s.id)) : new Set()),
                    }
                  : undefined
              }
            />
          ) : view === "cards" ? (
            <Box sx={{ display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(280px, 1fr))", gap: 2, alignItems: "stretch" }}>
              {shown.map((e) => (
                <EpicCard key={e.id} epic={e} typeName={level ? undefined : levelNameOf(e)} measure={measure} onOpen={() => open(e.id)} />
              ))}
              {/* Pinned last, and only when there is something in them: work that belongs to no theme
                  is exactly the work that goes missing, and it had nowhere to be seen before. */}
              {buckets.map((b) => (
                <NoEpicCard
                  key={b.level.id}
                  levelName={bucketName(b)}
                  itemCount={b.work?.itemCount ?? 0}
                  done={measure === "tasks" ? b.work?.doneItemCount ?? 0 : b.work?.donePoints ?? 0}
                  total={measure === "tasks" ? b.work?.itemCount ?? 0 : b.work?.totalPoints ?? 0}
                  measure={measure}
                  onOpen={() => openNone(b.level.id)}
                />
              ))}
            </Box>
          ) : (
            <Paper variant="outlined" sx={{ overflowX: "auto" }}>
              <Table size="small">
                <TableHead>
                  <TableRow>
                    {canEdit && (
                      <TableCell padding="checkbox">
                        <Checkbox
                          size="small"
                          checked={shown.length > 0 && shown.every((e) => picked.has(e.id))}
                          indeterminate={picked.size > 0 && !shown.every((e) => picked.has(e.id))}
                          onChange={(e) => pick(e.target.checked ? new Set(shown.map((s) => s.id)) : new Set())}
                          slotProps={{ input: { "aria-label": t("epics.selection.all") } }}
                        />
                      </TableCell>
                    )}
                    {sortHeader("ref", t("epics.columns.ref"))}
                    {sortHeader("title", level ? names.level : t("epics.sort.title"))}
                    {!level && <TableCell>{t("epics.containers.type")}</TableCell>}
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
                        {!level && (
                          <TableCell sx={{ color: "text.secondary", whiteSpace: "nowrap" }}>{levelNameOf(e)}</TableCell>
                        )}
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
                  {buckets.map((b) => (
                    <TableRow key={`none-${b.level.id}`} hover sx={{ cursor: "pointer" }} onClick={() => openNone(b.level.id)}>
                      {canEdit && <TableCell padding="checkbox" />}
                      <TableCell>
                        <Chip size="small" variant="outlined" label="-" />
                      </TableCell>
                      <TableCell sx={{ fontStyle: "italic" }}>{t("epics.noEpic.title", { level: bucketName(b) })}</TableCell>
                      {!level && <TableCell />}
                      {parentLevel && <TableCell />}
                      <TableCell />
                      <TableCell />
                      <TableCell align="right">{b.work?.itemCount ?? 0}</TableCell>
                      <TableCell sx={{ color: "text.secondary" }}>
                        {measure === "tasks"
                          ? t("epics.progressTasks", { done: b.work?.doneItemCount ?? 0, total: b.work?.itemCount ?? 0 })
                          : t("epics.progressPoints", { done: b.work?.donePoints ?? 0, total: b.work?.totalPoints ?? 0 })}
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </Paper>
          )}
        </>
      )}
    </Box>
  );
}

function EpicCard({
  epic,
  typeName,
  measure,
  onOpen,
}: {
  epic: CardDto;
  /** Its level's name, shown when the page lists every level. */
  typeName?: string;
  measure: Measure;
  onOpen: () => void;
}) {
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
        {typeName && (
          <Typography variant="caption" noWrap sx={{ color: "text.secondary" }}>
            {typeName}
          </Typography>
        )}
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
