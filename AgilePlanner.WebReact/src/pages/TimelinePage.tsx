import { useMemo, useState } from "react";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { Trans, useTranslation } from "react-i18next";
import { Link as RouterLink, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  IconButton,
  Link,
  MenuItem,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import FlagIcon from "@mui/icons-material/Flag";
import ListAltIcon from "@mui/icons-material/ListAlt";
import PlaylistAddCheckIcon from "@mui/icons-material/PlaylistAddCheck";
import SpaceDashboardIcon from "@mui/icons-material/SpaceDashboard";
import {
  useGetCardTypesQuery,
  useGetProgramTimelineQuery,
  useGetProjectCardsQuery,
  useGetProjectQuery,
  useLazyGetCardQuery,
} from "../store/api";
import { CardType, ProjectRole, ProjectType, type CardDto, type ProjectDto, type ProgramTimelineItemDto } from "../types";
import { cardRef, seededName } from "../labels";
import { offeredTypes } from "../quickAdd";
import { projectFeatures } from "../features";
import { canEditProject } from "../permissions";
import { prefKeys } from "../prefs";
import ResponsiveCardEditor from "../components/ResponsiveCardEditor";
import TimelineItemDialog from "../components/TimelineItemDialog";
import AssignEpicsDialog from "../components/AssignEpicsDialog";
import TimelineChart, { type TimelineGroup, type TimelineItem } from "../components/timeline/TimelineChart";
import { buildProgramTimeline, byStartDate, nest, rollUpSpans, type DaySpan } from "../components/timeline/model";
import { workUnder } from "../hierarchy";
import { readPref, writePref } from "../storage";

/** Project timeline row order. Programs are always start-ordered, so they have no toggle. */
type TimelineOrder = "default" | "startDate";

/**
 * The timeline editor for BOTH kinds of project. Regular projects plan epics/tasks/milestones
 * from the project's own cards; programs plan Program Epics and Milestones with the child
 * projects' epics nested under them. Both share the same chart (TimelineChart).
 */
export default function TimelinePage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { t } = useTranslation();

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );
  return project.type === ProjectType.Program ? (
    <ProgramTimeline project={project} />
  ) : (
    <ProjectTimeline project={project} />
  );
}

// ---- Regular projects: epics with their tasks, plus a milestone lane. ----

