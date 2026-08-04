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
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import MoreVertIcon from "@mui/icons-material/MoreVert";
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

type LastRunFilter = "all" | "passing" | "failing" | "never";
type SortKey = "updated" | "title" | "lastrun" | "status";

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

  // Filters / sort.
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [lastRunFilter, setLastRunFilter] = useState<LastRunFilter>("all");
  const [sort, setSort] = useState<SortKey>("updated");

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
    return testPlans
      .filter((t) => {
        if (q && !`${t.refCode} ${t.title} ${t.body}`.toLowerCase().includes(q)) return false;
        if (statusFilter && t.status !== statusFilter) return false;
        if (lastRunFilter === "passing" && t.lastRunStatus !== "passed") return false;
        if (lastRunFilter === "failing" && t.lastRunStatus !== "failed") return false;
        if (lastRunFilter === "never" && t.runCount !== 0) return false;
        return true;
      })
      .sort((a, b) => {
        switch (sort) {
          case "title":
            return a.title.localeCompare(b.title);
          case "status":
            return statusRank(a.status) - statusRank(b.status) || a.title.localeCompare(b.title);
          case "lastrun":
            // Most recent first; never-run last.
            return (b.lastRunAt ? Date.parse(b.lastRunAt) : 0) - (a.lastRunAt ? Date.parse(a.lastRunAt) : 0);
          default:
            return Date.parse(b.updatedAt) - Date.parse(a.updatedAt);
        }
      });
  }, [testPlans, search, statusFilter, lastRunFilter, sort]);

  const openEditor = (id: number) => navigate(`/projects/${projectId}/testplans/${id}`);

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

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  const filtered = testPlans.length > 0 && shown.length === 0;

  return (
    <Box>
      <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1} mb={2}>
        <Box>
          <Typography variant="h4">Test plans</Typography>
          <Typography variant="caption" color="text.secondary">
            Step-by-step procedures — run them and record every step's outcome.
          </Typography>
        </Box>
        {canEdit && (
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreatingOpen(true)}>
            New test plan
          </Button>
        )}
      </Stack>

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
            <TextField select size="small" label="Sort" value={sort} onChange={(e) => setSort(e.target.value as SortKey)} sx={{ minWidth: 150 }}>
              <MenuItem value="updated">Recently updated</MenuItem>
              <MenuItem value="title">Title</MenuItem>
              <MenuItem value="lastrun">Last run</MenuItem>
              <MenuItem value="status">Status</MenuItem>
            </TextField>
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
          ) : (
            <Box sx={{ display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(280px, 1fr))", gap: 2, alignItems: "stretch" }}>
              {shown.map((plan) => (
                <PlanCard
                  key={plan.id}
                  plan={plan}
                  canEdit={canEdit}
                  onOpen={() => openEditor(plan.id)}
                  onRun={() => runPlan(plan)}
                  onDelete={() => setConfirmDelete(plan)}
                />
              ))}
            </Box>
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
    </Box>
  );
}

function PlanCard({
  plan,
  canEdit,
  onOpen,
  onRun,
  onDelete,
}: {
  plan: TestPlanDto;
  canEdit: boolean;
  onOpen: () => void;
  onRun: () => void;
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
