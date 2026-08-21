import { useEffect, useState } from "react";
import { Link as RouterLink, useNavigate, useParams } from "react-router-dom";
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  FormControlLabel,
  IconButton,
  Link,
  List,
  ListItem,
  ListItemText,
  MenuItem,
  Snackbar,
  Stack,
  Switch,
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
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import AccountBalanceIcon from "@mui/icons-material/AccountBalance";
import {
  useAddMemberMutation,
  useDeleteProjectMutation,
  useGetMembersQuery,
  useGetProjectPluginSettingValuesQuery,
  useGetProjectPluginsQuery,
  useResetProjectPluginSettingValueMutation,
  useSetProjectPluginSettingValuesMutation,
  useSetProjectPluginSettingsMutation,
  useGetProjectQuery,
  useGetProjectKeyCheckQuery,
  useGetProjectsQuery,
  useGetUsersQuery,
  useGetWorkflowQuery,
  useGetCardTypesQuery,
  useAddWorkflowStateMutation,
  useDeleteWorkflowStateMutation,
  useRemoveMemberMutation,
  useUpdateMemberRoleMutation,
  useUpdateProjectMutation,
} from "../store/api";
import { CardType, ProjectRole, ProjectType, type ProjectPluginDto, type UserDto } from "../types";
import PluginSettingsForm from "../components/PluginSettingsForm";
import { cardTypeLabel, projectTypeLabel } from "../labels";
import { useDebounced } from "../hooks/useDebounced";
import UserAvatar from "../components/UserAvatar";
import ProgramChildrenManager from "../components/ProgramChildrenManager";
import CardTypesSettings from "../components/CardTypesSettings";
import { assignedKeyNotice, duplicateNameNotice, takenKeyNotice } from "../projectIdentity";
import ExportTasksDialog from "../components/transfer/ExportTasksDialog";
import ImportTasksDialog from "../components/transfer/ImportTasksDialog";

const userLabel = (u: UserDto) =>
  u.firstName || u.lastName ? `${u.firstName ?? ""} ${u.lastName ?? ""}`.trim() : u.username;

