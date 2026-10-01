import { Link as RouterLink, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  LinearProgress,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tooltip,
  Typography,
} from "@mui/material";
import AccountBalanceIcon from "@mui/icons-material/AccountBalance";
import FileDownloadIcon from "@mui/icons-material/FileDownload";
import SpaceDashboardIcon from "@mui/icons-material/SpaceDashboard";
import ViewTimelineIcon from "@mui/icons-material/ViewTimeline";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import { useGetProgramReportQuery, useGetProjectQuery } from "../store/api";
import { type ProgramReportRowDto } from "../types";
import { downloadCsv, type CsvValue } from "../csv";
import { fmtCalendarDay } from "../components/timeline/dates";

const pct = (done: number, total: number) => (total > 0 ? Math.round((done / total) * 100) : 0);

/**
 * Program reports: one health row per child project (aggregated over its whole subtree) -
 * task progress, epic/milestone completion, overdue counts, and the next milestone - so
 * anything behind schedule is visible at a glance.
 */
export default function ProgramReportsPage() {
  const programId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(programId);
  const { data: report, isLoading, isError } = useGetProgramReportQuery(programId);

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>Loading...</Typography>
  );

  const rows = report?.rows ?? [];
  const own = report?.own;
  const totalOverdue = (own?.overdueEpics ?? 0) + (own?.overdueMilestones ?? 0) +
    rows.reduce((s, r) => s + r.overdueEpics + r.overdueMilestones, 0);

  const exportCsv = () => {
    if (!report) return;
    const rowOf = (r: ProgramReportRowDto, label?: string): CsvValue[] => [
      label ?? r.key,
      r.name,
      r.doneTasks,
      r.totalTasks,
      r.completedEpics,
      r.totalEpics,
      r.overdueEpics,
      r.completedMilestones,
      r.totalMilestones,
      r.overdueMilestones,
      r.nextMilestoneTitle ?? "",
      r.nextMilestoneDate ? fmtCalendarDay(r.nextMilestoneDate) : "",
    ];
    downloadCsv(`${report.programKey}-report.csv`, [
      ["Program report", report.programName],
      [],
      ["Key", "Name", "Tasks done", "Tasks total", "Epics done", "Epics total", "Epics overdue", "Milestones done", "Milestones total", "Milestones overdue", "Next milestone", "Next milestone date"],
      rowOf(report.own, `${report.programKey} (program)`),
      ...report.rows.map((r) => rowOf(r)),
    ]);
  };

  return (
    <Box sx={{ maxWidth: 1100 }}>
      <Stack
        direction="row"
        sx={{
          justifyContent: "space-between",
          alignItems: "center",
          mb: 1,
          flexWrap: "wrap",
          gap: 1
        }}>
        <Typography variant="h4">{project.name} reports</Typography>
        <Stack direction="row" spacing={1}>
          <Button size="small" startIcon={<FileDownloadIcon />} onClick={exportCsv} disabled={!report}>
            Export CSV
          </Button>
          <Button size="small" startIcon={<ViewTimelineIcon />} component={RouterLink} to={`/projects/${programId}/timeline`}>
            Timeline
          </Button>
          <Button size="small" startIcon={<SpaceDashboardIcon />} component={RouterLink} to={`/projects/${programId}/dashboard`}>
            Dashboard
          </Button>
        </Stack>
      </Stack>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        Per-project health across the program. Each row aggregates that child's whole subtree;
        anything past due and not complete counts as overdue.
      </Typography>

      {isError ? (
        <Alert severity="warning">This program's report couldn't be loaded.</Alert>
      ) : isLoading || !report ? (
        <Typography sx={{
          color: "text.secondary"
        }}>Loading...</Typography>
      ) : (
        <Stack spacing={2}>
          {totalOverdue > 0 ? (
            <Alert severity="error" icon={<WarningAmberIcon />}>
              {totalOverdue} item{totalOverdue === 1 ? " is" : "s are"} behind schedule across the program.
            </Alert>
          ) : (
            <Alert severity="success">Nothing is behind schedule.</Alert>
          )}

          {/* The program's own plan (Program Epics + program milestones). */}
          {own && (own.totalEpics > 0 || own.totalMilestones > 0) && (
            <Paper variant="outlined" sx={{ p: 2 }}>
              <Typography variant="subtitle2" gutterBottom sx={{
                color: "text.secondary"
              }}>
                Program plan
              </Typography>
              <Stack direction="row" spacing={3} useFlexGap sx={{
                flexWrap: "wrap"
              }}>
                <CountStat label="Program Epics complete" done={own.completedEpics} total={own.totalEpics} overdue={own.overdueEpics} />
                <CountStat label="Program milestones complete" done={own.completedMilestones} total={own.totalMilestones} overdue={own.overdueMilestones} />
                {own.nextMilestoneTitle && (
                  <NextMilestone title={own.nextMilestoneTitle} date={own.nextMilestoneDate} overdue={own.nextMilestoneOverdue} />
                )}
              </Stack>
            </Paper>
          )}

          <Paper variant="outlined">
            {rows.length === 0 ? (
              <Typography
                variant="body2"
                sx={{
                  color: "text.secondary",
                  p: 2.5
                }}>
                No child projects yet - add some in the program's settings.
              </Typography>
            ) : (
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell>Project</TableCell>
                    <TableCell sx={{ minWidth: 220 }}>Tasks</TableCell>
                    <TableCell align="center">Epics</TableCell>
                    <TableCell align="center">Milestones</TableCell>
                    <TableCell>Next milestone</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {rows.map((r) => (
                    <ReportRow key={r.projectId} row={r} />
                  ))}
                </TableBody>
              </Table>
            )}
          </Paper>
        </Stack>
      )}
    </Box>
  );
}

