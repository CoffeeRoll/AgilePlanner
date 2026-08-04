import { useEffect, useMemo, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Card,
  CardActions,
  CardContent,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  Menu,
  MenuItem,
  Paper,
  Stack,
  Tab,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TableSortLabel,
  Tabs,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import MoreVertIcon from "@mui/icons-material/MoreVert";
import ViewModuleIcon from "@mui/icons-material/ViewModule";
import ViewListIcon from "@mui/icons-material/ViewList";
import {
  useCreateTestPlanMutation,
  useDeleteTestPlanMutation,
  useGetProjectQuery,
  useGetTestPlansQuery,
  useStartTestRunMutation,
} from "../store/api";
import type { TestPlanDto } from "../types";
import { canEditProject } from "../permissions";
import { PLAN_STATUSES, planStatusInfo } from "../testPlanStatus";
import { runStatusInfo } from "../testRunStatus";
import StepSetsLibrary from "../components/StepSetsLibrary";

type LastRunFilter = "all" | "passing" | "failing" | "never";
type SortKey = "ref" | "title" | "status" | "steps" | "lastrun" | "updated";
type ViewMode = "cards" | "table";

/** Text columns default to ascending; numeric/date columns to descending. */
const defaultDescending = (key: SortKey) => key !== "title" && key !== "status";

/** Compact relative time ("2d ago") for the last-run stamp. */
function timeAgo(iso: string): string {
  const s = Math.max(0, (Date.now() - new Date(iso).getTime()) / 1000);
  if (s < 60) return "just now";
  const units: [number, string][] = [
    [60, "m"],
    [3600, "h"],
    [86400, "d"],
    [2592000, "mo"],
    [31536000, "y"],
  ];
  let value = s;
  let suffix = "s";
  for (let i = units.length - 1; i >= 0; i--) {
    if (s >= units[i][0]) {
      value = s / units[i][0];
      suffix = units[i][1];
      break;
    }
  }
  return `${Math.floor(value)}${suffix} ago`;
}

/** A one-line description snippet from the plan's markdown body. */
function snippet(body: string): string {
  const text = body.replace(/[#*_`>\-]/g, " ").replace(/\s+/g, " ").trim();
  return text.length > 160 ? `${text.slice(0, 160)}…` : text;
}

/**
 * Browse hub for a project's test plans: scan each plan's title, description, status, size, and
 * last-run outcome; filter/sort to find one; run it, edit it, or create a new one. The editor and
 * run history live on their own routes.
 */
export default function TestPlansPage() {
  const projectId = Number(useParams().projectId);
  const navigate = useNavigate();
  const { data: project } = useGetProjectQuery(projectId);
  const { data: testPlans = [], isLoading } = useGetTestPlansQuery(projectId, { skip: !projectId });

  const [createTestPlan, { isLoading: creating }] = useCreateTestPlanMutation();
  const [deleteTestPlan] = useDeleteTestPlanMutation();
  const [startRun] = useStartTestRunMutation();

  const canEdit = canEditProject(project);

  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

  // Filters / sort / view.
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [lastRunFilter, setLastRunFilter] = useState<LastRunFilter>("all");
  const [sort, setSort] = useState<SortKey>("updated");
  const [descending, setDescending] = useState(true);
  const [view, setView] = useState<ViewMode>(() =>
    (localStorage.getItem("testplans.view") as ViewMode) || "cards",
  );
  const setViewMode = (v: ViewMode) => {
    setView(v);
    localStorage.setItem("testplans.view", v);
  };
  // Choosing a column resets to its natural direction; re-choosing the active one flips it.
  const chooseSort = (key: SortKey) => {
    setSort(key);
    setDescending(defaultDescending(key));
  };
  const toggleSort = (key: SortKey) => {
    if (sort === key) setDescending((d) => !d);
    else chooseSort(key);
  };

  const [tab, setTab] = useState(0);
  const [creatingOpen, setCreatingOpen] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState<TestPlanDto | null>(null);

  const failingCount = testPlans.filter((t) => t.lastRunStatus === "failed").length;
  const neverRunCount = testPlans.filter((t) => t.runCount === 0).length;

  const shown = useMemo(() => {
    const q = search.trim().toLowerCase();
    const statusRank = (s: string) => {
      const i = PLAN_STATUSES.findIndex((x) => x.value === s);
      return i < 0 ? PLAN_STATUSES.length : i;
    };
    // Ascending comparator per column; the descending flag flips it.
    const asc = (a: TestPlanDto, b: TestPlanDto): number => {
      switch (sort) {
        case "ref":
          return a.number - b.number;
        case "title":
          return a.title.localeCompare(b.title);
        case "status":
          return statusRank(a.status) - statusRank(b.status);
        case "steps":
          return a.stepCount - b.stepCount;
        case "lastrun":
          return (a.lastRunAt ? Date.parse(a.lastRunAt) : 0) - (b.lastRunAt ? Date.parse(b.lastRunAt) : 0);
        default:
          return Date.parse(a.updatedAt) - Date.parse(b.updatedAt);
      }
    };
    const dir = descending ? -1 : 1;
    return testPlans
      .filter((t) => {
        if (q && !`${t.refCode} ${t.title} ${t.body}`.toLowerCase().includes(q)) return false;
        if (statusFilter && t.status !== statusFilter) return false;
        if (lastRunFilter === "passing" && t.lastRunStatus !== "passed") return false;
        if (lastRunFilter === "failing" && t.lastRunStatus !== "failed") return false;
        if (lastRunFilter === "never" && t.runCount !== 0) return false;
        return true;
      })
      .sort((a, b) => dir * (asc(a, b) || a.number - b.number));
  }, [testPlans, search, statusFilter, lastRunFilter, sort, descending]);

  const openEditor = (id: number) => navigate(`/projects/${projectId}/testplans/${id}`);
  const viewRuns = (id: number) => navigate(`/projects/${projectId}/testplans/${id}/runs`);

  const create = (title: string, description: string) => {
    createTestPlan({ projectId, title: title.trim(), body: description.trim() || undefined })
      .unwrap()
      .then((c) => {
        setCreatingOpen(false);
        openEditor(c.id);
      })
      .catch(fail);
  };

  const runPlan = (plan: TestPlanDto) => {
    startRun({ testPlanId: plan.id })
      .unwrap()
      .then((r) => navigate(`/projects/${projectId}/testruns/${r.id}`))
      .catch(fail);
  };

  const doDelete = () => {
    if (!confirmDelete) return;
    deleteTestPlan(confirmDelete.id)
      .unwrap()
      .then(() => setConfirmDelete(null))
      .catch(fail);
  };

  const sortHeader = (field: SortKey, label: string, align: "left" | "right" = "left") => {
    const active = sort === field;
    const direction = active ? (descending ? "desc" : "asc") : "asc";
    return (
      <TableCell sortDirection={active ? direction : false} align={align} sx={{ whiteSpace: "nowrap" }}>
        <TableSortLabel active={active} direction={direction} onClick={() => toggleSort(field)}>
          {label}
        </TableSortLabel>
      </TableCell>
    );
  };

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  const filtered = testPlans.length > 0 && shown.length === 0;

  return (
    <Box>
      <Typography variant="h4">Test plans</Typography>
      <Typography variant="caption" color="text.secondary">
        Step-by-step procedures — run them and record every step's outcome.
      </Typography>
      <Tabs value={tab} onChange={(_, v) => setTab(v)} sx={{ borderBottom: 1, borderColor: "divider", mt: 1, mb: 2 }}>
        <Tab label="Test plans" />
        <Tab label="Step sets" />
      </Tabs>

      {tab === 1 ? (
        <StepSetsLibrary projectId={projectId} canEdit={canEdit} />
      ) : (
        <>
          {canEdit && (
            <Stack direction="row" justifyContent="flex-end" mb={1.5}>
              <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreatingOpen(true)}>
                New test plan
              </Button>
            </Stack>
          )}

          {error && (
            <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
              {error}
            </Alert>
          )}

          {isLoading ? (
        <Typography color="text.secondary">Loading…</Typography>
      ) : testPlans.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography color="text.secondary">
            No test plans yet.{canEdit ? " Create the first one to start recording test procedures." : ""}
          </Typography>
        </Paper>
      ) : (
        <>
          {/* Filter / sort bar */}
          <Stack direction="row" spacing={1.5} flexWrap="wrap" useFlexGap alignItems="center" mb={1.5}>
            <TextField
              size="small"
              placeholder="Search plans…"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              sx={{ minWidth: 220, flex: 1 }}
            />
            <TextField select size="small" label="Status" value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)} sx={{ minWidth: 150 }}>
              <MenuItem value="">Any status</MenuItem>
              {PLAN_STATUSES.map((s) => (
                <MenuItem key={s.value} value={s.value}>
                  {s.label}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              select
              size="small"
              label="Last run"
              value={lastRunFilter}
              onChange={(e) => setLastRunFilter(e.target.value as LastRunFilter)}
              sx={{ minWidth: 140 }}
            >
              <MenuItem value="all">Any</MenuItem>
              <MenuItem value="passing">Passing</MenuItem>
              <MenuItem value="failing">Failing</MenuItem>
              <MenuItem value="never">Never run</MenuItem>
            </TextField>
            <TextField select size="small" label="Sort" value={sort} onChange={(e) => chooseSort(e.target.value as SortKey)} sx={{ minWidth: 150 }}>
              <MenuItem value="updated">Recently updated</MenuItem>
              <MenuItem value="title">Title</MenuItem>
              <MenuItem value="lastrun">Last run</MenuItem>
              <MenuItem value="status">Status</MenuItem>
            </TextField>
            <Box sx={{ flexGrow: 1 }} />
            <ToggleButtonGroup
              size="small"
              exclusive
              value={view}
              onChange={(_, v) => v && setViewMode(v)}
              aria-label="View mode"
            >
              <ToggleButton value="table" aria-label="Table view">
                <Tooltip title="Table view">
                  <ViewListIcon fontSize="small" />
                </Tooltip>
              </ToggleButton>
              <ToggleButton value="cards" aria-label="Card view">
                <Tooltip title="Card view">
                  <ViewModuleIcon fontSize="small" />
                </Tooltip>
              </ToggleButton>
            </ToggleButtonGroup>
          </Stack>

          {/* Health strip — clickable quick-filters. */}
          <Stack direction="row" spacing={2} flexWrap="wrap" useFlexGap mb={2}>
            <Typography variant="body2" color="text.secondary">
              {testPlans.length} plan{testPlans.length === 1 ? "" : "s"}
            </Typography>
            <Typography
              variant="body2"
              color={failingCount ? "error.main" : "text.secondary"}
              sx={{ cursor: "pointer" }}
              onClick={() => setLastRunFilter(lastRunFilter === "failing" ? "all" : "failing")}
            >
              {failingCount} failing
            </Typography>
            <Typography
              variant="body2"
              color="text.secondary"
              sx={{ cursor: "pointer" }}
              onClick={() => setLastRunFilter(lastRunFilter === "never" ? "all" : "never")}
            >
              {neverRunCount} never run
            </Typography>
          </Stack>

          {filtered ? (
            <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
              <Typography color="text.secondary" gutterBottom>
                No plans match these filters.
              </Typography>
              <Button
                size="small"
                onClick={() => {
                  setSearch("");
                  setStatusFilter("");
                  setLastRunFilter("all");
                }}
              >
                Clear filters
              </Button>
            </Paper>
          ) : view === "cards" ? (
            <Box sx={{ display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(280px, 1fr))", gap: 2, alignItems: "stretch" }}>
              {shown.map((plan) => (
                <PlanCard
                  key={plan.id}
                  plan={plan}
                  canEdit={canEdit}
                  onOpen={() => openEditor(plan.id)}
                  onRun={() => runPlan(plan)}
                  onViewRuns={() => viewRuns(plan.id)}
                  onDelete={() => setConfirmDelete(plan)}
                />
              ))}
            </Box>
          ) : (
            <Paper variant="outlined" sx={{ overflowX: "auto" }}>
              <Table size="small" sx={{ minWidth: 760 }}>
                <TableHead>
                  <TableRow>
                    {sortHeader("ref", "Ref")}
                    {sortHeader("title", "Title")}
                    {sortHeader("status", "Status")}
                    {sortHeader("steps", "Steps", "right")}
                    {sortHeader("lastrun", "Last run")}
                    {sortHeader("updated", "Updated")}
                    {canEdit && <TableCell />}
                  </TableRow>
                </TableHead>
                <TableBody>
                  {shown.map((plan) => (
                    <PlanTableRow
                      key={plan.id}
                      plan={plan}
                      canEdit={canEdit}
                      onOpen={() => openEditor(plan.id)}
                      onRun={() => runPlan(plan)}
                      onViewRuns={() => viewRuns(plan.id)}
                      onDelete={() => setConfirmDelete(plan)}
                    />
                  ))}
                </TableBody>
              </Table>
            </Paper>
          )}
        </>
      )}

      <CreatePlanDialog open={creatingOpen} busy={creating} onClose={() => setCreatingOpen(false)} onCreate={create} />

      <Dialog open={confirmDelete != null} onClose={() => setConfirmDelete(null)} maxWidth="xs" fullWidth>
        <DialogTitle>Delete test plan?</DialogTitle>
        <DialogContent>
          <Typography variant="body2">
            {confirmDelete?.refCode} “{confirmDelete?.title}” will be removed. Its past runs are kept as a
            historical record.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirmDelete(null)}>Cancel</Button>
          <Button color="error" variant="contained" onClick={doDelete}>
            Delete
          </Button>
        </DialogActions>
      </Dialog>
        </>
      )}
    </Box>
  );
}

function PlanCard({
  plan,
  canEdit,
  onOpen,
  onRun,
  onViewRuns,
  onDelete,
}: {
  plan: TestPlanDto;
  canEdit: boolean;
  onOpen: () => void;
  onRun: () => void;
  onViewRuns: () => void;
  onDelete: () => void;
}) {
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);
  const closeMenu = () => setMenuAnchor(null);
  const status = planStatusInfo(plan.status);
  const desc = snippet(plan.body);

  return (
    <Card variant="outlined" sx={{ display: "flex", flexDirection: "column" }}>
      <CardContent sx={{ flexGrow: 1, cursor: "pointer" }} onClick={onOpen}>
        <Stack direction="row" spacing={1} alignItems="center" mb={0.5}>
          <Chip size="small" variant="outlined" label={plan.refCode} />
          <Typography fontWeight={600} noWrap>
            {plan.title}
          </Typography>
        </Stack>
        <Typography
          variant="body2"
          color="text.secondary"
          sx={{ mb: 1.5, minHeight: 40, display: "-webkit-box", WebkitLineClamp: 2, WebkitBoxOrient: "vertical", overflow: "hidden" }}
        >
          {desc || "No description yet."}
        </Typography>
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap mb={0.5}>
          <Chip size="small" color={status.color} label={status.label} />
          <Typography variant="caption" color="text.secondary">
            {plan.stepCount} step{plan.stepCount === 1 ? "" : "s"}
          </Typography>
        </Stack>
        <Typography variant="caption" color="text.secondary">
          {plan.lastRunStatus && plan.lastRunAt
            ? `${runStatusInfo(plan.lastRunStatus).label} · ${timeAgo(plan.lastRunAt)}`
            : "Never run"}
        </Typography>
      </CardContent>
      <CardActions sx={{ justifyContent: "space-between" }}>
        {canEdit ? (
          <Tooltip title={plan.stepCount === 0 ? "Add steps before running" : ""}>
            <span>
              <Button size="small" color="success" startIcon={<PlayArrowIcon />} disabled={plan.stepCount === 0} onClick={onRun}>
                Run
              </Button>
            </span>
          </Tooltip>
        ) : (
          <Button size="small" onClick={onOpen}>
            View
          </Button>
        )}
        {canEdit && (
          <>
            <IconButton size="small" aria-label="More actions" onClick={(e) => setMenuAnchor(e.currentTarget)}>
              <MoreVertIcon fontSize="small" />
            </IconButton>
            <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={closeMenu}>
              <MenuItem
                onClick={() => {
                  closeMenu();
                  onOpen();
                }}
              >
                Edit
              </MenuItem>
              <MenuItem
                onClick={() => {
                  closeMenu();
                  onViewRuns();
                }}
              >
                View runs
              </MenuItem>
              <MenuItem
                onClick={() => {
                  closeMenu();
                  onDelete();
                }}
                sx={{ color: "error.main" }}
              >
                Delete
              </MenuItem>
            </Menu>
          </>
        )}
      </CardActions>
    </Card>
  );
}

function PlanTableRow({
  plan,
  canEdit,
  onOpen,
  onRun,
  onViewRuns,
  onDelete,
}: {
  plan: TestPlanDto;
  canEdit: boolean;
  onOpen: () => void;
  onRun: () => void;
  onViewRuns: () => void;
  onDelete: () => void;
}) {
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);
  const closeMenu = () => setMenuAnchor(null);
  const status = planStatusInfo(plan.status);

  return (
    <TableRow hover sx={{ cursor: "pointer" }} onClick={onOpen}>
      <TableCell sx={{ whiteSpace: "nowrap" }}>
        <Chip size="small" variant="outlined" label={plan.refCode} />
      </TableCell>
      <TableCell>{plan.title}</TableCell>
      <TableCell>
        <Chip size="small" color={status.color} label={status.label} />
      </TableCell>
      <TableCell align="right">{plan.stepCount}</TableCell>
      <TableCell sx={{ whiteSpace: "nowrap" }}>
        {plan.lastRunStatus && plan.lastRunAt ? (
          <Stack direction="row" spacing={0.75} alignItems="center">
            <Chip size="small" color={runStatusInfo(plan.lastRunStatus).color} label={runStatusInfo(plan.lastRunStatus).label} />
            <Typography variant="caption" color="text.secondary">
              {timeAgo(plan.lastRunAt)}
            </Typography>
          </Stack>
        ) : (
          <Typography variant="caption" color="text.secondary">
            Never run
          </Typography>
        )}
      </TableCell>
      <TableCell sx={{ whiteSpace: "nowrap" }}>
        <Typography variant="caption" color="text.secondary">
          {timeAgo(plan.updatedAt)}
        </Typography>
      </TableCell>
      {canEdit && (
        <TableCell align="right" sx={{ whiteSpace: "nowrap" }} onClick={(e) => e.stopPropagation()}>
          <Tooltip title={plan.stepCount === 0 ? "Add steps before running" : "Run"}>
            <span>
              <IconButton size="small" color="success" disabled={plan.stepCount === 0} onClick={onRun} aria-label="Run">
                <PlayArrowIcon fontSize="small" />
              </IconButton>
            </span>
          </Tooltip>
          <IconButton size="small" aria-label="More actions" onClick={(e) => setMenuAnchor(e.currentTarget)}>
            <MoreVertIcon fontSize="small" />
          </IconButton>
          <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={closeMenu}>
            <MenuItem
              onClick={() => {
                closeMenu();
                onOpen();
              }}
            >
              Edit
            </MenuItem>
            <MenuItem
              onClick={() => {
                closeMenu();
                onViewRuns();
              }}
            >
              View runs
            </MenuItem>
            <MenuItem
              onClick={() => {
                closeMenu();
                onDelete();
              }}
              sx={{ color: "error.main" }}
            >
              Delete
            </MenuItem>
          </Menu>
        </TableCell>
      )}
    </TableRow>
  );
}

function CreatePlanDialog({
  open,
  busy,
  onClose,
  onCreate,
}: {
  open: boolean;
  busy: boolean;
  onClose: () => void;
  onCreate: (title: string, description: string) => void;
}) {
  const [title, setTitle] = useState("");
  const [description, setDescription] = useState("");

  // Start blank each time the dialog opens.
  useEffect(() => {
    if (open) {
      setTitle("");
      setDescription("");
    }
  }, [open]);

  return (
    <Dialog open={open} onClose={onClose} maxWidth="xs" fullWidth>
      <DialogTitle>New test plan</DialogTitle>
      <DialogContent>
        <Stack spacing={2} mt={0.5}>
          <TextField
            autoFocus
            size="small"
            label="Title"
            required
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter" && title.trim()) onCreate(title, description);
            }}
          />
          <TextField
            size="small"
            label="Description"
            placeholder="Purpose & preconditions (optional)"
            multiline
            minRows={2}
            value={description}
            onChange={(e) => setDescription(e.target.value)}
          />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Cancel</Button>
        <Button variant="contained" disabled={busy || !title.trim()} onClick={() => onCreate(title, description)}>
          Create
        </Button>
      </DialogActions>
    </Dialog>
  );
}
