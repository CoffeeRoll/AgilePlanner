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
  Tab,
  Tabs,
  TextField,
  Tooltip,
  useMediaQuery,
  useTheme,
  Typography,
} from "@mui/material";
import ViewKanbanIcon from "@mui/icons-material/ViewKanban";
import {
  useActivateSprintMutation,
  useAssignCardParentMutation,
  useAssignCardSprintMutation,
  useCompleteSprintMutation,
  useCreateSprintMutation,
  useGetBoardsByProjectQuery,
  useGetCardLevelsQuery,
  useGetCardTypesQuery,
  useGetProjectCardsQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
  useGetPlanningLayoutsQuery,
  useCreatePlanningLayoutMutation,
  useUpdatePlanningLayoutMutation,
} from "../store/api";
import { useProjectLevels } from "../projectLevels";
import {
  BACKLOG as BACKLOG_COLUMN,
  MAX_COLUMNS,
  SPRINTS,
  columnDtos,
  columnKey,
  columnsOf,
  levelColumn,
  parseColumns,
  presetFromOldPanels,
  presetKey,
  presets,
  sameColumns,
  savedKey,
  type ColumnSpec,
  type Preset,
} from "../planningLayouts";
import LayoutMenu, { type LayoutChoice } from "../components/planning/LayoutMenu";
import { AddColumnButton, ColumnMenu, type ColumnOption } from "../components/planning/ColumnMenu";
import SaveLayoutDialog from "../components/planning/SaveLayoutDialog";
import ManageLayoutsDialog from "../components/planning/ManageLayoutsDialog";
import { ProjectRole, ProjectType, SprintStatus, type CardDto, type PlanningLayoutDto, type SprintDto } from "../types";
import { projectTypeLabel } from "../labels";
import { projectFeatures } from "../features";
import { projectBoard, projectBoardPath } from "../boards";
import { canEditProject } from "../permissions";
import { prefKeys } from "../prefs";
import { CARD_SORTS, isCardSort, type CardSort } from "../cardSort";
import { BACKLOG, offeredTypes, type Destination } from "../quickAdd";
import { levelPlural, seededName } from "../labels";
import { parentTargets, sprintTargets, type MoveGroup } from "../moveTargets";
import { useIsPhone } from "../hooks/useIsPhone";
import { programHome } from "../phonePages";
import { useTranslation } from "react-i18next";
import AddIcon from "@mui/icons-material/Add";
import UnfoldLessIcon from "@mui/icons-material/UnfoldLess";
import UnfoldMoreIcon from "@mui/icons-material/UnfoldMore";
import ResponsiveCardEditor from "../components/ResponsiveCardEditor";
import QuickAddDialog from "../components/QuickAddDialog";
import BacklogBucket from "../components/planning/BacklogBucket";
import SprintBucket from "../components/planning/SprintBucket";
import PlanContainerDialog from "../components/PlanContainerDialog";
import LevelColumn from "../components/planning/LevelColumn";
import ExportBucketMenu from "../components/transfer/ExportBucketMenu";
import { useCardFlagMenu } from "../components/useCardFlagMenu";
import CompleteSprintDialog from "../components/CompleteSprintDialog";
import EditSprintDialog from "../components/EditSprintDialog";
import { readJsonPref, readPref, removePref, writeJsonPref, writePref } from "../storage";
import { apiErrorMessage } from "../apiError";

