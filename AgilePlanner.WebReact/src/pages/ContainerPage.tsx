import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, Navigate, useNavigate, useParams } from "react-router-dom";
import { Alert, Box, Breadcrumbs, Button, Chip, Divider, LinearProgress, Link, Stack, Typography } from "@mui/material";
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import OpenInNewIcon from "@mui/icons-material/OpenInNew";
import HubIcon from "@mui/icons-material/Hub";
import { dependenciesPath } from "../dependencies/scope";
import { DependencyGraphGate } from "../components/dependencies/DependencyShortcuts";
import {
  useAssignCardParentMutation,
  useGetCardLevelsQuery,
  useGetCardTypesQuery,
  useGetEpicItemsQuery,
  useGetProjectEpicsQuery,
  useGetProjectQuery,
  useGetSprintsQuery,
} from "../store/api";
import type { CardDto } from "../types";
import { canEditProject } from "../permissions";
import { cardRef, levelPlural, seededName } from "../labels";
import { inContainerOn } from "../projectLevels";
import { cardColor, readableText } from "../cardColors";
import { apiErrorMessage } from "../apiError";
import { completedAmount, type Measure } from "../reports";
import ResponsiveCardEditor from "../components/ResponsiveCardEditor";
import MeasureToggle from "../components/MeasureToggle";
import UserAvatar from "../components/UserAvatar";
import CardTypeChip from "../components/CardTypeChip";
import WorkItemBrowser from "../components/WorkItemBrowser";
import { useCardFlagMenu } from "../components/useCardFlagMenu";
import { childContainers, epicAmounts, isEpicOverdue } from "../epicBrowse";
import { parentTargets } from "../moveTargets";
import { epicDates } from "../epicDates";

/**
 * One container at its own URL: an epic, a feature, or a container of the project's own. Or, at
 * `/levels/{levelId}/none`, what sits in no container on that level (Specs/PlanningLayouts.md,
 * "The container page").
 *
 * Deliberately NOT an editor: a container is a card, and cards already have one. This page is for
 * reviewing what is inside it; "Open card" hands off to the editor that already exists rather
 * than creating a second place to change a title.
 */
