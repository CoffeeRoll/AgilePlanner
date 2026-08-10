import { useCallback, useEffect, useRef, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Typography,
} from "@mui/material";
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import {
  useDeleteRequirementMutation,
  useGetProjectQuery,
  useGetRequirementQuery,
  useUpdateRequirementMutation,
} from "../store/api";
import { canEditProject } from "../permissions";
import RequirementEditor from "../components/RequirementEditor";

/** One requirement on its own route - the editor (read-only for observers). Reached from the
 * browse page and after creating a requirement, and linkable/bookmarkable on its own. */
export default function RequirementEditorPage() {
  const projectId = Number(useParams().projectId);
  const requirementId = Number(useParams().requirementId);
  const navigate = useNavigate();

  const { data: project } = useGetProjectQuery(projectId);
  const { data: requirement, isLoading } = useGetRequirementQuery(requirementId, { skip: !requirementId });
  const [updateRequirement, { isLoading: saving }] = useUpdateRequirementMutation();
  const [deleteRequirement] = useDeleteRequirementMutation();

  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");
  const canEdit = canEditProject(project);

  // Unsaved-edit guard: the old single-page editor silently discarded changes when you clicked
  // another requirement. Here navigation is explicit, so a confirm is enough - plus a native
  // beforeunload prompt for tab close / reload.
  const [dirty, setDirty] = useState(false);
  const [confirmLeave, setConfirmLeave] = useState(false);
  const dirtyRef = useRef(false);
  dirtyRef.current = dirty;

  const onDirtyChange = useCallback((d: boolean) => setDirty(d), []);

  useEffect(() => {
    const onBeforeUnload = (e: BeforeUnloadEvent) => {
      if (dirtyRef.current) e.preventDefault();
    };
    window.addEventListener("beforeunload", onBeforeUnload);
    return () => window.removeEventListener("beforeunload", onBeforeUnload);
  }, []);

  const backToList = () => navigate(`/projects/${projectId}/requirements`);
  const leave = () => (dirty ? setConfirmLeave(true) : backToList());

  const [confirmDelete, setConfirmDelete] = useState(false);
  const doDelete = () => {
    if (!requirement) return;
    deleteRequirement(requirement.id)
      .unwrap()
      .then(() => {
        setConfirmDelete(false);
        setDirty(false);
        backToList();
      })
      .catch((e) => {
        setConfirmDelete(false);
        fail(e);
      });
  };

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>Loading…</Typography>
  );

  return (
    <Box>
      <Button size="small" startIcon={<ArrowBackIcon />} onClick={leave} sx={{ mb: 1 }}>
        Requirements
      </Button>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {isLoading || !requirement ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{isLoading ? "Loading…" : "Requirement not found."}</Typography>
      ) : (
        <RequirementEditor
          requirement={requirement}
          canEdit={canEdit}
          saving={saving}
          onDirtyChange={onDirtyChange}
          onSave={(title, body, status) =>
            updateRequirement({ id: requirement.id, body: { title, body, status } })
              .unwrap()
              .then(() => undefined)
              .catch(fail)
          }
          onDelete={() => setConfirmDelete(true)}
        />
      )}

      <Dialog open={confirmLeave} onClose={() => setConfirmLeave(false)} maxWidth="xs" fullWidth>
        <DialogTitle>Discard unsaved changes?</DialogTitle>
        <DialogContent>
          <Typography variant="body2">
            {requirement?.refCode} has edits that haven't been saved. Leaving now discards them.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirmLeave(false)}>Keep editing</Button>
          <Button
            color="error"
            variant="contained"
            onClick={() => {
              setConfirmLeave(false);
              setDirty(false);
              backToList();
            }}
          >
            Discard
          </Button>
        </DialogActions>
      </Dialog>

      <Dialog open={confirmDelete} onClose={() => setConfirmDelete(false)} maxWidth="xs" fullWidth>
        <DialogTitle>Delete requirement?</DialogTitle>
        <DialogContent>
          <Typography variant="body2">
            {requirement?.refCode} “{requirement?.title}” will be removed. Work items that reference
            it keep their link, but it will no longer resolve.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirmDelete(false)}>Cancel</Button>
          <Button color="error" variant="contained" onClick={doDelete}>
            Delete
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}
