import {
  Alert,
  Box,
  Chip,
  FormControlLabel,
  Paper,
  Stack,
  Switch,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Typography,
} from "@mui/material";
import {
  useGetMeQuery,
  useGetSystemPluginsQuery,
  useGetSystemUsersQuery,
  useSetPluginEnabledMutation,
  useSetUserPermissionsMutation,
} from "../store/api";
import type { UserDto } from "../types";
import LinkTypesSettings from "../components/LinkTypesSettings";
import UserAvatar from "../components/UserAvatar";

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

      {/* Users: creator permissions. */}
      <Box mt={3}>
        <UserPermissions enabled={isSystemAdmin} />
      </Box>

      {/* Link relations are one application-wide pool shared by every project. */}
      <Box mt={3} maxWidth={720}>
        <LinkTypesSettings />
      </Box>
    </Box>
  );
}

/** Assign PROJECT_CREATOR / PROGRAM_CREATOR. System admins hold both implicitly, shown as
 * fixed "Admin" chips rather than editable switches. */
function UserPermissions({ enabled }: { enabled: boolean }) {
  const { data: users = [], isLoading, isError } = useGetSystemUsersQuery(undefined, { skip: !enabled });
  const [setPermissions, { isLoading: saving }] = useSetUserPermissionsMutation();

  const displayName = (u: UserDto) =>
    u.firstName || u.lastName ? `${u.firstName ?? ""} ${u.lastName ?? ""}`.trim() : u.username;

  const toggle = (u: UserDto, field: "isProjectCreator" | "isProgramCreator", value: boolean) =>
    void setPermissions({
      id: u.id,
      body: {
        isProjectCreator: field === "isProjectCreator" ? value : Boolean(u.isProjectCreator),
        isProgramCreator: field === "isProgramCreator" ? value : Boolean(u.isProgramCreator),
      },
    });

  return (
    <Paper variant="outlined" sx={{ p: 2.5, maxWidth: 720 }}>
      <Typography variant="h6" gutterBottom>
        Users
      </Typography>
      <Typography variant="body2" color="text.secondary" mb={1.5}>
        Who can create projects and programs. System admins can always create both.
      </Typography>
      {isLoading ? (
        <Typography color="text.secondary">Loading…</Typography>
      ) : isError ? (
        <Alert severity="error">The user list couldn't be loaded.</Alert>
      ) : (
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>User</TableCell>
              <TableCell align="center">Create projects</TableCell>
              <TableCell align="center">Create programs</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {users.map((u) => (
              <TableRow key={u.id}>
                <TableCell>
                  <Stack direction="row" spacing={1} alignItems="center">
                    <UserAvatar name={displayName(u)} imageUrl={u.profileImageUrl} size={28} tooltip={false} />
                    <Box sx={{ minWidth: 0 }}>
                      <Typography variant="body2" noWrap>
                        {displayName(u)}
                      </Typography>
                      <Typography variant="caption" color="text.secondary" noWrap>
                        {u.email}
                      </Typography>
                    </Box>
                  </Stack>
                </TableCell>
                <TableCell align="center">
                  {u.isSystemAdmin ? (
                    <Chip size="small" label="Admin" />
                  ) : (
                    <FormControlLabel
                      control={
                        <Switch
                          size="small"
                          checked={Boolean(u.isProjectCreator)}
                          disabled={saving}
                          onChange={(_, c) => toggle(u, "isProjectCreator", c)}
                        />
                      }
                      label=""
                      sx={{ m: 0 }}
                    />
                  )}
                </TableCell>
                <TableCell align="center">
                  {u.isSystemAdmin ? (
                    <Chip size="small" label="Admin" />
                  ) : (
                    <FormControlLabel
                      control={
                        <Switch
                          size="small"
                          checked={Boolean(u.isProgramCreator)}
                          disabled={saving}
                          onChange={(_, c) => toggle(u, "isProgramCreator", c)}
                        />
                      }
                      label=""
                      sx={{ m: 0 }}
                    />
                  )}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}
    </Paper>
  );
}
