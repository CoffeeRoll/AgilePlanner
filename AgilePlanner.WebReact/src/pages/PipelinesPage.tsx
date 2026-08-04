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
  Link,
  Menu,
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
  useCreatePipelineMutation,
  useDeletePipelineMutation,
  useGetPipelinesQuery,
  useGetProjectQuery,
  useRunPipelineMutation,
} from "../store/api";
import type { PipelineDto, PipelineRunResultDto } from "../types";
import { canEditProject } from "../permissions";
import { ciStatusInfo, isCiBuilding, isCiFail, isCiPass } from "../ciStatus";
import { parseJenkinsfile } from "../pipelines/jenkinsfile";
import StageLibrary from "../components/StageLibrary";

type LastRunFilter = "all" | "passing" | "failing" | "building" | "unlinked";
type SortKey = "ref" | "name" | "stages" | "lastrun" | "updated";
type ViewMode = "cards" | "table";

/** Text columns default to ascending; numeric/date columns to descending. */
const defaultDescending = (key: SortKey) => key !== "name";

/** Compact relative time ("5m ago") for the CI sync stamp. */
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

/** Stage count from a Jenkinsfile: the parsed model, or a marker count for definitions the visual
 * editor can't represent. */
function stageCount(definition: string): number {
  const model = parseJenkinsfile(definition);
  if (model) return model.stages.length;
  return definition.match(/stage\s*\(/g)?.length ?? 0;
}

const isLinked = (p: PipelineDto) => p.lastRunStatus != null || p.lastRunUrl != null;

/**
 * Browse hub for a project's pipelines: scan each pipeline's name, size, and last CI-run status;
 * filter/sort to find one; run it, open it in CI, edit it, or create a new one. The editor lives
 * on its own route.
 */
export default function PipelinesPage() {
  const projectId = Number(useParams().projectId);
  const navigate = useNavigate();
  const { data: project } = useGetProjectQuery(projectId);
  const { data: pipelines = [], isLoading } = useGetPipelinesQuery(projectId, { skip: !projectId });

  const [createPipeline, { isLoading: creating }] = useCreatePipelineMutation();
  const [deletePipeline] = useDeletePipelineMutation();
  const [runPipeline] = useRunPipelineMutation();

  const canEdit = canEditProject(project);

  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

  const [search, setSearch] = useState("");
  const [lastRunFilter, setLastRunFilter] = useState<LastRunFilter>("all");
  const [sort, setSort] = useState<SortKey>("updated");
  const [descending, setDescending] = useState(true);
  const [view, setView] = useState<ViewMode>(() =>
    (localStorage.getItem("pipelines.view") as ViewMode) || "cards",
  );
  const setViewMode = (v: ViewMode) => {
    setView(v);
    localStorage.setItem("pipelines.view", v);
  };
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
  const [confirmDelete, setConfirmDelete] = useState<PipelineDto | null>(null);
  const [runResult, setRunResult] = useState<PipelineRunResultDto | null>(null);

  // Stage counts parse the Jenkinsfile, so compute them once per list rather than per sort/render.
  const stagesById = useMemo(
    () => new Map(pipelines.map((p) => [p.id, stageCount(p.definition)])),
    [pipelines],
  );
  const stagesOf = (p: PipelineDto) => stagesById.get(p.id) ?? 0;

  const failingCount = pipelines.filter((p) => isCiFail(p.lastRunStatus)).length;
  const unlinkedCount = pipelines.filter((p) => !isLinked(p)).length;

  const shown = useMemo(() => {
    const q = search.trim().toLowerCase();
    const asc = (a: PipelineDto, b: PipelineDto): number => {
      switch (sort) {
        case "ref":
          return a.number - b.number;
        case "name":
          return a.name.localeCompare(b.name);
        case "stages":
          return (stagesById.get(a.id) ?? 0) - (stagesById.get(b.id) ?? 0);
        case "lastrun":
          return (a.lastRunSyncedAt ? Date.parse(a.lastRunSyncedAt) : 0) - (b.lastRunSyncedAt ? Date.parse(b.lastRunSyncedAt) : 0);
        default:
          return Date.parse(a.updatedAt) - Date.parse(b.updatedAt);
      }
    };
    const dir = descending ? -1 : 1;
    return pipelines
      .filter((p) => {
        if (q && !`${p.refCode} ${p.name}`.toLowerCase().includes(q)) return false;
        if (lastRunFilter === "passing" && !isCiPass(p.lastRunStatus)) return false;
        if (lastRunFilter === "failing" && !isCiFail(p.lastRunStatus)) return false;
        if (lastRunFilter === "building" && !isCiBuilding(p.lastRunStatus)) return false;
        if (lastRunFilter === "unlinked" && isLinked(p)) return false;
        return true;
      })
      .sort((a, b) => dir * (asc(a, b) || a.number - b.number));
  }, [pipelines, search, lastRunFilter, sort, descending, stagesById]);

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

  const openEditor = (id: number) => navigate(`/projects/${projectId}/pipelines/${id}`);

  const create = (name: string) => {
    createPipeline({ projectId, name: name.trim() })
      .unwrap()
      .then((p) => {
        setCreatingOpen(false);
        openEditor(p.id);
      })
      .catch(fail);
  };

  const run = (p: PipelineDto) => {
    runPipeline(p.id)
      .unwrap()
      .then(setRunResult)
      .catch((e: unknown) => {
        const data = (e as { data?: unknown })?.data;
        setRunResult({ started: false, message: typeof data === "string" ? data : "The run couldn't be triggered." });
      });
  };

  const doDelete = () => {
    if (!confirmDelete) return;
    deletePipeline(confirmDelete.id)
      .unwrap()
      .then(() => setConfirmDelete(null))
      .catch(fail);
  };

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  const filtered = pipelines.length > 0 && shown.length === 0;

  return (
    <Box>
      <Typography variant="h4">Pipelines</Typography>
      <Typography variant="caption" color="text.secondary">
        CI/CD definitions — linked to the Jenkins jobs that run them and the work they deliver.
      </Typography>
      <Tabs value={tab} onChange={(_, v) => setTab(v)} sx={{ borderBottom: 1, borderColor: "divider", mt: 1, mb: 2 }}>
        <Tab label="Pipelines" />
        <Tab label="Stage library" />
      </Tabs>

      {tab === 1 ? (
        <StageLibrary projectId={projectId} canEdit={canEdit} />
      ) : (
        <>
          {canEdit && (
            <Stack direction="row" justifyContent="flex-end" mb={1.5}>
              <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreatingOpen(true)}>
                New pipeline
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
      ) : pipelines.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography color="text.secondary">
            No pipelines yet.{canEdit ? " Create the first one to start defining your CI/CD." : ""}
          </Typography>
        </Paper>
      ) : (
        <>
          {/* Filter / sort bar */}
          <Stack direction="row" spacing={1.5} flexWrap="wrap" useFlexGap alignItems="center" mb={1.5}>
            <TextField
              size="small"
              placeholder="Search pipelines…"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              sx={{ minWidth: 220, flex: 1 }}
            />
            <TextField
              select
              size="small"
              label="Last CI run"
              value={lastRunFilter}
              onChange={(e) => setLastRunFilter(e.target.value as LastRunFilter)}
              sx={{ minWidth: 150 }}
            >
              <MenuItem value="all">Any</MenuItem>
              <MenuItem value="passing">Passing</MenuItem>
              <MenuItem value="failing">Failing</MenuItem>
              <MenuItem value="building">Building</MenuItem>
              <MenuItem value="unlinked">Not linked</MenuItem>
            </TextField>
            <TextField select size="small" label="Sort" value={sort} onChange={(e) => chooseSort(e.target.value as SortKey)} sx={{ minWidth: 150 }}>
              <MenuItem value="updated">Recently updated</MenuItem>
              <MenuItem value="name">Name</MenuItem>
              <MenuItem value="lastrun">Last run</MenuItem>
              <MenuItem value="stages">Stages</MenuItem>
            </TextField>
            <Box sx={{ flexGrow: 1 }} />
            <ToggleButtonGroup size="small" exclusive value={view} onChange={(_, v) => v && setViewMode(v)} aria-label="View mode">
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
              {pipelines.length} pipeline{pipelines.length === 1 ? "" : "s"}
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
              onClick={() => setLastRunFilter(lastRunFilter === "unlinked" ? "all" : "unlinked")}
            >
              {unlinkedCount} not linked
            </Typography>
          </Stack>

          {filtered ? (
            <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
              <Typography color="text.secondary" gutterBottom>
                No pipelines match these filters.
              </Typography>
              <Button
                size="small"
                onClick={() => {
                  setSearch("");
                  setLastRunFilter("all");
                }}
              >
                Clear filters
              </Button>
            </Paper>
          ) : view === "cards" ? (
            <Box sx={{ display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(280px, 1fr))", gap: 2, alignItems: "stretch" }}>
              {shown.map((pipeline) => (
                <PipelineCard
                  key={pipeline.id}
                  pipeline={pipeline}
                  stages={stagesOf(pipeline)}
                  canEdit={canEdit}
                  onOpen={() => openEditor(pipeline.id)}
                  onRun={() => run(pipeline)}
                  onDelete={() => setConfirmDelete(pipeline)}
                />
              ))}
            </Box>
          ) : (
            <Paper variant="outlined" sx={{ overflowX: "auto" }}>
              <Table size="small" sx={{ minWidth: 760 }}>
                <TableHead>
                  <TableRow>
                    {sortHeader("ref", "Ref")}
                    {sortHeader("name", "Name")}
                    {sortHeader("stages", "Stages", "right")}
                    {sortHeader("lastrun", "Last CI run")}
                    {sortHeader("updated", "Updated")}
                    {canEdit && <TableCell />}
                  </TableRow>
                </TableHead>
                <TableBody>
                  {shown.map((pipeline) => (
                    <PipelineTableRow
                      key={pipeline.id}
                      pipeline={pipeline}
                      stages={stagesOf(pipeline)}
                      canEdit={canEdit}
                      onOpen={() => openEditor(pipeline.id)}
                      onRun={() => run(pipeline)}
                      onDelete={() => setConfirmDelete(pipeline)}
                    />
                  ))}
                </TableBody>
              </Table>
            </Paper>
          )}
        </>
      )}

      <CreatePipelineDialog open={creatingOpen} busy={creating} onClose={() => setCreatingOpen(false)} onCreate={create} />

      <Dialog open={confirmDelete != null} onClose={() => setConfirmDelete(null)} maxWidth="xs" fullWidth>
        <DialogTitle>Delete pipeline?</DialogTitle>
        <DialogContent>
          <Typography variant="body2">
            {confirmDelete?.refCode} “{confirmDelete?.name}” will be removed. The CI job it references
            is not affected.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirmDelete(null)}>Cancel</Button>
          <Button color="error" variant="contained" onClick={doDelete}>
            Delete
          </Button>
        </DialogActions>
      </Dialog>

      <Snackbar
        open={runResult != null}
        autoHideDuration={6000}
        onClose={() => setRunResult(null)}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
        message={
          runResult && (
            <span>
              {runResult.message ?? (runResult.started ? "Build queued." : "The run couldn't be triggered.")}
              {runResult.url && (
                <>
                  {" — "}
                  <Link href={runResult.url} target="_blank" rel="noopener" color="inherit" underline="always">
                    open CI
                  </Link>
                </>
              )}
            </span>
          )
        }
      />
        </>
      )}
    </Box>
  );
}