function ProjectTimeline({ project }: { project: ProjectDto }) {
  const { data: cards = [] } = useGetProjectCardsQuery(project.id);
  const { data: types = [] } = useGetCardTypesQuery(project.id);
  // The marker this project creates from the timeline: the first single-date type it offers.
  const markerType = offeredTypes(types, project.type).find((ct) => ct.timelineMarker);
  const { t } = useTranslation();
  const canEdit = canEditProject(project);
  const features = projectFeatures(project);

  const [selected, setSelected] = useState<CardDto | null>(null);
  const [creatingMilestone, setCreatingMilestone] = useState(false);

  // Row order: the project's own card order, or by planned start like a program timeline.
  // Display-only and remembered per project - nothing is written back to the server.
  const [order, setOrderState] = useState<TimelineOrder>("default");
  useAdjustOnChange([project.id], () => {
    const stored = readPref(prefKeys.timelineOrder(project.id));
    setOrderState(stored === "startDate" ? "startDate" : "default");
  });
  const setOrder = (v: TimelineOrder) => {
    setOrderState(v);
    writePref(prefKeys.timelineOrder(project.id), v);
  };

  const toItem = (c: CardDto, progress?: { done: number; total: number }, rollUp?: DaySpan): TimelineItem => ({
    id: c.id,
    refLabel: cardRef(c),
    title: c.title,
    type: c.type,
    color: c.color,
    typeColor: c.typeColor,
    startDate: c.startDate,
    dueDate: c.dueDate,
    progress,
    closed: c.state === "Closed",
    level: c.levelRank,
    rollUp: rollUp ?? null,
  });

  const { groups, loose, milestones } = useMemo(() => {
    // Containers of every level head their trees, with what is under them nested at its depth;
    // markers ride their own lane. Progress is the work under a container at any depth.
    const bars = cards.filter((c) => !c.timelineMarker);
    const progressOf = (c: CardDto) => {
      if (!c.canContainChildren) return undefined;
      const work = workUnder(cards, c.id);
      return { done: work.filter((w) => w.completedAt != null).length, total: work.length };
    };
    // Where the open work under each container falls, whatever its own dates say. Markers and
    // closed cards do not stretch it.
    const spans = rollUpSpans(
      cards,
      (c) => c.id,
      (c) => c.parentId,
      (c) => ({ start: c.startDate, due: c.dueDate }),
      (c) => !c.timelineMarker && c.completedAt == null,
    );
    const nested = nest(
      bars,
      (c) => c.id,
      (c) => c.parentId,
      (c) => c.canContainChildren,
      order === "startDate" ? byStartDate : undefined,
    );
    const groups: TimelineGroup[] = nested.groups.map((g) => ({
      item: toItem(g.root, progressOf(g.root), spans.get(g.root.id)),
      children: g.descendants.map((d) => ({ ...toItem(d.item, progressOf(d.item), spans.get(d.item.id)), depth: d.depth })),
    }));

    return {
      groups,
      loose: nested.loose.map((c) => toItem(c)),
      milestones: cards.filter((c) => c.timelineMarker).map((c) => toItem(c)),
    };
  }, [cards, order]);

  if (!features.gantt) {
    return (
      <Alert severity="info">
        {project.myRole === ProjectRole.Admin ? (
          <Trans
            i18nKey="timeline.disabledAdmin"
            components={{ a: <Link component={RouterLink} to={`/projects/${project.id}/settings`} /> }}
          />
        ) : (
          t("timeline.disabled")
        )}
      </Alert>
    );
  }

  return (
    <Box>
      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "center",
          mb: 1,
          flexWrap: "wrap",
          gap: 1
        }}>
        <Typography variant="h4">{t("timeline.title")}</Typography>
        <Stack
          direction="row"
          spacing={1}
          sx={{
            flexWrap: "wrap",
            alignItems: "center"
          }}>
          <TextField
            select
            size="small"
            label={t("timeline.order.label")}
            value={order}
            onChange={(e) => setOrder(e.target.value as TimelineOrder)}
            sx={{ minWidth: 140 }}
          >
            <MenuItem value="default">{t("timeline.order.default")}</MenuItem>
            <MenuItem value="startDate">{t("timeline.order.startDate")}</MenuItem>
          </TextField>
          {canEdit && markerType && (
            <Button size="small" variant="outlined" startIcon={<FlagIcon />} onClick={() => setCreatingMilestone(true)}>
              {seededName(markerType.name, markerType.nameKey)}
            </Button>
          )}
          <Button size="small" startIcon={<ListAltIcon />} component={RouterLink} to={`/projects/${project.id}`}>
            {t("timeline.planWork")}
          </Button>
        </Stack>
      </Stack>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        {t("timeline.intro")}
      </Typography>

      <TimelineChart
        key={project.id}
        rememberAs={prefKeys.timelineCollapsed(project.id)}
        groups={groups}
        loose={loose}
        looseLabel={t("timeline.loose")}
        milestones={milestones}
        emptyText={t("timeline.empty")}
        canEdit={canEdit}
        onOpen={(it) => setSelected(cards.find((c) => c.id === it.id) ?? null)}
      />

      <ResponsiveCardEditor card={selected} readOnly={!canEdit} onClose={() => setSelected(null)} />

      {creatingMilestone && markerType && (
        <TimelineItemDialog
          card={null}
          createType={markerType.type}
          projectId={project.id}
          canEdit={canEdit}
          onClose={() => setCreatingMilestone(false)}
        />
      )}
    </Box>
  );
}

// ---- Programs: Program Epics with the child projects' epics nested under them. ----

