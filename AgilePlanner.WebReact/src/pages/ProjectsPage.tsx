import { useState } from "react";
import { Link as RouterLink } from "react-router-dom";
import {
  Box,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  List,
  ListItemButton,
  ListItemText,

  Paper,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import ViewKanbanIcon from "@mui/icons-material/ViewKanban";
import SettingsIcon from "@mui/icons-material/Settings";
import ListAltIcon from "@mui/icons-material/ListAlt";
import AccountTreeIcon from "@mui/icons-material/AccountTree";
import DirectionsRunIcon from "@mui/icons-material/DirectionsRun";
import BarChartIcon from "@mui/icons-material/BarChart";
import StyleIcon from "@mui/icons-material/Style";
import ViewTimelineIcon from "@mui/icons-material/ViewTimeline";
import AccountBalanceIcon from "@mui/icons-material/AccountBalance";
import {
  useCreateProjectMutation,
  useGetBoardsByProjectQuery,
  useGetMeQuery,
  useGetMembersQuery,
  useGetProjectsQuery,
  useGetSprintsQuery,
} from "../store/api";
import { ProjectRole, ProjectType, type ProjectDto } from "../types";
import { projectTypeLabel } from "../labels";
import { PROJECT_TYPE_INFO, projectFeatures } from "../features";
import ActiveSprintProgress from "../components/ActiveSprintProgress";
import UserAvatar from "../components/UserAvatar";

/** Master/detail: assigned projects on the left, summary of the selected one on the right. */
export default function ProjectsPage() {
  const { data: projects = [], isLoading } = useGetProjectsQuery();
  const { data: me } = useGetMeQuery();
  const [createProject, { isLoading: creating }] = useCreateProjectMutation();

  // System admins hold both creator permissions implicitly.
  const canCreateProject = me?.isSystemAdmin || me?.isProjectCreator;
  const canCreateProgram = me?.isSystemAdmin || me?.isProgramCreator;

  const [selectedId, setSelectedId] = useState<number | null>(null);
  const selected = projects.find((p) => p.id === selectedId) ?? projects[0] ?? null;

  const [open, setOpen] = useState(false);
  const [creatingProgram, setCreatingProgram] = useState(false);
  const [step, setStep] = useState<"type" | "details">("type");
  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [key, setKey] = useState("");
  // Generic is the default: every feature stays available as optional.
  const [type, setType] = useState<ProjectType>(ProjectType.Generic);
  const [error, setError] = useState<string | null>(null);

  // Programs skip the type-template picker (there's only one kind); projects start at it.
  const openDialog = (asProgram: boolean) => {
    setError(null);
    setCreatingProgram(asProgram);
    setType(asProgram ? ProjectType.Program : ProjectType.Generic);
    setStep(asProgram ? "details" : "type");
    setOpen(true);
  };

  const submit = async () => {
    if (!name.trim()) return;
    try {
      const created = await createProject({
        name: name.trim(),
        description: description || null,
        key: key.trim() || null,
        type,
      }).unwrap();
      setSelectedId(created.id);
      setName("");
      setDescription("");
      setKey("");
      setOpen(false);
    } catch (e) {
      setError((e as { data?: string })?.data || "Couldn't create it.");
    }
  };

  return (
    <Box>
      <Stack direction="row" justifyContent="space-between" alignItems="center" mb={2}>
        <Typography variant="h4">Projects</Typography>
        <Stack direction="row" spacing={1}>
          {canCreateProgram && (
            <Button variant="outlined" startIcon={<AccountBalanceIcon />} onClick={() => openDialog(true)}>
              New program
            </Button>
          )}
          {canCreateProject && (
            <Button variant="contained" startIcon={<AddIcon />} onClick={() => openDialog(false)}>
              New project
            </Button>
          )}
        </Stack>
      </Stack>

      {isLoading ? (
        <Typography color="text.secondary">Loading…</Typography>
      ) : projects.length === 0 ? (
        <Typography color="text.secondary">No projects yet. Create your first one.</Typography>
      ) : (
        <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "320px 1fr" }, gap: 2, alignItems: "start" }}>
          {/* Project list */}
          <Paper variant="outlined" sx={{ maxHeight: "calc(100vh - 200px)", overflowY: "auto" }}>
            <List dense disablePadding>
              {projects.map((p) => (
                <ListItemButton
                  key={p.id}
                  selected={selected?.id === p.id}
                  onClick={() => setSelectedId(p.id)}
                  sx={{ py: 1 }}
                >
                  <ListItemText
                    primary={
                      <Stack direction="row" spacing={1} alignItems="center">
                        <Chip size="small" variant="outlined" label={p.key} />
                        <Typography fontWeight={600} noWrap>
                          {p.name}
                        </Typography>
                      </Stack>
                    }
                    secondary={projectTypeLabel(p.type)}
                  />
                </ListItemButton>
              ))}
            </List>
          </Paper>

          {/* Summary */}
          {selected ? <ProjectSummary project={selected} /> : <Box />}
        </Box>
      )}

      <Dialog open={open} onClose={() => setOpen(false)} fullWidth maxWidth="sm">
        <DialogTitle>
          {creatingProgram ? "New program" : step === "type" ? "What kind of project is this?" : "New project"}
        </DialogTitle>
        <DialogContent>
          {creatingProgram && (
            <Typography variant="body2" color="text.secondary" mb={1.5} mt={1}>
              A program is a planning and visibility environment. It parents projects and other
              programs, plans Program Epics and Milestones on a master timeline, and rolls up child
              progress on its dashboard.
            </Typography>
          )}
          {step === "type" ? (
            <Stack spacing={1} mt={1}>
              {PROJECT_TYPE_INFO.map((info) => (
                <Paper
                  key={info.type}
                  variant="outlined"
                  onClick={() => setType(info.type)}
                  sx={{
                    p: 1.5,
                    cursor: "pointer",
                    borderColor: type === info.type ? "primary.main" : undefined,
                    borderWidth: type === info.type ? 2 : 1,
                    bgcolor: type === info.type ? "board.highlight" : undefined,
                  }}
                >
                  <Stack direction="row" spacing={1} alignItems="center">
                    <Typography fontWeight={600}>{info.title}</Typography>
                    {info.type === ProjectType.Generic && <Chip size="small" label="Recommended default" />}
                  </Stack>
                  <Typography variant="body2" color="text.secondary">
                    {info.description}
                  </Typography>
                  <Typography variant="caption" color="text.secondary">
                    {info.features}
                  </Typography>
                </Paper>
              ))}
            </Stack>
          ) : (
            <Stack spacing={2} mt={1}>
              {!creatingProgram && (
                <Stack direction="row" spacing={1} alignItems="center">
                  <Chip size="small" label={projectTypeLabel(type)} />
                  <Button size="small" onClick={() => setStep("type")}>
                    Change type
                  </Button>
                </Stack>
              )}
              <TextField label="Name" value={name} onChange={(e) => setName(e.target.value)} autoFocus required />
              <TextField
                label="Key"
                value={key}
                onChange={(e) => setKey(e.target.value.toUpperCase())}
                placeholder="Auto-generated from the name"
                helperText="Short code used in task references, e.g. AGP → AGP-42"
                slotProps={{ htmlInput: { maxLength: 6 } }}
              />
              <TextField label="Description" value={description} onChange={(e) => setDescription(e.target.value)} multiline />
              <Typography variant="caption" color="text.secondary">
                {creatingProgram
                  ? "You'll add child projects and plan the timeline once it's created."
                  : "A board with starter columns for this type is created automatically. The type is a starting template — every feature can be toggled later in Settings."}
              </Typography>
              {error && (
                <Typography variant="caption" color="error">
                  {error}
                </Typography>
              )}
            </Stack>
          )}
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setOpen(false)}>Cancel</Button>
          {step === "type" ? (
            <Button variant="contained" onClick={() => setStep("details")}>
              Next
            </Button>
          ) : (
            <Button variant="contained" onClick={submit} disabled={creating || !name.trim()}>
              Create
            </Button>
          )}
        </DialogActions>
      </Dialog>
    </Box>
  );
}

