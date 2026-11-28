import { useState } from "react";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { Link as RouterLink, Navigate, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  FormControlLabel,
  IconButton,
  MenuItem,
  Paper,
  Stack,
  Switch,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from "@mui/material";
import ViewKanbanIcon from "@mui/icons-material/ViewKanban";
import {
  useActivateSprintMutation,
  useAssignCardParentMutation,
  useAssignCardSprintMutation,
  useCompleteSprintMutation,
  useCreateCardMutation,
  useCreateSprintMutation,
  useReorderCardMutation,
  useGetBoardsByProjectQuery,
  useGetCardLevelsQuery,
  useGetCardTypesQuery,
  useGetProjectCardsQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
} from "../store/api";
import { ProjectRole, ProjectType, SprintStatus, type CardDto, type SprintDto } from "../types";
import { projectTypeLabel } from "../labels";
import { projectFeatures } from "../features";
import { projectBoard, projectBoardPath } from "../boards";
import { canEditProject } from "../permissions";
import { prefKeys } from "../prefs";
import { CARD_SORTS, isCardSort, type CardSort } from "../cardSort";
import { BACKLOG, offeredTypes, type Destination } from "../quickAdd";
import { canParent, outsideLevel, workUnder } from "../hierarchy";
import { levelPlural, seededName } from "../labels";
import { i18n } from "../i18n";
import { useTranslation } from "react-i18next";
import AddIcon from "@mui/icons-material/Add";
import UnfoldLessIcon from "@mui/icons-material/UnfoldLess";
import UnfoldMoreIcon from "@mui/icons-material/UnfoldMore";
import CardEditorDialog from "../components/CardEditorDialog";
import QuickAddDialog from "../components/QuickAddDialog";
import BacklogBucket from "../components/planning/BacklogBucket";
import SprintBucket from "../components/planning/SprintBucket";
import EpicBucket from "../components/planning/EpicBucket";
import PlanContainerDialog from "../components/PlanContainerDialog";
import BucketShell from "../components/planning/BucketShell";
import ExportBucketMenu from "../components/transfer/ExportBucketMenu";
import { useCardFlagMenu } from "../components/useCardFlagMenu";
import CompleteSprintDialog from "../components/CompleteSprintDialog";
import EditSprintDialog from "../components/EditSprintDialog";
import { readJsonPref, readPref, writeJsonPref, writePref } from "../storage";
import { apiErrorMessage } from "../apiError";

/** The planning page's configurable columns. The "sprints" column plans into sprints, or - when
 * the project has sprints disabled - into dateless "boards" (a sprint IS a board); only the label
 * changes. */
type PanelId = "backlog" | "sprints" | "epics";

/** The columns a project can show. Constants, so the choice keeps its identity between
 * renders; nothing changes them in place. */
const PANELS_WITH_EPICS: readonly PanelId[] = ["backlog", "sprints", "epics"];
const PANELS_WITHOUT_EPICS: readonly PanelId[] = ["backlog", "sprints"];

/** Column label; the grouping column reads "Boards" when the project plans dateless boards. */
function panelLabel(id: PanelId, usesSprints: boolean): string {
  if (id === "backlog") return i18n.t("planning.panels.backlog");
  if (id === "epics") return i18n.t("planning.panels.epics");
  return usesSprints ? i18n.t("planning.panels.sprints") : i18n.t("planning.panels.boards");
}

export default function ProjectDetailPage() {
  const projectId = Number(useParams().projectId);
  const { t } = useTranslation();
  const { data: project } = useGetProjectQuery(projectId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId);
  const { data: boards = [] } = useGetBoardsByProjectQuery(projectId);

  const [assignCardSprint] = useAssignCardSprintMutation();
  const [activateSprint] = useActivateSprintMutation();
  const [completeSprint, { isLoading: completingBusy }] = useCompleteSprintMutation();

  const isAdmin = project?.myRole === ProjectRole.Admin;
  const canEdit = canEditProject(project);
  const features = projectFeatures(project);
  // A "board" on a non-sprint project is a dateless sprint, so both modes plan into sprints -
  // only the labels and the date fields differ.
  const usesSprints = features.sprints;
  const primaryBoard = projectBoard(boards);
  // Both modes plan into (non-completed) sprints; boards are just dateless sprints.
  const planningSprints = sprints.filter((s) => s.status !== SprintStatus.Completed);

  // ---- Configurable layout: pick two or three columns, remembered per project. The grouping
  // column is "Sprints" or "Boards" depending on the project, but always the same panel.
  const available = features.epics ? PANELS_WITH_EPICS : PANELS_WITHOUT_EPICS;

  const [panels, setPanels] = useState<PanelId[]>([]);
  useAdjustOnChange([projectId, available], () => {
    // Array-checked as well as parse-checked: the stored value is whatever JSON was there, and a
    // non-array would reach .filter and throw from an effect on the project's main page.
    const raw = readJsonPref<PanelId[]>(prefKeys.planningPanels(projectId), []);
    const stored = (Array.isArray(raw) ? raw : []).filter((p) => available.includes(p));
    setPanels(stored.length >= Math.min(2, available.length) ? stored : available.slice(0, 2));
  });

  const visible = panels.length > 0 ? panels : available.slice(0, 2);

  const changePanels = (_e: unknown, value: PanelId[]) => {
    // Two-column minimum (one when the project type only offers a single column). Unpressing a
    // shown column while only two are visible would drop below it; instead of dead-ending, swap
    // that column for the currently-hidden one so the count holds steady and the control stays
    // responsive.
    let next = value;
    if (value.length < Math.min(2, available.length)) {
      const hidden = available.filter((p) => !visible.includes(p));
      next = hidden.length > 0 ? [...value, ...hidden] : visible;
    }
    const ordered = available.filter((p) => next.includes(p));
    setPanels(ordered);
    writeJsonPref(prefKeys.planningPanels(projectId), ordered);
  };

  // Hide completed tasks from all three columns; on by default, remembered per project.
  const [hideCompleted, setHideCompletedState] = useState(true);
  useAdjustOnChange([projectId], () => {
    const stored = readPref(prefKeys.planningHideCompleted(projectId));
    setHideCompletedState(stored == null ? true : stored === "1");
  });
  const setHideCompleted = (v: boolean) => {
    setHideCompletedState(v);
    writePref(prefKeys.planningHideCompleted(projectId), v ? "1" : "0");
  };

  // Display-only ordering for every bucket in all three columns. Purely client-side: the
  // server's manual rank is untouched, so "Default" always restores the planned order.
  const [sort, setSortState] = useState<CardSort>("default");
  useAdjustOnChange([projectId], () => {
    const stored = readPref(prefKeys.planningSort(projectId));
    setSortState(isCardSort(stored) ? stored : "default");
  });
  const setSort = (v: CardSort) => {
    setSortState(v);
    writePref(prefKeys.planningSort(projectId), v);
  };

  // Containers panel data: all project cards (a container's contents span backlog, sprints, and
  // done work). The panel shows one level of containers at a time: features, epics, or whatever
  // levels the project's types sit on.
  const { data: projectCards = [] } = useGetProjectCardsQuery(projectId, {
    skip: !visible.includes("epics"),
  });
  const { data: cardTypes = [] } = useGetCardTypesQuery(projectId);
  const { data: hierarchyLevels = [] } = useGetCardLevelsQuery();
  const typeOf = (c: CardDto) => cardTypes.find((ct) => ct.type === c.type);
  const containerTypes = offeredTypes(cardTypes, project?.type ?? ProjectType.Kanban).filter((ct) => ct.kind === "Container");
  const containerRanks = [...new Set(containerTypes.map((ct) => ct.level).filter((r): r is number => r != null))].sort((a, b) => a - b);
  const [pickedRank, setPickedRank] = useState<number | null>(null);
  // Until one is picked: the highest level the project has containers on, which is where planning
  // starts, or else the lowest level it could create one on.
  const containerRank =
    pickedRank ??
    projectCards.reduce<number | null>((top, c) => (c.levelRank != null && c.levelRank > 0 && (top == null || c.levelRank > top) ? c.levelRank : top), null) ??
    containerRanks[0] ??
    null;
  const levelName = (rank: number | null) => {
    const level = hierarchyLevels.find((l) => l.rank === rank);
    return level ? seededName(level.name, level.nameKey) : t("planning.panels.epics");
  };
  const levelHeading = (rank: number | null) => {
    const level = hierarchyLevels.find((l) => l.rank === rank);
    return level ? levelPlural(level) : t("planning.panels.epics");
  };
  const epics = projectCards.filter((c) => typeOf(c)?.kind === "Container" && c.levelRank === containerRank);
  const childrenOfEpic = (epicId: number) => projectCards.filter((c) => c.parentId === epicId);
  // A container's row inside a bucket opens to what sits in it.
  const nested = { childrenOf: childrenOfEpic, workOf: (id: number) => workUnder(projectCards, id) };
  const typesAtLevel = containerTypes.filter((ct) => ct.level === containerRank);
  // The "No {level}" bucket: what could go in one of these containers and is in none, so it can
  // be dragged into one. Work is left out unless asked for, as the backlog already lists it.
  const [noneIncludesWork, setNoneIncludesWork] = useState(false);
  const [noneOpen, setNoneOpen] = useState(true);
  const outside = containerRank == null ? [] : outsideLevel(projectCards, typeOf, typesAtLevel, containerRank, noneIncludesWork);
  const [newContainerType, setNewContainerType] = useState<number | null>(null);
  const creatingType = typesAtLevel.find((ct) => ct.type === newContainerType) ?? typesAtLevel[0];
  // Whether the card being dragged may go in a container: the one rule (hierarchy.ts).
  const mayJoin = (card: CardDto, container: CardDto) => {
    const child = typeOf(card);
    const parent = typeOf(container);
    return card.id !== container.id && !!child && !!parent && canParent(child, parent, "SameProject");
  };

  const [createCard] = useCreateCardMutation();
  const [assignCardParent] = useAssignCardParentMutation();
  const [reorderCard] = useReorderCardMutation();
  const [createSprint, { isLoading: creatingSprint }] = useCreateSprintMutation();

  // Sprints and epics start collapsed so a busy project scans as a summary; the sets track
  // explicit expansions (reset when switching projects).
  const [expandedSprints, setExpandedSprints] = useState<Set<number>>(new Set());
  const [expandedEpics, setExpandedEpics] = useState<Set<number>>(new Set());
  useAdjustOnChange([projectId], () => {
    setExpandedSprints(new Set());
    setExpandedEpics(new Set());
  });
  const toggleIn = (set: Set<number>, id: number) => {
    const next = new Set(set);
    if (next.has(id)) next.delete(id);
    else next.add(id);
    return next;
  };
  // The header button toggles: "all expanded" flips to collapse-all, anything less expands all.
  const allSprintsExpanded =
    planningSprints.length > 0 && planningSprints.every((s) => expandedSprints.has(s.id));
  const allEpicsExpanded = epics.length > 0 && epics.every((e) => expandedEpics.has(e.id));

  const [dragged, setDragged] = useState<CardDto | null>(null);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [completing, setCompleting] = useState<SprintDto | null>(null);
  // Sprint editor: `forActivation` marks the "dates are required to activate" entry point.
  const [editingSprint, setEditingSprint] = useState<{ sprint: SprintDto; forActivation: boolean } | null>(null);
  const [sprintName, setSprintName] = useState("");
  const [epicTitle, setEpicTitle] = useState("");
  const [error, setError] = useState<string | null>(null);

  const fail = (e: unknown) => setError(apiErrorMessage(e));

  const { openMenu: openCardMenu, menu: cardMenu } = useCardFlagMenu({
    canEdit,
    onOpen: setSelected,
    onError: fail,
  });

  const addSprint = () => {
    if (!sprintName.trim()) return;
    // New sprints start dateless - a window is only required when activating one, so
    // planning ahead doesn't force you to guess dates up front.
    createSprint({ projectId, name: sprintName.trim(), goal: null, startDate: null, endDate: null })
      .unwrap()
      .then(() => setSprintName(""))
      .catch(fail);
  };

  // Activating a true sprint requires a date range (the server enforces the same rule);
  // when it's missing, open the editor prefilled with defaults and activate once saved.
  // Dateless "boards" (sprints disabled) activate as-is.
  const requestActivate = (sprint: SprintDto) => {
    if (usesSprints && (!sprint.startDate || !sprint.endDate)) {
      setEditingSprint({ sprint, forActivation: true });
      return;
    }
    activateSprint(sprint.id).unwrap().catch(fail);
  };

  // The bucket whose "+" was pressed; null closes the dialog. Held here rather than in each
  // bucket so there is one dialog on the page rather than one per sprint and epic.
  const [quickAdd, setQuickAdd] = useState<Destination | null>(null);

  const addEpic = () => {
    if (!epicTitle.trim() || !creatingType) return;
    createCard({ projectId, title: epicTitle.trim(), type: creatingType.type })
      .unwrap()
      .then(() => setEpicTitle(""))
      .catch(fail);
  };

  // Drop a dragged card into a bucket. Uses the dedicated sprint-assign endpoint so ONLY the
  // sprint changes - story points, assignee, etc. are preserved server-side. A plannable container
  // dropped there plans the open work under it instead, after a preview.
  const [planning, setPlanning] = useState<{ container: CardDto; sprintId: number | null } | null>(null);
  const assignTo = (sprintId: number | null) => {
    const card = dragged;
    setDragged(null);
    if (!card) return;
    if (card.canContainChildren) {
      if (card.plannable) setPlanning({ container: card, sprintId });
      return;
    }
    if ((card.sprintId ?? null) === sprintId) return;
    assignCardSprint({ id: card.id, sprintId }).unwrap().catch(fail);
  };

  // A container goes into a sprint, or back to the backlog, only by planning its work, so one that
  // cannot be planned has nowhere to land there.
  const cannotPlan = dragged != null && dragged.canContainChildren && !dragged.plannable;

  // Drop into a container's bucket: put the card in it, or reorder to the end when already inside.
  const assignToEpic = (epicId: number) => {
    const card = dragged;
    setDragged(null);
    const container = epics.find((e) => e.id === epicId);
    if (!card || !container || !mayJoin(card, container)) return;
    if ((card.parentId ?? null) === epicId) {
      // Already here: send it to the end of the manual rank - but only when that rank is
      // what's on screen, otherwise the card would jump somewhere the sort hides.
      if (sort !== "default") return;
      const last = childrenOfEpic(epicId).filter((c) => c.id !== card.id).at(-1);
      if (last) reorderCard({ id: card.id, body: { afterCardId: last.id } }).unwrap().catch(fail);
      return;
    }
    assignCardParent({ id: card.id, parentId: epicId }).unwrap().catch(fail);
  };

  // Drop on a card inside a container's bucket: reorder when the drag stays in that bucket,
  // otherwise bubble to the bucket drop (putting it in the container).
  const dropOnCardInEpic = (epicId: number) => (target: CardDto): boolean => {
    if (!dragged || (dragged.parentId ?? null) !== epicId) return false;
    if (dragged.id !== target.id) {
      reorderCard({ id: dragged.id, body: { beforeCardId: target.id } }).unwrap().catch(fail);
    }
    setDragged(null);
    return true;
  };

  // Drop on the "No {level}" bucket: the card leaves its container.
  const removeFromContainer = () => {
    const card = dragged;
    setDragged(null);
    if (!card || card.parentId == null) return;
    assignCardParent({ id: card.id, parentId: null }).unwrap().catch(fail);
  };
  const noneRefuses =
    dragged != null && (dragged.parentId == null || (dragged.levelRank ?? 0) >= (containerRank ?? 0));

  const confirmComplete = () => {
    if (!completing) return;
    completeSprint(completing.id)
      .unwrap()
      .then(() => setCompleting(null))
      .catch((e) => {
        setCompleting(null);
        fail(e);
      });
  };

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );

  // Programs have no backlog, sprints, or boards - their main editor is the program
  // timeline, so every "open the project" entry point (sidebar switcher, dashboard links)
  // lands there instead of this planning page.
  if (project.type === ProjectType.Program) {
    return <Navigate to={`/projects/${projectId}/timeline`} replace />;
  }

  return (
    <Box>
      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "center",
          flexWrap: "wrap",
          gap: 1,
          mb: 2
        }}>
        <Stack direction="row" spacing={1} sx={{
          alignItems: "center"
        }}>
          <Typography variant="h4">{project.name}</Typography>
          <Chip label={projectTypeLabel(project.type)} />
        </Stack>
        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            flexWrap: "wrap"
          }}>
          <FormControlLabel
            control={<Switch size="small" checked={hideCompleted} onChange={(_, v) => setHideCompleted(v)} />}
            label={t("planning.hideCompleted")}
            sx={{ mr: 0 }}
          />
          <TextField
            select
            size="small"
            label={t("planning.sort.label")}
            value={sort}
            onChange={(e) => setSort(e.target.value as CardSort)}
            sx={{ minWidth: 130 }}
            helperText={sort === "default" ? undefined : t("planning.sort.paused")}
            slotProps={{ formHelperText: { sx: { mx: 0, mt: 0.25, whiteSpace: "nowrap" } } }}
          >
            {CARD_SORTS.map((s) => (
              <MenuItem key={s.value} value={s.value}>
                {t(s.labelKey)}
              </MenuItem>
            ))}
          </TextField>
          {available.length > 1 && (
            <ToggleButtonGroup size="small" value={visible} onChange={changePanels} aria-label={t("planning.panels.visible")}>
              {available.map((p) => (
                <ToggleButton key={p} value={p} sx={{ px: 1.5, textTransform: "none" }}>
                  {panelLabel(p, usesSprints)}
                </ToggleButton>
              ))}
            </ToggleButtonGroup>
          )}
          {primaryBoard && (
            <Button variant="contained" startIcon={<ViewKanbanIcon />} component={RouterLink} to={projectBoardPath(primaryBoard.projectId)}>
              {t("planning.openBoard")}
            </Button>
          )}
        </Stack>
      </Stack>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {/* Configurable columns with independent scrolling; the toggle above picks which
          two or three of backlog/sprints/epics are shown. */}
      <Box
        sx={{
          display: "grid",
          gridTemplateColumns: { xs: "1fr", md: `repeat(${visible.length}, 1fr)` },
          gap: 2,
          alignItems: "start",
        }}
      >
        {visible.includes("backlog") && (
          <Box sx={{ display: "flex", flexDirection: "column", maxHeight: { md: "calc(100vh - 200px)" } }}>
            <Stack
              direction="row"
              sx={{ alignItems: "center", justifyContent: "space-between", flexShrink: 0, mb: 1 }}
            >
              <Typography sx={{ fontWeight: 600 }}>{t("planning.panels.backlog")}</Typography>
              {/* The backlog's header lives here rather than in the bucket (which hides its own
                  title), so its export action does too. */}
              <Stack direction="row" spacing={0.5} sx={{ alignItems: "center" }}>
                <ExportBucketMenu projectId={projectId} label={t("planning.panels.backlog")} scope={{ kind: "backlog" }} />
                {canEdit && (
                  <Tooltip title={t("planning.addBacklogItem")}>
                    <IconButton size="small" onClick={() => setQuickAdd(BACKLOG)} aria-label={t("planning.addBacklogItem")}>
                      <AddIcon fontSize="small" />
                    </IconButton>
                  </Tooltip>
                )}
              </Stack>
            </Stack>
            <BacklogBucket
              projectId={projectId}
              canEdit={canEdit}
              dragged={dragged}
              setDragged={setDragged}
              onDrop={() => assignTo(null)}
              refusesDrop={cannotPlan}
              onCardClick={setSelected}
              onCardContextMenu={openCardMenu}
              hideCompleted={hideCompleted}
              sort={sort}
              onError={fail}
            />
          </Box>
        )}

        {visible.includes("sprints") && (
          <Box sx={{ display: "flex", flexDirection: "column", maxHeight: { md: "calc(100vh - 200px)" } }}>
            <Stack
              direction="row"
              spacing={0.5}
              sx={{
                alignItems: "center",
                flexShrink: 0,
                mb: 1
              }}>
              <Typography sx={{
                fontWeight: 600
              }}>{usesSprints ? t("planning.panels.sprints") : t("planning.panels.boards")}</Typography>
              <Tooltip title={allSprintsExpanded ? t("planning.collapseAll") : t("planning.expandAll")}>
                <IconButton
                  size="small"
                  onClick={() =>
                    setExpandedSprints(
                      allSprintsExpanded ? new Set() : new Set(planningSprints.map((s) => s.id)),
                    )
                  }
                >
                  {allSprintsExpanded ? <UnfoldLessIcon fontSize="small" /> : <UnfoldMoreIcon fontSize="small" />}
                </IconButton>
              </Tooltip>
            </Stack>
            <Box sx={{ overflowY: "auto", minHeight: 0, pr: 0.5 }}>
              <Stack spacing={2}>
                {isAdmin && (
                  <Paper variant="outlined" sx={{ p: 1.5 }}>
                    <Stack direction="row" spacing={1}>
                      <TextField
                        size="small"
                        fullWidth
                        placeholder={usesSprints ? t("planning.newSprintName") : t("planning.newBoardName")}
                        value={sprintName}
                        onChange={(e) => setSprintName(e.target.value)}
                        onKeyDown={(e) => {
                          if (e.key === "Enter") addSprint();
                        }}
                      />
                      <Button
                        variant="contained"
                        startIcon={<AddIcon />}
                        disabled={creatingSprint || !sprintName.trim()}
                        onClick={addSprint}
                      >
                        {t("common.add")}
                      </Button>
                    </Stack>
                    <Typography variant="caption" sx={{
                      color: "text.secondary"
                    }}>
                      {usesSprints ? t("planning.newSprintHint") : t("planning.newBoardHint")}
                    </Typography>
                  </Paper>
                )}

                {[...planningSprints]
                  .sort((a, b) => Number(b.isActive) - Number(a.isActive))
                  .map((s) => (
                    <SprintBucket
                      key={s.id}
                      sprint={s}
                      usesSprints={usesSprints}
                      canEdit={canEdit}
                      dragged={dragged}
                      setDragged={setDragged}
                      onDrop={() => assignTo(s.id)}
                      refusesDrop={cannotPlan}
                      onCardClick={setSelected}
                      onCardContextMenu={openCardMenu}
                      hideCompleted={hideCompleted}
                      sort={sort}
                      collapsed={!expandedSprints.has(s.id)}
                      onToggleCollapse={() => setExpandedSprints((prev) => toggleIn(prev, s.id))}
                      onActivate={() => requestActivate(s)}
                      onComplete={() => setCompleting(s)}
                      onEdit={isAdmin ? () => setEditingSprint({ sprint: s, forActivation: false }) : undefined}
                      onQuickAdd={
                        canEdit
                          ? () => setQuickAdd({ kind: "sprint", sprintId: s.id, label: s.name })
                          : undefined
                      }
                    />
                  ))}

                {planningSprints.length === 0 && (
                  <Paper variant="outlined" sx={{ p: 2, textAlign: "center" }}>
                    <Typography variant="body2" sx={{
                      color: "text.secondary"
                    }}>
                      {usesSprints ? t("planning.noOpenSprints") : t("planning.noBoards")}{" "}
                      {isAdmin ? t("planning.createAbove") : t("planning.askAdmin")}
                    </Typography>
                  </Paper>
                )}
              </Stack>
            </Box>
          </Box>
        )}

        {visible.includes("epics") && (
          <Box sx={{ display: "flex", flexDirection: "column", maxHeight: { md: "calc(100vh - 200px)" } }}>
            <Stack
              direction="row"
              spacing={0.5}
              sx={{
                alignItems: "center",
                flexShrink: 0,
                mb: 1
              }}>
              {containerRanks.length > 1 ? (
                <TextField
                  select
                  size="small"
                  variant="standard"
                  value={containerRank ?? ""}
                  onChange={(e) => setPickedRank(Number(e.target.value))}
                  slotProps={{ htmlInput: { "aria-label": t("planning.containerLevel") } }}
                  sx={{ "& .MuiInputBase-input": { fontWeight: 600 } }}
                >
                  {containerRanks.map((rank) => (
                    <MenuItem key={rank} value={rank}>
                      {levelHeading(rank)}
                    </MenuItem>
                  ))}
                </TextField>
              ) : (
                <Typography sx={{ fontWeight: 600 }}>{levelHeading(containerRank)}</Typography>
              )}
              <Tooltip title={allEpicsExpanded ? t("planning.collapseAll") : t("planning.expandAll")}>
                <IconButton
                  size="small"
                  onClick={() =>
                    setExpandedEpics(allEpicsExpanded ? new Set() : new Set(epics.map((e) => e.id)))
                  }
                >
                  {allEpicsExpanded ? <UnfoldLessIcon fontSize="small" /> : <UnfoldMoreIcon fontSize="small" />}
                </IconButton>
              </Tooltip>
            </Stack>
            <Box sx={{ overflowY: "auto", minHeight: 0, pr: 0.5 }}>
              <Stack spacing={2}>
                {canEdit && creatingType && (
                  <Paper variant="outlined" sx={{ p: 1.5 }}>
                    <Stack direction="row" spacing={1}>
                      {typesAtLevel.length > 1 && (
                        <TextField
                          select
                          size="small"
                          value={creatingType.type}
                          onChange={(e) => setNewContainerType(Number(e.target.value))}
                          slotProps={{ htmlInput: { "aria-label": t("planning.newContainerType") } }}
                          sx={{ minWidth: 120 }}
                        >
                          {typesAtLevel.map((ct) => (
                            <MenuItem key={ct.type} value={ct.type}>
                              {seededName(ct.name, ct.nameKey)}
                            </MenuItem>
                          ))}
                        </TextField>
                      )}
                      <TextField
                        size="small"
                        fullWidth
                        placeholder={t("planning.newContainerTitle", { type: seededName(creatingType.name, creatingType.nameKey) })}
                        value={epicTitle}
                        onChange={(e) => setEpicTitle(e.target.value)}
                        onKeyDown={(e) => {
                          if (e.key === "Enter") addEpic();
                        }}
                      />
                      <Button variant="contained" startIcon={<AddIcon />} disabled={!epicTitle.trim()} onClick={addEpic}>
                        {t("common.add")}
                      </Button>
                    </Stack>
                  </Paper>
                )}

                {containerRank != null && (
                  <BucketShell
                    label={t("planning.noContainer.label", { level: levelName(containerRank) })}
                    title={t("planning.noContainer.title", { level: levelName(containerRank), n: outside.length })}
                    cards={outside}
                    canEdit={canEdit}
                    dragged={dragged}
                    setDragged={setDragged}
                    onDrop={removeFromContainer}
                    refusesDrop={noneRefuses}
                    onCardClick={setSelected}
                    onCardContextMenu={openCardMenu}
                    hideCompleted={hideCompleted}
                    sort={sort}
                    collapsible
                    collapsed={!noneOpen || outside.length === 0}
                    onToggleCollapse={() => setNoneOpen((v) => !v)}
                    rowVariant="epic"
                    nested={nested}
                    headerAction={
                      <FormControlLabel
                        sx={{ mr: 0 }}
                        control={
                          <Switch size="small" checked={noneIncludesWork} onChange={(e) => setNoneIncludesWork(e.target.checked)} />
                        }
                        label={<Typography variant="caption">{t("planning.noContainer.includeWork")}</Typography>}
                      />
                    }
                  />
                )}

                {epics.map((epic) => (
                  <EpicBucket
                    key={epic.id}
                    epic={epic}
                    cards={childrenOfEpic(epic.id)}
                    work={workUnder(projectCards, epic.id)}
                    nested={nested}
                    dragged={dragged}
                    setDragged={setDragged}
                    refusesDrop={dragged != null && !mayJoin(dragged, epic) && (dragged.parentId ?? null) !== epic.id}
                    onDrop={() => assignToEpic(epic.id)}
                    onDropOnCard={dropOnCardInEpic(epic.id)}
                    onCardClick={setSelected}
                    onCardContextMenu={openCardMenu}
                    canEdit={canEdit}
                    hideCompleted={hideCompleted}
                    sort={sort}
                    collapsed={!expandedEpics.has(epic.id)}
                    onToggleCollapse={() => setExpandedEpics((prev) => toggleIn(prev, epic.id))}
                    onEditEpic={() => setSelected(epic)}
                    onQuickAdd={() => setQuickAdd({ kind: "epic", epicId: epic.id, label: epic.title })}
                  />
                ))}

                {epics.length === 0 && (
                  <Typography variant="body2" sx={{
                    color: "text.secondary"
                  }}>
                    {canEdit ? t("planning.noContainersCanEdit", { level: levelHeading(containerRank) }) : t("planning.noContainers", { level: levelHeading(containerRank) })}
                  </Typography>
                )}
              </Stack>
            </Box>
          </Box>
        )}
      </Box>

      {cardMenu}

      {planning && (
        <PlanContainerDialog
          container={planning.container}
          sprintId={planning.sprintId}
          sprintName={planningSprints.find((s) => s.id === planning.sprintId)?.name}
          onClose={() => setPlanning(null)}
        />
      )}

      <CardEditorDialog
        card={selected}
        readOnly={!canEdit}
        onClose={() => setSelected(null)}
      />

      {completing && (
        <CompleteSprintDialog
          sprint={completing}
          busy={completingBusy}
          onConfirm={confirmComplete}
          onClose={() => setCompleting(null)}
          onOpenCard={(c) => {
            setCompleting(null);
            setSelected(c);
          }}
        />
      )}

      <QuickAddDialog
        projectId={projectId}
        projectType={project.type}
        usesSprints={usesSprints}
        destination={quickAdd ?? BACKLOG}
        open={quickAdd !== null}
        onClose={() => setQuickAdd(null)}
        onOpenCard={(c) => {
          setQuickAdd(null);
          setSelected(c);
        }}
      />

      {editingSprint && (
        <EditSprintDialog
          sprint={editingSprint.sprint}
          activationNote={editingSprint.forActivation}
          requireDates={usesSprints}
          onClose={() => setEditingSprint(null)}
          // Opened to supply the missing dates -> finish the activation once they're saved.
          onSaved={(saved) => {
            if (editingSprint.forActivation) {
              activateSprint(saved.id).unwrap().catch(fail);
            }
          }}
        />
      )}
    </Box>
  );
}
