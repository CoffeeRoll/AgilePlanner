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
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TableSortLabel,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import MoreVertIcon from "@mui/icons-material/MoreVert";
import LinkIcon from "@mui/icons-material/Link";
import ViewModuleIcon from "@mui/icons-material/ViewModule";
import ViewListIcon from "@mui/icons-material/ViewList";
import {
  useCreateRequirementMutation,
  useDeleteRequirementMutation,
  useGetProjectQuery,
  useGetRequirementsQuery,
} from "../store/api";
import type { RequirementDto } from "../types";
import { canEditProject } from "../permissions";
import { REQUIREMENT_STATUSES, requirementStatusInfo } from "../requirementStatus";
import {
  defaultDescending,
  filterSortRequirements,
  type CoverageFilter,
  type RequirementSortKey,
} from "../requirementBrowse";
import { snippet, timeAgo } from "../format";
import { useListView } from "../hooks/useListView";
import ConfirmDeleteDialog from "../components/ConfirmDeleteDialog";
import { apiErrorMessage } from "../apiError";
import ResponsiveDialog from "../components/ResponsiveDialog";
import FilterBar from "../components/FilterBar";

type SortKey = RequirementSortKey;

/**
 * Browse hub for a project's requirements: scan each document's title, description, status, and
 * coverage (whether anything links to it); filter/sort to find one; open, or create a new one.
 * The editor lives on its own route.
 */
