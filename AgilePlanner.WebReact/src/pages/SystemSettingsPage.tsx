import { Alert, Box, Chip, Paper, Stack, Switch, Typography } from "@mui/material";
import { useGetMeQuery, useGetSystemPluginsQuery, useSetPluginEnabledMutation } from "../store/api";
import LinkTypesSettings from "../components/LinkTypesSettings";

/**
 * System-level administration, visible only to system admins (the Keycloak realm role
 * "admin" — held by the seeded default admin). Lists the dynamically loaded backend plugins
 * with enable/disable toggles; toggling takes effect immediately (the API filters disabled
 * plugins' providers per request), no restart required.
 */
export default function SystemSettingsPage() {
  const { data: me } = useGetMeQuery();
  const isSystemAdmin = Boolean(me?.isSystemAdmin);
  const { data: plugins = [], isLoading, isError } = useGetSystemPluginsQuery(undefined, {
    skip: !isSystemAdmin,
  });
  const [setEnabled, { isLoading: saving }] = useSetPluginEnabledMutation();

  if (me && !isSystemAdmin) {
    return (
      <Alert severity="warning">
        System settings are only available to system administrators.
      </Alert>
    );
  }

  return (
    <Box>
      <Typography variant="h4">System settings</Typography>
      <Typography variant="body2" color="text.secondary" mb={2}>
        Instance-wide administration — visible to system administrators only.
      </Typography>

      <Paper variant="outlined" sx={{ p: 2.5, maxWidth: 720 }}>
        <Typography variant="h6" gutterBottom>
          Plugins
        </Typography>
        <Typography variant="body2" color="text.secondary" mb={1.5}>
          Dynamically loaded integrations. Disabling a plugin takes effect immediately: its
          reference providers stop resolving, searching, and enriching, and its UI actions
          disappear. Existing references are kept (they just stop refreshing).
        </Typography>

        {isLoading ? (
          <Typography color="text.secondary">Loading…</Typography>
        ) : isError ? (
          <Alert severity="error">The plugin list couldn't be loaded.</Alert>
        ) : plugins.length === 0 ? (
          <Typography variant="body2" color="text.secondary">
            No plugins are loaded. Drop plugin folders into the API's <code>plugins/</code>{" "}
            directory and restart — see PLUGINS.md.
          </Typography>
        ) : (
          <Stack spacing={1}>
            {plugins.map((p) => (
              <Paper key={p.name} variant="outlined" sx={{ px: 1.5, py: 1 }}>
                <Stack direction="row" alignItems="center" spacing={1.5} flexWrap="wrap">
                  <Switch
                    checked={p.enabled}
                    disabled={saving}
                    onChange={(_, checked) => void setEnabled({ name: p.name, enabled: checked })}
                    slotProps={{ input: { "aria-label": `Enable ${p.name}` } }}
                  />
                  <Box sx={{ minWidth: 0, flexGrow: 1 }}>
                    <Typography fontWeight={600}>{p.name}</Typography>
                    <Typography variant="caption" color="text.secondary">
                      {p.assemblyName}
                    </Typography>
                  </Box>
                  <Stack direction="row" spacing={0.5} flexWrap="wrap" useFlexGap>
                    {p.providerKeys.map((key) => (
                      <Chip key={key} size="small" variant="outlined" label={key} />
                    ))}
                  </Stack>
                  {!p.enabled && <Chip size="small" color="warning" label="Disabled" />}
                </Stack>
              </Paper>
            ))}
          </Stack>
        )}
      </Paper>

      {/* Link relations are one application-wide pool shared by every project. */}
      <Box mt={3} maxWidth={720}>
        <LinkTypesSettings />
      </Box>
    </Box>
  );
}
