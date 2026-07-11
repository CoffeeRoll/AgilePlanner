import { useEffect, useMemo, useState } from "react";
import { useParams } from "react-router-dom";
import {
  Alert,
  Box,

  Card,
  CardContent,
  Chip,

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
  Typography,
} from "@mui/material";
import { LineChart } from "@mui/x-charts/LineChart";
import { BarChart } from "@mui/x-charts/BarChart";
import { useGetCardsBySprintQuery, useGetProjectQuery, useGetSprintsQuery } from "../store/api";
import { SprintStatus, type CardDto } from "../types";
import { buildBurn, completedPoints, sprintTotalPoints } from "../reports";
import { cardRef, cardTypeColor, cardTypeLabel } from "../labels";
import { useCloneCard } from "../hooks/useCloneCard";
import ArchivedCardDialog from "../components/ArchivedCardDialog";

export default function ReportsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: sprints = [] } = useGetSprintsQuery(projectId);

  const completedSprints = useMemo(() => sprints.filter((s) => s.status === SprintStatus.Completed), [sprints]);

  const [sprintId, setSprintId] = useState<number | "">("");
  useEffect(() => {
    if (sprintId === "" && sprints.length > 0) {
      const preferred = completedSprints[0] ?? sprints.find((s) => s.isActive) ?? sprints[0];
      if (preferred) setSprintId(preferred.id);
    }
  }, [sprints, completedSprints, sprintId]);

  const sprint = sprints.find((s) => s.id === sprintId);
  const { data: cards = [] } = useGetCardsBySprintQuery(sprintId === "" ? 0 : sprintId, { skip: sprintId === "" });

  // One chart at a time keeps the page compact; the tabs pick which.
  const [report, setReport] = useState<"burndown" | "burnup" | "velocity">("burndown");

  const burn = sprint ? buildBurn(sprint, cards) : null;
  const total = sprint ? sprintTotalPoints(sprint, cards) : 0;
  const done = completedPoints(cards);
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
      setSnack(`"${c.title}" cloned to the backlog.`);
    } catch (e) {
      setSnack(e instanceof Error ? e.message : "Clone failed.");
    }
  };

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  return (
    <Box>
      <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1} mb={2}>
        <Typography variant="h4">Reports</Typography>
        <TextField
          select
          size="small"
          label="Sprint"
          value={sprintId}
          onChange={(e) => setSprintId(Number(e.target.value))}
          sx={{ minWidth: 220 }}
        >
          {sprints.length === 0 && <MenuItem value="">No sprints</MenuItem>}
          {sprints.map((s) => (
            <MenuItem key={s.id} value={s.id}>
              {s.name}
              {s.isActive ? " (active)" : s.status === SprintStatus.Completed ? " (completed)" : ""}
            </MenuItem>
          ))}
        </TextField>
      </Stack>

      {!sprint ? (
        <Typography color="text.secondary">Select a sprint to see its report.</Typography>
      ) : (
        <Stack spacing={3}>
          {/* Summary */}
          <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr 1fr", md: "repeat(4, 1fr)" }, gap: 2 }}>
            <Stat label="Committed" value={`${total} pts`} />
            <Stat label="Completed" value={`${done} pts`} />
            <Stat label="Remaining" value={`${Math.max(total - done, 0)} pts`} />
            <Stat label="Progress" value={`${pct}%`} />
          </Box>

          {/* Charts beside the completed-items list; stacked on narrow screens */}
          <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", lg: "1fr 1fr" }, gap: 2, alignItems: "start" }}>
            {/* One chart at a time, picked by tab */}
            <Card>
              <CardContent>
                <Tabs value={report} onChange={(_, v) => setReport(v)} sx={{ mb: 1.5 }}>
                  <Tab value="burndown" label="Burndown" />
                  <Tab value="burnup" label="Burnup" />
                  <Tab value="velocity" label="Velocity" />
                </Tabs>

                {report === "burndown" &&
                  (burn ? (
                    <LineChart
                      height={300}
                      xAxis={[{ data: burn.labels, scaleType: "point" }]}
                      series={[
                        { data: burn.ideal, label: "Ideal", color: "#bdbdbd", showMark: false, curve: "linear" },
                        { data: burn.remaining, label: "Remaining", color: "#1b6ec2", curve: "linear" },
                      ]}
                    />
                  ) : (
                    <Alert severity="info">Set the sprint's start and end dates to see the burndown chart.</Alert>
                  ))}

                {report === "burnup" &&
                  (burn ? (
                    <LineChart
                      height={300}
                      xAxis={[{ data: burn.labels, scaleType: "point" }]}
                      series={[
                        { data: burn.completed, label: "Completed", color: "#2e7d32", curve: "linear" },
                        {
                          data: burn.labels.map(() => burn.total),
                          label: "Scope",
                          color: "#bdbdbd",
                          showMark: false,
                          curve: "linear",
                        },
                      ]}
                    />
                  ) : (
                    <Alert severity="info">Set the sprint's start and end dates to see the burnup chart.</Alert>
                  ))}

                {report === "velocity" &&
                  (completedSprints.length > 0 ? (
                    <>
                      <Typography variant="body2" color="text.secondary">
                        Committed points by completed sprint
                      </Typography>
                      <BarChart
                        height={280}
                        xAxis={[{ data: completedSprints.map((s) => s.name), scaleType: "band" }]}
                        series={[
                          {
                            data: completedSprints.map((s) => s.committedPoints ?? 0),
                            label: "Committed",
                            color: "#1b6ec2",
                          },
                        ]}
                      />
                    </>
                  ) : (
                    <Alert severity="info">Velocity appears once at least one sprint has been completed.</Alert>
                  ))}
              </CardContent>
            </Card>

            {/* What was completed, and when */}
            <Card>
              <CardContent>
                <Typography variant="h6" gutterBottom>
                  Completed items
                </Typography>
                {completedCards.length === 0 ? (
                  <Typography variant="body2" color="text.secondary">
                    No items have been completed in this sprint.
                  </Typography>
                ) : (
                  <Box sx={{ overflowX: "auto" }}>
                    <Table size="small">
                      <TableHead>
                        <TableRow>
                          <TableCell>Ref</TableCell>
                          <TableCell>Item</TableCell>
                          <TableCell>Type</TableCell>
                          <TableCell>Assignee</TableCell>
                          <TableCell align="right">Points</TableCell>
                          <TableCell align="right">Completed</TableCell>
                        </TableRow>
                      </TableHead>
                      <TableBody>
                        {completedCards.map((c) => (
                          <TableRow key={c.id} hover onClick={() => setSelected(c)} sx={{ cursor: "pointer" }}>
                            <TableCell sx={{ whiteSpace: "nowrap" }}>{cardRef(c)}</TableCell>
                            <TableCell>{c.title}</TableCell>
                            <TableCell>
                              <Chip size="small" color={cardTypeColor(c.type)} label={cardTypeLabel(c.type)} />
                            </TableCell>
                            <TableCell>{c.assignedUserName ?? "—"}</TableCell>
                            <TableCell align="right">{c.storyPoints ?? "—"}</TableCell>
                            <TableCell align="right">{new Date(c.completedAt!).toLocaleString()}</TableCell>
                          </TableRow>
                        ))}
                      </TableBody>
                    </Table>
                  </Box>
                )}

                {openCards.length > 0 && (
                  <>
                    <Typography variant="subtitle2" sx={{ mt: 2 }}>
                      Not completed ({openCards.length})
                    </Typography>
                    <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap mt={0.5}>
                      {openCards.map((c) => (
                        <Chip
                          key={c.id}
                          size="small"
                          variant="outlined"
                          clickable
                          onClick={() => setSelected(c)}
                          label={`${cardRef(c)} · ${c.title}${c.storyPoints != null ? ` (${c.storyPoints} pt)` : ""}`}
                        />
                      ))}
                    </Stack>
                  </>
                )}
              </CardContent>
            </Card>
          </Box>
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
      <Typography variant="caption" color="text.secondary">
        {label}
      </Typography>
      <Typography variant="h5">{value}</Typography>
    </Paper>
  );
}
