import { useState } from "react";
import { Alert, Box, List, ListItemButton, ListItemText, Paper, Stack, Typography } from "@mui/material";
import {
  useGetSystemPluginSettingValuesQuery,
  useGetSystemPluginsQuery,
  useResetSystemPluginSettingValueMutation,
  useSetSystemPluginSettingValuesMutation,
} from "../store/api";
import PluginSettingsForm from "./PluginSettingsForm";

/**
 * Configuring plugins, on a screen of its own.
 *
 * These forms used to render inside every row of the plugin list, which put a plugin's on/off
 * switch, its capability approvals, its settings and the whole install browser on one page. Pick a
 * plugin here and configure that one; the Plugins tab goes back to being about what is installed
 * and what it is allowed to do.
 *
 * Only the selected plugin's settings are fetched, so this stays one request rather than one per
 * plugin - which is what the inline version cost on every visit.
 */
export default function PluginSettingsTab({ enabled }: { enabled: boolean }) {
  const { data: plugins = [], isLoading } = useGetSystemPluginsQuery();
  const [selected, setSelected] = useState<string | null>(null);

  if (isLoading) {
    return null;
  }
  if (plugins.length === 0) {
    return (
      <Typography variant="body2" sx={{
        color: "text.secondary"
      }}>No plugins are installed, so there is nothing to configure.
              </Typography>
    );
  }

  const current = selected ?? plugins[0].name;

  return (
    <Stack direction={{ xs: "column", sm: "row" }} spacing={2} sx={{
      alignItems: "flex-start"
    }}>
      <Paper variant="outlined" sx={{ minWidth: 200, flexShrink: 0 }}>
        <List dense disablePadding>
          {plugins.map((plugin) => (
            <ListItemButton
              key={plugin.name}
              selected={plugin.name === current}
              onClick={() => setSelected(plugin.name)}
            >
              <ListItemText
                primary={plugin.name}
                secondary={plugin.enabled ? undefined : "Disabled"}
                slotProps={{ secondary: { color: "warning.main" } }}
              />
            </ListItemButton>
          ))}
        </List>
      </Paper>

      <Box sx={{ flexGrow: 1, minWidth: 0 }}>
        <PluginSettings name={current} enabled={enabled} />
      </Box>
    </Stack>
  );
}

function PluginSettings({ name, enabled }: { name: string; enabled: boolean }) {
  const { data, isLoading } = useGetSystemPluginSettingValuesQuery(name);
  const [save, { isLoading: saving, error: saveError }] = useSetSystemPluginSettingValuesMutation();
  const [reset] = useResetSystemPluginSettingValueMutation();

  if (isLoading) {
    return null;
  }

  return (
    <Box>
      <Typography variant="subtitle1">{name}</Typography>
      <Typography
        variant="caption"
        sx={{
          color: "text.secondary",
          display: "block",
          mb: 1.5
        }}>
        These override deployment configuration and apply on the next request — no restart needed.
      </Typography>

      {data && data.fields.length === 0 ? (
        <Alert severity="info" variant="outlined">
          {name} has no settings.
        </Alert>
      ) : (
        <PluginSettingsForm
          fields={data?.fields ?? []}
          disabled={!enabled}
          saving={saving}
          error={saveError ? "The settings couldn't be saved." : undefined}
          onSave={(values) => void save({ name, values })}
          onReset={(key) => void reset({ name, key })}
        />
      )}
    </Box>
  );
}