function ReportRow({ row }: { row: ProgramReportRowDto }) {
  const taskPct = pct(row.doneTasks, row.totalTasks);
  return (
    <TableRow hover>
      <TableCell>
        <Stack direction="row" spacing={1} sx={{
          alignItems: "center"
        }}>
          <Chip
            size="small"
            variant="outlined"
            icon={row.isProgram ? <AccountBalanceIcon /> : undefined}
            label={row.key}
            component={RouterLink}
            clickable
            to={row.isProgram ? `/projects/${row.projectId}/timeline` : `/projects/${row.projectId}`}
          />
          <Typography variant="body2" noWrap>
            {row.name}
          </Typography>
        </Stack>
      </TableCell>
      <TableCell>
        <Stack direction="row" spacing={1} sx={{
          alignItems: "center"
        }}>
          <LinearProgress variant="determinate" value={taskPct} sx={{ flexGrow: 1, height: 8, borderRadius: 4 }} />
          <Typography
            variant="caption"
            sx={{
              color: "text.secondary",
              whiteSpace: "nowrap"
            }}>
            {row.doneTasks}/{row.totalTasks} ({taskPct}%)
          </Typography>
        </Stack>
      </TableCell>
      <TableCell align="center">
        <CountCell done={row.completedEpics} total={row.totalEpics} overdue={row.overdueEpics} kind="epic" />
      </TableCell>
      <TableCell align="center">
        <CountCell done={row.completedMilestones} total={row.totalMilestones} overdue={row.overdueMilestones} kind="milestone" />
      </TableCell>
      <TableCell>
        {row.nextMilestoneTitle ? (
          <NextMilestone title={row.nextMilestoneTitle} date={row.nextMilestoneDate} overdue={row.nextMilestoneOverdue} />
        ) : (
          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            -
          </Typography>
        )}
      </TableCell>
    </TableRow>
  );
}

function CountCell({ done, total, overdue, kind }: { done: number; total: number; overdue: number; kind: string }) {
  if (total === 0) {
    return (
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>-
              </Typography>
    );
  }
  return (
    <Stack
      direction="row"
      spacing={0.75}
      sx={{
        alignItems: "center",
        justifyContent: "center"
      }}>
      <Typography variant="body2">
        {done}/{total}
      </Typography>
      {overdue > 0 && (
        <Tooltip title={`${overdue} ${kind}${overdue === 1 ? "" : "s"} overdue`}>
          <Chip size="small" color="error" icon={<WarningAmberIcon />} label={overdue} sx={{ height: 20 }} />
        </Tooltip>
      )}
    </Stack>
  );
}

function CountStat({ label, done, total, overdue }: { label: string; done: number; total: number; overdue: number }) {
  if (total === 0) return null;
  return (
    <Stack direction="row" spacing={0.75} sx={{
      alignItems: "center"
    }}>
      <Typography variant="body2">
        {done}/{total} {label.toLowerCase()}
      </Typography>
      {overdue > 0 && <Chip size="small" color="error" icon={<WarningAmberIcon />} label={`${overdue} overdue`} sx={{ height: 20 }} />}
    </Stack>
  );
}

function NextMilestone({ title, date, overdue }: { title: string; date?: string | null; overdue: boolean }) {
  return (
    <Stack direction="row" spacing={0.75} sx={{
      alignItems: "center"
    }}>
      {overdue && <WarningAmberIcon color="error" sx={{ fontSize: 16 }} />}
      <Typography variant="body2" color={overdue ? "error.main" : "text.primary"} noWrap sx={{
        fontWeight: overdue ? 600 : 400
      }}>
        {title}
      </Typography>
      <Typography variant="caption" color={overdue ? "error.main" : "text.secondary"} sx={{ whiteSpace: "nowrap" }}>
        {fmtCalendarDay(date)}
      </Typography>
    </Stack>
  );
}