export default function ProjectSettingsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project, isLoading } = useGetProjectQuery(projectId);
  const isAdmin = project?.myRole === ProjectRole.Admin;
  const isProgram = project?.type === ProjectType.Program;

  const { data: members = [] } = useGetMembersQuery(projectId, { skip: !isAdmin });

  const [addMember] = useAddMemberMutation();
  const [updateRole] = useUpdateMemberRoleMutation();
  const [removeMember] = useRemoveMemberMutation();
  const [updateProject, { isLoading: savingBehavior }] = useUpdateProjectMutation();
  const [deleteProject, { isLoading: deleting }] = useDeleteProjectMutation();
  const navigate = useNavigate();

  const [tab, setTab] = useState(0);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [exporting, setExporting] = useState(false);
  const [importing, setImporting] = useState(false);
  const [addUser, setAddUser] = useState<UserDto | null>(null);
  const [userSearch, setUserSearch] = useState("");
  const [addRole, setAddRole] = useState<ProjectRole>(ProjectRole.Member);

  // Server-side typeahead: the user table is filtered and capped on the API. When the input
  // still shows the picked user's label, search with "" so reopening lists the first matches.
  const userTerm = useDebounced(addUser && userSearch === userLabel(addUser) ? "" : userSearch);
  const { data: users = [] } = useGetUsersQuery(userTerm, { skip: !isAdmin });
  const [deleteBehavior, setDeleteBehavior] = useState("inherit"); // inherit | archive | delete
  const [closeBehavior, setCloseBehavior] = useState("inherit");
  const [visibility, setVisibility] = useState("public"); // public | members
  const [feat, setFeat] = useState({
    sprints: true,
    epics: true,
    storyPoints: true,
    reports: true,
    hardWip: false,
    gantt: true,
    testPlans: true,
    defaultCardType: CardType.Task as CardType,
  });
  // Identity: the name, the key, and the description. Seeded from the project below.
  const [name, setName] = useState("");
  const [keyText, setKeyText] = useState("");
  const [description, setDescription] = useState("");
  // Plugin names this project turned off (a subset of the system-enabled plugins).
  const [pluginsOff, setPluginsOff] = useState<string[]>([]);
  const { data: projectPlugins = [] } = useGetProjectPluginsQuery(projectId, { skip: !isAdmin });
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  // Same feedback as the create dialog, from the same helpers, so the two cannot describe the same
  // situation differently. Renaming asks a slightly different question than naming: this project
  // is not a duplicate of itself, and its own key is not a collision.
  const debouncedKey = useDebounced(keyText, 300);
  const keyChanged = project != null && debouncedKey.trim().toUpperCase() !== project.key;
  const { data: keyCheck } = useGetProjectKeyCheckQuery(
    { key: debouncedKey, projectId },
    { skip: !isAdmin || !keyChanged || !debouncedKey.trim() },
  );
  const { data: allProjects = [] } = useGetProjectsQuery();
  const nameNotice = duplicateNameNotice(name, allProjects, projectId);
  const keyNotice = takenKeyNotice(keyCheck, keyChanged);

  useEffect(() => {
    if (project) {
      setDeleteBehavior(
        project.archiveDeletedCards == null ? "inherit" : project.archiveDeletedCards ? "archive" : "delete",
      );
      setCloseBehavior(
        project.confirmDirectClose == null ? "inherit" : project.confirmDirectClose ? "ask" : "never",
      );
      setVisibility(project.isPublic ? "public" : "members");
      setFeat({
        sprints: project.enableSprints,
        epics: project.enableEpics,
        storyPoints: project.enableStoryPoints,
        reports: project.enableReports,
        hardWip: project.enforceWipLimits,
        gantt: project.enableGantt,
        testPlans: project.enableTestPlans,
        defaultCardType: project.defaultCardType,
      });
      setPluginsOff(project.disabledPlugins ?? []);
      setName(project.name);
      setKeyText(project.key);
      setDescription(project.description ?? "");
    }
  }, [project]);

  // Save buttons enable only when something actually changed; after a save the refetched
  // project resets the form, so the button disabling again doubles as the "saved" signal.
  const identityDirty =
    project != null &&
    (name.trim() !== project.name ||
      keyText.trim().toUpperCase() !== project.key ||
      description !== (project.description ?? ""));
  const generalDirty =
    project != null &&
    (visibility !== (project.isPublic ? "public" : "members") ||
      deleteBehavior !==
        (project.archiveDeletedCards == null ? "inherit" : project.archiveDeletedCards ? "archive" : "delete") ||
      closeBehavior !==
        (project.confirmDirectClose == null ? "inherit" : project.confirmDirectClose ? "ask" : "never"));
  const featuresDirty =
    project != null &&
    (feat.sprints !== project.enableSprints ||
      feat.epics !== project.enableEpics ||
      feat.storyPoints !== project.enableStoryPoints ||
      feat.reports !== project.enableReports ||
      feat.hardWip !== project.enforceWipLimits ||
      feat.gantt !== project.enableGantt ||
      feat.testPlans !== project.enableTestPlans ||
      feat.defaultCardType !== project.defaultCardType ||
      pluginsOff.length !== (project.disabledPlugins ?? []).length ||
      pluginsOff.some((n) => !(project.disabledPlugins ?? []).includes(n)));

  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Something went wrong.");
    }
  };

  const memberIds = new Set(members.map((m) => m.userId));
  const addableUsers = users.filter((u) => !memberIds.has(u.id));

  const saveFeatures = () =>
    run(async () => {
      if (!project) return;
      await updateProject({
        id: projectId,
        body: {
          name: project.name,
          description: project.description,
          type: project.type,
          archiveDeletedCards: project.archiveDeletedCards ?? null,
          confirmDirectClose: project.confirmDirectClose ?? null,
          enableSprints: feat.sprints,
          enableEpics: feat.epics,
          enableStoryPoints: feat.storyPoints,
          enableReports: feat.reports,
          enforceWipLimits: feat.hardWip,
          enableGantt: feat.gantt,
          enableTestPlans: feat.testPlans,
          defaultCardType: feat.defaultCardType,
          disabledPlugins: pluginsOff,
        },
      }).unwrap();
    });

  // The name, key and description. Separate from the behaviour save below because changing a key
  // is a different kind of act from flipping a toggle - it changes how every task here is
  // referenced - and it deserves its own button and its own confirmation.
  const saveIdentity = () =>
    run(async () => {
      if (!project) return;
      const result = await updateProject({
        id: projectId,
        body: {
          name: name.trim(),
          description: description || null,
          key: keyText.trim() || null,
          type: project.type,
        },
      }).unwrap();
      // Same race the create dialog has: a key can be taken while this page sits open, and the
      // server de-dupes rather than failing. Say so rather than letting the field quietly change.
      setNotice(assignedKeyNotice(keyText.trim() || null, result.key));
    });

  const saveBehavior = () =>
    run(async () => {
      if (!project) return;
      await updateProject({
        id: projectId,
        body: {
          name: project.name,
          description: project.description,
          type: project.type,
          archiveDeletedCards: deleteBehavior === "inherit" ? null : deleteBehavior === "archive",
          confirmDirectClose: closeBehavior === "inherit" ? null : closeBehavior === "ask",
          isPublic: visibility === "public",
        },
      }).unwrap();
    });


  if (isLoading) return (
    <Typography sx={{
      color: "text.secondary"
    }}>Loading…</Typography>
  );
  if (!project) return <Typography>Project not found.</Typography>;
  if (!isAdmin)
    return (
      <Alert severity="warning">
        Only a project admin can configure boards and manage members.{" "}
        <Link component={RouterLink} to={`/projects/${projectId}`}>
          Back to project
        </Link>
      </Alert>
    );

  return (
    <Box sx={{ maxWidth: 860 }}>
      <Typography variant="h4" sx={{
        mb: 1
      }}>
        {project.name} — settings
      </Typography>

      <Tabs
        value={tab}
        onChange={(_, v) => setTab(v)}
        variant="scrollable"
        allowScrollButtonsMobile
        sx={{ borderBottom: 1, borderColor: "divider", mb: 3 }}
      >
        <Tab label="General" />
        <Tab label="Features" />
        <Tab label="Members" />
        <Tab label="Workflows" />
        <Tab label="Card types" />
        <Tab label="Import & export" />
        <Tab label="Danger zone" />
      </Tabs>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {/* General: hierarchy, visibility, delete behavior */}
      {tab === 0 && (
        <Stack spacing={2} sx={{ maxWidth: 520 }}>
          {/* Parenting is managed by programs (a project can only be parented to a program,
              from the program side) - so this is a read-only notice, not a selector. */}
          {project.parentProjectId != null ? (
            <Alert severity="info" icon={<AccountBalanceIcon />}>
              This {isProgram ? "program" : "project"} is part of the{" "}
              <strong>{project.parentProjectName ?? "program"}</strong> program. It inherits program
              planning constraints; remove it from the parent program's settings to detach.
            </Alert>
          ) : !isProgram ? (
            <Alert severity="info" variant="outlined">
              This project has no parent program. A program admin can add it to a program from the
              program's settings.
            </Alert>
          ) : null}

          {isProgram && (
            <>
              <Box sx={{ borderTop: 1, borderColor: "divider", pt: 2 }} />
              <ProgramChildrenManager programId={projectId} />
              <Box sx={{ borderTop: 1, borderColor: "divider", pt: 2 }} />
            </>
          )}

          <TextField
            label="Name"
            value={name}
            onChange={(e) => setName(e.target.value)}
            required
            helperText={nameNotice ?? " "}
            slotProps={{ formHelperText: { sx: { color: nameNotice ? "warning.main" : undefined } } }}
          />

          <TextField
            label="Key"
            value={keyText}
            onChange={(e) => setKeyText(e.target.value.toUpperCase())}
            slotProps={{
              htmlInput: { maxLength: 6 },
              formHelperText: { sx: { color: keyNotice ? "warning.main" : undefined } },
            }}
            helperText={
              keyNotice ??
              (keyChanged
                ? `Every task here becomes ${keyText.trim() || "?"}-42 instead of ${project.key}-42. Links written down elsewhere with the old ref will stop resolving.`
                : "Short code used in task references, e.g. AGP → AGP-42")
            }
          />

          <TextField
            label="Description"
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            multiline
          />

          <Box>
            <Button variant="contained" onClick={saveIdentity} disabled={!identityDirty || !name.trim() || savingBehavior}>
              {savingBehavior ? "Saving…" : "Save details"}
            </Button>
          </Box>

          <Box sx={{ borderTop: 1, borderColor: "divider", pt: 2 }} />

          <TextField
            select
            label="Visibility"
            value={visibility}
            onChange={(e) => setVisibility(e.target.value)}
            helperText="Non-members can never change anything either way."
          >
            <MenuItem value="public">Everyone — any signed-in user can view (read-only)</MenuItem>
            <MenuItem value="members">Members only</MenuItem>
          </TextField>

          <TextField
            select
            label="Deleted tasks"
            value={deleteBehavior}
            onChange={(e) => setDeleteBehavior(e.target.value)}
            helperText={`Currently effective: ${
              project.effectiveArchiveDeletedCards ? "archive" : "delete permanently"
            }.`}
          >
            <MenuItem value="inherit">Inherit{project.parentProjectId != null ? " from parent" : " (default: archive)"}</MenuItem>
            <MenuItem value="archive">Archive (recoverable)</MenuItem>
            <MenuItem value="delete">Delete permanently</MenuItem>
          </TextField>

          <TextField
            select
            label="Closing tasks"
            value={closeBehavior}
            onChange={(e) => setCloseBehavior(e.target.value)}
            helperText={`Confirm before closing a task from the card editor rather than the board. Currently effective: ${
              project.effectiveConfirmDirectClose ? "ask" : "don't ask"
            }. Dragging on the board is never interrupted.`}
          >
            <MenuItem value="inherit">Inherit{project.parentProjectId != null ? " from parent" : " (default: ask)"}</MenuItem>
            <MenuItem value="ask">Ask before closing</MenuItem>
            <MenuItem value="never">Close without asking</MenuItem>
          </TextField>

          <Box>
            <Button variant="contained" onClick={saveBehavior} disabled={!generalDirty || savingBehavior}>
              {savingBehavior ? "Saving…" : "Save"}
            </Button>
          </Box>
        </Stack>
      )}

      {/* Features */}
      {tab === 1 && (
        <Box sx={{ maxWidth: 520 }}>
          <Typography
            variant="body2"
            sx={{
              color: "text.secondary",
              mb: 1
            }}>
            The project type ({projectTypeLabel(project.type)}) only chose the starting configuration —
            these switches are the live settings.
          </Typography>

          <Stack spacing={0.5}>
            {(
              [
                { key: "sprints", label: "Sprints", hint: "Sprint planning and activation, plus the completed-sprint archive." },
                { key: "epics", label: "Epics", hint: "Group and track work as epics." },
                { key: "storyPoints", label: "Story points", hint: "Estimation fields on tasks." },
                { key: "reports", label: "Reports", hint: "Burndown, burnup, and velocity charts — needs sprints." },
                { key: "gantt", label: "Timeline (Gantt)", hint: "Plan epics and tasks on a drag-and-drop timeline with start and due dates." },
                { key: "testPlans", label: "Test plans", hint: "Record test procedures and link them to the requirements and work they verify." },
                { key: "hardWip", label: "Enforce WIP limits", hint: "Block dropping tasks into board columns that are at their limit." },
              ] as { key: "sprints" | "epics" | "storyPoints" | "reports" | "gantt" | "testPlans" | "hardWip"; label: string; hint: string }[]
            ).map((f) => (
              <Box key={f.key}>
                <FormControlLabel
                  control={<Switch checked={feat[f.key]} onChange={(_, v) => setFeat({ ...feat, [f.key]: v })} />}
                  label={f.label}
                />
                <Typography
                  variant="caption"
                  sx={{
                    color: "text.secondary",
                    display: "block",
                    ml: 5.75,
                    mt: -1
                  }}>
                  {f.hint}
                </Typography>
              </Box>
            ))}
          </Stack>

          <TextField
            select
            size="small"
            label="New tasks default to"
            value={feat.defaultCardType}
            onChange={(e) => setFeat({ ...feat, defaultCardType: Number(e.target.value) })}
            sx={{ minWidth: 200, mt: 2 }}
          >
            {[CardType.Task, CardType.Bug, CardType.Story, CardType.Feature].map((t) => (
              <MenuItem key={t} value={t}>
                {cardTypeLabel(t)}
              </MenuItem>
            ))}
          </TextField>

          {projectPlugins.length > 0 && (
            <Box sx={{
              mt: 3
            }}>
              <Typography variant="subtitle1">Integrations</Typography>
              <Typography
                variant="body2"
                sx={{
                  color: "text.secondary",
                  mb: 0.5
                }}>
                Plugins enabled on this server. Turning one off here hides its references,
                search results, and actions in this project only.
              </Typography>
              <Stack spacing={1}>
                {projectPlugins.map((p) => (
                  <Box key={p.name}>
                    <FormControlLabel
                      control={
                        <Switch
                          checked={!pluginsOff.includes(p.name)}
                          onChange={(_, on) =>
                            setPluginsOff((prev) =>
                              on ? prev.filter((n) => n !== p.name) : [...prev, p.name],
                            )
                          }
                        />
                      }
                      label={p.name}
                    />
                    {/* Acting with no user is this project's own call - see below. */}
                    {p.requiresSystemActor && !pluginsOff.includes(p.name) && (
                      <UnattendedToggle projectId={projectId} plugin={p} />
                    )}
                    {!pluginsOff.includes(p.name) && (
                      <ProjectPluginSettings projectId={projectId} name={p.name} />
                    )}
                  </Box>
                ))}
              </Stack>
            </Box>
          )}

          <Box sx={{
            mt: 3
          }}>
            <Button variant="contained" onClick={saveFeatures} disabled={!featuresDirty || savingBehavior}>
              {savingBehavior ? "Saving…" : "Save"}
            </Button>
          </Box>
        </Box>
      )}

      {/* Members & permissions */}
      {tab === 2 && (
        <Box>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>User</TableCell>
                <TableCell>Email</TableCell>
                <TableCell>Role</TableCell>
                <TableCell />
              </TableRow>
            </TableHead>
            <TableBody>
              {members.map((m) => (
                <TableRow key={m.userId}>
                  <TableCell>
                    <Stack direction="row" spacing={1} sx={{
                      alignItems: "center"
                    }}>
                      <UserAvatar name={m.displayName} imageUrl={m.profileImageUrl} size={26} tooltip={false} />
                      <span>{m.displayName}</span>
                    </Stack>
                  </TableCell>
                  <TableCell>{m.email}</TableCell>
                  <TableCell>
                    <TextField
                      select
                      size="small"
                      value={m.role}
                      onChange={(e) =>
                        run(() =>
                          updateRole({ projectId, userId: m.userId, role: Number(e.target.value) }).unwrap(),
                        )
                      }
                    >
                      <MenuItem value={ProjectRole.Member}>Member</MenuItem>
                      <MenuItem value={ProjectRole.Admin}>Admin</MenuItem>
                      <MenuItem value={ProjectRole.Observer}>Observer</MenuItem>
                    </TextField>
                  </TableCell>
                  <TableCell align="right">
                    <IconButton onClick={() => run(() => removeMember({ projectId, userId: m.userId }).unwrap())}>
                      <DeleteOutlineIcon />
                    </IconButton>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>

          <Typography variant="subtitle2" sx={{ mt: 3 }}>
            Add a member
          </Typography>
          <Stack direction={{ xs: "column", sm: "row" }} spacing={1} sx={{
            mt: 1
          }}>
            <Autocomplete
              size="small"
              sx={{ flex: 1, minWidth: 220 }}
              options={addableUsers}
              value={addUser}
              onChange={(_, v) => setAddUser(v)}
              inputValue={userSearch}
              onInputChange={(_, v) => setUserSearch(v)}
              filterOptions={(x) => x} // options are already filtered server-side
              getOptionLabel={userLabel}
              isOptionEqualToValue={(o, v) => o.id === v.id}
              noOptionsText="No matching users"
              renderOption={(props, u) => (
                <li {...props} key={u.id}>
                  <Stack direction="row" spacing={1} sx={{
                    alignItems: "center"
                  }}>
                    <UserAvatar name={userLabel(u)} imageUrl={u.profileImageUrl} size={26} tooltip={false} />
                    <Box>
                      <Typography variant="body2">{userLabel(u)}</Typography>
                      <Typography
                        variant="caption"
                        sx={{
                          color: "text.secondary",
                          display: "block"
                        }}>
                        {u.email}
                      </Typography>
                    </Box>
                  </Stack>
                </li>
              )}
              renderInput={(params) => <TextField {...params} label="User" placeholder="Search by name or email" />}
            />
            <TextField
              select
              size="small"
              label="Role"
              value={addRole}
              onChange={(e) => setAddRole(Number(e.target.value))}
              sx={{ minWidth: 120 }}
            >
              <MenuItem value={ProjectRole.Member}>Member</MenuItem>
              <MenuItem value={ProjectRole.Admin}>Admin</MenuItem>
              <MenuItem value={ProjectRole.Observer}>Observer</MenuItem>
            </TextField>
            <Button
              variant="contained"
              disabled={!addUser}
              onClick={() =>
                run(async () => {
                  if (!addUser) return;
                  await addMember({ projectId, body: { userId: addUser.id, role: addRole } }).unwrap();
                  setAddUser(null);
                  setUserSearch("");
                  setAddRole(ProjectRole.Member);
                })
              }
            >
              Add
            </Button>
          </Stack>
          <Typography
            variant="caption"
            sx={{
              color: "text.secondary",
              display: "block",
              mt: 1
            }}>
            A user can't see this project until you add them here. Observers can view everything but change nothing.
          </Typography>
        </Box>
      )}

      {/* Workflows */}
      {tab === 3 && <WorkflowSettings projectId={projectId} onError={(m) => setError(m)} />}

      {/* Card types */}
      {tab === 4 && <CardTypesSettings projectId={projectId} onError={(m) => setError(m)} />}

      {/* Import & export: the whole project. The other two places that export - a planning
          bucket and a search - live where that set of work already is. */}
      {tab === 5 && (
        <Stack spacing={2} sx={{ maxWidth: 520 }}>
          <Typography variant="body2" sx={{ color: "text.secondary" }}>
            An export is a JSON file of this project's work items, carrying no project assignment, so
            it can be imported into any project. An import shows you what it will do before it does
            anything.
          </Typography>
          <Stack direction="row" spacing={1}>
            <Button variant="outlined" onClick={() => setExporting(true)}>
              Export tasks
            </Button>
            <Button variant="outlined" onClick={() => setImporting(true)}>
              Import tasks
            </Button>
          </Stack>
        </Stack>
      )}

      {exporting && (
        <ExportTasksDialog
          projectId={projectId}
          label={project.name}
          scope={{ kind: "project" }}
          onClose={() => setExporting(false)}
        />
      )}
      {importing && (
        <ImportTasksDialog
          projectId={projectId}
          projectLabel={`${project.name} (${project.key})`}
          onClose={() => setImporting(false)}
        />
      )}

      {/* Only ever set when the key saved is not the key that was typed - taken in the seconds
          this page sat open, which the check above cannot rule out. */}
      <Snackbar
        open={notice != null}
        autoHideDuration={6000}
        onClose={() => setNotice(null)}
        message={notice}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
      />

      {/* Danger zone */}
      {tab === 6 && (
        <Box sx={{ maxWidth: 520, border: 1, borderColor: "error.light", borderRadius: 1, p: 2 }}>
          <Typography
            variant="body2"
            sx={{
              color: "text.secondary",
              mb: 1.5
            }}>
            Deleting a project permanently removes its boards, tasks, sprints, and history.
          </Typography>
          {confirmDelete ? (
            <Stack
              direction="row"
              spacing={1}
              useFlexGap
              sx={{
                alignItems: "center",
                flexWrap: "wrap"
              }}>
              <Typography variant="body2" color="error">
                Delete "{project.name}" and all of its work?
              </Typography>
              <Button
                size="small"
                color="error"
                variant="contained"
                disabled={deleting}
                onClick={() =>
                  run(async () => {
                    await deleteProject(projectId).unwrap();
                    navigate("/");
                  })
                }
              >
                Delete
              </Button>
              <Button size="small" onClick={() => setConfirmDelete(false)}>
                Cancel
              </Button>
            </Stack>
          ) : (
            <Button
              color="error"
              variant="outlined"
              startIcon={<DeleteOutlineIcon />}
              onClick={() => setConfirmDelete(true)}
            >
              Delete project
            </Button>
          )}
        </Box>
      )}
    </Box>
  );
}

/**
 * Admin editor for the per-card-type workflows. "New" and "Closed" are built-in and
 * locked; intermediates can be added and removed. Removing a state never touches its
 * tasks - they surface in the board's orphan list until moved to a mapped state.
 */
function WorkflowSettings({ projectId, onError }: { projectId: number; onError: (message: string) => void }) {
  const [cardType, setCardType] = useState<CardType>(CardType.Task);
  const [newState, setNewState] = useState("");

  const { data: states = [] } = useGetWorkflowQuery({ projectId, cardType });
  // Types that carry a workflow: the schedulable/container built-ins plus every custom type
  // (markers like Milestone have no board workflow to configure).
  const { data: cardTypes = [] } = useGetCardTypesQuery(projectId);
  const workflowTypes = [
    ...cardTypes.filter((t) => t.isBuiltIn && [CardType.Task, CardType.Bug, CardType.Story, CardType.Feature, CardType.Epic].includes(t.type)),
    ...cardTypes.filter((t) => !t.isBuiltIn && !t.timelineMarker),
  ];
  const [addState] = useAddWorkflowStateMutation();
  const [deleteState] = useDeleteWorkflowStateMutation();

  const run = async (fn: () => Promise<unknown>) => {
    try {
      await fn();
    } catch (e) {
      const detail = (e as { data?: unknown })?.data;
      onError(typeof detail === "string" ? detail : "Something went wrong.");
    }
  };

  const add = () =>
    run(async () => {
      if (!newState.trim()) return;
      await addState({ projectId, body: { cardType, name: newState.trim() } }).unwrap();
      setNewState("");
    });

  return (
    <Box sx={{ maxWidth: 520 }}>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        The states tasks move through, per task type. Board columns map to these states.
      </Typography>

      <TextField
        select
        size="small"
        label="Task type"
        value={cardType}
        onChange={(e) => setCardType(Number(e.target.value))}
        sx={{ minWidth: 160, mb: 1 }}
      >
        {workflowTypes.map((t) => (
          <MenuItem key={t.type} value={t.type}>
            {t.name}
          </MenuItem>
        ))}
      </TextField>

      <List dense>
        {states.map((s) => (
          <ListItem
            key={s.id}
            secondaryAction={
              s.isFixed ? undefined : (
                <IconButton edge="end" size="small" onClick={() => run(() => deleteState({ projectId, stateId: s.id }).unwrap())}>
                  <DeleteOutlineIcon fontSize="small" />
                </IconButton>
              )
            }
          >
            <ListItemText
              primary={s.name}
              secondary={
                s.isFixed
                  ? s.name === "New"
                    ? "Built-in start — every task begins here"
                    : "Built-in end — tasks here count as complete"
                  : undefined
              }
            />
          </ListItem>
        ))}
      </List>

      <Stack direction="row" spacing={1}>
        <TextField
          size="small"
          fullWidth
          placeholder="Add a state (e.g. In Progress)"
          value={newState}
          onChange={(e) => setNewState(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") add();
          }}
        />
        <Button variant="contained" disabled={!newState.trim()} onClick={add}>
          Add
        </Button>
      </Stack>
      <Typography
        variant="caption"
        sx={{
          color: "text.secondary",
          display: "block",
          mt: 1
        }}>
        Deleting a state never touches its tasks — they appear in the board's "Off-board tasks" list until
        they're dragged into a column.
      </Typography>
    </Box>
  );
}

/**
 * A plugin's project-scope settings.
 *
 * Saved immediately on its own, rather than joining this page's Save button: everything else here
 * is one project record written in a single request, while these are per-plugin rows with their
 * own endpoint and their own permission. Folding them in would mean one button whose failure modes
 * are "the project didn't save" and "one plugin's settings didn't save" at the same time.
 */
function ProjectPluginSettings({ projectId, name }: { projectId: number; name: string }) {
  const { data } = useGetProjectPluginSettingValuesQuery({ projectId, name });
  const [save, { isLoading: saving, error: saveError }] = useSetProjectPluginSettingValuesMutation();
  const [reset] = useResetProjectPluginSettingValueMutation();

  const fields = data?.fields ?? [];
  if (fields.length === 0) {
    return null;
  }

  return (
    <Box sx={{ pl: 6, pb: 1 }}>
      <PluginSettingsForm
        fields={fields}
        saving={saving}
        error={saveError ? "The settings couldn't be saved." : undefined}
        onSave={(values) => void save({ projectId, name, values })}
        onReset={(key) => void reset({ projectId, name, key })}
      />
    </Box>
  );
}

/**
 * Whether a plugin may act in THIS project with no user present (Specs/PluginDataAccess.md D1).
 *
 * Deliberately separate from the plugin's on/off switch, and off by default: enabling a plugin
 * says "I want its features here", which is bounded by whoever is using it. Letting it act
 * unattended removes that ceiling, so it is its own affirmative decision - and system approval
 * only says the plugin may do this somewhere, not that it may do it here.
 *
 * Saved immediately rather than with the Save button, because it is a permission rather than a
 * preference and shouldn't be ambiguous about whether it took effect.
 */
function UnattendedToggle({ projectId, plugin }: { projectId: number; plugin: ProjectPluginDto }) {
  const [save, { isLoading }] = useSetProjectPluginSettingsMutation();

  return (
    <Box sx={{ pl: 4, pb: 0.5 }}>
      <FormControlLabel
        control={
          <Switch
            size="small"
            checked={plugin.systemActorAllowed}
            disabled={isLoading}
            onChange={(_, on) =>
              void save({
                projectId,
                name: plugin.name,
                withheldCapabilities: plugin.withheldCapabilities,
                systemActorAllowed: on,
              })
            }
          />
        }
        label={
          <Box>
            <Typography variant="body2">Allow this plugin to act on its own, without a user</Typography>
            <Typography variant="caption" sx={{
              color: "text.secondary"
            }}>
              Needed for background automation. Anything it does is recorded as done by the plugin.
              {plugin.effectiveCapabilities.length > 0 &&
                ` It may: ${plugin.effectiveCapabilities.join(", ")}.`}
            </Typography>
          </Box>
        }
      />
    </Box>
  );
}
