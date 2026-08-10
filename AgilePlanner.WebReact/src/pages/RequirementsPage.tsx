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

type SortKey = RequirementSortKey;
type ViewMode = "cards" | "table";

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

  const [createRequirement, { isLoading: creating }] = useCreateRequirementMutation();
  const [deleteRequirement] = useDeleteRequirementMutation();

  const canEdit = canEditProject(project);

  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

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
  const [view, setView] = useState<ViewMode>(() =>
    (localStorage.getItem("requirements.view") as ViewMode) || "cards",
  );
  const setViewMode = (v: ViewMode) => {
    setView(v);
    localStorage.setItem("requirements.view", v);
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
    }}>Loading…</Typography>
  );

  const filtered = requirements.length > 0 && shown.length === 0;

  return (
    <Box>
      <Typography variant="h4">Requirements</Typography>
      <Typography variant="caption" sx={{
        color: "text.secondary"
      }}>
        What must be built — linked to the docs that describe it and the work that implements it.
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
            New requirement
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
        }}>Loading…</Typography>
      ) : requirements.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography sx={{
            color: "text.secondary"
          }}>
            No requirements yet.{canEdit ? " Create the first one to start capturing what must be built." : ""}
          </Typography>
        </Paper>
      ) : (
        <>
          {/* Filter / sort bar */}
          <Stack
            direction="row"
            spacing={1.5}
            useFlexGap
            sx={{
              flexWrap: "wrap",
              alignItems: "center",
              mb: 1.5
            }}>
            <TextField
              size="small"
              placeholder="Search requirements…"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              sx={{ minWidth: 220, flex: 1 }}
            />
            <TextField
              select
              size="small"
              label="Status"
              value={statusFilter}
              onChange={(e) => setStatusFilter(e.target.value)}
              sx={{ minWidth: 150 }}
            >
              <MenuItem value="">Any status</MenuItem>
              {REQUIREMENT_STATUSES.map((s) => (
                <MenuItem key={s.value} value={s.value}>
                  {s.label}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              select
              size="small"
              label="Coverage"
              value={coverage}
              onChange={(e) => setCoverage(e.target.value as CoverageFilter)}
              sx={{ minWidth: 160 }}
            >
              <MenuItem value="all">Any</MenuItem>
              <MenuItem value="linked">Has links</MenuItem>
              <MenuItem value="none">Not implemented</MenuItem>
            </TextField>
            <TextField
              select
              size="small"
              label="Sort"
              value={sort}
              onChange={(e) => chooseSort(e.target.value as SortKey)}
              sx={{ minWidth: 160 }}
            >
              <MenuItem value="updated">Recently updated</MenuItem>
              <MenuItem value="ref">Ref</MenuItem>
              <MenuItem value="title">Title</MenuItem>
              <MenuItem value="status">Status</MenuItem>
              <MenuItem value="links">Links</MenuItem>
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
              {requirements.length} requirement{requirements.length === 1 ? "" : "s"}
            </Typography>
            <Typography
              variant="body2"
              onClick={() => setStatusFilter(statusFilter === "draft" ? "" : "draft")}
              sx={{
                color: "text.secondary",
                cursor: "pointer"
              }}>
              {draftCount} draft
            </Typography>
            <Typography
              variant="body2"
              color={unlinkedCount ? "warning.main" : "text.secondary"}
              sx={{ cursor: "pointer" }}
              onClick={() => setCoverage(coverage === "none" ? "all" : "none")}
            >
              {unlinkedCount} not implemented
            </Typography>
          </Stack>

          {filtered ? (
            <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
              <Typography gutterBottom sx={{
                color: "text.secondary"
              }}>
                No requirements match these filters.
              </Typography>
              <Button size="small" onClick={clearFilters}>
                Clear filters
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
                    {sortHeader("ref", "Ref")}
                    {sortHeader("title", "Title")}
                    {sortHeader("status", "Status")}
                    {sortHeader("links", "Links", "right")}
                    {sortHeader("updated", "Updated")}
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

      <Dialog open={confirmDelete != null} onClose={() => setConfirmDelete(null)} maxWidth="xs" fullWidth>
        <DialogTitle>Delete requirement?</DialogTitle>
        <DialogContent>
          <Typography variant="body2">
            {confirmDelete?.refCode} “{confirmDelete?.title}” will be removed. Work items that
            reference it keep their link, but it will no longer resolve.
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

  // Start blank each time the dialog opens.
  useEffect(() => {
    if (open) {
      setTitle("");
      setDescription("");
    }
  }, [open]);

  return (
    <Dialog open={open} onClose={onClose} maxWidth="xs" fullWidth>
      <DialogTitle>New requirement</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{
          mt: 0.5
        }}>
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
            placeholder="What must be built (optional — markdown)"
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
            none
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
          {desc || "No description yet."}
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
              {requirement.linkCount > 0 ? `${requirement.linkCount} link${requirement.linkCount === 1 ? "" : "s"}` : "no links"}
            </Typography>
          </Stack>
        </Stack>
        <Typography variant="caption" sx={{
          color: "text.secondary"
        }}>
          updated {timeAgo(requirement.updatedAt)}
        </Typography>
      </CardContent>
      <CardActions sx={{ justifyContent: "space-between" }}>
        <Button size="small" onClick={onOpen}>
          {canEdit ? "Open" : "View"}
        </Button>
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