export default function ProjectDetailPage() {
  const projectId = Number(useParams().projectId);
  const { t } = useTranslation();
  const { data: project } = useGetProjectQuery(projectId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId);
  const { data: boards = [] } = useGetBoardsByProjectQuery(projectId);

  const [assignCardSprint] = useAssignCardSprintMutation();
  const [assignCardParent] = useAssignCardParentMutation();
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

  // ---- Layouts: the columns shown, from a preset, a layout of the user's own or one shared with
  // the project (Specs/PlanningLayouts.md). The last one used is remembered per project.
  const { levels: projectLevels } = useProjectLevels(projectId);
  const { data: cardTypes = [] } = useGetCardTypesQuery(projectId);
  const { data: savedLayouts = [] } = useGetPlanningLayoutsQuery(projectId);
  const { data: hierarchyLevels = [] } = useGetCardLevelsQuery();
  const levelPluralById = (id: number) => {
    const level = hierarchyLevels.find((l) => l.id === id);
    return level ? levelPlural(level) : "";
  };
  const offeredContainers = offeredTypes(cardTypes, project?.type ?? ProjectType.Kanban).filter((ct) => ct.kind === "Container");
  const plannableLevels = projectLevels.filter((l) => offeredContainers.some((ct) => ct.level === l.rank && ct.plannable));
  const presetName = (preset: Preset) => {
    const level = preset.level ? levelPlural(preset.level) : "";
    switch (preset.id) {
      case "backlogAndSprints":
        return usesSprints ? t("planning.layouts.preset.backlogAndSprints") : t("planning.layouts.preset.backlogAndBoards");
      case "sprintsAndTop":
        return usesSprints ? t("planning.layouts.preset.sprintsAnd", { level }) : t("planning.layouts.preset.boardsAnd", { level });
      case "breakdown":
        return t("planning.layouts.preset.breakdown");
      case "planLevel":
        return t("planning.layouts.preset.plan", { level });
    }
  };
  const layouts: (LayoutChoice & { columns: ColumnSpec[]; saved?: PlanningLayoutDto })[] = [
    ...presets(features.epics, projectLevels, plannableLevels).map((p) => ({
      key: presetKey(p.id),
      name: presetName(p),
      group: "preset" as const,
      columns: p.columns,
    })),
    ...savedLayouts.map((l) => ({
      key: savedKey(l.id),
      name: l.name,
      group: l.projectId == null ? ("mine" as const) : ("shared" as const),
      columns: columnsOf(l),
      saved: l,
    })),
  ];
  const [layoutKey, setLayoutKey] = useState<string>(presetKey("backlogAndSprints"));
  useAdjustOnChange([projectId], () => {
    const stored = readPref(prefKeys.planningLayout(projectId));
    if (stored) {
      setLayoutKey(stored);
      return;
    }
    // The columns this project showed before layouts open as the preset that matches them.
    const old = presetFromOldPanels(readJsonPref<unknown>(prefKeys.planningPanels(projectId), null));
    removePref(prefKeys.planningPanels(projectId));
    setLayoutKey(presetKey(old ?? "backlogAndSprints"));
    if (old) writePref(prefKeys.planningLayout(projectId), presetKey(old));
  });
  // A saved layout still loading, or one deleted since, falls back to the first preset.
  const layout = layouts.find((l) => l.key === layoutKey) ?? layouts[0];

  // Columns changed from the layout's apply at once and are kept for this project until saved or
  // another layout is picked (Specs/PlanningLayouts.md, "Changing columns").
  const [edited, setEdited] = useState<ColumnSpec[] | null>(null);
  useAdjustOnChange([projectId], () => {
    setEdited(parseColumns(readJsonPref<unknown>(prefKeys.planningColumns(projectId), null)));
  });
  const columns = edited ?? layout.columns;
  const changed = edited != null && !sameColumns(edited, layout.columns);
  const setColumns = (next: ColumnSpec[]) => {
    setEdited(next);
    writeJsonPref(prefKeys.planningColumns(projectId), next);
  };
  const discardChanges = () => {
    setEdited(null);
    removePref(prefKeys.planningColumns(projectId));
  };
  const chooseLayout = (key: string) => {
    setLayoutKey(key);
    writePref(prefKeys.planningLayout(projectId), key);
    discardChanges();
  };
  // What each column could show instead; one another column shows is offered but disabled.
  const columnOptions = (except?: number): ColumnOption[] =>
    [
      { spec: BACKLOG_COLUMN, label: t("planning.panels.backlog") },
      { spec: SPRINTS, label: usesSprints ? t("planning.panels.sprints") : t("planning.panels.boards") },
      ...(features.epics ? projectLevels.map((l) => ({ spec: levelColumn(l), label: levelPlural(l) })) : []),
    ].map((o) => ({ ...o, shown: columns.some((c, i) => i !== except && columnKey(c) === columnKey(o.spec)) }));
  const columnMenu = (index: number, label: string) => (
    <ColumnMenu
      label={label}
      options={columnOptions(index)}
      current={columns[index]}
      canMoveLeft={index > 0}
      canMoveRight={index < columns.length - 1}
      canRemove={columns.length > 1}
      onShow={(spec) => setColumns(columns.map((c, i) => (i === index ? spec : c)))}
      onMoveLeft={() => setColumns(columns.map((c, i) => (i === index - 1 ? columns[index] : i === index ? columns[index - 1] : c)))}
      onMoveRight={() => setColumns(columns.map((c, i) => (i === index ? columns[index + 1] : i === index + 1 ? columns[index] : c)))}
      onRemove={() => setColumns(columns.filter((_, i) => i !== index))}
    />
  );

  // On a phone the columns stack no more: one shows at a time, picked from tabs
  // (Specs/PlanningLayouts.md, "Phones"). Dragging between columns needs two on screen, so the
  // card editor's Parent and Sprint pickers stand in for it there.
  const theme = useTheme();
  const narrow = useMediaQuery(theme.breakpoints.down("md"));
  const [phoneColumn, setPhoneColumn] = useState(0);
  const columnLabel = (c: ColumnSpec) => columnOptions().find((o) => columnKey(o.spec) === columnKey(c))?.label ?? levelPluralById(c.kind === "level" ? c.levelId : 0);
  const shownColumns = narrow ? [columns[Math.min(phoneColumn, columns.length - 1)]] : columns;

  // Saving: over the layout itself when it is the user's, or a shared one and they administer the
  // project; as a new one always.
  const [createLayout] = useCreatePlanningLayoutMutation();
  const [updateLayout] = useUpdatePlanningLayoutMutation();
  const [savingAs, setSavingAs] = useState(false);
  const [managing, setManaging] = useState(false);
  const saved = layout.saved;
  const canSave = saved != null && (saved.projectId == null ? saved.isMine : project?.myRole === ProjectRole.Admin);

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

  // The containers columns' data: all project cards (a container's contents span backlog,
  // sprints, and done work). A phone loads them whatever the layout, for "Move to...".
  const isPhone = useIsPhone();
  const { data: projectCards = [] } = useGetProjectCardsQuery(projectId, {
    skip: !columns.some((c) => c.kind === "level") && !(isPhone && features.epics),
  });

  const [createSprint, { isLoading: creatingSprint }] = useCreateSprintMutation();

  // Sprints start collapsed so a busy project scans as a summary; the set tracks explicit
  // expansions (reset when switching projects).
  const [expandedSprints, setExpandedSprints] = useState<Set<number>>(new Set());
  useAdjustOnChange([projectId], () => {
    setExpandedSprints(new Set());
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

  const [dragged, setDragged] = useState<CardDto | null>(null);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [completing, setCompleting] = useState<SprintDto | null>(null);
  // Sprint editor: `forActivation` marks the "dates are required to activate" entry point.
  const [editingSprint, setEditingSprint] = useState<{ sprint: SprintDto; forActivation: boolean } | null>(null);
  const [sprintName, setSprintName] = useState("");
  const [error, setError] = useState<string | null>(null);

  const fail = (e: unknown) => setError(apiErrorMessage(e));

  // "Move to..." on a phone: the backlog, every open sprint and every level's containers, whatever
  // the layout's columns are, each move made the way a drop there makes it. A phone shows one
  // column at a time, so a list bounded by the layout hid what the card's own Sprint and Parent
  // fields offer: a story could not reach a feature from a layout without a Features column.
  const typeOf = (c: CardDto) => cardTypes.find((ct) => ct.type === c.type);
  const moveTargets = (card: CardDto): MoveGroup[] => {
    // The backlog, then the sprints.
    const [backlog, ...inSprints] = sprintTargets(card, planningSprints, t("planning.panels.backlog"));
    const levelAt = (rank: number) => projectLevels.find((l) => l.rank === rank);
    const containers = features.epics ? projectCards.filter((c) => typeOf(c)?.kind === "Container") : [];
    return [
      { title: "", targets: backlog ? [backlog] : [] },
      {
        title: usesSprints ? t("planning.panels.sprints") : t("planning.panels.boards"),
        targets: inSprints,
      },
      ...parentTargets(
        card,
        containers,
        typeOf,
        (rank) => {
          const level = levelAt(rank);
          return level ? levelPlural(level) : "";
        },
        (rank) => {
          const level = levelAt(rank);
          return t("planning.noContainer.label", { level: level ? seededName(level.name, level.nameKey) : "" });
        },
      ),
    ];
  };

  const { openMenu: openCardMenu, menu: cardMenu } = useCardFlagMenu({
    canEdit,
    onOpen: setSelected,
    onError: fail,
    move: {
      targets: moveTargets,
      onMove: (card, destination) => {
        if (destination.kind === "sprint") assignCardTo(card, destination.sprintId);
        else if (destination.kind === "parent") {
          assignCardParent({ id: card.id, parentId: destination.parentId }).unwrap().catch(fail);
        }
      },
    },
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


  // Drop a dragged card into a bucket. Uses the dedicated sprint-assign endpoint so ONLY the
  // sprint changes - story points, assignee, etc. are preserved server-side. A plannable container
  // dropped there plans the open work under it instead, after a preview.
  const [planning, setPlanning] = useState<{ container: CardDto; sprintId: number | null } | null>(null);
  const assignTo = (sprintId: number | null) => {
    const card = dragged;
    setDragged(null);
    if (card) assignCardTo(card, sprintId);
  };
  // What a drop on the backlog or a sprint does, and what "Move to..." there does on a phone.
  const assignCardTo = (card: CardDto, sprintId: number | null) => {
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
  // lands there instead of this planning page. A phone, which does not get the timeline, lands
  // on the program's dashboard.
  if (project.type === ProjectType.Program) {
    return <Navigate to={programHome(projectId, isPhone)} replace />;
  }

  // One column of the layout. A level column the project cannot show keeps its place, so
  // switching projects does not shuffle the others.
  const renderColumn = (column: ColumnSpec, index: number) => {
    switch (column.kind) {
      case "backlog":
        return (
          <Box key="backlog" sx={{ display: "flex", flexDirection: "column", maxHeight: { md: "calc(100vh - 200px)" } }}>
            <Stack
              direction="row"
              sx={{ alignItems: "center", justifyContent: "space-between", flexShrink: 0, mb: 1 }}
            >
              <Stack direction="row" sx={{ alignItems: "center" }}>
                <Typography sx={{ fontWeight: 600 }}>{t("planning.panels.backlog")}</Typography>
                {columnMenu(index, t("planning.panels.backlog"))}
              </Stack>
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
        );
      case "sprints":
        return (
          <Box key="sprints" sx={{ display: "flex", flexDirection: "column", maxHeight: { md: "calc(100vh - 200px)" } }}>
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
              {columnMenu(index, usesSprints ? t("planning.panels.sprints") : t("planning.panels.boards"))}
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
        );
      case "level": {
        const level = projectLevels.find((l) => l.id === column.levelId);
        if (!features.epics || !level) {
          return (
            <Paper key={columnKey(column)} variant="outlined" sx={{ p: 2, color: "text.secondary" }}>
              <Stack direction="row" sx={{ justifyContent: "flex-end" }}>
                {columnMenu(index, levelPluralById(column.levelId))}
              </Stack>
              <Typography variant="body2">
                {features.epics
                  ? t("planning.layouts.unavailable.level", { level: levelPluralById(column.levelId) })
                  : t("planning.layouts.unavailable.containersOff")}
              </Typography>
            </Paper>
          );
        }
        return (
          <LevelColumn
            key={`${projectId}-${columnKey(column)}`}
            projectId={projectId}
            projectType={project.type}
            rank={level.rank}
            menu={columnMenu(index, levelPlural(level))}
            projectCards={projectCards}
            cardTypes={cardTypes}
            canEdit={canEdit}
            dragged={dragged}
            setDragged={setDragged}
            hideCompleted={hideCompleted}
            sort={sort}
            onCardClick={setSelected}
            onCardContextMenu={openCardMenu}
            onQuickAdd={setQuickAdd}
            onError={fail}
          />
        );
      }
    }
  };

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
        {/* On a phone the controls wrap below the title, and a wrapped Stack spaces them with left
            margins: the rows touched and the second row started indented. There they are a
            two-column grid instead, level with the title, 40px tall like the sort field, with gaps
            between the rows (Specs/MobileLayout.md D7). The switch steps back over its own 7px
            padding so its track lines up too, and sits in 40px of its own, so the sort field's
            "paused" line below it does not pull it off the field's middle. From sm up it is the
            row it was (D11). */}
        <Stack
          direction="row"
          spacing={{ xs: 0, sm: 1 }}
          sx={{
            alignItems: { xs: "start", sm: "center" },
            flexWrap: "wrap",
            display: { xs: "grid", sm: "flex" },
            gridTemplateColumns: "1fr 1fr",
            gap: { xs: 1, sm: 0 },
            width: { xs: "100%", sm: "auto" },
            "& > .MuiButton-root": { minHeight: { xs: 40, sm: "auto" } },
            "& > .MuiFormControlLabel-root": { ml: { xs: "-7px", sm: 0 }, minHeight: { xs: 40, sm: "auto" } },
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
          <LayoutMenu
            choices={layouts}
            currentKey={layout.key}
            changed={changed}
            onChoose={chooseLayout}
            actions={(close) => [
              <MenuItem
                key="saveAs"
                onClick={() => {
                  close();
                  setSavingAs(true);
                }}
              >
                {t("planning.layouts.saveAs")}
              </MenuItem>,
              savedLayouts.length > 0 && (
                <MenuItem
                  key="manage"
                  onClick={() => {
                    close();
                    setManaging(true);
                  }}
                >
                  {t("planning.layouts.manage.open")}
                </MenuItem>
              ),
            ]}
          />
          {changed && (
            <>
              {canSave && saved && (
                <Button
                  size="small"
                  variant="contained"
                  onClick={() =>
                    updateLayout({ id: saved.id, body: { columns: columnDtos(columns) } })
                      .unwrap()
                      .then(discardChanges)
                      .catch(fail)
                  }
                >
                  {t("common.save")}
                </Button>
              )}
              <Button size="small" onClick={() => setSavingAs(true)}>
                {t("planning.layouts.saveAs")}
              </Button>
              <Button size="small" onClick={discardChanges}>
                {t("planning.layouts.discard")}
              </Button>
            </>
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

      {narrow && columns.length > 1 && (
        <Tabs
          value={Math.min(phoneColumn, columns.length - 1)}
          onChange={(_, v: number) => setPhoneColumn(v)}
          variant="scrollable"
          sx={{ mb: 1 }}
          aria-label={t("planning.columns.tabs")}
        >
          {columns.map((c) => (
            <Tab key={columnKey(c)} label={columnLabel(c)} sx={{ textTransform: "none" }} />
          ))}
        </Tabs>
      )}

      {/* The layout's columns, each scrolling on its own. */}
      <Box
        sx={{
          display: "grid",
          gridTemplateColumns: { xs: "1fr", md: `repeat(${columns.length}, minmax(0, 1fr))${columns.length < MAX_COLUMNS ? " auto" : ""}` },
          gap: 2,
          alignItems: "start",
        }}
      >
        {shownColumns.map((c) => renderColumn(c, columns.indexOf(c)))}
        {!narrow && columns.length < MAX_COLUMNS && <AddColumnButton options={columnOptions()} onAdd={(spec) => setColumns([...columns, spec])} />}
      </Box>

      {cardMenu}

      {managing && (
        <ManageLayoutsDialog
          projectId={projectId}
          layouts={savedLayouts}
          isAdmin={project.myRole === ProjectRole.Admin}
          onError={fail}
          onClose={() => setManaging(false)}
        />
      )}

      {savingAs && (
        <SaveLayoutDialog
          canShare={project.myRole === ProjectRole.Admin}
          onClose={() => setSavingAs(false)}
          onSave={(name, shared) =>
            createLayout({ projectId, body: { name, columns: columnDtos(columns), shared } })
              .unwrap()
              .then((created) => chooseLayout(savedKey(created.id)))
              .catch((e) => {
                fail(e);
                throw e;
              })
          }
        />
      )}

      {planning && (
        <PlanContainerDialog
          container={planning.container}
          sprintId={planning.sprintId}
          sprintName={planningSprints.find((s) => s.id === planning.sprintId)?.name}
          onClose={() => setPlanning(null)}
        />
      )}

      <ResponsiveCardEditor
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
