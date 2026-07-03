import { useEffect, useState } from "react";
import { Link as RouterLink, useNavigate, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  CardHeader,
  IconButton,
  Link,
  List,
  ListItem,
  ListItemText,
  MenuItem,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from "@mui/material";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import {
  useAddMemberMutation,
  useCreateBoardMutation,
  useDeleteBoardMutation,
  useDeleteProjectMutation,
  useGetBoardsByProjectQuery,
  useGetMembersQuery,
  useGetProjectQuery,
  useGetProjectsQuery,
  useGetUsersQuery,
  useRemoveMemberMutation,
  useUpdateMemberRoleMutation,
  useUpdateProjectMutation,
} from "../store/api";
import { ProjectRole } from "../types";

export default function ProjectSettingsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project, isLoading } = useGetProjectQuery(projectId);
  const isAdmin = project?.myRole === ProjectRole.Admin;

  const { data: boards = [] } = useGetBoardsByProjectQuery(projectId, { skip: !isAdmin });
  const { data: members = [] } = useGetMembersQuery(projectId, { skip: !isAdmin });
  const { data: users = [] } = useGetUsersQuery(undefined, { skip: !isAdmin });
  const { data: allProjects = [] } = useGetProjectsQuery(undefined, { skip: !isAdmin });

  const [createBoard] = useCreateBoardMutation();
  const [deleteBoard] = useDeleteBoardMutation();
  const [addMember] = useAddMemberMutation();
  const [updateRole] = useUpdateMemberRoleMutation();
  const [removeMember] = useRemoveMemberMutation();
  const [updateProject, { isLoading: savingBehavior }] = useUpdateProjectMutation();
  const [deleteProject, { isLoading: deleting }] = useDeleteProjectMutation();
  const navigate = useNavigate();

  const [boardName, setBoardName] = useState("");
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [addUserId, setAddUserId] = useState("");
  const [addRole, setAddRole] = useState<ProjectRole>(ProjectRole.Member);
  const [parent, setParent] = useState("");
  const [deleteBehavior, setDeleteBehavior] = useState("inherit"); // inherit | archive | delete
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (project) {
      setParent(project.parentProjectId != null ? String(project.parentProjectId) : "");
      setDeleteBehavior(
        project.archiveDeletedCards == null ? "inherit" : project.archiveDeletedCards ? "archive" : "delete",
      );
    }
  }, [project]);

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
  const parentOptions = allProjects.filter((p) => p.id !== projectId);

  const saveBehavior = () =>
    run(async () => {
      if (!project) return;
      await updateProject({
        id: projectId,
        body: {
          name: project.name,
          description: project.description,
          type: project.type,
          parentProjectId: parent ? Number(parent) : null,
          archiveDeletedCards: deleteBehavior === "inherit" ? null : deleteBehavior === "archive",
        },
      }).unwrap();
    });


  if (isLoading) return <Typography color="text.secondary">Loading…</Typography>;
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
    <Box>
      <Typography variant="h4" mb={2}>
        {project.name} — settings
      </Typography>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "5fr 7fr" }, gap: 3 }}>
        {/* Boards */}
        <Card>
            <CardHeader title="Boards" />
            <List dense>
              {boards.map((b) => (
                <ListItem
                  key={b.id}
                  secondaryAction={
                    boards.length > 1 ? (
                      <IconButton edge="end" onClick={() => run(() => deleteBoard(b.id).unwrap())}>
                        <DeleteOutlineIcon />
                      </IconButton>
                    ) : undefined
                  }
                >
                  <ListItemText primary={<Link component={RouterLink} to={`/boards/${b.id}`}>{b.name}</Link>} />
                </ListItem>
              ))}
            </List>
            <CardContent>
              <Stack direction="row" spacing={1}>
                <TextField
                  size="small"
                  fullWidth
                  placeholder="New board name (optional)"
                  value={boardName}
                  onChange={(e) => setBoardName(e.target.value)}
                />
                <Button
                  variant="contained"
                  onClick={() =>
                    run(async () => {
                      await createBoard({ projectId, name: boardName.trim() || null }).unwrap();
                      setBoardName("");
                    })
                  }
                >
                  Add
                </Button>
              </Stack>
            </CardContent>
          </Card>

        {/* Members */}
        <Card>
            <CardHeader title="Members & permissions" />
            <CardContent>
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
                      <TableCell>{m.displayName}</TableCell>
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

              <Typography variant="subtitle2" sx={{ mt: 2 }}>
                Add a member
              </Typography>
              {addableUsers.length === 0 ? (
                <Typography variant="body2" color="text.secondary">
                  Everyone is already a member.
                </Typography>
              ) : (
                <Stack direction={{ xs: "column", sm: "row" }} spacing={1} mt={1}>
                  <TextField
                    select
                    size="small"
                    label="User"
                    value={addUserId}
                    onChange={(e) => setAddUserId(e.target.value)}
                    sx={{ flex: 1, minWidth: 180 }}
                  >
                    {addableUsers.map((u) => (
                      <MenuItem key={u.id} value={u.id}>
                        {u.firstName || u.lastName ? `${u.firstName ?? ""} ${u.lastName ?? ""}`.trim() : u.username} ({u.email})
                      </MenuItem>
                    ))}
                  </TextField>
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
                    disabled={!addUserId}
                    onClick={() =>
                      run(async () => {
                        await addMember({ projectId, body: { userId: addUserId, role: addRole } }).unwrap();
                        setAddUserId("");
                        setAddRole(ProjectRole.Member);
                      })
                    }
                  >
                    Add
                  </Button>
                </Stack>
              )}
              <Typography variant="caption" color="text.secondary" display="block" mt={1}>
                A user can't see this project until you add them here. Observers can view everything but change nothing.
              </Typography>
            </CardContent>
          </Card>
      </Box>

      <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "5fr 7fr" }, gap: 3, mt: 3 }}>
        {/* Hierarchy & behavior */}
        <Card>
          <CardHeader title="Hierarchy & behavior" />
          <CardContent>
            <Stack spacing={2}>
              <TextField
                select
                label="Parent project"
                value={parent}
                onChange={(e) => setParent(e.target.value)}
                helperText="Child projects inherit settings and custom link types from their parent."
              >
                <MenuItem value="">None</MenuItem>
                {parentOptions.map((p) => (
                  <MenuItem key={p.id} value={String(p.id)}>
                    {p.key} · {p.name}
                  </MenuItem>
                ))}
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
                <MenuItem value="inherit">Inherit{parent ? " from parent" : " (default: archive)"}</MenuItem>
                <MenuItem value="archive">Archive (recoverable)</MenuItem>
                <MenuItem value="delete">Delete permanently</MenuItem>
              </TextField>

              <Box>
                <Button variant="contained" onClick={saveBehavior} disabled={savingBehavior}>
                  {savingBehavior ? "Saving…" : "Save"}
                </Button>
              </Box>
            </Stack>
          </CardContent>
        </Card>

        {/* Danger zone */}
        <Card sx={{ borderColor: "error.light", borderWidth: 1, borderStyle: "solid", alignSelf: "start" }}>
          <CardHeader title="Danger zone" titleTypographyProps={{ color: "error" }} />
          <CardContent>
            <Typography variant="body2" color="text.secondary" mb={1.5}>
              Deleting a project permanently removes its boards, tasks, sprints, and history.
            </Typography>
            {confirmDelete ? (
              <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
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
                      navigate("/projects");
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
          </CardContent>
        </Card>
      </Box>
    </Box>
  );
}
