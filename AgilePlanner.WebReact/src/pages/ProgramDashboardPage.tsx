import { useMemo } from "react";
import { useTranslation } from "react-i18next";
import { Link as RouterLink, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  LinearProgress,
  Paper,
  Stack,
  Typography,
} from "@mui/material";
import ViewTimelineIcon from "@mui/icons-material/ViewTimeline";
import FlagIcon from "@mui/icons-material/Flag";
import { useGetProgramTimelineQuery, useGetProjectQuery } from "../store/api";
import { ProjectType, type ProgramTimelineItemDto } from "../types";
import { fmtCalendarDay } from "../components/timeline/dates";
import { cardColor, readableText } from "../cardColors";
import { useIsPhone } from "../hooks/useIsPhone";
import { programHome } from "../phonePages";

/**
 * The program dashboard: a comprehensive rollup of child progress. Each Program Epic's bar
 * reflects tasks completed across its child epics (story points are not considered at the
 * program level). Milestones are listed with their target date.
 */
export default function ProgramDashboardPage() {
  const programId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(programId);
  const { data: timeline, isLoading, isError } = useGetProgramTimelineQuery(programId);
  const { t } = useTranslation();
  // A phone does not get the timeline (Specs/MobileLayout.md D12): no button to it, and a child
  // program opens at its dashboard.
  const isPhone = useIsPhone();

  const items = useMemo(() => timeline?.items ?? [], [timeline]);
  // This program's OWN Program Epics and Milestones (the timeline also carries the direct
  // children's epics and milestones); the rollups already aggregate the whole subtree.
  // The program's own bars (its containers) and its own markers.
  const programEpics = items.filter((i) => !i.timelineMarker && i.projectId === programId);
  const milestones = items.filter((i) => i.timelineMarker && i.projectId === programId);
  const children = timeline?.children ?? [];

  const totals = useMemo(() => {
    const done = programEpics.reduce((s, e) => s + e.doneTasks, 0);
    const total = programEpics.reduce((s, e) => s + e.totalTasks, 0);
    return { done, total, pct: total > 0 ? Math.round((done / total) * 100) : 0 };
  }, [programEpics]);

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );
  if (project.type !== ProjectType.Program) return <Alert severity="info">{t("programs.dashboard.onlyPrograms")}</Alert>;

  return (
    <Box sx={{ maxWidth: 1000 }}>
      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "center",
          mb: 1,
          flexWrap: "wrap",
          gap: 1
        }}>
        <Typography variant="h4">{t("programs.dashboard.title", { name: project.name })}</Typography>
        {!isPhone && (
          <Button size="small" variant="outlined" startIcon={<ViewTimelineIcon />} component={RouterLink} to={`/projects/${programId}/timeline`}>
            {t("programs.links.timeline")}
          </Button>
        )}
      </Stack>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        {t("programs.dashboard.intro")} {t("programs.dashboard.children", { count: children.length })}
      </Typography>

      {isError ? (
        <Alert severity="warning">{t("programs.dashboard.noAccess")}</Alert>
      ) : isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("common.loading")}</Typography>
      ) : (
        <Stack spacing={2}>
          {/* Overall */}
          <Paper variant="outlined" sx={{ p: 2.5 }}>
            <Typography variant="subtitle2" gutterBottom sx={{
              color: "text.secondary"
            }}>
              {t("programs.dashboard.overall")}
            </Typography>
            <Stack direction="row" spacing={1} sx={{
              alignItems: "center"
            }}>
              <LinearProgress variant="determinate" value={totals.pct} sx={{ flexGrow: 1, height: 10, borderRadius: 5 }} />
              <Typography variant="body2" sx={{ whiteSpace: "nowrap" }}>
                {t("programs.dashboard.overallTasks", { done: totals.done, total: totals.total, pct: totals.pct })}
              </Typography>
            </Stack>
            {children.length > 0 && (
              <Stack
                direction="row"
                spacing={0.75}
                useFlexGap
                sx={{
                  flexWrap: "wrap",
                  mt: 1.5
                }}>
                {children.map((c) => (
                  <Chip
                    key={c.projectId}
                    size="small"
                    variant="outlined"
                    label={`${c.key} · ${c.name}`}
                    icon={c.isProgram ? <ViewTimelineIcon /> : undefined}
                    component={RouterLink}
                    clickable
                    to={c.isProgram ? programHome(c.projectId, isPhone) : `/projects/${c.projectId}`}
                  />
                ))}
              </Stack>
            )}
          </Paper>

          {/* Program epics */}
          <Paper variant="outlined" sx={{ p: 2.5 }}>
            <Typography variant="subtitle2" gutterBottom sx={{
              color: "text.secondary"
            }}>
              {t("programs.dashboard.epics", { count: programEpics.length })}
            </Typography>
            {programEpics.length === 0 ? (
              <Typography variant="body2" sx={{
                color: "text.secondary"
              }}>
                {t("programs.dashboard.noEpics")}
              </Typography>
            ) : (
              <Stack spacing={1.5}>
                {programEpics.map((e) => (
                  <EpicRow key={e.cardId} item={e} />
                ))}
              </Stack>
            )}
          </Paper>

          {/* Milestones */}
          {milestones.length > 0 && (
            <Paper variant="outlined" sx={{ p: 2.5 }}>
              <Typography variant="subtitle2" gutterBottom sx={{
                color: "text.secondary"
              }}>
                {t("programs.dashboard.milestones")}
              </Typography>
              <Stack spacing={1}>
                {milestones
                  .slice()
                  .sort((a, b) => (a.dueDate ?? "9999").localeCompare(b.dueDate ?? "9999"))
                  .map((m) => (
                    <Stack key={m.cardId} direction="row" spacing={1} sx={{
                      alignItems: "center"
                    }}>
                      <FlagIcon fontSize="small" sx={{ color: cardColor(m) }} />
                      <Typography variant="body2" sx={{ flexGrow: 1 }}>
                        {m.title}
                      </Typography>
                      <Typography variant="caption" sx={{
                        color: "text.secondary"
                      }}>
                        {fmtCalendarDay(m.dueDate)}
                      </Typography>
                    </Stack>
                  ))}
              </Stack>
            </Paper>
          )}
        </Stack>
      )}
    </Box>
  );
}

