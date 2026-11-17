import { useState } from "react";
import { useAdjustOnChange } from "../hooks/useAdjustOnChange";
import { useTranslation } from "react-i18next";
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
import { pluginOptionText, pluginText } from "../pluginText";
import type { PluginSettingFieldDto } from "../types";

/**
 * Renders a plugin's declared settings.
 *
 * Generic on purpose (Specs/FrontendPlugins.md): the plugin declares a schema and core draws the
 * form, so a plugin installed at runtime - or one with no frontend at all, as Triage is -
 * can still be configured. Nothing here knows what any particular plugin's fields mean.
 */
export default function PluginSettingsForm({
  namespace,
  fields,
  disabled,
  saving,
  error,
  onSave,
  onReset,
}: {
  /** The plugin's package id, whose catalog has its fields' labels in the reader's language. */
  namespace?: string | null;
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
  const { t } = useTranslation();

  // Drop pending edits once the saved values come back, so the fields show what is stored rather
  // than what was typed. Keyed on the server's own view of each field.
  useAdjustOnChange([fields], () => {
    setEdits({});
  });

  const dirty = Object.keys(edits).length > 0;

  if (fields.length === 0) {
    return (
      <Typography variant="body2" sx={{
        color: "text.secondary"
      }}>{t("plugins.form.none")}</Typography>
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
        // The plugin's own words for its field, from its catalog, or the English it declared.
        const label = pluginText(namespace, `settings.${field.key}.label`, field.label);
        const help = field.help && pluginText(namespace, `settings.${field.key}.help`, field.help);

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
                label={label}
              />
            ) : (
              <TextField
                fullWidth
                size="small"
                label={label}
                required={field.required}
                disabled={disabled}
                select={field.kind === "Select"}
                type={field.kind === "Number" ? "number" : field.kind === "Secret" ? "password" : "text"}
                value={current}
                onChange={(e) => set(e.target.value)}
                placeholder={
                  field.kind === "Secret" && field.hasValue ? t("plugins.form.secretUnchanged") : undefined
                }
                slotProps={{ inputLabel: { shrink: true } }}
              >
                {field.kind === "Select" &&
                  field.options.map((option) => (
                    <MenuItem key={option} value={option}>
                      {pluginOptionText(namespace, `settings.${field.key}.options`, option)}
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
              {help && (
                <Typography variant="caption" sx={{
                  color: "text.secondary"
                }}>
                  {help}
                </Typography>
              )}
              <Box sx={{ flexGrow: 1 }} />
              <SourceChip field={field} />
              {field.isOverridden && (
                <Tooltip title={t("plugins.form.resetHint")}>
                  <span>
                    <Button size="small" disabled={disabled || saving} onClick={() => onReset(field.key)}>
                      {t("plugins.form.reset")}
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
          {saving ? t("plugins.form.saving") : t("common.save")}
        </Button>
        {dirty && (
          <Button size="small" disabled={saving} onClick={() => setEdits({})}>
            {t("plugins.form.discard")}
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
  const { t } = useTranslation();
  const [label, tooltip] =
    field.source === "Project"
      ? [t("plugins.form.sources.project"), t("plugins.form.sources.projectHint")]
      : field.source === "System"
        ? [t("plugins.form.sources.system"), t("plugins.form.sources.systemHint")]
        : field.source === "Configuration"
          ? [t("plugins.form.sources.configuration"), t("plugins.form.sources.configurationHint")]
          : field.source === "Default"
            ? [t("plugins.form.sources.default"), t("plugins.form.sources.defaultHint")]
            : [t("plugins.form.sources.unset"), t("plugins.form.sources.unsetHint")];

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
