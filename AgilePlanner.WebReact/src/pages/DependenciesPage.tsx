import { useCallback, useEffect, useMemo, useRef, useState, type DragEvent, type KeyboardEvent, type ReactNode } from "react";
import { Trans, useTranslation } from "react-i18next";
import { Link as RouterLink, useNavigate, useParams, useSearchParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Drawer,
  FormControl,
  FormControlLabel,
  IconButton,
  InputLabel,
  LinearProgress,
  Link,
  ListItemText,
  Menu,
  MenuItem,
  Paper,
  Select,
  Snackbar,
  Stack,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
  useTheme,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import ChevronLeftIcon from "@mui/icons-material/ChevronLeft";
import ChevronRightIcon from "@mui/icons-material/ChevronRight";
import {
  Background,
  ConnectionMode,
  Controls,
  MarkerType,
  MiniMap,
  ReactFlow,
  ReactFlowProvider,
  useNodesState,
  useReactFlow,
  type Connection,
  type EdgeTypes,
  type NodeTypes,
  type OnConnectEnd,
  type OnConnectStart,
} from "@xyflow/react";
import "@xyflow/react/dist/style.css";
import {
  useAddCardLinkMutation,
  useAssignCardSprintMutation,
  useCreateSprintMutation,
  useDeleteCardLinkMutation,
  useGetCardQuery,
  useGetDependencyGraphQuery,
  useGetLinkTypesQuery,
  useGetProjectEpicsQuery,
  useGetProjectQuery,
  useGetProjectsQuery,
  useGetSprintsQuery,
  useUpdateCardLinkMutation,
} from "../store/api";
import {
  ProjectRole,
  SprintStatus,
  type CardDto,
  type CardLinkDto,
  type DependencyCardDto,
  type DependencyGraphDto,
  type DependencyProblemDto,
  type DependencySprintDto,
  type LinkTypeDto,
  type ProjectDto,
  type SprintDto,
} from "../types";
import { canEditProject } from "../permissions";
import { projectFeatures } from "../features";
import { apiErrorMessage } from "../apiError";
import { prefKeys } from "../prefs";
import { readPref, writePref } from "../storage";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { useIsPhone } from "../hooks/useIsPhone";
import { i18n } from "../i18n";
import ResponsiveCardEditor from "../components/ResponsiveCardEditor";
import CardNode from "../components/dependencies/CardNode";
import LaneNode from "../components/dependencies/LaneNode";
import LinkEdge from "../components/dependencies/LinkEdge";
import { useLinkColor } from "../components/dependencies/linkColor";
import UnlinkedList from "../components/dependencies/UnlinkedList";
import ProblemsPanel from "../components/dependencies/ProblemsPanel";
import LinkTable from "../components/dependencies/LinkTable";
import ScopePicker from "../components/dependencies/ScopePicker";
import { LinkToDialog, LoopDialog, RelationMenu } from "../components/dependencies/LinkDialogs";
import NewSprintDialog from "../components/dependencies/NewSprintDialog";
import { nextSprintName } from "../dependencies/sprints";
import { CARD_DRAG_TYPE } from "../components/dependencies/cardRows";
import type { CardFlowNode, FlowNode, LaneFlowNode, LinkFlowEdge } from "../components/dependencies/flowTypes";
import { DEFAULT_DEPTH, MAX_DEPTH, dependenciesPath, scopeArgs, scopeFromSearch, scopeSearch, type DependencyScope } from "../dependencies/scope";
import { chainOf, linkLooks, orderTypeIds, problemCounts, sortedProblems, wouldLoop, type LinkLook } from "../dependencies/plan";
import { linkText, problemText, relationOptions, slotLabel, type RelationOption } from "../dependencies/describe";
import {
  backlogPlace,
  flowLayout,
  laneLayout,
  laneOf,
  laneSprints,
  NODE_HEIGHT,
  NODE_WIDTH,
  type BacklogPlace,
  type Lane,
  type Point,
} from "../dependencies/layout";

type LayoutKind = "flow" | "lanes";
type ScopeKind = DependencyScope["kind"];

const nodeTypes: NodeTypes = { card: CardNode, lane: LaneNode };
const edgeTypes: EdgeTypes = { link: LinkEdge };
// Stable empty lists for queries still loading. A fresh `= []` on every render would rebuild the
// layout on every render, and the layout adjusts state when it changes, which never settles.
const NO_CARDS: DependencyCardDto[] = [];
const NO_LINKS: CardLinkDto[] = [];
const NO_SPRINTS: SprintDto[] = [];
const NO_LINK_TYPES: LinkTypeDto[] = [];
const NO_PROJECTS: ProjectDto[] = [];
const NO_DEPENDENCY_SPRINTS: DependencySprintDto[] = [];
const NO_CONTAINERS: CardDto[] = [];
const PROBLEM_KINDS = ["outOfOrder", "notPlanned", "loop", "sameSprint", "overlaps"] as const;
const SUMMARY_KEYS = {
  outOfOrder: "dependencies.summary.outOfOrder",
  notPlanned: "dependencies.summary.notPlanned",
  loop: "dependencies.summary.loop",
  sameSprint: "dependencies.summary.sameSprint",
  overlaps: "dependencies.summary.overlaps",
} as const;

const SCOPE_KINDS: readonly ScopeKind[] = ["card", "sprint", "container", "backlog", "all"];

/**
 * The layout each scope kind was last switched to. A kind with none uses Sprint lanes where the
 * project uses sprints, so planning problems can be fixed from any scope, and Flow where it does not.
 */
function readLayouts(): Partial<Record<ScopeKind, LayoutKind>> {
  const layouts: Partial<Record<ScopeKind, LayoutKind>> = {};
  for (const kind of SCOPE_KINDS) {
    const stored = readPref(prefKeys.dependencyLayout(kind));
    if (stored === "flow" || stored === "lanes") layouts[kind] = stored;
  }
  return layouts;
}

/** Keeps what React Flow measured and, in Flow, where the user put each card. */
function mergeNodes(previous: FlowNode[], desired: FlowNode[], keepPositions: boolean): FlowNode[] {
  const byId = new Map(previous.map((n) => [n.id, n]));
  return desired.map((node) => {
    const old = byId.get(node.id);
    if (!old || old.type !== node.type) return node;
    return {
      ...old,
      ...node,
      measured: old.measured,
      selected: old.selected,
      position: keepPositions && node.type === "card" ? old.position : node.position,
    } as FlowNode;
  });
}

/** To the right of everything on the graph, for a card added without dragging. */
function nextFreeSpot(nodes: readonly FlowNode[], placed: number): Point {
  const cards = nodes.filter((n) => n.type === "card");
  if (cards.length === 0) return { x: 0, y: placed * (NODE_HEIGHT + 24) };
  const right = Math.max(...cards.map((n) => n.position.x));
  const top = Math.min(...cards.map((n) => n.position.y));
  return { x: right + NODE_WIDTH + 80, y: top + placed * (NODE_HEIGHT + 24) };
}

const parseOption = (key: string) => {
  const [typeId, direction] = key.split(":");
  return { typeId: Number(typeId), reverse: direction === "in" };
};

const isTyping = (target: EventTarget) =>
  target instanceof HTMLElement && (target.isContentEditable || ["INPUT", "TEXTAREA", "SELECT"].includes(target.tagName));

const FINE: LinkLook = { status: "fine", symmetric: false };

/**
 * The dependency graph (Specs/DependencyGraph.md): the links among a scope's cards, drawn as a
 * directed graph and checked against the plan, with the scope's unlinked cards in a side list
 * that can be dragged in and linked.
 */
export default function DependenciesPage() {
  const { t } = useTranslation();
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  // Turned off in the project's settings: say so, as the timeline does, and load nothing.
  if (project && !projectFeatures(project).dependencies) {
    return (
      <Alert severity="info">
        {project.myRole === ProjectRole.Admin ? (
          <Trans
            i18nKey="dependencies.disabledAdmin"
            components={{ a: <Link component={RouterLink} to={`/projects/${project.id}/settings`} /> }}
          />
        ) : (
          t("dependencies.disabled")
        )}
      </Alert>
    );
  }
  return (
    <ReactFlowProvider>
      <DependenciesView />
    </ReactFlowProvider>
  );
}

function DependenciesView() {
  const { t } = useTranslation();
  const theme = useTheme();
  const isPhone = useIsPhone();
  const navigate = useNavigate();
  const { fitView, screenToFlowPosition } = useReactFlow<FlowNode, LinkFlowEdge>();
  const { projectId: projectIdParam } = useParams();
  const projectId = Number(projectIdParam);
  const [searchParams] = useSearchParams();

  const { data: project } = useGetProjectQuery(projectId);
  const features = projectFeatures(project);
  const { data: sprints = NO_SPRINTS, isLoading: sprintsLoading } = useGetSprintsQuery(projectId);
  const { data: epics } = useGetProjectEpicsQuery(projectId, { skip: !features.epics });
  const { data: linkTypes = NO_LINK_TYPES } = useGetLinkTypesQuery();
  const { data: projects = NO_PROJECTS } = useGetProjectsQuery();

  const urlScope = scopeFromSearch(searchParams);
  const activeSprint = sprints.find((s) => s.status === SprintStatus.Active);
  const scope: DependencyScope =
    urlScope ?? (features.sprints && activeSprint ? { kind: "sprint", id: activeSprint.id } : { kind: "backlog" });
  const scopeKey = `${projectId}${scopeSearch(scope)}`;
  const ready = !!urlScope || !sprintsLoading;

  const { data: graph, isFetching, error } = useGetDependencyGraphQuery({ projectId, ...scopeArgs(scope) }, { skip: !ready });

  const [addLink] = useAddCardLinkMutation();
  const [updateLink] = useUpdateCardLinkMutation();
  const [deleteLink] = useDeleteCardLinkMutation();
  const [assignSprint] = useAssignCardSprintMutation();
  const [createSprint, { isLoading: creatingSprint }] = useCreateSprintMutation();

  // ---- What the user has chosen ----
  const [layouts, setLayouts] = useState(readLayouts);
  const layoutKind = layouts[scope.kind] ?? (features.sprints ? "lanes" : "flow");
  const [backlogAt, setBacklogAt] = useState<BacklogPlace>(() => backlogPlace(readPref(prefKeys.dependencyBacklogAt)));
  const [everySprint, setEverySprint] = useState(() => readPref(prefKeys.dependencyEverySprint) !== "0");
  const [newTypeId, setNewTypeId] = useState<number | null>(() => {
    const stored = Number(readPref(prefKeys.dependencyLinkType));
    return Number.isFinite(stored) && stored > 0 ? stored : null;
  });
  const [hideDone, setHideDone] = useState(false);
  // A sprint header's problem badge opens the graph with "Only problems" on.
  const [onlyProblems, setOnlyProblems] = useState(() => searchParams.has("problems"));
  const [hiddenTypes, setHiddenTypes] = useState<ReadonlySet<number>>(new Set());
  const [focusId, setFocusId] = useState<number | null>(null);
  const [view, setView] = useState<"graph" | "table">(isPhone ? "table" : "graph");
  const [listOpen, setListOpen] = useState(true);
  const [problemsOpen, setProblemsOpen] = useState(true);
  const [phoneListOpen, setPhoneListOpen] = useState(false);
  const [staged, setStaged] = useState<ReadonlyMap<number, DependencyCardDto>>(new Map());
  const [dropAt, setDropAt] = useState<ReadonlyMap<number, Point>>(new Map());
  const [selectedLinkId, setSelectedLinkId] = useState<number | null>(null);
  const [nodeMenu, setNodeMenu] = useState<{ cardId: number; anchor: HTMLElement } | null>(null);
  const [relationAsk, setRelationAsk] = useState<{
    first: DependencyCardDto;
    secondId: number;
    anchor: { top: number; left: number };
  } | null>(null);
  const [linkFrom, setLinkFrom] = useState<DependencyCardDto | null>(null);
  const [pendingLoop, setPendingLoop] = useState<{ source: number; target: number; typeId: number; cycle: string } | null>(null);
  const [openCardId, setOpenCardId] = useState<number | null>(null);
  const [notice, setNotice] = useState<{ text: string; undo?: () => void; error?: boolean } | null>(null);
  const [layoutVersion, setLayoutVersion] = useState(0);
  const [newSprintOpen, setNewSprintOpen] = useState(false);
  // Sprints made on this page keep their lane while it is open, even with "Every sprint" off.
  const [madeSprints, setMadeSprints] = useState<ReadonlySet<number>>(new Set());
  const connectFrom = useRef<string | null>(null);
  // A sprint just made, whose lane the graph zooms out to show once it is drawn.
  const revealSprint = useRef<number | null>(null);

  // A new scope starts clean: nothing staged, nothing focused or selected.
  useAdjustOnChange([scopeKey], () => {
    setStaged(new Map());
    setDropAt(new Map());
    setFocusId(null);
    setSelectedLinkId(null);
  });

  const { data: openCard } = useGetCardQuery(openCardId ?? 0, { skip: openCardId == null });

  // ---- What the graph holds ----
  const canEditHere = canEditProject(project);
  // Only a project admin can make a sprint; the server refuses anyone else.
  const canMakeSprints = project?.myRole === ProjectRole.Admin;
  const editable = useMemo(() => new Set(projects.filter((p) => canEditProject(p)).map((p) => p.id)), [projects]);
  const typeById = useMemo(() => new Map(linkTypes.map((lt) => [lt.id, lt])), [linkTypes]);
  const orderTypes = useMemo(() => orderTypeIds(linkTypes), [linkTypes]);
  const options = useMemo(() => relationOptions(linkTypes), [linkTypes]);
  const forwardOptions = useMemo(() => options.filter((o) => !o.reverse), [options]);
  const newType = typeById.get(newTypeId ?? -1) ?? linkTypes.find((lt) => lt.setsOrder) ?? linkTypes[0];
  const canLinkFrom = useCallback(
    (cardProjectId: number) => editable.has(cardProjectId) || (cardProjectId === projectId && canEditHere),
    [editable, projectId, canEditHere],
  );
  const canLinkAnything = canEditHere || editable.size > 0;

  const graphCards = graph?.cards ?? NO_CARDS;
  const graphLinks = graph?.links ?? NO_LINKS;
  const sprintsById = useMemo(() => new Map((graph?.sprints ?? []).map((s) => [s.id, s])), [graph]);
  const cardsById = useMemo(() => {
    const map = new Map(graphCards.map((c) => [c.id, c]));
    for (const card of staged.values()) if (!map.has(card.id)) map.set(card.id, card);
    return map;
  }, [graphCards, staged]);
  const linkedIds = useMemo(() => new Set(graphLinks.flatMap((l) => [l.sourceCardId, l.targetCardId])), [graphLinks]);
  const isStaged = useCallback((id: number) => staged.has(id) && !linkedIds.has(id), [staged, linkedIds]);
  const slotOf = useCallback((card: DependencyCardDto) => slotLabel(card, sprintsById, projectId), [sprintsById, projectId]);

  const looks = useMemo(
    () => (graph ? linkLooks({ ...graph, cards: [...cardsById.values()] }, linkTypes) : new Map<number, LinkLook>()),
    [graph, cardsById, linkTypes],
  );
  const problems = useMemo(() => sortedProblems(graph?.problems ?? []), [graph]);
  const problemCount = useMemo(() => problemCounts(problems), [problems]);
  const inProblem = useMemo(() => new Set(problems.flatMap((p) => p.cardIds)), [problems]);
  const problemLinks = useMemo(() => new Set(problems.flatMap((p) => p.linkIds)), [problems]);
  const chain = useMemo(() => (focusId == null ? null : chainOf(focusId, graphLinks, orderTypes)), [focusId, graphLinks, orderTypes]);

  const shownCards = useMemo(() => {
    const onGraph = [...cardsById.values()].filter((c) => !c.listed || isStaged(c.id));
    return onGraph.filter((c) => (!hideDone || !c.isDone) && (!chain || chain.has(c.id)));
  }, [cardsById, isStaged, hideDone, chain]);
  const shownIds = useMemo(() => new Set(shownCards.map((c) => c.id)), [shownCards]);
  const shownLinks = useMemo(
    () => graphLinks.filter((l) => !hiddenTypes.has(l.linkTypeId) && shownIds.has(l.sourceCardId) && shownIds.has(l.targetCardId)),
    [graphLinks, hiddenTypes, shownIds],
  );
  const listCards = useMemo(() => graphCards.filter((c) => c.listed && !staged.has(c.id)), [graphCards, staged]);
  const candidates = useMemo(() => [...cardsById.values()], [cardsById]);

  // ---- Layout ----
  const layoutEdges = useMemo(
    () =>
      shownLinks.map((l) => ({
        source: String(l.sourceCardId),
        target: String(l.targetCardId),
        order: orderTypes.has(l.linkTypeId),
      })),
    [shownLinks, orderTypes],
  );
  const currentSprintId = scope.kind === "sprint" ? scope.id : null;
  const computed = useMemo(() => {
    if (layoutKind === "lanes") {
      const keep = new Set([...madeSprints, ...(currentSprintId != null ? [currentSprintId] : [])]);
      const sprintLanes = laneSprints(graph?.sprints ?? NO_DEPENDENCY_SPRINTS, shownCards, projectId, everySprint, keep);
      return laneLayout(shownCards, sprintLanes, projectId, layoutEdges, backlogAt);
    }
    return { positions: flowLayout(shownCards.map((c) => String(c.id)), layoutEdges), lanes: [] as Lane[] };
  }, [layoutKind, shownCards, graph, projectId, layoutEdges, backlogAt, everySprint, currentSprintId, madeSprints]);

  const onMenu = useCallback((cardId: number, anchor: HTMLElement) => setNodeMenu({ cardId, anchor }), []);
  const onOpenGraph = useCallback(
    (cardId: number) => navigate(dependenciesPath(projectId, { kind: "card", id: cardId, depth: DEFAULT_DEPTH })),
    [navigate, projectId],
  );

  const desired = useMemo<FlowNode[]>(() => {
    const lanes: LaneFlowNode[] = computed.lanes.map((lane) => ({
      id: `lane:${lane.key}`,
      type: "lane",
      position: { x: lane.x, y: lane.y },
      draggable: false,
      selectable: false,
      focusable: false,
      connectable: false,
      zIndex: -1,
      data: {
        label: laneLabel(lane),
        width: lane.width,
        height: lane.height,
        current: lane.sprint?.id != null && lane.sprint.id === currentSprintId,
      },
    }));
    const cards: CardFlowNode[] = shownCards.map((card) => {
      const id = String(card.id);
      const placed = layoutKind === "flow" ? dropAt.get(card.id) : undefined;
      const slot = slotOf(card);
      return {
        id,
        type: "card",
        position: placed ?? computed.positions.get(id) ?? { x: 0, y: 0 },
        ariaLabel: t("dependencies.node.label", { ref: card.ref, title: card.title, slot }),
        data: {
          card,
          slot,
          problems: problemCount.get(card.id) ?? 0,
          staged: isStaged(card.id),
          dimmed: onlyProblems && !inProblem.has(card.id),
          canLink: canLinkFrom(card.projectId),
          onMenu,
          onOpenGraph,
        },
      };
    });
    return [...lanes, ...cards];
  }, [computed, shownCards, layoutKind, dropAt, slotOf, problemCount, isStaged, onlyProblems, inProblem, canLinkFrom, onMenu, onOpenGraph, currentSprintId, t]);

  const [nodes, setNodes, onNodesChange] = useNodesState<FlowNode>([]);
  // A new layout, scope or Tidy lays every card out again; anything else keeps where they are.
  useAdjustOnChange([layoutKind, layoutVersion, scopeKey], () => setNodes(desired));
  useAdjustOnChange([desired], () => setNodes((previous) => mergeNodes(previous, desired, layoutKind === "flow")));

  const colorOf = useLinkColor();
  const onChangeLink = useCallback(
    async (linkId: number, optionKey: string) => {
      const { typeId, reverse } = parseOption(optionKey);
      try {
        await updateLink({ id: linkId, linkTypeId: typeId, reverse }).unwrap();
      } catch (e) {
        setNotice({ text: apiErrorMessage(e), error: true });
      }
    },
    [updateLink],
  );
  const onRemoveLink = useCallback(
    async (linkId: number) => {
      const link = graphLinks.find((l) => l.id === linkId);
      if (!link) return;
      try {
        await deleteLink(linkId).unwrap();
        setSelectedLinkId(null);
        setNotice({
          text: t("dependencies.link.removed"),
          undo: () =>
            void addLink({ sourceCardId: link.sourceCardId, targetCardId: link.targetCardId, linkTypeId: link.linkTypeId })
              .unwrap()
              .catch((e) => setNotice({ text: apiErrorMessage(e), error: true })),
        });
      } catch (e) {
        setNotice({ text: apiErrorMessage(e), error: true });
      }
    },
    [graphLinks, deleteLink, addLink, t],
  );

  const edges: LinkFlowEdge[] = shownLinks.map((link) => {
    const look = looks.get(link.id) ?? FINE;
    const color = colorOf(look.status);
    const source = cardsById.get(link.sourceCardId);
    return {
      id: String(link.id),
      source: String(link.sourceCardId),
      target: String(link.targetCardId),
      sourceHandle: "out",
      targetHandle: "in",
      type: "link",
      selected: selectedLinkId === link.id,
      markerEnd: look.symmetric ? undefined : { type: MarkerType.ArrowClosed, color, width: 18, height: 18 },
      data: {
        link,
        look,
        text: linkText(link, typeById),
        reason: look.problem ? problemText(look.problem, cardsById, sprintsById, projectId) : undefined,
        dimmed: onlyProblems && !problemLinks.has(link.id),
        canChange: !!source && canLinkFrom(source.projectId),
        options,
        onChange: onChangeLink,
        onRemove: onRemoveLink,
      },
    };
  });

  // Fit the graph once a scope's or a layout's cards are first drawn.
  const fitted = useRef("");
  useEffect(() => {
    const key = `${scopeKey}|${layoutKind}|${backlogAt}|${everySprint}|${layoutVersion}`;
    if (!graph || fitted.current === key) return;
    fitted.current = key;
    const frame = requestAnimationFrame(() => void fitView({ padding: 0.08, maxZoom: 1.2 }));
    return () => cancelAnimationFrame(frame);
  }, [graph, scopeKey, layoutKind, backlogAt, everySprint, layoutVersion, fitView]);

  // A new sprint's lane is drawn once the graph has been fetched again; then zoom out to it.
  useEffect(() => {
    const id = revealSprint.current;
    if (id == null || !nodes.some((n) => n.id === `lane:sprint:${id}`)) return;
    revealSprint.current = null;
    const frame = requestAnimationFrame(() => void fitView({ padding: 0.08, duration: 300, maxZoom: 1.2 }));
    return () => cancelAnimationFrame(frame);
  }, [nodes, fitView]);

  const makeSprint = async (name: string) => {
    try {
      const created = await createSprint({ projectId, name, goal: null, startDate: null, endDate: null }).unwrap();
      revealSprint.current = created.id;
      setMadeSprints((previous) => new Set(previous).add(created.id));
      setNewSprintOpen(false);
      setNotice({ text: t("dependencies.newSprint.created", { name: created.name }) });
    } catch (e) {
      setNotice({ text: apiErrorMessage(e), error: true });
    }
  };

  // ---- Making links ----
  const createLink = async (source: number, target: number, typeId: number, confirmed = false) => {
    if (source === target) return;
    const existing = graphLinks.find(
      (l) => (l.sourceCardId === source && l.targetCardId === target) || (l.sourceCardId === target && l.targetCardId === source),
    );
    if (existing) {
      setNotice({ text: t("dependencies.link.already", { text: linkText(existing, typeById) }), error: true });
      return;
    }
    if (!confirmed && orderTypes.has(typeId)) {
      const cycle = wouldLoop(source, target, graphLinks, orderTypes, cardsById);
      if (cycle) {
        setPendingLoop({ source, target, typeId, cycle: cycle.map((id) => cardsById.get(id)?.ref ?? `#${id}`).join(" -> ") });
        return;
      }
    }
    try {
      const created = await addLink({ sourceCardId: source, targetCardId: target, linkTypeId: typeId }).unwrap();
      setNotice({ text: t("dependencies.link.linked", { text: linkText(created, typeById) }) });
    } catch (e) {
      setNotice({ text: apiErrorMessage(e), error: true });
    }
  };

  const linkByOption = (first: number, second: number, option: Pick<RelationOption, "typeId" | "reverse">) =>
    option.reverse ? createLink(second, first, option.typeId) : createLink(first, second, option.typeId);

  const onConnectStart: OnConnectStart = (_, params) => {
    connectFrom.current = params.nodeId;
  };
  const onConnect = (connection: Connection) => {
    // The arrow points the way it was drawn, whichever dot the drag started from.
    const from = connectFrom.current ?? connection.source;
    const to = from === connection.source ? connection.target : connection.source;
    connectFrom.current = null;
    if (!newType) return;
    void createLink(Number(from), Number(to), newType.id);
  };
  // React Flow connects only when the drag ends on a dot; ending anywhere on a card links to it too.
  const onConnectEnd: OnConnectEnd = (event, state) => {
    if (state.isValid || !state.fromNode || !newType) return;
    const point = "changedTouches" in event ? event.changedTouches[0] : event;
    const onto = document
      .elementFromPoint(point.clientX, point.clientY)
      ?.closest(".react-flow__node-card")
      ?.getAttribute("data-id");
    if (!onto || onto === state.fromNode.id) return;
    connectFrom.current = null;
    void createLink(Number(state.fromNode.id), Number(onto), newType.id);
  };

  const stage = (card: DependencyCardDto, at?: Point) => {
    setStaged((previous) => new Map(previous).set(card.id, card));
    setDropAt((previous) => new Map(previous).set(card.id, at ?? nextFreeSpot(nodes, previous.size)));
  };
  const unstage = (cardId: number) =>
    setStaged((previous) => {
      const next = new Map(previous);
      next.delete(cardId);
      return next;
    });

  const onDragOver = (e: DragEvent) => {
    if (!e.dataTransfer.types.includes(CARD_DRAG_TYPE)) return;
    e.preventDefault();
    e.dataTransfer.dropEffect = "link";
  };
  const onDrop = (e: DragEvent) => {
    const raw = e.dataTransfer.getData(CARD_DRAG_TYPE);
    if (!raw) return;
    e.preventDefault();
    const card = JSON.parse(raw) as DependencyCardDto;
    const onto = (e.target as Element).closest?.(".react-flow__node-card")?.getAttribute("data-id");
    if (onto && Number(onto) !== card.id) {
      setRelationAsk({ first: card, secondId: Number(onto), anchor: { top: e.clientY, left: e.clientX } });
      return;
    }
    const at = screenToFlowPosition({ x: e.clientX, y: e.clientY });
    stage(card, { x: at.x - NODE_WIDTH / 2, y: at.y - 20 });
  };

  // ---- Moving a card between lanes (decision G9) ----
  const onNodeDragStop = async (node: FlowNode) => {
    if (layoutKind !== "lanes" || node.type !== "card") return;
    const card = cardsById.get(Number(node.id));
    // A card dropped past the top of a backlog row below the sprints goes to the backlog; anywhere
    // else, to the column it is over.
    const middle = { x: node.position.x + NODE_WIDTH / 2, y: node.position.y + NODE_HEIGHT / 2 };
    const row = computed.lanes.find((l) => l.y > 0);
    const lane =
      row && middle.y >= row.y
        ? row
        : computed.lanes.find((l) => l !== row && middle.x >= l.x && middle.x < l.x + l.width);
    const openLanes = computed.lanes.flatMap((l) => (l.sprint ? [l.sprint] : []));
    const current = card ? laneOf(card, projectId, sprintsById, openLanes) : null;
    const target = lane ? (lane.kind === "sprint" ? `sprint:${lane.sprint?.id}` : lane.kind) : null;
    const movable =
      !!card &&
      !!lane &&
      target !== current &&
      canEditHere &&
      card.projectId === projectId &&
      (card.levelRank ?? 0) === 0 &&
      (lane.kind === "sprint" || lane.kind === "backlog");
    if (movable && card && lane) {
      try {
        await assignSprint({ id: card.id, sprintId: lane.kind === "sprint" ? lane.sprint!.id : null }).unwrap();
        setNotice({ text: t("dependencies.link.moved", { ref: card.ref, slot: laneLabel(lane) }) });
      } catch (e) {
        setNotice({ text: apiErrorMessage(e), error: true });
      }
    }
    setLayoutVersion((v) => v + 1);
  };

  // ---- Keyboard ----
  const selectedNode = nodes.find((n) => n.selected && n.type === "card");
  const onKeyDown = (e: KeyboardEvent) => {
    if (isTyping(e.target)) return;
    const cardId = selectedNode ? Number(selectedNode.id) : null;
    if (e.key === "Enter" && cardId != null) {
      e.preventDefault();
      setOpenCardId(cardId);
    } else if ((e.key === "f" || e.key === "F") && cardId != null) {
      setFocusId(cardId);
    } else if (e.key === "Escape") {
      setFocusId(null);
      setSelectedLinkId(null);
    } else if ((e.key === "Delete" || e.key === "Backspace") && selectedLinkId != null) {
      if (edges.find((x) => x.id === String(selectedLinkId))?.data?.canChange) void onRemoveLink(selectedLinkId);
    }
  };

  const showProblem = (problem: DependencyProblemDto) => {
    setView("graph");
    setSelectedLinkId(problem.linkIds[0] ?? null);
    void fitView({ nodes: problem.cardIds.map((id) => ({ id: String(id) })), padding: 0.6, duration: 300, maxZoom: 1.2 });
  };

  const menuCard = nodeMenu ? cardsById.get(nodeMenu.cardId) : undefined;
  const askedSecond = relationAsk ? cardsById.get(relationAsk.secondId) : undefined;
  const drawnInScope = graph ? graph.cards.filter((c) => c.inScope && !c.listed).length : 0;
  const textOf = (problem: DependencyProblemDto) => problemText(problem, cardsById, sprintsById, projectId);

  const list = (
    <UnlinkedList
      projectId={projectId}
      cards={listCards}
      onGraph={shownIds}
      canLink={canLinkAnything}
      slotOf={slotOf}
      onAdd={(card) => {
        stage(card);
        setPhoneListOpen(false);
      }}
      onLinkTo={(card) => {
        setLinkFrom(card);
        setPhoneListOpen(false);
      }}
    />
  );

  const problemsPanel = <ProblemsPanel problems={problems} cards={cardsById} textOf={textOf} onShow={showProblem} />;

  return (
    <Box onKeyDown={onKeyDown}>
      <Stack direction="row" spacing={2} sx={{ alignItems: "baseline", mb: 1, flexWrap: "wrap" }}>
        <Typography variant="h5">{t("dependencies.title")}</Typography>
        <Typography variant="body2" sx={{ color: "text.secondary" }}>
          {t("dependencies.intro")}
        </Typography>
      </Stack>

      <Stack direction="row" spacing={1.5} useFlexGap sx={{ alignItems: "center", flexWrap: "wrap", mb: 1 }}>
        <ScopePicker
          projectId={projectId}
          value={scope}
          title={graph?.scope.title ?? ""}
          sprints={sprints}
          containers={epics?.epics ?? NO_CONTAINERS}
          showSprints={features.sprints}
          showContainers={features.epics}
          onChange={(next) => navigate(dependenciesPath(projectId, next))}
        />
        {scope.kind === "card" && (
          <FormControl size="small">
            <InputLabel id="dependency-depth">{t("dependencies.scope.depth")}</InputLabel>
            <Select
              labelId="dependency-depth"
              label={t("dependencies.scope.depth")}
              value={scope.depth}
              onChange={(e) => navigate(dependenciesPath(projectId, { ...scope, depth: Number(e.target.value) }))}
            >
              {Array.from({ length: MAX_DEPTH }, (_, i) => i + 1).map((d) => (
                <MenuItem key={d} value={d}>
                  {t("dependencies.scope.depthValue", { count: d })}
                </MenuItem>
              ))}
            </Select>
          </FormControl>
        )}
        <ToggleButtonGroup
          size="small"
          exclusive
          value={layoutKind}
          aria-label={t("dependencies.layout.label")}
          onChange={(_, value: LayoutKind | null) => {
            if (!value) return;
            setLayouts((previous) => ({ ...previous, [scope.kind]: value }));
            writePref(prefKeys.dependencyLayout(scope.kind), value);
          }}
        >
          <ToggleButton value="flow">{t("dependencies.layout.flow")}</ToggleButton>
          <ToggleButton value="lanes">{t("dependencies.layout.lanes")}</ToggleButton>
        </ToggleButtonGroup>
        {layoutKind === "lanes" && (
          <FormControl size="small" sx={{ minWidth: 160 }}>
            <InputLabel id="dependency-backlog-at">{t("dependencies.layout.backlogAt")}</InputLabel>
            <Select
              labelId="dependency-backlog-at"
              label={t("dependencies.layout.backlogAt")}
              value={backlogAt}
              onChange={(e) => {
                const value = backlogPlace(e.target.value);
                setBacklogAt(value);
                writePref(prefKeys.dependencyBacklogAt, value);
              }}
            >
              <MenuItem value="right">{t("dependencies.layout.backlogRight")}</MenuItem>
              <MenuItem value="left">{t("dependencies.layout.backlogLeft")}</MenuItem>
              <MenuItem value="below">{t("dependencies.layout.backlogBelow")}</MenuItem>
            </Select>
          </FormControl>
        )}
        {layoutKind === "lanes" && (
          <Tooltip title={t("dependencies.layout.everySprintHint")}>
            <FormControlLabel
              control={
                <Checkbox
                  size="small"
                  checked={everySprint}
                  onChange={(e) => {
                    setEverySprint(e.target.checked);
                    writePref(prefKeys.dependencyEverySprint, e.target.checked ? "1" : "0");
                  }}
                />
              }
              label={t("dependencies.layout.everySprint")}
            />
          </Tooltip>
        )}
        {layoutKind === "lanes" && canMakeSprints && (
          <Button size="small" variant="outlined" startIcon={<AddIcon />} onClick={() => setNewSprintOpen(true)}>
            {t("dependencies.newSprint.button")}
          </Button>
        )}
        {canLinkAnything && newType && (
          <FormControl size="small" sx={{ minWidth: 170 }}>
            <InputLabel id="dependency-new-type">{t("dependencies.newLinks")}</InputLabel>
            <Select
              labelId="dependency-new-type"
              label={t("dependencies.newLinks")}
              value={newType.id}
              onChange={(e) => {
                const id = Number(e.target.value);
                setNewTypeId(id);
                writePref(prefKeys.dependencyLinkType, String(id));
              }}
            >
              {forwardOptions.map((option) => (
                <MenuItem key={option.typeId} value={option.typeId}>
                  {option.label}
                </MenuItem>
              ))}
            </Select>
          </FormControl>
        )}
        <FormControlLabel
          control={<Checkbox size="small" checked={hideDone} onChange={(e) => setHideDone(e.target.checked)} />}
          label={t("dependencies.hideDone")}
        />
        <FormControlLabel
          control={<Checkbox size="small" checked={onlyProblems} onChange={(e) => setOnlyProblems(e.target.checked)} />}
          label={t("dependencies.onlyProblems")}
        />
        <FormControl size="small" sx={{ minWidth: 120 }}>
          <InputLabel id="dependency-types">{t("dependencies.linkTypes.label")}</InputLabel>
          <Select<number[]>
            labelId="dependency-types"
            label={t("dependencies.linkTypes.label")}
            multiple
            value={linkTypes.filter((lt) => !hiddenTypes.has(lt.id)).map((lt) => lt.id)}
            renderValue={(shown) =>
              shown.length === linkTypes.length
                ? t("dependencies.linkTypes.all")
                : shown.map((id) => typeById.get(id)?.forwardLabel).join(", ")
            }
            onChange={(e) => {
              const shown = new Set(e.target.value as number[]);
              setHiddenTypes(new Set(linkTypes.filter((lt) => !shown.has(lt.id)).map((lt) => lt.id)));
            }}
          >
            {linkTypes.map((lt) => (
              <MenuItem key={lt.id} value={lt.id}>
                <Checkbox size="small" checked={!hiddenTypes.has(lt.id)} />
                <ListItemText primary={lt.forwardLabel} />
              </MenuItem>
            ))}
          </Select>
        </FormControl>
        <Box sx={{ flex: 1 }} />
        {view === "graph" && (
          <>
            <Button size="small" onClick={() => void fitView({ padding: 0.08, duration: 300, maxZoom: 1.2 })}>
              {t("dependencies.fit")}
            </Button>
            <Button
              size="small"
              onClick={() => {
                setDropAt(new Map());
                setLayoutVersion((v) => v + 1);
              }}
            >
              {t("dependencies.tidy")}
            </Button>
          </>
        )}
        <ToggleButtonGroup
          size="small"
          exclusive
          value={view}
          aria-label={t("dependencies.view.label")}
          onChange={(_, value: "graph" | "table" | null) => value && setView(value)}
        >
          <ToggleButton value="graph">{t("dependencies.view.graph")}</ToggleButton>
          <ToggleButton value="table">{t("dependencies.view.table")}</ToggleButton>
        </ToggleButtonGroup>
      </Stack>

      {isFetching && <LinearProgress sx={{ mb: 0.5 }} />}
      {error && (
        <Alert severity="error" sx={{ mb: 1 }}>
          {apiErrorMessage(error)}
        </Alert>
      )}
      {graph && (
        <Typography variant="body2" sx={{ color: "text.secondary", mb: 1 }} data-testid="dependency-summary">
          {summarize(graph, shownCards.length)}
        </Typography>
      )}
      {graph?.truncated && (
        <Alert severity="info" sx={{ mb: 1 }}>
          {graph.linkedTotal > drawnInScope
            ? t("dependencies.summary.truncated", { shown: drawnInScope, total: graph.linkedTotal })
            : t("dependencies.summary.truncatedList", { shown: listCards.length, total: graph.listedTotal })}
        </Alert>
      )}
      {!canEditHere && project && (
        <Alert severity="info" sx={{ mb: 1 }}>
          {t("dependencies.readOnly")}
        </Alert>
      )}
      {focusId != null && (
        <Alert
          severity="info"
          sx={{ mb: 1 }}
          action={
            <Button color="inherit" size="small" onClick={() => setFocusId(null)}>
              {t("dependencies.showAll")}
            </Button>
          }
        >
          {t("dependencies.focusing", { ref: cardsById.get(focusId)?.ref ?? "" })}
        </Alert>
      )}

      {isPhone && (
        <Button size="small" variant="outlined" sx={{ mb: 1 }} onClick={() => setPhoneListOpen(true)}>
          {t("dependencies.notLinked.count", { count: listCards.length })}
        </Button>
      )}

      <Box
        sx={{
          display: "grid",
          gridTemplateColumns: isPhone ? "1fr" : `${listOpen ? "260px" : "40px"} minmax(0, 1fr) ${problemsOpen ? "300px" : "40px"}`,
          gap: 1,
          height: isPhone ? "auto" : "calc(100vh - 280px)",
          minHeight: 440,
        }}
      >
        {!isPhone && (
          <SidePanel
            open={listOpen}
            title={t("dependencies.notLinked.count", { count: listCards.length })}
            collapseLabel={t("dependencies.notLinked.collapse")}
            expandLabel={t("dependencies.notLinked.expand")}
            side="left"
            onToggle={() => setListOpen((o) => !o)}
          >
            {list}
          </SidePanel>
        )}

        {view === "table" ? (
          <Paper variant="outlined" sx={{ p: 1, overflow: "auto" }}>
            <LinkTable
              links={graphLinks.filter((l) => !hiddenTypes.has(l.linkTypeId))}
              looks={looks}
              cards={cardsById}
              candidates={candidates}
              options={options}
              canEdit={canLinkAnything}
              slotOf={slotOf}
              onChange={(id, key) => void onChangeLink(id, key)}
              onRemove={(id) => void onRemoveLink(id)}
              onAdd={(from, to, key) => void linkByOption(from, to, parseOption(key))}
            />
          </Paper>
        ) : (
          <Paper
            variant="outlined"
            sx={{ position: "relative", overflow: "hidden", minHeight: isPhone ? 480 : 0 }}
            onDragOver={onDragOver}
            onDrop={onDrop}
            data-testid="dependency-canvas"
          >
            <ReactFlow<FlowNode, LinkFlowEdge>
              nodes={nodes}
              edges={edges}
              nodeTypes={nodeTypes}
              edgeTypes={edgeTypes}
              onNodesChange={onNodesChange}
              onConnectStart={onConnectStart}
              onConnect={onConnect}
              onConnectEnd={onConnectEnd}
              onNodeDragStop={(_, node) => void onNodeDragStop(node)}
              onNodeDoubleClick={(_, node) => node.type === "card" && setOpenCardId(Number(node.id))}
              onEdgeClick={(_, edge) => setSelectedLinkId(Number(edge.id))}
              onPaneClick={() => setSelectedLinkId(null)}
              connectionMode={ConnectionMode.Loose}
              nodesConnectable={canLinkAnything && !isPhone}
              nodesDraggable={!isPhone}
              deleteKeyCode={null}
              minZoom={0.1}
              maxZoom={2}
              colorMode={theme.palette.mode}
              proOptions={{ hideAttribution: true }}
            >
              <Background gap={24} />
              <Controls showInteractive={false} />
              {nodes.length > 40 && <MiniMap pannable zoomable />}
            </ReactFlow>
            {graph && shownCards.length === 0 && (
              <Box
                sx={{
                  position: "absolute",
                  inset: 0,
                  display: "flex",
                  alignItems: "center",
                  justifyContent: "center",
                  pointerEvents: "none",
                  p: 4,
                }}
              >
                <Typography sx={{ color: "text.secondary", maxWidth: 420, textAlign: "center" }}>{t("dependencies.empty")}</Typography>
              </Box>
            )}
          </Paper>
        )}

        {isPhone ? (
          <Paper variant="outlined" sx={{ p: 1 }}>
            <Typography variant="subtitle2" sx={{ mb: 1 }}>
              {t("dependencies.problems.count", { count: problems.length })}
            </Typography>
            {problemsPanel}
          </Paper>
        ) : (
          <SidePanel
            open={problemsOpen}
            title={t("dependencies.problems.count", { count: problems.length })}
            collapseLabel={t("dependencies.problems.collapse")}
            expandLabel={t("dependencies.problems.expand")}
            side="right"
            onToggle={() => setProblemsOpen((o) => !o)}
          >
            {problemsPanel}
          </SidePanel>
        )}
      </Box>

      <Drawer anchor="bottom" open={isPhone && phoneListOpen} onClose={() => setPhoneListOpen(false)}>
        <Box sx={{ p: 2, height: "60vh" }}>{list}</Box>
      </Drawer>

      <Menu open={!!nodeMenu} anchorEl={nodeMenu?.anchor} onClose={() => setNodeMenu(null)}>
        {menuCard && (
          <MenuItem
            onClick={() => {
              setOpenCardId(menuCard.id);
              setNodeMenu(null);
            }}
          >
            {t("dependencies.node.open")}
          </MenuItem>
        )}
        {menuCard && canLinkAnything && (
          <MenuItem
            onClick={() => {
              setLinkFrom(menuCard);
              setNodeMenu(null);
            }}
          >
            {t("dependencies.node.linkTo")}
          </MenuItem>
        )}
        {menuCard && (
          <MenuItem
            onClick={() => {
              setFocusId(menuCard.id);
              setNodeMenu(null);
            }}
          >
            {t("dependencies.node.focus")}
          </MenuItem>
        )}
        {menuCard && (
          <MenuItem
            onClick={() => {
              onOpenGraph(menuCard.id);
              setNodeMenu(null);
            }}
          >
            {t("dependencies.node.openGraph")}
          </MenuItem>
        )}
        {menuCard && isStaged(menuCard.id) && (
          <MenuItem
            onClick={() => {
              unstage(menuCard.id);
              setNodeMenu(null);
            }}
          >
            {t("dependencies.node.backToList")}
          </MenuItem>
        )}
      </Menu>

      <RelationMenu
        anchor={relationAsk?.anchor ?? null}
        first={relationAsk?.first.ref ?? ""}
        second={askedSecond?.ref ?? ""}
        options={options}
        onClose={() => setRelationAsk(null)}
        onPick={(option) => {
          if (relationAsk) void linkByOption(relationAsk.first.id, relationAsk.secondId, option);
          setRelationAsk(null);
        }}
      />
      <LinkToDialog
        from={linkFrom}
        candidates={candidates}
        options={options}
        onClose={() => setLinkFrom(null)}
        onSubmit={(toId, key) => {
          if (linkFrom) void linkByOption(linkFrom.id, toId, parseOption(key));
        }}
      />
      <LoopDialog
        cycle={pendingLoop?.cycle ?? null}
        onCancel={() => setPendingLoop(null)}
        onConfirm={() => {
          if (pendingLoop) void createLink(pendingLoop.source, pendingLoop.target, pendingLoop.typeId, true);
          setPendingLoop(null);
        }}
      />
      {newSprintOpen && (
        <NewSprintDialog
          suggested={nextSprintName(sprints)}
          busy={creatingSprint}
          onCreate={(name) => void makeSprint(name)}
          onClose={() => setNewSprintOpen(false)}
        />
      )}
      <ResponsiveCardEditor card={openCardId != null ? (openCard ?? null) : null} readOnly={!canEditHere} onClose={() => setOpenCardId(null)} />
      <Snackbar
        open={!!notice}
        autoHideDuration={notice?.undo ? 8000 : 4000}
        onClose={() => setNotice(null)}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
      >
        <Alert
          severity={notice?.error ? "error" : "success"}
          onClose={() => setNotice(null)}
          action={
            notice?.undo && (
              <Button
                color="inherit"
                size="small"
                onClick={() => {
                  notice.undo?.();
                  setNotice(null);
                }}
              >
                {t("dependencies.link.undo")}
              </Button>
            )
          }
        >
          {notice?.text}
        </Alert>
      </Snackbar>
    </Box>
  );
}

function laneLabel(lane: Lane): string {
  const t = i18n.t;
  switch (lane.kind) {
    case "earlier":
      return t("dependencies.lane.earlier");
    case "backlog":
      return t("dependencies.lane.backlog");
    case "elsewhere":
      return t("dependencies.lane.elsewhere");
    default:
      return lane.sprint?.status === SprintStatus.Active
        ? t("dependencies.lane.active", { name: lane.sprint.name })
        : (lane.sprint?.name ?? "");
  }
}

function summarize(graph: DependencyGraphDto, onGraph: number): string {
  const t = i18n.t;
  const parts: string[] = [t("dependencies.summary.onGraph", { count: onGraph })];
  for (const kind of PROBLEM_KINDS) {
    const count = graph.problems.filter((p) => p.kind === kind).length;
    if (count > 0) parts.push(t(SUMMARY_KEYS[kind], { count }));
  }
  if (graph.problems.length === 0) parts.push(t("dependencies.summary.noProblems"));
  if (graph.scope.kind === "sprint" && graph.longestChain) {
    parts.push(t("dependencies.summary.longestChain", { sprint: graph.scope.title, count: graph.longestChain }));
  }
  return parts.join(" · ");
}

/** A side column that folds to a thin bar, to give the graph the width. */
function SidePanel({
  open,
  title,
  collapseLabel,
  expandLabel,
  side,
  onToggle,
  children,
}: {
  open: boolean;
  title: string;
  collapseLabel: string;
  expandLabel: string;
  side: "left" | "right";
  onToggle: () => void;
  children: ReactNode;
}) {
  const towards = side === "left" ? <ChevronLeftIcon fontSize="small" /> : <ChevronRightIcon fontSize="small" />;
  const away = side === "left" ? <ChevronRightIcon fontSize="small" /> : <ChevronLeftIcon fontSize="small" />;
  return (
    <Paper variant="outlined" sx={{ p: open ? 1 : 0.25, display: "flex", flexDirection: "column", minHeight: 0, overflow: "hidden" }}>
      <Stack direction="row" sx={{ alignItems: "center", mb: open ? 1 : 0 }}>
        {open && (
          <Typography variant="subtitle2" sx={{ flex: 1 }}>
            {title}
          </Typography>
        )}
        <Tooltip title={open ? collapseLabel : expandLabel}>
          <IconButton size="small" aria-label={open ? collapseLabel : expandLabel} onClick={onToggle}>
            {open ? towards : away}
          </IconButton>
        </Tooltip>
      </Stack>
      {open && <Box sx={{ flex: 1, minHeight: 0 }}>{children}</Box>}
    </Paper>
  );
}