export default function ContainerPage() {
  const { projectId: projectIdParam, cardId: cardIdParam, levelId: levelIdParam } = useParams();
  const projectId = Number(projectIdParam);
  const isUnassigned = cardIdParam == null;
  const epicId = isUnassigned ? undefined : Number(cardIdParam);
  const noneLevelId = isUnassigned ? Number(levelIdParam) : undefined;

  const { data: project } = useGetProjectQuery(projectId);
  const { data: epicsResult, isLoading: epicsLoading } = useGetProjectEpicsQuery(projectId);
  const { data: hierarchyLevels = [] } = useGetCardLevelsQuery();
  const { data: cards = [], isLoading: cardsLoading } = useGetEpicItemsQuery({ projectId, epicId, levelId: noneLevelId });
  const { data: sprints = [] } = useGetSprintsQuery(projectId);
  const { data: cardTypes = [] } = useGetCardTypesQuery(projectId);
  const [assignCardParent] = useAssignCardParentMutation();
  const { t } = useTranslation();
  const navigate = useNavigate();

  const [measure, setMeasure] = useState<Measure>("points");
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [error, setError] = useState<string | null>(null);

  const canEdit = canEditProject(project);
  const { openMenu, menu } = useCardFlagMenu({
    canEdit,
    onOpen: setSelected,
    onError: (e) => setError(apiErrorMessage(e)),
    // "Move to..." on a phone: any container of the project the card may go in, or out of the one
    // holding it, the move ContainersPage's "Move to" makes.
    move: {
      targets: (card) => {
        const levelAt = (rank: number) => hierarchyLevels.find((l) => l.rank === rank);
        return parentTargets(
          card,
          epicsResult?.epics ?? [],
          (c) => cardTypes.find((ct) => ct.type === c.type),
          (rank) => {
            const l = levelAt(rank);
            return l ? levelPlural(l) : "";
          },
          (rank) => {
            const l = levelAt(rank);
            return t("epics.parent.none", { level: l ? seededName(l.name, l.nameKey) : "" });
          },
        );
      },
      onMove: (card, destination) => {
        if (destination.kind === "parent") {
          assignCardParent({ id: card.id, parentId: destination.parentId })
            .unwrap()
            .catch((e) => setError(apiErrorMessage(e)));
        }
      },
    },
  });

  const sprintName = useMemo(() => {
    const byId = new Map(sprints.map((s) => [s.id, s.name]));
    return (id: number) => byId.get(id) ?? t("cards.browser.groups.sprintFallback", { id });
  }, [sprints, t]);

  const all = epicsResult?.epics ?? [];
  const epic = all.find((e) => e.id === epicId);
  // The level this page is about: the container's, or the one the "none" page is for.
  const level = isUnassigned
    ? hierarchyLevels.find((l) => l.id === noneLevelId)
    : hierarchyLevels.find((l) => l.rank === epic?.levelRank);
  const names = { level: level ? seededName(level.name, level.nameKey) : "", levels: level ? levelPlural(level) : "" };
  const nameOfRank = (rank?: number | null) => {
    const l = hierarchyLevels.find((x) => x.rank === rank);
    return l ? seededName(l.name, l.nameKey) : "";
  };
  const backToBrowse = level ? `/projects/${projectId}/containers?level=${level.id}` : `/projects/${projectId}`;
  const backLabel = level ? names.levels : t("epics.detail.toPlanning");

  if (epicsLoading || cardsLoading) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );

  // Someone edited the URL, or the card's type changed so it is no longer a container. Rendering an
  // epic page around a task would be a lie; hand off to the card view instead.
  if (!isUnassigned && !epic) {
    return epicId && Number.isFinite(epicId) ? (
      <Navigate to={`/cards/${epicId}`} replace />
    ) : (
      <Box>
        <Button startIcon={<ArrowBackIcon />} component={RouterLink} to={backToBrowse} sx={{ mb: 2 }}>
          {backLabel}
        </Button>
        <Alert severity="error">{t("epics.detail.notFound")}</Alert>
      </Box>
    );
  }

  // A container's progress is the work under it at any depth, as the server counts it; the list
  // below is only what sits straight in it. The no-container bucket has nothing nested to count.
  const { done, total } = epic
    ? epicAmounts(epic, measure)
    : {
        done: completedAmount(cards, measure),
        total: measure === "tasks" ? cards.length : cards.reduce((s, c) => s + (c.storyPoints ?? 0), 0),
      };
  const pct = total > 0 ? (done / total) * 100 : 0;
  // What sits in it: its child containers; on the "none" page, the containers below the level
  // that sit in none on it.
  const inside = epic
    ? childContainers(all, epic.id)
    : level
      ? all.filter((e) => (e.levelRank ?? 0) < level.rank && !inContainerOn(e, level.rank, all))
      : [];
  // What holds it, top first, as far as this project's containers go.
  const holders: CardDto[] = [];
  const seen = new Set<number>();
  for (let id = epic?.parentId; id != null && !seen.has(id); ) {
    seen.add(id);
    const parent = all.find((e) => e.id === id);
    if (!parent) break;
    holders.unshift(parent);
    id = parent.parentId;
  }

  const byState = new Map<string, number>();
  for (const c of cards) byState.set(c.state, (byState.get(c.state) ?? 0) + 1);
  const assignees = [
    ...new Map(cards.filter((c) => c.assignedUserName != null).map((c) => [c.assignedUserName as string, c])).values(),
  ];

  const late = epic ? isEpicOverdue(epic) : false;
  const dates = epic ? epicDates(epic) : null;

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
          {backLabel}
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
          gap: 1,
          flexWrap: "wrap"
        }}>
        <Box sx={{ minWidth: 0 }}>
          <Stack
            direction="row"
            spacing={1}
            sx={{
              alignItems: "center",
              flexWrap: "wrap",
              minWidth: 0
            }}>
            {epic ? (
              <>
                <Chip
                  size="small"
                  label={cardRef(epic)}
                  sx={{ bgcolor: cardColor(epic), color: readableText(cardColor(epic)) }}
                />
                <Typography variant="h4" sx={{ overflowWrap: "anywhere" }}>
                  {epic.title}
                </Typography>
                <Chip size="small" variant="outlined" label={epic.state} />
              </>
            ) : (
              <Typography variant="h4">{t("epics.noEpic.title", names)}</Typography>
            )}
          </Stack>
          <Typography
            variant="caption"
            color={late ? "error.main" : "text.secondary"}
            sx={{
              display: "block",
              mt: 0.5
            }}>
            {isUnassigned
              ? t("epics.noEpic.description", names)
              : [dates, late ? t("epics.overdue") : null, t("epics.items", { count: cards.length })]
                  .filter(Boolean)
                  .join(" · ")}
          </Typography>
        </Box>
        {epic && (
          <Stack direction="row" spacing={1} sx={{ flexShrink: 0 }}>
            <DependencyGraphGate projectId={projectId}>
              <Button
                size="small"
                startIcon={<HubIcon fontSize="small" />}
                component={RouterLink}
                to={dependenciesPath(projectId, { kind: "container", id: epic.id })}
              >
                {t("dependencies.openPage")}
              </Button>
            </DependencyGraphGate>
            <Button size="small" startIcon={<OpenInNewIcon fontSize="small" />} onClick={() => setSelected(epic)}>
              {t("epics.detail.openCard")}
            </Button>
          </Stack>
        )}
      </Stack>

      {epic && holders.length > 0 && (
        <Breadcrumbs aria-label={t("epics.detail.path")} sx={{ mt: 0.5 }}>
          {holders.map((holder) => (
            <Link
              key={holder.id}
              component={RouterLink}
              to={`/projects/${projectId}/containers/${holder.id}`}
              underline="hover"
              variant="body2"
            >
              {nameOfRank(holder.levelRank)}: {cardRef(holder)} · {holder.title}
            </Link>
          ))}
          <Typography variant="body2" sx={{ color: "text.primary" }}>
            {names.level}: {cardRef(epic)}
          </Typography>
        </Breadcrumbs>
      )}

      {epic?.description && (
        <Typography
          variant="body2"
          sx={{
            color: "text.secondary",
            mt: 1,
            overflowWrap: "anywhere",
            whiteSpace: "pre-wrap"
          }}>
          {epic.description}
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
          {t("epics.detail.percent", { value: Math.round(pct) })}
        </Typography>
      </Stack>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mt: 0.75
        }}>
        {t(measure === "tasks" ? "epics.detail.doneOfTasks" : "epics.detail.doneOfPoints", { done, total })}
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
            <Chip key={state} size="small" variant="outlined" label={t("epics.detail.stateCount", { count, state })} />
          ))}
          <Box sx={{ flexGrow: 1 }} />
          {assignees.map((c) => (
            <UserAvatar key={c.assignedUserName} name={c.assignedUserName} imageUrl={c.assignedUserImageUrl} size={26} />
          ))}
        </Stack>
      )}

      <Divider sx={{ my: 2 }} />

      {inside.length > 0 && (
        <Box sx={{ mb: 2 }}>
          <Typography variant="subtitle2" sx={{ color: "text.secondary", mb: 1 }}>
            {isUnassigned
              ? t("epics.detail.outsideContainers", { count: inside.length, level: names.level })
              : t("epics.detail.containers", { count: inside.length })}
          </Typography>
          <Stack spacing={0.75}>
            {inside.map((child) => {
              const amounts = epicAmounts(child, measure);
              const share = amounts.total > 0 ? (amounts.done / amounts.total) * 100 : 0;
              return (
                <Stack
                  key={child.id}
                  direction="row"
                  spacing={1}
                  role="link"
                  tabIndex={0}
                  onClick={() => navigate(`/projects/${projectId}/containers/${child.id}`)}
                  onKeyDown={(e) => {
                    if (e.key === "Enter") navigate(`/projects/${projectId}/containers/${child.id}`);
                  }}
                  sx={{ alignItems: "center", cursor: "pointer", "&:hover": { bgcolor: "action.hover" }, px: 1, py: 0.5, borderRadius: 1 }}
                >
                  <CardTypeChip card={child} />
                  <Typography variant="caption" sx={{ color: "text.secondary", whiteSpace: "nowrap" }}>
                    {cardRef(child)}
                  </Typography>
                  <Typography variant="body2" sx={{ flexGrow: 1, overflowWrap: "anywhere" }}>
                    {child.title}
                  </Typography>
                  <LinearProgress variant="determinate" value={share} sx={{ width: 120, height: 6, borderRadius: 3 }} />
                  <Typography variant="caption" sx={{ color: "text.secondary", whiteSpace: "nowrap", minWidth: 64, textAlign: "right" }}>
                    {t(measure === "tasks" ? "epics.detail.doneOfTasks" : "epics.detail.doneOfPoints", amounts)}
                  </Typography>
                </Stack>
              );
            })}
          </Stack>
        </Box>
      )}

      <Typography
        variant="subtitle2"
        sx={{
          color: "text.secondary",
          mb: 1
        }}>
        {t(isUnassigned ? "epics.detail.unassignedWork" : "epics.detail.work", { count: cards.length, level: names.level })}
      </Typography>
      <WorkItemBrowser
        cards={cards}
        defaultGroup="sprint"
        groupOptions={[
          { value: "none", label: t("cards.browser.groupBy.none") },
          { value: "sprint", label: t("cards.browser.groupBy.sprint") },
          { value: "state", label: t("cards.browser.groupBy.state") },
          { value: "assignee", label: t("cards.browser.groupBy.assignee") },
        ]}
        sprintName={sprintName}
        emptyMessage={isUnassigned ? t("epics.detail.emptyUnassigned", names) : t("epics.detail.empty", names)}
        onOpenCard={setSelected}
        onCardContextMenu={canEdit ? openMenu : undefined}
      />

      {menu}

      <ResponsiveCardEditor card={selected} readOnly={!canEdit} onClose={() => setSelected(null)} />
    </Box>
  );
}
