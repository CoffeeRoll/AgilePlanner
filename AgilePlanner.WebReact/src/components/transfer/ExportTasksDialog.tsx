import { useState } from "react";
import {
  Alert,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  Radio,
  RadioGroup,
  Stack,
  Typography,
} from "@mui/material";
import { useGetTaskExportCountQuery } from "../../store/api";
import { downloadTaskExport, exportScopeParams, type ExportScope } from "../../taskTransfer";
import type { TaskExportOptions } from "../../types";

interface Props {
  projectId: number;
  /** What is being exported, in the words the user is looking at ("Sprint 14", "Backlog"). */
  label: string;
  scope: ExportScope;
  onClose: () => void;
}

/**
 * The export dialog (Specs/ImportExport.md).
 *
 * Two modes rather than a field picker, because they answer different needs and the difference is
 * how many decisions land on whoever imports the file. The count is shown BEFORE the download and
 * the item cap is enforced here as well as on the way in: a product that produces files it then
 * refuses is a trap, and the only place to say so is before the file exists.
 */
export default function ExportTasksDialog({ projectId, label, scope, onClose }: Props) {
  const [options, setOptions] = useState<TaskExportOptions>({
    mode: "full",
    comments: true,
    links: true,
    pluginData: true,
    resources: true,
  });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const { data: count } = useGetTaskExportCountQuery({ projectId, params: exportScopeParams(scope) });

  const minimal = options.mode === "minimal";
  const set = (patch: Partial<TaskExportOptions>) => setOptions((o) => ({ ...o, ...patch }));

  const download = () => {
    setBusy(true);
    setError(null);
    downloadTaskExport(projectId, scope, options)
      .then(onClose)
      .catch((e: unknown) => setError(e instanceof Error ? e.message : "The export could not be produced."))
      .finally(() => setBusy(false));
  };

  const included = ([key, text]: [keyof TaskExportOptions, string]) => (
    <FormControlLabel
      key={key}
      control={
        <Checkbox
          size="small"
          checked={Boolean(options[key])}
          disabled={minimal}
          onChange={(e) => set({ [key]: e.target.checked } as Partial<TaskExportOptions>)}
        />
      }
      label={text}
    />
  );

  return (
    <Dialog open onClose={busy ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        <Stack direction="row" spacing={2} sx={{ alignItems: "baseline", justifyContent: "space-between" }}>
          <span>Export - {label}</span>
          {count && (
            <Typography variant="body2" sx={{ color: "text.secondary" }}>
              {count.count} item{count.count === 1 ? "" : "s"}
            </Typography>
          )}
        </Stack>
      </DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2}>
          {count && !count.withinLimit && (
            <Alert severity="warning">
              An import accepts at most {count.limit} items, and this selection holds {count.count}. Export it
              a sprint or an epic at a time.
            </Alert>
          )}
          {error && <Alert severity="error">{error}</Alert>}

          <div>
            <Typography variant="subtitle2">Mode</Typography>
            <RadioGroup
              value={options.mode}
              onChange={(e) => set({ mode: e.target.value as TaskExportOptions["mode"] })}
            >
              <FormControlLabel
                value="full"
                control={<Radio size="small" />}
                label="Full - everything, for a backup or a move"
              />
              <FormControlLabel
                value="minimal"
                control={<Radio size="small" />}
                label="Minimal - type, title and description only"
              />
            </RadioGroup>
            {/* Links are refs INTO the file, so they resolve against nothing in the target and
                cost the importer no decisions - the one inclusion minimal mode can still carry. */}
            <FormControlLabel
              sx={{ ml: 3 }}
              control={
                <Checkbox
                  size="small"
                  checked={options.links}
                  onChange={(e) => set({ links: e.target.checked })}
                />
              }
              label="Include links between exported tasks"
            />
          </div>

          <div>
            <Typography variant="subtitle2" sx={{ color: minimal ? "text.disabled" : undefined }}>
              Included (full mode)
            </Typography>
            <Stack direction="row" useFlexGap sx={{ flexWrap: "wrap" }}>
              {([
                ["comments", "Comments"],
                ["pluginData", "Plugin data"],
                ["resources", "Resources"],
              ] as [keyof TaskExportOptions, string][]).map(included)}
            </Stack>
          </div>

          <Typography variant="caption" sx={{ color: "text.secondary" }}>
            Minimal exports import with nothing to decide. Full exports restore a project. The file
            contains no project assignment, so it can be imported into any project.
          </Typography>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={busy}>
          Cancel
        </Button>
        <Button
          variant="contained"
          onClick={download}
          disabled={busy || count?.withinLimit === false || count?.count === 0}
        >
          {busy ? "Exporting..." : "Export JSON"}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
