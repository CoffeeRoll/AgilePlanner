import { useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  List,
  ListItemButton,
  ListItemText,
  Paper,
  Stack,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import {
  useCreateRequirementMutation,
  useGetProjectQuery,
  useGetRequirementsQuery,
} from "../store/api";
import { canEditProject } from "../permissions";
import { requirementStatusInfo } from "../requirementStatus";

/**
 * The project's requirement documents (WHAT must be built). Each requirement opens on its own
 * route, so it can be linked, bookmarked, and shared — the editor no longer lives inside this
 * page. The search/filter/sort browse hub lands in the next phase (Specs/Requirements.md).
 */
export default function RequirementsPage() {
  const projectId = Number(useParams().projectId);
  const navigate = useNavigate();
  const { data: project } = useGetProjectQuery(projectId);
  const { data: requirements = [], isLoading } = useGetRequirementsQuery(projectId, { skip: !projectId });

  const [createRequirement, { isLoading: creating }] = useCreateRequirementMutation();
  const canEdit = canEditProject(project);

  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

  const openEditor = (id: number) => navigate(`/projects/${projectId}/requirements/${id}`);

  const addRequirement = () => {
    createRequirement({ projectId, title: "Untitled requirement" })
      .unwrap()
      .then((created) => openEditor(created.id))
      .catch(fail);
  };

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  return (
    <Box>
      <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1} mb={2}>
        <Box>
          <Typography variant="h4">Requirements</Typography>
          <Typography variant="caption" color="text.secondary">
            What must be built — linked to the docs that describe it and the work that implements it.
          </Typography>
        </Box>
        {canEdit && (
          <Button variant="contained" startIcon={<AddIcon />} disabled={creating} onClick={addRequirement}>
            New requirement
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
      ) : requirements.length === 0 ? (
        <Paper variant="outlined" sx={{ p: 3, textAlign: "center" }}>
          <Typography color="text.secondary">
            No requirements yet.{canEdit ? " Create the first one to start capturing what must be built." : ""}
          </Typography>
        </Paper>
      ) : (
        <Paper variant="outlined">
          <List dense disablePadding>
            {requirements.map((r) => {
              const status = requirementStatusInfo(r.status);
              return (
                <ListItemButton key={r.id} onClick={() => openEditor(r.id)} sx={{ py: 1 }}>
                  <ListItemText
                    primary={
                      <Stack direction="row" spacing={1} alignItems="center">
                        <Chip size="small" variant="outlined" label={r.refCode} />
                        <Typography fontWeight={600} noWrap>
                          {r.title}
                        </Typography>
                      </Stack>
                    }
                    secondary={
                      <Stack direction="row" spacing={1} alignItems="center" sx={{ mt: 0.5 }}>
                        <Chip size="small" component="span" color={status.color} label={status.label} />
                        <Typography variant="caption" component="span" color="text.secondary">
                          {r.linkCount > 0 ? `${r.linkCount} link${r.linkCount === 1 ? "" : "s"}` : "No links"}
                        </Typography>
                      </Stack>
                    }
                    slotProps={{ secondary: { component: "span" } }}
                  />
                </ListItemButton>
              );
            })}
          </List>
        </Paper>
      )}
    </Box>
  );
}