export default function RequirementsPage() {
  const projectId = Number(useParams().projectId);
  const navigate = useNavigate();
  const { data: project } = useGetProjectQuery(projectId);
  const { data: requirements = [], isLoading } = useGetRequirementsQuery(projectId, { skip: !projectId });
  const { t } = useTranslation();

  const [createRequirement, { isLoading: creating }] = useCreateRequirementMutation();
  const [deleteRequirement] = useDeleteRequirementMutation();

  const canEdit = canEditProject(project);

  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(apiErrorMessage(e));

  // Filters / sort.
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [coverage, setCoverage] = useState<CoverageFilter>("all");
  const [sort, setSort] = useState<SortKey>("updated");
  const [descending, setDescending] = useState(true);
  // Choosing a column resets to its natural direction; re-choosing the active one flips it.
  const chooseSort = (key: SortKey) => {
    setSort(key);
    setDescending(defaultDescending(key));
  };
  // Clicking the active column header flips direction; a new column resets to its natural one.
  const toggleSort = (key: SortKey) => {
    if (sort === key) setDescending((d) => !d);
    else chooseSort(key);
  };
  const { view, setViewMode, choosable } = useListView("requirements");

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

  const [confirmDelete, setConfirmDelete] = useState<RequirementDto | null>(null);
  const [creatingOpen, setCreatingOpen] = useState(false);

  const draftCount = requirements.filter((r) => r.status === "draft").length;
  const unlinkedCount = requirements.filter((r) => r.linkCount === 0).length;

  const shown = useMemo(
    () => filterSortRequirements(requirements, { search, status: statusFilter, coverage, sort, descending }),
    [requirements, search, statusFilter, coverage, sort, descending],
  );

  const openEditor = (id: number) => navigate(`/projects/${projectId}/requirements/${id}`);

  const create = (title: string, description: string) => {
    createRequirement({ projectId, title: title.trim(), body: description.trim() || undefined })
      .unwrap()
      .then((created) => {
        setCreatingOpen(false);
        openEditor(created.id);
      })
      .catch(fail);
  };

  const doDelete = () => {
    if (!confirmDelete) return;
    deleteRequirement(confirmDelete.id)
      .unwrap()
      .then(() => setConfirmDelete(null))
      .catch(fail);
  };

  const clearFilters = () => {
    setSearch("");
    setStatusFilter("");
    setCoverage("all");
  };

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>{t("common.loading")}</Typography>
  );

  const filtered = requirements.length > 0 && shown.length === 0;

  return (
    <Box>
      <Typography variant="h4">{t("requirements.title")}</Typography>
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        {t("requirements.intro")}
      </Typography>

      {canEdit && (
        <Stack
          direction="row"
          sx={{
            justifyContent: "flex-end",
            mb: 1.5,
            mt: 1
          }}>
          <Button variant="contained" startIcon={<AddIcon />} onClick={() => setCreatingOpen(true)}>
            {t("requirements.new")}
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
      ) : requirements.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography sx={{
            color: "text.secondary"
          }}>
            {canEdit ? t("requirements.noneCanEdit") : t("requirements.none")}
          </Typography>
        </Paper>
      ) : (
        <>
          {/* Filter / sort bar */}
          <FilterBar
            active={statusFilter !== "" || coverage !== "all"}
            spacing={1.5}
            sx={{ flexWrap: "wrap", alignItems: "center", mb: 1.5 }}
            primary={
              <TextField
                size="small"
                placeholder={t("requirements.search")}
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                sx={{ minWidth: 220, flex: 1 }}
              />
            }>
            <TextField
              select
              size="small"
              label={t("requirements.filter.status")}
              value={statusFilter}
              onChange={(e) => setStatusFilter(e.target.value)}
              sx={{ minWidth: 150 }}
            >
              <MenuItem value="">{t("requirements.filter.anyStatus")}</MenuItem>
              {REQUIREMENT_STATUSES.map((s) => (
                <MenuItem key={s.value} value={s.value}>
                  {t(s.labelKey)}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              select
              size="small"
              label={t("requirements.filter.coverage")}
              value={coverage}
              onChange={(e) => setCoverage(e.target.value as CoverageFilter)}
              sx={{ minWidth: 160 }}
            >
              <MenuItem value="all">{t("requirements.filter.anyCoverage")}</MenuItem>
              <MenuItem value="linked">{t("requirements.filter.linked")}</MenuItem>
              <MenuItem value="none">{t("requirements.filter.notImplemented")}</MenuItem>
            </TextField>
            <TextField
              select
              size="small"
              label={t("requirements.sort.label")}
              value={sort}
              onChange={(e) => chooseSort(e.target.value as SortKey)}
              sx={{ minWidth: 160 }}
            >
              <MenuItem value="updated">{t("requirements.sort.updated")}</MenuItem>
              <MenuItem value="ref">{t("requirements.sort.ref")}</MenuItem>
              <MenuItem value="title">{t("requirements.sort.title")}</MenuItem>
              <MenuItem value="status">{t("requirements.sort.status")}</MenuItem>
              <MenuItem value="links">{t("requirements.sort.links")}</MenuItem>
            </TextField>
            <Box sx={{ flexGrow: 1 }} />
            {choosable && (
              <ToggleButtonGroup
                size="small"
                exclusive
                value={view}
                onChange={(_, v) => v && setViewMode(v)}
                aria-label={t("requirements.view.label")}
              >
                <ToggleButton value="table" aria-label={t("requirements.view.table")}>
                  <Tooltip title={t("requirements.view.table")}>
                    <ViewListIcon fontSize="small" />
                  </Tooltip>
                </ToggleButton>
                <ToggleButton value="cards" aria-label={t("requirements.view.cards")}>
                  <Tooltip title={t("requirements.view.cards")}>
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
              {t("requirements.count", { count: requirements.length })}
            </Typography>
            <Typography
              variant="body2"
              onClick={() => setStatusFilter(statusFilter === "draft" ? "" : "draft")}
              sx={{
                color: "text.secondary",
                cursor: "pointer"
              }}>
              {t("requirements.health.draft", { count: draftCount })}
            </Typography>
            <Typography
              variant="body2"
              color={unlinkedCount ? "warning.main" : "text.secondary"}
              sx={{ cursor: "pointer" }}
              onClick={() => setCoverage(coverage === "none" ? "all" : "none")}
            >
              {t("requirements.health.notImplemented", { count: unlinkedCount })}
            </Typography>
          </Stack>

          {filtered ? (
            <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
              <Typography gutterBottom sx={{
                color: "text.secondary"
              }}>
                {t("requirements.noMatch")}
              </Typography>
              <Button size="small" onClick={clearFilters}>
                {t("requirements.clearFilters")}
              </Button>
            </Paper>
          ) : view === "cards" ? (
            <Box sx={{ display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(280px, 1fr))", gap: 2, alignItems: "stretch" }}>
              {shown.map((requirement) => (
                <RequirementCard
                  key={requirement.id}
                  requirement={requirement}
                  canEdit={canEdit}
                  onOpen={() => openEditor(requirement.id)}
                  onDelete={() => setConfirmDelete(requirement)}
                />
              ))}
            </Box>
          ) : (
            <Paper variant="outlined" sx={{ overflowX: "auto" }}>
              <Table size="small" sx={{ minWidth: 720 }}>
                <TableHead>
                  <TableRow>
                    {sortHeader("ref", t("requirements.columns.ref"))}
                    {sortHeader("title", t("requirements.columns.title"))}
                    {sortHeader("status", t("requirements.columns.status"))}
                    {sortHeader("links", t("requirements.columns.links"), "right")}
                    {sortHeader("updated", t("requirements.columns.updated"))}
                    {canEdit && <TableCell />}
                  </TableRow>
                </TableHead>
                <TableBody>
                  {shown.map((requirement) => (
                    <RequirementTableRow
                      key={requirement.id}
                      requirement={requirement}
                      canEdit={canEdit}
                      onOpen={() => openEditor(requirement.id)}
                      onDelete={() => setConfirmDelete(requirement)}
                    />
                  ))}
                </TableBody>
              </Table>
            </Paper>
          )}
        </>
      )}

      <CreateRequirementDialog
        open={creatingOpen}
        busy={creating}
        onClose={() => setCreatingOpen(false)}
        onCreate={create}
      />

      <ConfirmDeleteDialog
        open={confirmDelete != null}
        title={t("requirements.delete.title")}
        onCancel={() => setConfirmDelete(null)}
        onConfirm={doDelete}
      >
        {t("requirements.delete.body", { ref: confirmDelete?.refCode, title: confirmDelete?.title })}
      </ConfirmDeleteDialog>
    </Box>
  );
}

function CreateRequirementDialog({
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
      <DialogTitle>{t("requirements.new")}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{
          mt: 0.5
        }}>
          <TextField
            autoFocus
            size="small"
            label={t("requirements.fields.title")}
            required
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter" && title.trim()) onCreate(title, description);
            }}
          />
          <TextField
            size="small"
            label={t("requirements.fields.description")}
            placeholder={t("requirements.create.descriptionHint")}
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
          {t("requirements.create.submit")}
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  );
}

function RequirementTableRow({
  requirement,
  canEdit,
  onOpen,
  onDelete,
}: {
  requirement: RequirementDto;
  canEdit: boolean;
  onOpen: () => void;
  onDelete: () => void;
}) {
  const { t } = useTranslation();
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);
  const closeMenu = () => setMenuAnchor(null);
  const status = requirementStatusInfo(requirement.status);

  return (
    <TableRow hover sx={{ cursor: "pointer" }} onClick={onOpen}>
      <TableCell sx={{ whiteSpace: "nowrap" }}>
        <Chip size="small" variant="outlined" label={requirement.refCode} />
      </TableCell>
      <TableCell>{requirement.title}</TableCell>
      <TableCell>
        <Chip size="small" color={status.color} label={status.label} />
      </TableCell>
      <TableCell align="right">
        {requirement.linkCount > 0 ? (
          requirement.linkCount
        ) : (
          <Typography variant="caption" sx={{
            color: "warning.main"
          }}>
            {t("requirements.linksNone")}
          </Typography>
        )}
      </TableCell>
      <TableCell sx={{ whiteSpace: "nowrap" }}>
        <Typography variant="caption" sx={{
          color: "text.secondary"
        }}>
          {timeAgo(requirement.updatedAt)}
        </Typography>
      </TableCell>
      {canEdit && (
        <TableCell align="right" sx={{ whiteSpace: "nowrap" }} onClick={(e) => e.stopPropagation()}>
          <IconButton size="small" aria-label={t("requirements.actions.more")} onClick={(e) => setMenuAnchor(e.currentTarget)}>
            <MoreVertIcon fontSize="small" />
          </IconButton>
          <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={closeMenu}>
            <MenuItem
              onClick={() => {
                closeMenu();
                onOpen();
              }}
            >
              {t("requirements.actions.edit")}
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

function RequirementCard({
  requirement,
  canEdit,
  onOpen,
  onDelete,
}: {
  requirement: RequirementDto;
  canEdit: boolean;
  onOpen: () => void;
  onDelete: () => void;
}) {
  const { t } = useTranslation();
  const [menuAnchor, setMenuAnchor] = useState<HTMLElement | null>(null);
  const closeMenu = () => setMenuAnchor(null);
  const status = requirementStatusInfo(requirement.status);
  const desc = snippet(requirement.body);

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
          <Chip size="small" variant="outlined" label={requirement.refCode} />
          <Typography noWrap sx={{
            fontWeight: 600
          }}>
            {requirement.title}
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
          {desc || t("requirements.noDescription")}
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
          <Stack direction="row" spacing={0.5} sx={{
            alignItems: "center"
          }}>
            <LinkIcon color={requirement.linkCount ? "inherit" : "disabled"} sx={{
              fontSize: "inherit"
            }} />
            <Typography variant="caption" color={requirement.linkCount ? "text.secondary" : "warning.main"}>
              {requirement.linkCount > 0 ? t("requirements.links", { count: requirement.linkCount }) : t("requirements.noLinks")}
            </Typography>
          </Stack>
        </Stack>
        <Typography variant="caption" sx={{
          color: "text.secondary"
        }}>
          {t("requirements.updated", { when: timeAgo(requirement.updatedAt) })}
        </Typography>
      </CardContent>
      <CardActions sx={{ justifyContent: "space-between" }}>
        <Button size="small" onClick={onOpen}>
          {canEdit ? t("requirements.actions.open") : t("requirements.actions.view")}
        </Button>
        {canEdit && (
          <>
            <IconButton size="small" aria-label={t("requirements.actions.more")} onClick={(e) => setMenuAnchor(e.currentTarget)}>
              <MoreVertIcon fontSize="small" />
            </IconButton>
            <Menu anchorEl={menuAnchor} open={Boolean(menuAnchor)} onClose={closeMenu}>
              <MenuItem
                onClick={() => {
                  closeMenu();
                  onOpen();
                }}
              >
                {t("requirements.actions.edit")}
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
