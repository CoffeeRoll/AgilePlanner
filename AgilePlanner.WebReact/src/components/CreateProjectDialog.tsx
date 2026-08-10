import { useState } from "react";
import {
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Paper,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import { useCreateProjectMutation } from "../store/api";
import { ProjectType } from "../types";
import { projectTypeLabel } from "../labels";
import { PROJECT_TYPE_INFO } from "../features";

/**
 * Creates a project or a program. Projects start on the type-template picker (the type only
 * seeds the feature flags - everything is toggleable later); programs skip it since there's
 * only one kind.
 */
export default function CreateProjectDialog({
  asProgram,
  onClose,
  onCreated,
}: {
  asProgram: boolean;
  onClose: () => void;
  onCreated: (projectId: number) => void;
}) {
  const [createProject, { isLoading: creating }] = useCreateProjectMutation();

  const [step, setStep] = useState<"type" | "details">(asProgram ? "details" : "type");
  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [key, setKey] = useState("");
  // Generic is the default: every feature stays available as optional.
  const [type, setType] = useState<ProjectType>(asProgram ? ProjectType.Program : ProjectType.Generic);
  const [error, setError] = useState<string | null>(null);

  const submit = async () => {
    if (!name.trim()) return;
    try {
      const created = await createProject({
        name: name.trim(),
        description: description || null,
        key: key.trim() || null,
        type,
      }).unwrap();
      onCreated(created.id);
      onClose();
    } catch (e) {
      setError((e as { data?: string })?.data || "Couldn't create it.");
    }
  };

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        {asProgram ? "New program" : step === "type" ? "What kind of project is this?" : "New project"}
      </DialogTitle>
      <DialogContent>
        {asProgram && (
          <Typography
            variant="body2"
            sx={{
              color: "text.secondary",
              mb: 1.5,
              mt: 1
            }}>
            A program is a planning and visibility environment. It parents projects and other
            programs, plans Program Epics and Milestones on a master timeline, and rolls up child
            progress on its dashboard.
          </Typography>
        )}
        {step === "type" ? (
          <Stack spacing={1} sx={{
            mt: 1
          }}>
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
                <Stack direction="row" spacing={1} sx={{
                  alignItems: "center"
                }}>
                  <Typography sx={{
                    fontWeight: 600
                  }}>{info.title}</Typography>
                  {info.type === ProjectType.Generic && <Chip size="small" label="Recommended default" />}
                </Stack>
                <Typography variant="body2" sx={{
                  color: "text.secondary"
                }}>
                  {info.description}
                </Typography>
                <Typography variant="caption" sx={{
                  color: "text.secondary"
                }}>
                  {info.features}
                </Typography>
              </Paper>
            ))}
          </Stack>
        ) : (
          <Stack spacing={2} sx={{
            mt: 1
          }}>
            {!asProgram && (
              <Stack direction="row" spacing={1} sx={{
                alignItems: "center"
              }}>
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
            <Typography variant="caption" sx={{
              color: "text.secondary"
            }}>
              {asProgram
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
        <Button onClick={onClose}>Cancel</Button>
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
  );
}
