import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  Divider,
  List,
  ListItemButton,
  ListItemText,
  MenuItem,
  Paper,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from "@mui/material";
import AddIcon from "@mui/icons-material/Add";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import {
  useCreateRequirementMutation,
  useDeleteRequirementMutation,
  useGetProjectQuery,
  useGetRequirementsQuery,
  useUpdateRequirementMutation,
} from "../store/api";
import type { RequirementDto } from "../types";
import { canEditProject } from "../permissions";
import MarkdownView from "../components/MarkdownView";
import ReferencesPanel from "../components/ReferencesPanel";
import { requirementActions, requirementTabs } from "../plugins";

/** Lifecycle states; stored as freeform strings so plugins/workflows can extend them. */
const STATUSES: { value: string; label: string; color: "default" | "info" | "success" | "warning" | "error" }[] = [
  { value: "draft", label: "Draft", color: "default" },
  { value: "in-review", label: "In review", color: "info" },
  { value: "approved", label: "Approved", color: "success" },
  { value: "implemented", label: "Implemented", color: "warning" },
  { value: "obsolete", label: "Obsolete", color: "error" },
];

const statusInfo = (value: string) =>
  STATUSES.find((s) => s.value === value) ?? { value, label: value, color: "default" as const };

/**
 * The requirements editor: requirement documents (WHAT must be built) as first-class project
 * artifacts. Each requirement is a reference-graph node, so the panel below the editor links
 * it to the Wiki.js pages that elaborate it and the work items / Gitea PRs that implement it —
 * and cards can reference requirements back by typing "REQ-7".
 */
export default function RequirementsPage() {
  const projectId = Number(useParams().projectId);
  const { data: project } = useGetProjectQuery(projectId);
  const { data: requirements = [], isLoading } = useGetRequirementsQuery(projectId, { skip: !projectId });

  const [createRequirement, { isLoading: creating }] = useCreateRequirementMutation();
  const [updateRequirement, { isLoading: saving }] = useUpdateRequirementMutation();
  const [deleteRequirement] = useDeleteRequirementMutation();

  const canEdit = canEditProject(project);

  const [selectedId, setSelectedId] = useState<number | null>(null);
  const selected = requirements.find((r) => r.id === selectedId) ?? requirements[0] ?? null;

  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");

  const addRequirement = () => {
    createRequirement({ projectId, title: "Untitled requirement" })
      .unwrap()
      .then((created) => setSelectedId(created.id))
      .catch(fail);
  };

  if (!project) return <Typography color="text.secondary">Loading…</Typography>;

  return (
    <Box>
      <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1} mb={2}>
        <Box>
          <Typography variant="h4">Requirements</Typography>
          <Typography variant="caption" color="text.secondary">
            What must be built — linked to the wiki pages that describe it and the work that implements it.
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
        <Box sx={{ display: "grid", gridTemplateColumns: { xs: "1fr", md: "320px minmax(0, 1fr)" }, gap: 2, alignItems: "start" }}>
          {/* Requirement list */}
          <Paper variant="outlined" sx={{ maxHeight: "calc(100vh - 220px)", overflowY: "auto" }}>
            <List dense disablePadding>
              {requirements.map((r) => (
                <ListItemButton
                  key={r.id}
                  selected={selected?.id === r.id}
                  onClick={() => setSelectedId(r.id)}
                  sx={{ py: 1 }}
                >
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
                      <Chip
                        size="small"
                        component="span"
                        color={statusInfo(r.status).color}
                        label={statusInfo(r.status).label}
                        sx={{ mt: 0.5 }}
                      />
                    }
                    slotProps={{ secondary: { component: "span" } }}
                  />
                </ListItemButton>
              ))}
            </List>
          </Paper>

          {/* Editor */}
          {selected ? (
            <RequirementEditor
              key={selected.id}
              requirement={selected}
              canEdit={canEdit}
              saving={saving}
              onSave={(title, body, status) =>
                updateRequirement({ id: selected.id, body: { title, body, status } })
                  .unwrap()
                  .then(() => undefined)
                  .catch(fail)
              }
              onDelete={() => {
                deleteRequirement(selected.id)
                  .unwrap()
                  .then(() => setSelectedId(null))
                  .catch(fail);
              }}
            />
          ) : (
            <Box />
          )}
        </Box>
      )}
    </Box>
  );
}

