import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, useNavigate, useParams } from "react-router-dom";
import HubIcon from "@mui/icons-material/Hub";
import { dependenciesPath } from "../dependencies/scope";
import { DependencyGraphGate } from "../components/dependencies/DependencyShortcuts";
import {
  Alert,
  Box,
  Button,
  Chip,
  Divider,
  LinearProgress,
  Stack,
  Typography,
} from "@mui/material";
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import BarChartIcon from "@mui/icons-material/BarChart";
import CheckCircleIcon from "@mui/icons-material/CheckCircle";
import EditIcon from "@mui/icons-material/Edit";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import {
  useActivateSprintMutation,
  useAssignCardSprintMutation,
  useCompleteSprintMutation,
  useGetCardsBySprintQuery,
  useGetProjectQuery,
  useGetSprintQuery,
  useGetSprintsQuery,
} from "../store/api";
import { ProjectRole, SprintStatus, type CardDto, type SprintDto } from "../types";
import { canEditProject } from "../permissions";
import { apiErrorMessage } from "../apiError";
import { completedAmount, sprintTotal, type Measure } from "../reports";
import ResponsiveCardEditor from "../components/ResponsiveCardEditor";
import MeasureToggle from "../components/MeasureToggle";
import UserAvatar from "../components/UserAvatar";
import WorkItemBrowser from "../components/WorkItemBrowser";
import { useCardFlagMenu } from "../components/useCardFlagMenu";
import CompleteSprintDialog from "../components/CompleteSprintDialog";
import EditSprintDialog from "../components/EditSprintDialog";
import SprintStatusChip from "../components/SprintStatusChip";
import { daysLeftLabel } from "../sprintBrowse";
import { sprintTargets } from "../moveTargets";
import SlotHost from "../components/SlotHost";
import { CoreSlots, type SprintSlotContext } from "../plugin-sdk/coreSlots";
import { formatDate } from "../format";
import { parseDay } from "../components/timeline/dates";

const fmtDate = (d?: string | null) => (d ? formatDate(parseDay(d)) : null);

/**
 * One sprint, at its own URL: its progress, its lifecycle actions, and its contents as a
 * filterable list. The route is the point: every card inside a sprint has a ref, and the sprint
 * needs an address too, to be linked to.
 */