function ProjectSummary({ project }: { project: ProjectDto }) {
  const { data: boards = [] } = useGetBoardsByProjectQuery(project.id);
  const { data: sprints = [] } = useGetSprintsQuery(project.id);
  const { data: members = [] } = useGetMembersQuery(project.id);

  const isAdmin = project.myRole === ProjectRole.Admin;
  const isProgram = project.type === ProjectType.Program;
  const features = projectFeatures(project);
  const activeSprint = sprints.find((s) => s.isActive);
  const board = boards.find((b) => b.sprintId == null) ?? boards[0];

  return (
    <Paper variant="outlined" sx={{ p: 2.5 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="flex-start" flexWrap="wrap" gap={1}>
        <Box sx={{ minWidth: 0 }}>
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
            <Typography variant="h5" sx={{ overflowWrap: "anywhere" }}>
              {project.name}
            </Typography>
            <Chip size="small" variant="outlined" label={project.key} />
            <Chip size="small" label={projectTypeLabel(project.type)} />
            {isAdmin && <Chip size="small" color="primary" variant="outlined" label="Admin" />}
            {project.isPublic && <Chip size="small" variant="outlined" label="Public" />}
            {project.myRole == null && <Chip size="small" label="Read-only" />}
          </Stack>
          {project.description && (
            <Typography variant="body2" color="text.secondary" mt={0.5}>
              {project.description}
            </Typography>
          )}
          <Typography variant="caption" color="text.secondary">
            Created {new Date(project.createdAt).toLocaleDateString()}
          </Typography>
        </Box>
      </Stack>

      <Stack direction="row" spacing={1} mt={2} flexWrap="wrap" useFlexGap>
        {isProgram ? (
          <Button
            variant="contained"
            size="small"
            startIcon={<ViewTimelineIcon />}
            component={RouterLink}
            to={`/projects/${project.id}/timeline`}
          >
            Timeline
          </Button>
        ) : (
          <Button
            variant="contained"
            size="small"
            startIcon={<ListAltIcon />}
            component={RouterLink}
            to={`/projects/${project.id}`}
          >
            Planning
          </Button>
        )}
        {!isProgram && board && (
          <Button size="small" variant="outlined" startIcon={<ViewKanbanIcon />} component={RouterLink} to={`/boards/${board.id}`}>
            Board
          </Button>
        )}
        {features.epics && (
          <Button
            size="small"
            variant="outlined"
            startIcon={<AccountTreeIcon />}
            component={RouterLink}
            to={`/projects/${project.id}/epics`}
          >
            Epics
          </Button>
        )}
        {features.sprints && (
          <Button
            size="small"
            variant="outlined"
            startIcon={<DirectionsRunIcon />}
            component={RouterLink}
            to={`/projects/${project.id}/sprints`}
          >
            Sprints
          </Button>
        )}
        {features.poker && (
          <Button
            size="small"
            variant="outlined"
            startIcon={<StyleIcon />}
            component={RouterLink}
            to={`/projects/${project.id}/poker`}
          >
            Poker
          </Button>
        )}
        {features.reports && (
          <Button
            size="small"
            variant="outlined"
            startIcon={<BarChartIcon />}
            component={RouterLink}
            to={`/projects/${project.id}/reports`}
          >
            Reports
          </Button>
        )}
        {features.gantt && (
          <Button
            size="small"
            variant="outlined"
            startIcon={<ViewTimelineIcon />}
            component={RouterLink}
            to={`/projects/${project.id}/gantt`}
          >
            Timeline
          </Button>
        )}
        {isAdmin && (
          <Button
            size="small"
            variant="outlined"
            startIcon={<SettingsIcon />}
            component={RouterLink}
            to={`/projects/${project.id}/settings`}
          >
            Settings
          </Button>
        )}
      </Stack>

      {features.sprints && (
        <Box mt={2.5}>
          {activeSprint ? (
            <ActiveSprintProgress sprint={activeSprint} />
          ) : (
            <Typography variant="caption" color="text.secondary">
              No active sprint — start one from the Sprints page.
            </Typography>
          )}
        </Box>
      )}

      <Box mt={2.5}>
        <Typography variant="subtitle2" gutterBottom>
          Members
        </Typography>
        <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
          {members.map((m) => (
            <UserAvatar key={m.userId} name={m.displayName} imageUrl={m.profileImageUrl} size={30} />
          ))}
          {members.length === 0 && (
            <Typography variant="caption" color="text.secondary">
              No members yet.
            </Typography>
          )}
        </Stack>
      </Box>

    </Paper>
  );
}