function RequirementEditor({
  requirement,
  canEdit,
  saving,
  onSave,
  onDelete,
}: {
  requirement: RequirementDto;
  canEdit: boolean;
  saving: boolean;
  onSave: (title: string, body: string, status: string) => void;
  onDelete: () => void;
}) {
  const [title, setTitle] = useState(requirement.title);
  const [body, setBody] = useState(requirement.body);
  const [status, setStatus] = useState(requirement.status);

  // Write/Preview like a GitHub comment box, plus any body views contributed by frontend
  // plugins (e.g. the wikijs plugin's live "Wiki page" tab). Documents with content open
  // rendered; saving flips back to the rendered view.
  const [mode, setMode] = useState<string>(requirement.body.trim() || !canEdit ? "preview" : "write");

  // Server-confirmed updates (e.g. after save) re-sync the form.
  useEffect(() => {
    setTitle(requirement.title);
    setBody(requirement.body);
    setStatus(requirement.status);
  }, [requirement.title, requirement.body, requirement.status]);

  const dirty = title !== requirement.title || body !== requirement.body || status !== requirement.status;

  // Plugin slots. requirementTabs is a static module-level list, so calling each tab's
  // presence hook in order keeps React's hook order stable across renders.
  const slotCtx = { requirement, canEdit };
  const tabPresence = requirementTabs.map((tab) => tab.usePresence(slotCtx));
  const visibleTabs = requirementTabs.filter((_, i) => tabPresence[i].show);
  const preferredTabId = requirementTabs.find((_, i) => tabPresence[i].show && tabPresence[i].preferred)?.id ?? null;

  // A newly available preferred view (e.g. the wiki page once linked) becomes the default,
  // unless the user is actively writing.
  useEffect(() => {
    if (preferredTabId) setMode((m) => (m === "write" ? m : preferredTabId));
  }, [preferredTabId]);

  const activeTab = mode !== "write" && mode !== "preview" ? visibleTabs.find((t) => t.id === mode) : undefined;

  return (
    <Paper variant="outlined" sx={{ p: 2.5 }}>
      <Stack spacing={2}>
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
          <Chip variant="outlined" label={requirement.refCode} />
          <TextField
            fullWidth
            size="small"
            label="Title"
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            disabled={!canEdit}
            sx={{ flex: 1, minWidth: 240 }}
          />
          <TextField
            select
            size="small"
            label="Status"
            value={status}
            onChange={(e) => setStatus(e.target.value)}
            disabled={!canEdit}
            sx={{ minWidth: 160 }}
          >
            {STATUSES.map((s) => (
              <MenuItem key={s.value} value={s.value}>
                {s.label}
              </MenuItem>
            ))}
          </TextField>
        </Stack>

        <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
          <ToggleButtonGroup
            size="small"
            exclusive
            value={mode}
            onChange={(_, v: string | null) => {
              if (v) setMode(v);
            }}
            aria-label="Body view mode"
          >
            <ToggleButton value="write" disabled={!canEdit} sx={{ px: 1.5, textTransform: "none" }}>
              Write
            </ToggleButton>
            <ToggleButton value="preview" sx={{ px: 1.5, textTransform: "none" }}>
              Preview
            </ToggleButton>
            {visibleTabs.map((tab) => (
              <ToggleButton key={tab.id} value={tab.id} sx={{ px: 1.5, textTransform: "none" }}>
                {tab.label}
              </ToggleButton>
            ))}
          </ToggleButtonGroup>
          <Stack direction="row" spacing={1} alignItems="center">
            {requirementActions.map(({ key, Action }) => (
              <Action key={key} requirement={requirement} canEdit={canEdit} />
            ))}
          </Stack>
        </Stack>

        {canEdit && mode === "write" ? (
          <TextField
            fullWidth
            multiline
            minRows={10}
            label="Description & acceptance criteria (markdown)"
            value={body}
            onChange={(e) => setBody(e.target.value)}
            placeholder={"## Summary\n\n## Acceptance criteria\n- [ ] …"}
          />
        ) : activeTab ? (
          <activeTab.View requirement={requirement} canEdit={canEdit} />
        ) : (
          <Paper variant="outlined" sx={{ p: 2, minHeight: 160, bgcolor: "board.bucket" }}>
            {body.trim() ? (
              <MarkdownView>{body}</MarkdownView>
            ) : (
              <Typography variant="body2" color="text.secondary">
                Nothing written yet.
              </Typography>
            )}
          </Paper>
        )}

        {canEdit && (
          <Stack direction="row" spacing={1} justifyContent="space-between">
            <Button
              color="error"
              size="small"
              startIcon={<DeleteOutlineIcon />}
              onClick={onDelete}
            >
              Delete
            </Button>
            <Button
              variant="contained"
              disabled={saving || !dirty || !title.trim()}
              onClick={() => {
                onSave(title.trim(), body, status);
                setMode("preview"); // render the markdown once saved
              }}
            >
              {saving ? "Saving…" : "Save"}
            </Button>
          </Stack>
        )}

        <Divider />
        <Typography variant="subtitle1">References</Typography>
        <Typography variant="caption" color="text.secondary" sx={{ mt: -1.5 }}>
          Link the wiki pages that elaborate this requirement and the work items / PRs that implement it.
        </Typography>
        <ReferencesPanel
          subject="requirements"
          subjectId={requirement.id}
          projectId={requirement.projectId}
          readOnly={!canEdit}
        />

        <Typography variant="caption" color="text.secondary">
          Created {new Date(requirement.createdAt).toLocaleDateString()} by {requirement.createdByName} · Work items
          can reference this as {requirement.refCode}.
        </Typography>
      </Stack>
    </Paper>
  );
}
