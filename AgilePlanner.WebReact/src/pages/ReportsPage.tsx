import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  IconButton,

  MenuItem,
  Paper,
  Snackbar,
  Stack,
  Tab,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tabs,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from "@mui/material";
import { LineChart } from "@mui/x-charts/LineChart";
import { BarChart } from "@mui/x-charts/BarChart";
import FileDownloadIcon from "@mui/icons-material/FileDownload";
import { useGetCardsBySprintQuery, useGetProjectQuery, useGetSprintScopeEventsQuery, useGetSprintsQuery } from "../store/api";
import { ProjectType, SprintStatus, type CardDto } from "../types";
import { buildBurn, completedAmount, sprintTotal, type Measure } from "../reports";
import { downloadCsv, type CsvValue } from "../csv";
import { cardRef } from "../labels";
import CardTypeChip from "../components/CardTypeChip";
import { useCloneCard } from "../hooks/useCloneCard";
import ArchivedCardDialog from "../components/ArchivedCardDialog";
import ProgramReportsPage from "./ProgramReportsPage";
import { formatDate } from "../format";
import TitleRow from "../components/TitleRow";
import { useIsPhone } from "../hooks/useIsPhone";
import { apiErrorMessage } from "../apiError";

/** Programs get the per-project health report; everything else gets the sprint charts. */
export default function ReportsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  if (project?.type === ProjectType.Program) return <ProgramReportsPage />;
  return <SprintReportsPage />;
}

function SprintReportsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId);
  const { t } = useTranslation();
  const isPhone = useIsPhone();

  const completedSprints = useMemo(() => sprints.filter((s) => s.status === SprintStatus.Completed), [sprints]);

  const [sprintId, setSprintId] = useState<number | "">("");
  if (sprintId === "" && sprints.length > 0) {
    const preferred = completedSprints[0] ?? sprints.find((s) => s.isActive) ?? sprints[0];
    if (preferred) setSprintId(preferred.id);
  }

  const sprint = sprints.find((s) => s.id === sprintId);
  const { data: cards = [] } = useGetCardsBySprintQuery(sprintId === "" ? 0 : sprintId, { skip: sprintId === "" });
  // Scope changes recorded while the sprint was active (cards added/removed mid-flight).
  const { data: scopeEvents = [] } = useGetSprintScopeEventsQuery(sprintId === "" ? 0 : sprintId, {
    skip: sprintId === "",
  });

  // One chart at a time keeps the page compact; the tabs pick which.
  const [report, setReport] = useState<"burndown" | "burnup" | "velocity">("burndown");

  // Charts can measure story points or the number of tasks.
  const [measure, setMeasure] = useState<Measure>("points");
  const amount = (value: number) => t(measure === "tasks" ? "reports.amountTasks" : "reports.amountPoints", { value });
  const remainingLabel = t(measure === "tasks" ? "reports.series.remainingTasks" : "reports.series.remainingPoints");
  const completedLabel = t(measure === "tasks" ? "reports.series.completedTasks" : "reports.series.completedPoints");
  // Chart axes/tooltips: whole numbers only (no "0.000000").
  const intFmt = (v: number | null) => (v == null ? "" : Math.round(v).toString());

  const burn = sprint ? buildBurn(sprint, cards, measure, scopeEvents) : null;
  const total = sprint ? sprintTotal(sprint, cards, measure) : 0;
  const done = completedAmount(cards, measure);
  const pct = total > 0 ? Math.round((done / total) * 100) : 0;

  const completedCards = cards
    .filter((c) => c.completedAt)
    .sort((a, b) => new Date(a.completedAt!).getTime() - new Date(b.completedAt!).getTime());
  const openCards = cards.filter((c) => !c.completedAt);

  // Every task mention is navigable: rows/chips open a read-only viewer (with clone).
  const { clone, cloning } = useCloneCard(projectId);
  const [selected, setSelected] = useState<CardDto | null>(null);
  const [snack, setSnack] = useState<string | null>(null);
  const doClone = async (c: CardDto) => {
    try {
      await clone(c);
      setSnack(t("archive.card.cloned", { title: c.title }));
    } catch (e) {
      setSnack(apiErrorMessage(e, t("archive.card.cloneFailed")));
    }
  };

  // Everything on the page in one file: summary, per-day burn series, scope changes, items.
  const exportCsv = () => {
    if (!sprint) return;
    const rows: CsvValue[][] = [
      [t("reports.csv.title"), sprint.name],
      [t("reports.csv.project"), project?.name ?? ""],
      [t("reports.csv.measure"), t(measure === "tasks" ? "reports.csv.tasks" : "reports.csv.points")],
      [t("reports.stats.committed"), total],
      [t("reports.stats.completed"), done],
      [t("reports.stats.remaining"), Math.max(total - done, 0)],
      [],
    ];
    if (burn) {
      rows.push([t("reports.csv.day"), t("reports.series.ideal"), remainingLabel, completedLabel, t("reports.series.scope")]);
      burn.labels.forEach((label, i) =>
        rows.push([label, Math.round(burn.ideal[i]), burn.remaining[i], burn.completed[i], burn.scope[i]]),
      );
      rows.push([]);
    }
    rows.push(
      [t("reports.scope.title")],
      [t("reports.scope.columns.when"), t("reports.scope.columns.change"), t("reports.scope.columns.card"), t("reports.columns.points")],
    );
    for (const e of scopeEvents) {
      rows.push([formatDate(e.occurredAt, "dateTime"), e.added ? t("reports.scope.added") : t("reports.scope.removed"), e.cardTitle, e.storyPoints ?? ""]);
    }
    rows.push(
      [],
      [t("reports.csv.items")],
      [
        t("reports.csv.columns.ref"),
        t("reports.csv.columns.title"),
        t("reports.csv.columns.type"),
        t("reports.csv.columns.state"),
        t("reports.csv.columns.assignee"),
        t("reports.csv.columns.points"),
        t("reports.csv.columns.completedAt"),
      ],
    );
    for (const c of cards) {
      rows.push([
        cardRef(c),
        c.title,
        c.typeName,
        c.state,
        c.assignedUserName ?? "",
        c.storyPoints ?? "",
        c.completedAt ? formatDate(c.completedAt, "dateTime") : "",
      ]);
    }
    downloadCsv(`${sprint.name.replace(/[^\w-]+/g, "_")}-report.csv`, rows);
  };

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );

  // The header's controls. A phone keeps the measure on the title's row, with the export as an
  // icon, and gives the sprint picker a row of its own (Specs/MobileLayout.md D14).
  const exportButton = (
    <Button size="small" startIcon={<FileDownloadIcon />} onClick={exportCsv} disabled={!sprint}>
      {t("reports.exportCsv")}
    </Button>
  );
  const measureToggle = (
    <ToggleButtonGroup
      size="small"
      exclusive
      value={measure}
      onChange={(_, v: Measure | null) => v && setMeasure(v)}
      aria-label={t("reports.chartMeasure")}
    >
      <ToggleButton value="points" sx={{ px: 1.5, textTransform: "none" }}>
        {t("common.measure.points")}
      </ToggleButton>
      <ToggleButton value="tasks" sx={{ px: 1.5, textTransform: "none" }}>
        {t("common.measure.tasks")}
      </ToggleButton>
    </ToggleButtonGroup>
  );
  const sprintPicker = (fullWidth: boolean) => (
    <TextField
      select
      size="small"
      label={t("reports.sprint")}
      value={sprintId}
      onChange={(e) => setSprintId(Number(e.target.value))}
      fullWidth={fullWidth}
      sx={{ minWidth: 220 }}
    >
      {sprints.length === 0 && <MenuItem value="">{t("reports.noSprints")}</MenuItem>}
      {sprints.map((s) => (
        <MenuItem key={s.id} value={s.id}>
          {s.isActive
            ? t("reports.sprintActive", { name: s.name })
            : s.status === SprintStatus.Completed
              ? t("reports.sprintCompleted", { name: s.name })
              : s.name}
        </MenuItem>
      ))}
    </TextField>
  );

  return (
    <Box>
      <TitleRow title={t("reports.title")} mb={2}>
        {isPhone ? (
          <Stack direction="row" spacing={1} sx={{ alignItems: "center", flexShrink: 0 }}>
            <Tooltip title={t("reports.exportCsv")}>
              <span>
                <IconButton onClick={exportCsv} disabled={!sprint} aria-label={t("reports.exportCsv")}>
                  <FileDownloadIcon />
                </IconButton>
              </span>
            </Tooltip>
            {measureToggle}
          </Stack>
        ) : (
          <Stack
            direction="row"
            spacing={1.5}
            sx={{
              alignItems: "center",
              flexWrap: "wrap"
            }}>
            {exportButton}
            {measureToggle}
            {sprintPicker(false)}
          </Stack>
        )}
      </TitleRow>
      {isPhone && <Box sx={{ mb: 2 }}>{sprintPicker(true)}</Box>}

      {!sprint ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("reports.pickSprint")}</Typography>
      ) : (
        <Stack spacing={3}>
          {/* Summary */}
          <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr 1fr", md: "repeat(4, 1fr)" }, gap: 2 }}>
            <Stat label={t("reports.stats.committed")} value={amount(total)} />
            <Stat label={t("reports.stats.completed")} value={amount(done)} />
            <Stat label={t("reports.stats.remaining")} value={amount(Math.max(total - done, 0))} />
            <Stat label={t("reports.stats.progress")} value={t("reports.percent", { value: pct })} />
          </Box>

          {/* Charts beside the completed-items list; stacked on narrow screens */}
          <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", lg: "1fr 1fr" }, gap: 2, alignItems: "start" }}>
            {/* One chart at a time, picked by tab */}
            <Card>
              <CardContent>
                <Tabs value={report} onChange={(_, v) => setReport(v)} sx={{ mb: 1.5 }}>
                  <Tab value="burndown" label={t("reports.tabs.burndown")} />
                  <Tab value="burnup" label={t("reports.tabs.burnup")} />
                  <Tab value="velocity" label={t("reports.tabs.velocity")} />
                </Tabs>

                {report === "burndown" &&
                  (burn ? (
                    <LineChart
                      height={300}
                      xAxis={[{ data: burn.labels, scaleType: "point" }]}
                      yAxis={[{ valueFormatter: intFmt }]}
                      series={[
                        { data: burn.ideal, label: t("reports.series.ideal"), color: "#bdbdbd", showMark: false, curve: "linear", valueFormatter: intFmt },
                        { data: burn.remaining, label: remainingLabel, color: "#1b6ec2", curve: "linear", valueFormatter: intFmt },
                      ]}
                    />
                  ) : (
                    <Alert severity="info">{t("reports.needDates.burndown")}</Alert>
                  ))}

                {report === "burnup" &&
                  (burn ? (
                    <LineChart
                      height={300}
                      xAxis={[{ data: burn.labels, scaleType: "point" }]}
                      yAxis={[{ valueFormatter: intFmt }]}
                      series={[
                        { data: burn.completed, label: completedLabel, color: "#2e7d32", curve: "linear", valueFormatter: intFmt },
                        {
                          // Rises as work is added to the sprint over time (scope creep).
                          data: burn.scope,
                          label: t("reports.series.scope"),
                          color: "#bdbdbd",
                          showMark: false,
                          curve: "stepAfter",
                          valueFormatter: intFmt,
                        },
                      ]}
                    />
                  ) : (
                    <Alert severity="info">{t("reports.needDates.burnup")}</Alert>
                  ))}

                {report === "velocity" &&
                  (completedSprints.length > 0 ? (
                    <>
                      <Typography variant="body2" sx={{
                        color: "text.secondary"
                      }}>
                        {t("reports.velocityCaption")}
                      </Typography>
                      <BarChart
                        height={280}
                        xAxis={[{ data: completedSprints.map((s) => s.name), scaleType: "band" }]}
                        yAxis={[{ valueFormatter: intFmt }]}
                        series={[
                          {
                            data: completedSprints.map((s) => s.committedPoints ?? 0),
                            label: t("reports.series.committedPoints"),
                            color: "#1b6ec2",
                            valueFormatter: intFmt,
                          },
                        ]}
                      />
                    </>
                  ) : (
                    <Alert severity="info">{t("reports.velocityEmpty")}</Alert>
                  ))}
              </CardContent>
            </Card>

            {/* What was completed, and when */}
            <Card>
              <CardContent>
                <Typography variant="h6" gutterBottom>
                  {t("reports.completedItems")}
                </Typography>
                {completedCards.length === 0 ? (
                  <Typography variant="body2" sx={{
                    color: "text.secondary"
                  }}>
                    {t("reports.noneCompleted")}
                  </Typography>
                ) : (
                  <Box sx={{ overflowX: "auto" }}>
                    <Table size="small">
                      <TableHead>
                        <TableRow>
                          <TableCell>{t("reports.columns.ref")}</TableCell>
                          <TableCell>{t("reports.columns.item")}</TableCell>
                          <TableCell>{t("reports.columns.type")}</TableCell>
                          <TableCell>{t("reports.columns.assignee")}</TableCell>
                          <TableCell align="right">{t("reports.columns.points")}</TableCell>
                          <TableCell align="right">{t("reports.columns.completed")}</TableCell>
                        </TableRow>
                      </TableHead>
                      <TableBody>
                        {completedCards.map((c) => (
                          <TableRow key={c.id} hover onClick={() => setSelected(c)} sx={{ cursor: "pointer" }}>
                            <TableCell sx={{ whiteSpace: "nowrap" }}>{cardRef(c)}</TableCell>
                            <TableCell>{c.title}</TableCell>
                            <TableCell>
                              <CardTypeChip card={c} />
                            </TableCell>
                            <TableCell>{c.assignedUserName ?? "-"}</TableCell>
                            <TableCell align="right">{c.storyPoints ?? "-"}</TableCell>
                            <TableCell align="right">{formatDate(c.completedAt!, "dateTime")}</TableCell>
                          </TableRow>
                        ))}
                      </TableBody>
                    </Table>
                  </Box>
                )}

                {openCards.length > 0 && (
                  <>
                    <Typography variant="subtitle2" sx={{ mt: 2 }}>
                      {t("reports.notCompleted", { count: openCards.length })}
                    </Typography>
                    <Stack
                      direction="row"
                      spacing={1}
                      useFlexGap
                      sx={{
                        flexWrap: "wrap",
                        mt: 0.5
                      }}>
                      {openCards.map((c) => (
                        <Chip
                          key={c.id}
                          size="small"
                          variant="outlined"
                          clickable
                          onClick={() => setSelected(c)}
                          label={`${cardRef(c)} · ${c.title}${c.storyPoints != null ? ` (${t("reports.pointsShort", { count: c.storyPoints })})` : ""}`}
                        />
                      ))}
                    </Stack>
                  </>
                )}
              </CardContent>
            </Card>
          </Box>

          {/* Scope changes: cards added to / removed from the sprint while it was ACTIVE -
              the raw record behind the burnup's scope line. */}
          <Card>
            <CardContent>
              <Stack
                direction="row"
                sx={{
                  justifyContent: "space-between",
                  alignItems: "center",
                  flexWrap: "wrap",
                  gap: 1
                }}>
                <Typography variant="h6" gutterBottom>
                  {t("reports.scope.title")}
                </Typography>
                {scopeEvents.length > 0 && (
                  <Stack direction="row" spacing={1}>
                    <Chip
                      size="small"
                      color="success"
                      variant="outlined"
                      label={t("reports.scope.addedSummary", {
                        count: scopeEvents.filter((e) => e.added).length,
                        points: scopeEvents.filter((e) => e.added).reduce((s, e) => s + (e.storyPoints ?? 0), 0),
                      })}
                    />
                    <Chip
                      size="small"
                      color="error"
                      variant="outlined"
                      label={t("reports.scope.removedSummary", {
                        count: scopeEvents.filter((e) => !e.added).length,
                        points: scopeEvents.filter((e) => !e.added).reduce((s, e) => s + (e.storyPoints ?? 0), 0),
                      })}
                    />
                  </Stack>
                )}
              </Stack>
              {scopeEvents.length === 0 ? (
                <Typography variant="body2" sx={{
                  color: "text.secondary"
                }}>
                  {t("reports.scope.none")}
                </Typography>
              ) : (
                <Box sx={{ overflowX: "auto" }}>
                  <Table size="small">
                    <TableHead>
                      <TableRow>
                        <TableCell>{t("reports.scope.columns.when")}</TableCell>
                        <TableCell>{t("reports.scope.columns.change")}</TableCell>
                        <TableCell>{t("reports.scope.columns.card")}</TableCell>
                        <TableCell align="right">{t("reports.columns.points")}</TableCell>
                      </TableRow>
                    </TableHead>
                    <TableBody>
                      {scopeEvents.map((e) => (
                        <TableRow key={e.id}>
                          <TableCell sx={{ whiteSpace: "nowrap" }}>{formatDate(e.occurredAt, "dateTime")}</TableCell>
                          <TableCell>
                            <Chip size="small" color={e.added ? "success" : "error"} variant="outlined" label={e.added ? t("reports.scope.added") : t("reports.scope.removed")} />
                          </TableCell>
                          <TableCell>{e.cardTitle}</TableCell>
                          <TableCell align="right">{e.storyPoints ?? "-"}</TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                </Box>
              )}
            </CardContent>
          </Card>
        </Stack>
      )}

      {selected && (
        <ArchivedCardDialog
          key={selected.id}
          card={selected}
          cloning={cloning}
          onClone={doClone}
          onClose={() => setSelected(null)}
        />
      )}

      <Snackbar
        open={snack != null}
        autoHideDuration={4000}
        onClose={() => setSnack(null)}
        message={snack}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
      />
    </Box>
  );
}

function Stat({ label, value }: { label: string; value: string }) {
  return (
    <Paper variant="outlined" sx={{ p: 2 }}>
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {label}
      </Typography>
      <Typography variant="h5">{value}</Typography>
    </Paper>
  );
}
