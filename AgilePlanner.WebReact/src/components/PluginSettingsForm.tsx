import { useEffect, useState } from "react";
import {
  Alert,
  Box,
  Button,
  Chip,
  FormControlLabel,
  MenuItem,
  Stack,
  Switch,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import type { PluginSettingFieldDto } from "../types";

/**
 * Renders a plugin's declared settings.
 *
 * Generic on purpose (Specs/FrontendPlugins.md): the plugin declares a schema and core draws the
 * form, so a plugin installed at runtime - or one with no frontend at all, as Mattermost is -
 * can still be configured. Nothing here knows what any particular plugin's fields mean.
 */
export default function PluginSettingsForm({
  fields,
  disabled,
  saving,
  error,
  onSave,
  onReset,
}: {
  fields: PluginSettingFieldDto[];
  disabled?: boolean;
  saving?: boolean;
  error?: string;
  /** Only the keys the user actually changed; everything else must be left alone. */
  onSave: (values: Record<string, string | null>) => void;
  onReset: (key: string) => void;
}) {
  // Edits only. A key absent from here is a key the server should not touch - which is what keeps
  // a secret the client never received from being blanked when the form around it is saved.
  const [edits, setEdits] = useState<Record<string, string>>({});

  // Drop pending edits once the saved values come back, so the fields show what is stored rather
  // than what was typed. Keyed on the server's own view of each field.
  useEffect(() => {
    setEdits({});
  }, [fields]);

  const dirty = Object.keys(edits).length > 0;

  if (fields.length === 0) {
    return (
      <Typography variant="body2" sx={{
        color: "text.secondary"
      }}>This plugin has no settings.
              </Typography>
    );
  }

  return (
    <Stack spacing={2}>
      {error && <Alert severity="error">{error}</Alert>}

      {fields.map((field) => {
        const edited = edits[field.key];
        // A secret's value is never sent to us, so its input starts empty and a placeholder says
        // whether one is stored. Typing replaces it; leaving it alone keeps what is there.
        const current = edited ?? (field.kind === "Secret" ? "" : field.value ?? "");
        const set = (value: string) => setEdits((e) => ({ ...e, [field.key]: value }));

        return (
          <Box key={field.key}>
            {field.kind === "Bool" ? (
              <FormControlLabel
                control={
                  <Switch
                    checked={current === "true"}
                    disabled={disabled}
                    onChange={(_, checked) => set(checked ? "true" : "false")}
                  />
                }
                label={field.label}
              />
            ) : (
              <TextField
                fullWidth
                size="small"
                label={field.label}
                required={field.required}
                disabled={disabled}
                select={field.kind === "Select"}
                type={field.kind === "Number" ? "number" : field.kind === "Secret" ? "password" : "text"}
                value={current}
                onChange={(e) => set(e.target.value)}
                placeholder={
                  field.kind === "Secret" && field.hasValue ? "•••••••• (unchanged)" : undefined
                }
                slotProps={{ inputLabel: { shrink: true } }}
              >
                {field.kind === "Select" &&
                  field.options.map((option) => (
                    <MenuItem key={option} value={option}>
                      {option}
                    </MenuItem>
                  ))}
              </TextField>
            )}

            <Stack
              direction="row"
              spacing={1}
              useFlexGap
              sx={{
                alignItems: "center",
                flexWrap: "wrap",
                mt: 0.5
              }}>
              {field.help && (
                <Typography variant="caption" sx={{
                  color: "text.secondary"
                }}>
                  {field.help}
                </Typography>
              )}
              <Box sx={{ flexGrow: 1 }} />
              <SourceChip field={field} />
              {field.isOverridden && (
                <Tooltip title="Delete the stored value and go back to what this inherits">
                  <span>
                    <Button size="small" disabled={disabled || saving} onClick={() => onReset(field.key)}>
                      Reset
                    </Button>
                  </span>
                </Tooltip>
              )}
            </Stack>
          </Box>
        );
      })}

      <Stack direction="row" spacing={1}>
        <Button
          variant="contained"
          size="small"
          disabled={disabled || saving || !dirty}
          onClick={() => onSave(edits)}
        >
          {saving ? "Saving…" : "Save"}
        </Button>
        {dirty && (
          <Button size="small" disabled={saving} onClick={() => setEdits({})}>
            Discard changes
          </Button>
        )}
      </Stack>
    </Stack>
  );
}

/**
 * Where the current value comes from.
 *
 * Worth showing rather than just displaying the value: a field filled in from an environment
 * variable looks identical to one stored here, and the difference decides whether editing a file
 * will silently override what someone typed - or whether Reset does anything at all.
 */
function SourceChip({ field }: { field: PluginSettingFieldDto }) {
  const [label, tooltip] =
    field.source === "Project"
      ? ["Set for this project", "Stored against this project"]
      : field.source === "System"
        ? ["Set here", "Stored for the whole instance"]
        : field.source === "Configuration"
          ? ["From deployment config", "Inherited from an environment variable; saving here overrides it"]
          : field.source === "Default"
            ? ["Default", "The plugin's own default"]
            : ["Not set", "Nothing supplies a value"];

  return (
    <Tooltip title={tooltip}>
      <Chip
        size="small"
        variant="outlined"
        label={label}
        color={field.source === "Unset" && field.required ? "warning" : "default"}
      />
    </Tooltip>
  );
}