function ProgramTimeline({ project }: { project: ProjectDto }) {
  const programId = project.id;
  const { data: timeline, isLoading, isError } = useGetProgramTimelineQuery(programId);
  const [fetchCard] = useLazyGetCardQuery();
  const { t } = useTranslation();

  const canEdit = canEditProject(project);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [creating, setCreating] = useState<CardType | null>(null);
  // What a program creates from its timeline: the first container and the first marker it offers.
  const { data: types = [] } = useGetCardTypesQuery(programId);
  const programTypes = offeredTypes(types, project.type);
  const containerType = programTypes.find((ct) => ct.kind === "Container");
  const markerType = programTypes.find((ct) => ct.timelineMarker);
  const [assignFor, setAssignFor] = useState<ProgramTimelineItemDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const items = useMemo(() => timeline?.items ?? [], [timeline]);
  const rawById = useMemo(() => new Map(items.map((it) => [it.cardId, it])), [items]);

  const { groups, loose, milestones, milestoneSubLanes, candidates } = useMemo(
    () => buildProgramTimeline(items, timeline?.children ?? [], programId),
    [items, timeline?.children, programId],
  );

  // Program items open the light dialog (read-only for a child program's items); child
  // project epics open the full card editor, which turns read-only by itself when the user
  // can't edit that project. Always fetch the real card - the editors save the whole card.
  const openItem = (it: TimelineItem) => {
    fetchCard(it.id)
      .unwrap()
      .then(setSelected)
      .catch(() => setError(t("timeline.program.openFailed")));
  };

  return (
    <Box>
      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "center",
          mb: 1,
          flexWrap: "wrap",
          gap: 1
        }}>
        <Typography variant="h4">{t("timeline.program.title")}</Typography>
        <Stack direction="row" spacing={1} sx={{
          flexWrap: "wrap"
        }}>
          <Button size="small" startIcon={<SpaceDashboardIcon />} component={RouterLink} to={`/projects/${programId}/dashboard`}>
            {t("timeline.program.dashboard")}
          </Button>
          {canEdit && (
            <>
              {containerType && (
                <Button size="small" variant="outlined" startIcon={<AddIcon />} onClick={() => setCreating(containerType.type)}>
                  {seededName(containerType.name, containerType.nameKey)}
                </Button>
              )}
              {markerType && (
                <Button size="small" variant="outlined" startIcon={<FlagIcon />} onClick={() => setCreating(markerType.type)}>
                  {seededName(markerType.name, markerType.nameKey)}
                </Button>
              )}
            </>
          )}
        </Stack>
      </Stack>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        {t("timeline.program.introFor", { name: project.name })}{" "}
        <Trans
          i18nKey="timeline.program.introAssign"
          components={{ icon: <PlaylistAddCheckIcon fontSize="inherit" sx={{ verticalAlign: "text-bottom" }} /> }}
        />
      </Typography>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {isError ? (
        <Alert severity="warning">{t("timeline.program.loadFailed")}</Alert>
      ) : isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("common.loading")}</Typography>
      ) : (
        <TimelineChart
          key={project.id}
          rememberAs={prefKeys.timelineCollapsed(project.id)}
          groups={groups}
          loose={loose}
          looseLabel={t("timeline.program.loose")}
          milestones={milestones}
          milestoneSubLanes={milestoneSubLanes}
          emptyText={canEdit ? t("timeline.program.emptyCanEdit") : t("timeline.program.empty")}
          canEdit={canEdit}
          defaultCollapsed
          onOpen={openItem}
          groupAction={
            canEdit
              ? (item) => (
                  <Tooltip title={t("timeline.program.assign")}>
                    <IconButton
                      size="small"
                      onClick={() => setAssignFor(rawById.get(item.id) ?? null)}
                      aria-label={t("timeline.program.assign")}
                    >
                      <PlaylistAddCheckIcon fontSize="small" />
                    </IconButton>
                  </Tooltip>
                )
              : undefined
          }
        />
      )}

      {/* The program's own containers edit through the light dialog; a child project's
          containers and every marker use the full card editor (color, description, links,
          references, status), which turns read-only by itself when the user can't edit the
          item's project. */}
      {selected && selected.projectId === programId && !selected.timelineMarker ? (
        <TimelineItemDialog
          card={selected}
          projectId={selected.projectId}
          canEdit={canEdit && selected.projectId === programId}
          onClose={() => setSelected(null)}
        />
      ) : (
        <ResponsiveCardEditor card={selected} onClose={() => setSelected(null)} />
      )}

      {creating != null && (
        <TimelineItemDialog
          card={null}
          createType={creating}
          projectId={programId}
          canEdit={canEdit}
          onClose={() => setCreating(null)}
        />
      )}

      {assignFor && (
        <AssignEpicsDialog
          programEpic={assignFor}
          candidates={candidates}
          onClose={() => setAssignFor(null)}
        />
      )}
    </Box>
  );
}
