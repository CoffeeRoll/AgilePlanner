import { useMemo, useState } from "react";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { useTranslation } from "react-i18next";
import { useNavigate, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Card,
  CardActions,
  CardContent,
  Chip,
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
import { defaultDescending, filterSortPlans, type LastRunFilter, type PlanSortKey } from "../testPlanBrowse";
import StepSetsLibrary from "../components/StepSetsLibrary";
import { snippet, timeAgo } from "../format";
import { useListView } from "../hooks/useListView";
import ConfirmDeleteDialog from "../components/ConfirmDeleteDialog";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "../components/ResponsiveDialog";
import FilterBar from "../components/FilterBar";

type SortKey = PlanSortKey;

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
  const { t } = useTranslation();

  const [createTestPlan, { isLoading: creating }] = useCreateTestPlanMutation();
  const [deleteTestPlan] = useDeleteTestPlanMutation();
  const [startRun] = useStartTestRunMutation();

  const canEdit = canEditProject(project);

  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(apiErrorMessage(e));

  // Filters / sort / view.
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [lastRunFilter, setLastRunFilter] = useState<LastRunFilter>("all");
  const [sort, setSort] = useState<SortKey>("updated");
  const [descending, setDescending] = useState(true);
  const { view, setViewMode, choosable } = useListView("testplans");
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

  const failingCount = testPlans.filter((plan) => plan.lastRunStatus === "failed").length;
  const neverRunCount = testPlans.filter((plan) => plan.runCount === 0).length;

  const shown = useMemo(
    () => filterSortPlans(testPlans, { search, status: statusFilter, lastRun: lastRunFilter, sort, descending }),
    [testPlans, search, statusFilter, lastRunFilter, sort, descending],
  );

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

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );

  const filtered = testPlans.length > 0 && shown.length === 0;

  return (
    <Box>
      <Typography variant="h4">{t("testPlans.title")}</Typography>
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {t("testPlans.intro")}
      </Typography>
      <Tabs value={tab} onChange={(_, v) => setTab(v)} sx={{ borderBottom: 1, borderColor: "divider", mt: 1, mb: 2 }}>
        <Tab label={t("testPlans.tabs.plans")} />
        <Tab label={t("testPlans.tabs.sets")} />
      </Tabs>

      {tab === 1 ? (
        <StepSetsLibrary projectId={projectId} canEdit={canEdit} />
      ) : (
        <>
          {canEdit && (
            <Stack
              direction="row"
              sx={{
                justifyContent: "flex-end",
                mb: 1.5
              }}>
              <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreatingOpen(true)}>
                {t("testPlans.new")}
              </Button>
            </Stack>
          )}

          {error && (
            <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
              {error}
            </Alert>
          )}

          {isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("common.loading")}</Typography>
      ) : testPlans.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography sx={{
            color: "text.secondary"
          }}>
            {canEdit ? t("testPlans.noneCanEdit") : t("testPlans.none")}
          </Typography>
        </Paper>
      ) : (
        <>
          {/* Filter / sort bar */}
          <FilterBar
            active={statusFilter !== "" || lastRunFilter !== "all"}
            spacing={1.5}
            sx={{ flexWrap: "wrap", alignItems: "center", mb: 1.5 }}
            primary={
              <TextField
                size="small"
                placeholder={t("testPlans.search")}
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                sx={{ minWidth: 220, flex: 1 }}
              />
            }>
            <TextField select size="small" label={t("testPlans.filter.status")} value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)} sx={{ minWidth: 150 }}>
              <MenuItem value="">{t("testPlans.filter.anyStatus")}</MenuItem>
              {PLAN_STATUSES.map((s) => (
                <MenuItem key={s.value} value={s.value}>
                  {t(s.labelKey)}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              select
              size="small"
              label={t("testPlans.filter.lastRun")}
              value={lastRunFilter}
              onChange={(e) => setLastRunFilter(e.target.value as LastRunFilter)}
              sx={{ minWidth: 140 }}
            >
              <MenuItem value="all">{t("testPlans.filter.anyLastRun")}</MenuItem>
              <MenuItem value="passing">{t("testPlans.filter.passing")}</MenuItem>
              <MenuItem value="failing">{t("testPlans.filter.failing")}</MenuItem>
              <MenuItem value="never">{t("testPlans.filter.never")}</MenuItem>
            </TextField>
            <TextField select size="small" label={t("testPlans.sort.label")} value={sort} onChange={(e) => chooseSort(e.target.value as SortKey)} sx={{ minWidth: 150 }}>
              <MenuItem value="updated">{t("testPlans.sort.updated")}</MenuItem>
              <MenuItem value="title">{t("testPlans.sort.title")}</MenuItem>
              <MenuItem value="lastrun">{t("testPlans.sort.lastRun")}</MenuItem>
              <MenuItem value="status">{t("testPlans.sort.status")}</MenuItem>
            </TextField>
            <Box sx={{ flexGrow: 1 }} />
            {choosable && (
              <ToggleButtonGroup
                size="small"
                exclusive
                value={view}
                onChange={(_, v) => v && setViewMode(v)}
                aria-label={t("testPlans.view.label")}
              >
                <ToggleButton value="table" aria-label={t("testPlans.view.table")}>
                  <Tooltip title={t("testPlans.view.table")}>
                    <ViewListIcon fontSize="small" />
                  </Tooltip>
                </ToggleButton>
                <ToggleButton value="cards" aria-label={t("testPlans.view.cards")}>
                  <Tooltip title={t("testPlans.view.cards")}>
                    <ViewModuleIcon fontSize="small" />
                  </Tooltip>
                </ToggleButton>
              </ToggleButtonGroup>
            )}
          </FilterBar>

          {/* Health strip - clickable quick-filters. */}
          <Stack
            direction="row"
            spacing={2}
            useFlexGap
            sx={{
              flexWrap: "wrap",
              mb: 2
            }}>
            <Typography variant="body2" sx={{
              color: "text.secondary"
            }}>
              {t("testPlans.count", { count: testPlans.length })}
            </Typography>
            <Typography
              variant="body2"
              color={failingCount ? "error.main" : "text.secondary"}
              sx={{ cursor: "pointer" }}
              onClick={() => setLastRunFilter(lastRunFilter === "failing" ? "all" : "failing")}
            >
              {t("testPlans.health.failing", { count: failingCount })}
            </Typography>
            <Typography
              variant="body2"
              onClick={() => setLastRunFilter(lastRunFilter === "never" ? "all" : "never")}
              sx={{
                color: "text.secondary",
                cursor: "pointer"
              }}>
              {t("testPlans.health.neverRun", { count: neverRunCount })}
            </Typography>
          </Stack>

          {filtered ? (
            <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
              <Typography gutterBottom sx={{
                color: "text.secondary"
              }}>
                {t("testPlans.noMatch")}
              </Typography>
              <Button
                size="small"
                onClick={() => {
                  setSearch("");
                  setStatusFilter("");
                  setLastRunFilter("all");
                }}
              >
                {t("testPlans.clearFilters")}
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
                    {sortHeader("ref", t("testPlans.columns.ref"))}
                    {sortHeader("title", t("testPlans.columns.title"))}
                    {sortHeader("status", t("testPlans.columns.status"))}
                    {sortHeader("steps", t("testPlans.columns.steps"), "right")}
                    {sortHeader("lastrun", t("testPlans.columns.lastRun"))}
                    {sortHeader("updated", t("testPlans.columns.updated"))}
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

      <ConfirmDeleteDialog
        open={confirmDelete != null}
        title={t("testPlans.delete.title")}
        onCancel={() => setConfirmDelete(null)}
        onConfirm={doDelete}
      >
        {t("testPlans.delete.body", { ref: confirmDelete?.refCode, title: confirmDelete?.title })}
      </ConfirmDeleteDialog>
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
  const { t } = useTranslation();
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);
  const closeMenu = () => setMenuAnchor(null);
  const status = planStatusInfo(plan.status);
  const desc = snippet(plan.body);

  return (
    <Card variant="outlined" sx={{ display: "flex", flexDirection: "column" }}>
      <CardContent sx={{ flexGrow: 1, cursor: "pointer" }} onClick={onOpen}>
        <Stack
          direction="row"
          spacing={1}
          sx={{
            alignItems: "center",
            mb: 0.5
          }}>
          <Chip size="small" variant="outlined" label={plan.refCode} />
          <Typography noWrap sx={{
            fontWeight: 600
          }}>
            {plan.title}
          </Typography>
        </Stack>
        <Typography
          variant="body2"
          sx={{
            color: "text.secondary",
            mb: 1.5,
            minHeight: 40,
            display: "-webkit-box",
            WebkitLineClamp: 2,
            WebkitBoxOrient: "vertical",
            overflow: "hidden"
          }}>
          {desc || t("testPlans.noDescription")}
        </Typography>
        <Stack
          direction="row"
          spacing={1}
          useFlexGap
          sx={{
            alignItems: "center",
            flexWrap: "wrap",
            mb: 0.5
          }}>
          <Chip size="small" color={status.color} label={status.label} />
          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            {t("testPlans.steps", { count: plan.stepCount })}
          </Typography>
        </Stack>
        <Typography variant="caption" sx={{
          color: "text.secondary"
        }}>
          {plan.lastRunStatus && plan.lastRunAt
            ? t("testPlans.lastRun", { status: runStatusInfo(plan.lastRunStatus).label, when: timeAgo(plan.lastRunAt) })
            : t("testPlans.neverRun")}
        </Typography>
      </CardContent>
      <CardActions sx={{ justifyContent: "space-between" }}>
        {canEdit ? (
          <Tooltip title={plan.stepCount === 0 ? t("testPlans.addStepsFirst") : ""}>
            <span>
              <Button size="small" color="success" startIcon={<PlayArrowIcon />} disabled={plan.stepCount === 0} onClick={onRun}>
                {t("testPlans.actions.run")}
              </Button>
            </span>
          </Tooltip>
        ) : (
          <Button size="small" onClick={onOpen}>
            {t("testPlans.actions.view")}
          </Button>
        )}
        {canEdit && (
          <>
            <IconButton size="small" aria-label={t("testPlans.actions.more")} onClick={(e) => setMenuAnchor(e.currentTarget)}>
              <MoreVertIcon fontSize="small" />
            </IconButton>
            <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={closeMenu}>
              <MenuItem
                onClick={() => {
                  closeMenu();
                  onOpen();
                }}
              >
                {t("testPlans.actions.edit")}
              </MenuItem>
              <MenuItem
                onClick={() => {
                  closeMenu();
                  onViewRuns();
                }}
              >
                {t("testPlans.actions.viewRuns")}
              </MenuItem>
              <MenuItem
                onClick={() => {
                  closeMenu();
                  onDelete();
                }}
                sx={{ color: "error.main" }}
              >
                {t("common.delete")}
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
  const { t } = useTranslation();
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
          <Stack direction="row" spacing={0.75} sx={{
            alignItems: "center"
          }}>
            <Chip size="small" color={runStatusInfo(plan.lastRunStatus).color} label={runStatusInfo(plan.lastRunStatus).label} />
            <Typography variant="caption" sx={{
              color: "text.secondary"
            }}>
              {timeAgo(plan.lastRunAt)}
            </Typography>
          </Stack>
        ) : (
          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            {t("testPlans.neverRun")}
          </Typography>
        )}
      </TableCell>
      <TableCell sx={{ whiteSpace: "nowrap" }}>
        <Typography variant="caption" sx={{
          color: "text.secondary"
        }}>
          {timeAgo(plan.updatedAt)}
        </Typography>
      </TableCell>
      {canEdit && (
        <TableCell align="right" sx={{ whiteSpace: "nowrap" }} onClick={(e) => e.stopPropagation()}>
          <Tooltip title={plan.stepCount === 0 ? t("testPlans.addStepsFirst") : t("testPlans.actions.run")}>
            <span>
              <IconButton size="small" color="success" disabled={plan.stepCount === 0} onClick={onRun} aria-label={t("testPlans.actions.run")}>
                <PlayArrowIcon fontSize="small" />
              </IconButton>
            </span>
          </Tooltip>
          <IconButton size="small" aria-label={t("testPlans.actions.more")} onClick={(e) => setMenuAnchor(e.currentTarget)}>
            <MoreVertIcon fontSize="small" />
          </IconButton>
          <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={closeMenu}>
            <MenuItem
              onClick={() => {
                closeMenu();
                onOpen();
              }}
            >
              {t("testPlans.actions.edit")}
            </MenuItem>
            <MenuItem
              onClick={() => {
                closeMenu();
                onViewRuns();
              }}
            >
              {t("testPlans.actions.viewRuns")}
            </MenuItem>
            <MenuItem
              onClick={() => {
                closeMenu();
                onDelete();
              }}
              sx={{ color: "error.main" }}
            >
              {t("common.delete")}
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
  const { t } = useTranslation();

  // Start blank each time the dialog opens.
  useAdjustOnChange([open], () => {
    if (open) {
      setTitle("");
      setDescription("");
    }
  });

  return (
    <ResponsiveDialog open={open} onClose={onClose} maxWidth="xs" fullWidth>
      <DialogTitle>{t("testPlans.new")}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{
          mt: 0.5
        }}>
          <TextField
            autoFocus
            size="small"
            label={t("testPlans.fields.title")}
            required
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter" && title.trim()) onCreate(title, description);
            }}
          />
          <TextField
            size="small"
            label={t("testPlans.fields.description")}
            placeholder={t("testPlans.create.descriptionHint")}
            multiline
            minRows={2}
            value={description}
            onChange={(e) => setDescription(e.target.value)}
          />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t("common.cancel")}</Button>
        <Button variant="contained" disabled={busy || !title.trim()} onClick={() => onCreate(title, description)}>
          {t("testPlans.create.submit")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}