export default function SprintDetailPage() {
  const { projectId: projectIdParam, sprintId: sprintIdParam } = useParams();
  const projectId = Number(projectIdParam);
  const sprintId = Number(sprintIdParam);
  const navigate = useNavigate();
  const { t } = useTranslation();

  const { data: project } = useGetProjectQuery(projectId);
  const { data: sprint, isLoading, isError } = useGetSprintQuery(sprintId);
  const { data: cards = [] } = useGetCardsBySprintQuery(sprintId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId);
  const [assignCardSprint] = useAssignCardSprintMutation();

  const [activateSprint] = useActivateSprintMutation();
  const [completeSprint, { isLoading: completingBusy }] = useCompleteSprintMutation();

  const [measure, setMeasure] = useState<Measure>("points");
  const [completing, setCompleting] = useState<SprintDto | null>(null);
  const [editing, setEditing] = useState<{ sprint: SprintDto; forActivation: boolean } | null>(null);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const isAdmin = project?.myRole === ProjectRole.Admin;
  const canAct = canEditProject(project);
  const fail = (e: unknown) => setError(apiErrorMessage(e));

  const { openMenu, menu } = useCardFlagMenu({
    canEdit: canAct,
    onOpen: setSelected,
    onError: fail,
    // "Move to..." on a phone: the backlog or another open sprint, as the editor's Sprint field
    // moves it. A completed sprint's work stays where it was done, and a container goes into a
    // sprint only by planning its work, which is the planning page's.
    move:
      sprint && sprint.status !== SprintStatus.Completed
        ? {
            targets: (card) =>
              card.canContainChildren
                ? []
                : [
                    {
                      title: "",
                      targets: sprintTargets(
                        card,
                        sprints.filter((s) => s.status !== SprintStatus.Completed),
                        t("planning.panels.backlog"),
                      ),
                    },
                  ],
            onMove: (card, destination) => {
              if (destination.kind === "sprint") {
                assignCardSprint({ id: card.id, sprintId: destination.sprintId }).unwrap().catch(fail);
              }
            },
          }
        : undefined,
  });

  const backToBrowse = `/projects/${projectId}/sprints`;

  if (isLoading) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );
  if (isError || !sprint) {
    return (
      <Box>
        <Button startIcon={<ArrowBackIcon />} component={RouterLink} to={backToBrowse} sx={{ mb: 2 }}>
          {t("sprints.title")}
        </Button>
        <Alert severity="error">{t("sprints.detail.notFound")}</Alert>
      </Box>
    );
  }

  // Computed from the real cards rather than the list enrichment: the detail has them anyway, and
  // exact beats approximately-right when someone is looking at the number closely.
  const total = sprintTotal(sprint, cards, measure);
  const done = completedAmount(cards, measure);
  const pct = total > 0 ? (done / total) * 100 : 0;

  const byState = new Map<string, number>();
  for (const c of cards) byState.set(c.state, (byState.get(c.state) ?? 0) + 1);
  const assignees = [
    ...new Map(cards.filter((c) => c.assignedUserName != null).map((c) => [c.assignedUserName as string, c])).values(),
  ];

  const isDone = sprint.status === SprintStatus.Completed;
  const daysLeft = sprint.isActive ? daysLeftLabel(sprint.endDate) : null;
  const dates =
    sprint.startDate || sprint.endDate
      ? t("sprints.dates", { start: fmtDate(sprint.startDate) ?? "-", end: fmtDate(sprint.endDate) ?? "-" })
      : t("sprints.noDates");

  // Activation requires dates; when missing, open the editor (prefilled) instead of failing.
  const requestActivate = () => {
    if (!sprint.startDate || !sprint.endDate) {
      setEditing({ sprint, forActivation: true });
      return;
    }
    activateSprint(sprint.id).unwrap().catch(fail);
  };

  const confirmComplete = () => {
    if (!completing) return;
    completeSprint(completing.id)
      .unwrap()
      // A completed sprint drops out of the browse hub's default filter, so returning there beats
      // leaving someone on a page that has quietly become history. Direct links still work.
      .then(() => navigate(backToBrowse))
      .catch((e) => {
        setCompleting(null);
        fail(e);
      });
  };

  return (
    <Box sx={{ maxWidth: 1100 }}>
      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "center",
          flexWrap: "wrap",
          gap: 1,
          mb: 1
        }}>
        <Button startIcon={<ArrowBackIcon />} component={RouterLink} to={backToBrowse}>
          {t("sprints.title")}
        </Button>
        <MeasureToggle value={measure} onChange={setMeasure} />
      </Stack>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "flex-start",
          flexWrap: "wrap",
          gap: 1
        }}>
        <Box sx={{ minWidth: 0 }}>
          <Stack
            direction="row"
            spacing={1}
            sx={{
              alignItems: "center",
              flexWrap: "wrap"
            }}>
            <Typography variant="h4" sx={{ overflowWrap: "anywhere" }}>
              {sprint.name}
            </Typography>
            <SprintStatusChip sprint={sprint} />
            {daysLeft && (
              <Typography variant="caption" sx={{
                color: "text.secondary"
              }}>
                {daysLeft}
              </Typography>
            )}
          </Stack>
          <Typography
            variant="caption"
            sx={{
              color: "text.secondary",
              display: "block",
              mt: 0.5
            }}>
            {dates} · {t("sprints.items", { count: cards.length })}
          </Typography>
        </Box>
        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            flexWrap: "wrap"
          }}>
          {isAdmin && !isDone && (
            <Button size="small" startIcon={<EditIcon />} onClick={() => setEditing({ sprint, forActivation: false })}>
              {t("sprints.detail.edit")}
            </Button>
          )}
          {canAct && !sprint.isActive && !isDone && (
            <Button size="small" variant="outlined" startIcon={<PlayArrowIcon />} onClick={requestActivate}>
              {t("sprints.detail.activate")}
            </Button>
          )}
          {canAct && sprint.isActive && (
            <Button
              size="small"
              variant="outlined"
              color="success"
              startIcon={<CheckCircleIcon />}
              onClick={() => setCompleting(sprint)}
            >
              {t("sprints.detail.complete")}
            </Button>
          )}
          <DependencyGraphGate projectId={projectId}>
            <Button
              size="small"
              startIcon={<HubIcon />}
              component={RouterLink}
              to={dependenciesPath(projectId, { kind: "sprint", id: sprint.id })}
            >
              {t("dependencies.openPage")}
            </Button>
          </DependencyGraphGate>
          {isDone && (
            <Button
              size="small"
              startIcon={<BarChartIcon />}
              component={RouterLink}
              to={`/projects/${projectId}/reports`}
            >
              {t("sprints.detail.report")}
            </Button>
          )}
        </Stack>
      </Stack>

      {sprint.goal && (
        <Typography
          variant="body2"
          sx={{
            color: "text.secondary",
            mt: 1,
            overflowWrap: "anywhere",
            whiteSpace: "pre-wrap"
          }}>
          {sprint.goal}
        </Typography>
      )}

      <Stack
        direction="row"
        spacing={1}
        sx={{
          alignItems: "center",
          mt: 2
        }}>
        <LinearProgress variant="determinate" value={pct} sx={{ flexGrow: 1, height: 8, borderRadius: 4 }} />
        <Typography
          variant="caption"
          sx={{
            color: "text.secondary",
            whiteSpace: "nowrap"
          }}>
          {t("sprints.detail.percent", { value: Math.round(pct) })}
        </Typography>
      </Stack>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mt: 0.75
        }}>
        {t(measure === "tasks" ? "sprints.detail.doneOfTasks" : "sprints.detail.doneOfPoints", { done, total })}
      </Typography>

      {(byState.size > 0 || assignees.length > 0) && (
        <Stack
          direction="row"
          spacing={0.75}
          useFlexGap
          sx={{
            alignItems: "center",
            flexWrap: "wrap",
            mt: 1.5
          }}>
          {[...byState].map(([state, count]) => (
            <Chip key={state} size="small" variant="outlined" label={t("sprints.detail.stateCount", { count, state })} />
          ))}
          <Box sx={{ flexGrow: 1 }} />
          {assignees.map((c) => (
            <UserAvatar key={c.assignedUserName} name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={26} />
          ))}
        </Stack>
      )}

      <Divider sx={{ my: 2 }} />

      <Typography
        variant="subtitle2"
        sx={{
          color: "text.secondary",
          mb: 1
        }}>
        {t("sprints.detail.contents", { count: cards.length })}
      </Typography>
      <WorkItemBrowser
        cards={cards}
        groupOptions={[
          { value: "none", label: t("cards.browser.groupBy.none") },
          { value: "state", label: t("cards.browser.groupBy.state") },
          { value: "assignee", label: t("cards.browser.groupBy.assignee") },
          { value: "epic", label: t("cards.browser.groupBy.epic") },
        ]}
        emptyMessage={t("sprints.detail.empty")}
        onOpenCard={setSelected}
        onCardContextMenu={canAct ? openMenu : undefined}
      />

      {menu}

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

      {editing && (
        <EditSprintDialog
          sprint={editing.sprint}
          activationNote={editing.forActivation}
          onClose={() => setEditing(null)}
        />
      )}

      <SlotHost<SprintSlotContext>
        slot={CoreSlots.SprintPanel}
        context={{ projectId, sprintId, canEdit: canAct }}
      />

      <ResponsiveCardEditor card={selected} onClose={() => setSelected(null)} readOnly={!canAct} />
    </Box>
  );
}
