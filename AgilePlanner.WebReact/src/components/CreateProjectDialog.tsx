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
import { useCreateProjectMutation, useGetProjectKeyCheckQuery, useGetProjectsQuery } from "../store/api";
import { ProjectType } from "../types";
import { projectTypeLabel } from "../labels";
import { PROJECT_TYPE_INFO } from "../features";
import { useDebounced } from "../hooks/useDebounced";
import { assignedKeyNotice, duplicateNameNotice, takenKeyNotice } from "../projectIdentity";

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
  /** @param notice Set only when the project did not get the key that was asked for - see
   * assignedKeyNotice. This dialog closes on success, so whoever called it shows the message. */
  onCreated: (projectId: number, notice: string | null) => void;
}) {
  const [createProject, { isLoading: creating }] = useCreateProjectMutation();

  const [step, setStep] = useState<"type" | "details">(asProgram ? "details" : "type");
  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [key, setKey] = useState("");
  // Whether the key was typed rather than derived. Until it is, the field follows the name; after
  // it is, it stays exactly as entered - which is the whole of "auto-fill, then leave me alone".
  // Emptying the field hands it back, so there is a way to undo without reopening the dialog.
  const [keyEdited, setKeyEdited] = useState(false);
  // Generic is the default: every feature stays available as optional.
  const [type, setType] = useState<ProjectType>(asProgram ? ProjectType.Program : ProjectType.Generic);
  const [error, setError] = useState<string | null>(null);

  // One request per pause in typing, not per keystroke.
  const debouncedName = useDebounced(name, 300);
  const debouncedKey = useDebounced(key, 300);

  // The server owns both the derivation and the collision rules (ApiService ProjectKeys), so the
  // key shown here is the key that will be assigned rather than a second guess at it.
  const { data: keyCheck } = useGetProjectKeyCheckQuery(
    { key: keyEdited ? debouncedKey : undefined, name: debouncedName },
    { skip: step !== "details" || (!debouncedName.trim() && !debouncedKey.trim()) },
  );

  // Derived, never stored: storing it would mean syncing state to a query result, and the field
  // would fight whatever the user typed while a request was in flight.
  const shownKey = keyEdited ? key : keyCheck?.suggested ?? "";

  const { data: projects = [] } = useGetProjectsQuery();
  const nameNotice = duplicateNameNotice(name, projects);
  const keyNotice = takenKeyNotice(keyCheck, keyEdited);

  const submit = async () => {
    if (!name.trim()) return;
    // An untouched field sends nothing: the server derives it again at the moment of creation, so
    // a suggestion that went stale while the dialog sat open cannot be written in.
    const requestedKey = keyEdited ? key.trim() || null : null;
    try {
      const created = await createProject({
        name: name.trim(),
        description: description || null,
        key: requestedKey,
        type,
      }).unwrap();
      // The check above can be overtaken: somebody else can take the key in the seconds a dialog
      // sits open, and the server still de-dupes rather than failing. This dialog is about to
      // close, so the notice travels to whoever stays on screen.
      onCreated(created.id, assignedKeyNotice(requestedKey, created.key));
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
            <TextField
              label="Name"
              value={name}
              onChange={(e) => setName(e.target.value)}
              autoFocus
              required
              helperText={nameNotice ?? " "}
              slotProps={{ formHelperText: { sx: { color: nameNotice ? "warning.main" : undefined } } }}
            />
            <TextField
              label="Key"
              value={shownKey}
              onChange={(e) => {
                const next = e.target.value.toUpperCase();
                setKey(next);
                // An emptied field goes back to following the name.
                setKeyEdited(next.length > 0);
              }}
              placeholder="Auto-generated from the name"
              helperText={keyNotice ?? "Short code used in task references, e.g. AGP -> AGP-42"}
              slotProps={{
                htmlInput: { maxLength: 6 },
                formHelperText: { sx: { color: keyNotice ? "warning.main" : undefined } },
              }}
            />
            <TextField label="Description" value={description} onChange={(e) => setDescription(e.target.value)} multiline />
            <Typography variant="caption" sx={{
              color: "text.secondary"
            }}>
              {asProgram
                ? "You'll add child projects and plan the timeline once it's created."
                : "A board with starter columns for this type is created automatically. The type is a starting template - every feature can be toggled later in Settings."}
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
