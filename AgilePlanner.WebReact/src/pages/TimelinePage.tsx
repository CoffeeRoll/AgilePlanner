import { useEffect, useMemo, useState } from "react";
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
  useGetProgramTimelineQuery,
  useGetProjectCardsQuery,
  useGetProjectQuery,
  useLazyGetCardQuery,
} from "../store/api";
import { CardType, ProjectRole, ProjectType, type CardDto, type ProjectDto, type ProgramTimelineItemDto } from "../types";
import { cardRef } from "../labels";
import { projectFeatures } from "../features";
import { canEditProject } from "../permissions";
import { prefKeys } from "../prefs";
import CardEditorDialog from "../components/CardEditorDialog";
import TimelineItemDialog from "../components/TimelineItemDialog";
import AssignEpicsDialog from "../components/AssignEpicsDialog";
import TimelineChart, { type TimelineGroup, type TimelineItem } from "../components/timeline/TimelineChart";
import { buildProgramTimeline, byStartDate } from "../components/timeline/model";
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

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>Loading...</Typography>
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
  const canEdit = canEditProject(project);
  const features = projectFeatures(project);

  const [selected, setSelected] = useState<CardDto | null>(null);
  const [creatingMilestone, setCreatingMilestone] = useState(false);

  // Row order: the project's own card order, or by planned start like a program timeline.
  // Display-only and remembered per project - nothing is written back to the server.
  const [order, setOrderState] = useState<TimelineOrder>("default");
  useEffect(() => {
    const stored = readPref(prefKeys.timelineOrder(project.id));
    setOrderState(stored === "startDate" ? "startDate" : "default");
  }, [project.id]);
  const setOrder = (v: TimelineOrder) => {
    setOrderState(v);
    writePref(prefKeys.timelineOrder(project.id), v);
  };

  const toItem = (c: CardDto, progress?: { done: number; total: number }): TimelineItem => ({
    id: c.id,
    refLabel: cardRef(c),
    title: c.title,
    type: c.type,
    color: c.color,
    startDate: c.startDate,
    dueDate: c.dueDate,
    progress,
    closed: c.state === "Closed",
  });

  const { groups, loose, milestones } = useMemo(() => {
    const epics = cards.filter((c) => c.type === CardType.Epic);
    const tasks = cards.filter((c) => c.type !== CardType.Epic && c.type !== CardType.Milestone);
    // Sorting the built items (not the cards) keeps the comparator identical to the program
    // timeline's, which orders TimelineItems the same way.
    const byOrder = (items: TimelineItem[]) =>
      order === "startDate" ? [...items].sort(byStartDate) : items;

    const built: TimelineGroup[] = epics.map((epic) => {
      const children = tasks.filter((t) => t.epicId === epic.id);
      const done = children.filter((t) => t.completedAt != null).length;
      return {
        item: toItem(epic, { done, total: children.length }),
        children: byOrder(children.map((t) => toItem(t))),
      };
    });
    // Groups order by their epic's own start date; their tasks are already sorted above.
    const groups = order === "startDate" ? [...built].sort((a, b) => byStartDate(a.item, b.item)) : built;

    return {
      groups,
      loose: byOrder(tasks.filter((t) => t.epicId == null).map((t) => toItem(t))),
      milestones: cards.filter((c) => c.type === CardType.Milestone).map((c) => toItem(c)),
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cards, order]);

  if (!features.gantt) {
    return (
      <Alert severity="info">
        The timeline is disabled for this project.
        {project.myRole === ProjectRole.Admin ? (
          <>
            {" "}
            Enable it under{" "}
            <Link component={RouterLink} to={`/projects/${project.id}/settings`}>
              Settings -&gt; Features
            </Link>
            .
          </>
        ) : (
          " A project admin can enable it in the project settings."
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
        <Typography variant="h4">Timeline</Typography>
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
            label="Order"
            value={order}
            onChange={(e) => setOrder(e.target.value as TimelineOrder)}
            sx={{ minWidth: 140 }}
          >
            <MenuItem value="default">Default</MenuItem>
            <MenuItem value="startDate">Start date</MenuItem>
          </TextField>
          {canEdit && (
            <Button size="small" variant="outlined" startIcon={<FlagIcon />} onClick={() => setCreatingMilestone(true)}>
              Milestone
            </Button>
          )}
          <Button size="small" startIcon={<ListAltIcon />} component={RouterLink} to={`/projects/${project.id}`}>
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
        Gantt-style planning: drag a bar to move it, drag its edges to change the start or due date,
        click it to open the item. Milestones live on the pinned lane below the dates.
      </Typography>

      <TimelineChart
        groups={groups}
        loose={loose}
        looseLabel="Not in an epic"
        milestones={milestones}
        emptyText="Nothing to plan yet - create epics and tasks first."
        canEdit={canEdit}
        onOpen={(it) => setSelected(cards.find((c) => c.id === it.id) ?? null)}
      />

      <CardEditorDialog card={selected} readOnly={!canEdit} onClose={() => setSelected(null)} />

      {creatingMilestone && (
        <TimelineItemDialog
          card={null}
          createType={CardType.Milestone}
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

  const canEdit = canEditProject(project);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [creating, setCreating] = useState<CardType | null>(null);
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
      .catch(() => setError("Couldn't open that item."));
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
        <Typography variant="h4">Program timeline</Typography>
        <Stack direction="row" spacing={1} sx={{
          flexWrap: "wrap"
        }}>
          <Button size="small" startIcon={<SpaceDashboardIcon />} component={RouterLink} to={`/projects/${programId}/dashboard`}>
            Dashboard
          </Button>
          {canEdit && (
            <>
              <Button size="small" variant="outlined" startIcon={<AddIcon />} onClick={() => setCreating(CardType.ProgramEpic)}>
                Program Epic
              </Button>
              <Button size="small" variant="outlined" startIcon={<FlagIcon />} onClick={() => setCreating(CardType.Milestone)}>
                Milestone
              </Button>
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
        The master timeline for {project.name}. Program Epics show progress by tasks completed
        across their child epics; use a Program Epic's{" "}
        <PlaylistAddCheckIcon fontSize="inherit" sx={{ verticalAlign: "text-bottom" }} /> button to
        assign child-project epics in bulk.
      </Typography>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {isError ? (
        <Alert severity="warning">This program's timeline couldn't be loaded.</Alert>
      ) : isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>Loading...</Typography>
      ) : (
        <TimelineChart
          groups={groups}
          loose={loose}
          looseLabel="Not in a Program Epic"
          milestones={milestones}
          milestoneSubLanes={milestoneSubLanes}
          emptyText={`No Program Epics or Milestones yet.${canEdit ? " Create one above to start planning." : ""}`}
          canEdit={canEdit}
          defaultCollapsed
          onOpen={openItem}
          groupAction={
            canEdit
              ? (item) => (
                  <Tooltip title="Assign child epics">
                    <IconButton
                      size="small"
                      onClick={() => setAssignFor(rawById.get(item.id) ?? null)}
                      aria-label="Assign child epics"
                    >
                      <PlaylistAddCheckIcon fontSize="small" />
                    </IconButton>
                  </Tooltip>
                )
              : undefined
          }
        />
      )}

      {/* Program Epics edit through the light dialog; epics AND milestones use the full card
          editor (color, description, links, references, status), which turns read-only by
          itself when the user can't edit the item's project. */}
      {selected && selected.type === CardType.ProgramEpic ? (
        <TimelineItemDialog
          card={selected}
          projectId={selected.projectId}
          canEdit={canEdit && selected.projectId === programId}
          onClose={() => setSelected(null)}
        />
      ) : (
        <CardEditorDialog card={selected?.type !== CardType.ProgramEpic ? selected : null} onClose={() => setSelected(null)} />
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