function PipelineCard({
  pipeline,
  stages,
  canEdit,
  onOpen,
  onRun,
  onDelete,
}: {
  pipeline: PipelineDto;
  stages: number;
  canEdit: boolean;
  onOpen: () => void;
  onRun: () => void;
  onDelete: () => void;
}) {
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);
  const closeMenu = () => setMenuAnchor(null);
  const linked = isLinked(pipeline);

  return (
    <Card variant="outlined" sx={{ display: "flex", flexDirection: "column" }}>
      <CardContent sx={{ flexGrow: 1, cursor: "pointer" }} onClick={onOpen}>
        <Stack direction="row" spacing={1} alignItems="center" mb={1}>
          <Chip size="small" variant="outlined" label={pipeline.refCode} />
          <Typography fontWeight={600} noWrap>
            {pipeline.name}
          </Typography>
        </Stack>
        <Typography variant="caption" color="text.secondary" display="block" mb={0.75}>
          {stages} stage{stages === 1 ? "" : "s"}
        </Typography>
        {pipeline.lastRunStatus ? (
          <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap" useFlexGap>
            <Chip size="small" color={ciStatusInfo(pipeline.lastRunStatus).color} label={ciStatusInfo(pipeline.lastRunStatus).label} />
            {pipeline.lastRunSyncedAt && (
              <Typography variant="caption" color="text.secondary">
                synced {timeAgo(pipeline.lastRunSyncedAt)}
              </Typography>
            )}
          </Stack>
        ) : (
          <Typography variant="caption" color="text.secondary">
            {linked ? "Linked · not built" : "Not linked"}
          </Typography>
        )}
      </CardContent>
      <CardActions sx={{ justifyContent: "space-between" }}>
        {canEdit ? (
          <Tooltip title={linked ? "" : "Link a Jenkins job in the editor's References first"}>
            <span>
              <Button size="small" color="success" startIcon={<PlayArrowIcon />} disabled={!linked} onClick={onRun}>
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
              {pipeline.lastRunUrl && (
                <MenuItem
                  component="a"
                  href={pipeline.lastRunUrl}
                  target="_blank"
                  rel="noopener"
                  onClick={closeMenu}
                >
                  Open in CI
                </MenuItem>
              )}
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

function PipelineTableRow({
  pipeline,
  stages,
  canEdit,
  onOpen,
  onRun,
  onDelete,
}: {
  pipeline: PipelineDto;
  stages: number;
  canEdit: boolean;
  onOpen: () => void;
  onRun: () => void;
  onDelete: () => void;
}) {
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);
  const closeMenu = () => setMenuAnchor(null);
  const linked = isLinked(pipeline);

  return (
    <TableRow hover sx={{ cursor: "pointer" }} onClick={onOpen}>
      <TableCell sx={{ whiteSpace: "nowrap" }}>
        <Chip size="small" variant="outlined" label={pipeline.refCode} />
      </TableCell>
      <TableCell>{pipeline.name}</TableCell>
      <TableCell align="right">{stages}</TableCell>
      <TableCell sx={{ whiteSpace: "nowrap" }}>
        {pipeline.lastRunStatus ? (
          <Stack direction="row" spacing={0.75} alignItems="center">
            <Chip size="small" color={ciStatusInfo(pipeline.lastRunStatus).color} label={ciStatusInfo(pipeline.lastRunStatus).label} />
            {pipeline.lastRunSyncedAt && (
              <Typography variant="caption" color="text.secondary">
                {timeAgo(pipeline.lastRunSyncedAt)}
              </Typography>
            )}
          </Stack>
        ) : (
          <Typography variant="caption" color="text.secondary">
            {linked ? "Not built" : "Not linked"}
          </Typography>
        )}
      </TableCell>
      <TableCell sx={{ whiteSpace: "nowrap" }}>
        <Typography variant="caption" color="text.secondary">
          {timeAgo(pipeline.updatedAt)}
        </Typography>
      </TableCell>
      {canEdit && (
        <TableCell align="right" sx={{ whiteSpace: "nowrap" }} onClick={(e) => e.stopPropagation()}>
          <Tooltip title={linked ? "Run" : "Link a Jenkins job in the editor's References first"}>
            <span>
              <IconButton size="small" color="success" disabled={!linked} onClick={onRun} aria-label="Run">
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
            {pipeline.lastRunUrl && (
              <MenuItem component="a" href={pipeline.lastRunUrl} target="_blank" rel="noopener" onClick={closeMenu}>
                Open in CI
              </MenuItem>
            )}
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

function CreatePipelineDialog({
  open,
  busy,
  onClose,
  onCreate,
}: {
  open: boolean;
  busy: boolean;
  onClose: () => void;
  onCreate: (name: string) => void;
}) {
  const [name, setName] = useState("");

  useEffect(() => {
    if (open) setName("");
  }, [open]);

  return (
    <Dialog open={open} onClose={onClose} maxWidth="xs" fullWidth>
      <DialogTitle>New pipeline</DialogTitle>
      <DialogContent>
        <TextField
          autoFocus
          fullWidth
          size="small"
          label="Name"
          required
          value={name}
          onChange={(e) => setName(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter" && name.trim()) onCreate(name);
          }}
          sx={{ mt: 0.5 }}
        />
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>Cancel</Button>
        <Button variant="contained" disabled={busy || !name.trim()} onClick={() => onCreate(name)}>
          Create
        </Button>
      </DialogActions>
    </Dialog>
  );
}