function EpicRow({ item }: { item: ProgramTimelineItemDto }) {
  const { t } = useTranslation();
  const pct = item.totalTasks > 0 ? Math.round((item.doneTasks / item.totalTasks) * 100) : 0;
  return (
    <Box>
      <Stack
        direction="row"
        spacing={1}
        sx={{
          alignItems: "center",
          mb: 0.5
        }}>
        <Chip
          size="small"
          label={`${item.projectKey}-${item.number}`}
          sx={{ bgcolor: cardColor(item), color: readableText(cardColor(item)) }}
        />
        <Typography
          variant="body2"
          noWrap
          sx={{
            fontWeight: 600,
            flexGrow: 1,
            minWidth: 0
          }}>
          {item.title}
        </Typography>
        <Typography
          variant="caption"
          sx={{
            color: "text.secondary",
            whiteSpace: "nowrap"
          }}>
          {t("programs.dashboard.dates", { start: fmtCalendarDay(item.startDate), end: fmtCalendarDay(item.dueDate) })}
        </Typography>
      </Stack>
      <Stack direction="row" spacing={1} sx={{
        alignItems: "center"
      }}>
        <LinearProgress variant="determinate" value={pct} sx={{ flexGrow: 1, height: 8, borderRadius: 4 }} />
        <Typography
          variant="caption"
          sx={{
            color: "text.secondary",
            whiteSpace: "nowrap"
          }}>
          {t("programs.dashboard.epicTasks", { done: item.doneTasks, total: item.totalTasks })}
        </Typography>
      </Stack>
    </Box>
  );
}
