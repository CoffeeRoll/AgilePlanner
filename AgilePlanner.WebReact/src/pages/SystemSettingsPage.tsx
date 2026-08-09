import { useState } from "react";
import {
  Alert,
  Box,
  Chip,
  FormControlLabel,
  Paper,
  Stack,
  Switch,
  Tab,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tabs,
  Typography,
} from "@mui/material";
import {
  useGetMeQuery,
  useGetSystemPluginSettingValuesQuery,
  useGetSystemPluginsQuery,
  useGetSystemUsersQuery,
  useResetSystemPluginSettingValueMutation,
  useSetPluginEnabledMutation,
  useSetPluginGrantsMutation,
  useSetSystemPluginSettingValuesMutation,
  useSetUserPermissionsMutation,
} from "../store/api";
import type { PluginStateDto, UserDto } from "../types";
import LinkTypesSettings from "../components/LinkTypesSettings";
import PluginSettingsForm from "../components/PluginSettingsForm";
import PluginInstallSection from "../components/PluginInstallSection";
import UserAvatar from "../components/UserAvatar";

/**
 * System-level administration, visible only to system admins (the Keycloak realm role
 * "admin" — held by the seeded default admin).
 *
 * Split across tabs because the three areas are unrelated: which integrations are loaded and what
 * they may touch, who may create projects and programs, and the shared link vocabulary. Stacking
 * them made the page tall enough that the ones below the fold were easy to miss entirely.
 */
export default function SystemSettingsPage() {
  const { data: me } = useGetMeQuery();
  const isSystemAdmin = Boolean(me?.isSystemAdmin);
  const [tab, setTab] = useState(0);

  if (me && !isSystemAdmin) {
    return (
      <Alert severity="warning">
        System settings are only available to system administrators.
      </Alert>
    );
  }

  return (
    <Box sx={{ maxWidth: 860 }}>
      <Typography variant="h4">System settings</Typography>
      <Typography variant="body2" color="text.secondary" mb={2}>
        Instance-wide administration — visible to system administrators only.
      </Typography>

      <Tabs
        value={tab}
        onChange={(_, v) => setTab(v)}
        variant="scrollable"
        allowScrollButtonsMobile
        sx={{ borderBottom: 1, borderColor: "divider", mb: 3 }}
      >
        <Tab label="Plugins" />
        <Tab label="Users" />
        <Tab label="Link types" />
      </Tabs>

      {tab === 0 && <Plugins enabled={isSystemAdmin} />}
      {tab === 1 && <UserPermissions enabled={isSystemAdmin} />}
      {/* Link relations are one application-wide pool shared by every project. */}
      {tab === 2 && <LinkTypesSettings />}
    </Box>
  );
}

/** Loaded integrations: the enable switch, and what each may do with core data. */
function Plugins({ enabled }: { enabled: boolean }) {
  const { data: plugins = [], isLoading, isError } = useGetSystemPluginsQuery(undefined, {
    skip: !enabled,
  });
  const [setEnabled, { isLoading: saving }] = useSetPluginEnabledMutation();

  return (
    <Box>
      <Typography variant="body2" color="text.secondary" mb={1.5}>
        Dynamically loaded integrations. Disabling a plugin takes effect immediately: its reference
        providers stop resolving, searching, and enriching, and its UI actions disappear. Existing
        references are kept (they just stop refreshing).
      </Typography>

      {isLoading ? (
        <Typography color="text.secondary">Loading…</Typography>
      ) : isError ? (
        <Alert severity="error">The plugin list couldn't be loaded.</Alert>
      ) : plugins.length === 0 ? (
        <Typography variant="body2" color="text.secondary">
          No plugins are loaded. Drop plugin folders into the API's <code>plugins/</code> directory
          and restart — see PLUGINS.md.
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
              <PluginCapabilities plugin={p} />
              <PluginSettings name={p.name} enabled={enabled} />
            </Paper>
          ))}
        </Stack>
      )}

      {/* Installing joins this tab rather than adding a page: an administrator managing plugins
          should not have to know which of two screens a given plugin is on. Admin-gated by the
          endpoints themselves, and this whole tab is already behind the system-admin check. */}
      {enabled && (
        <Box sx={{ mt: 3, pt: 2, borderTop: 1, borderColor: "divider" }}>
          <PluginInstallSection />
        </Box>
      )}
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
    <Box>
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
    </Box>
  );
}

/**
 * A plugin's system-scope settings, on its own card in the plugin list.
 *
 * Fetched per plugin rather than with the list: most plugins are never configured in a given
 * visit, and the schema plus effective values is a second query per plugin for something usually
 * left alone. A plugin that declares nothing renders nothing.
 */
function PluginSettings({ name, enabled }: { name: string; enabled: boolean }) {
  const { data, isLoading } = useGetSystemPluginSettingValuesQuery(name);
  const [save, { isLoading: saving, error: saveError }] = useSetSystemPluginSettingValuesMutation();
  const [reset] = useResetSystemPluginSettingValueMutation();

  const fields = data?.fields ?? [];
  if (isLoading || fields.length === 0) {
    return null;
  }

  return (
    <Box sx={{ mt: 1.5, pl: 6 }}>
      <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 1 }}>
        Settings — these override deployment configuration and apply on the next request.
      </Typography>
      <PluginSettingsForm
        fields={fields}
        disabled={!enabled}
        saving={saving}
        error={saveError ? "The settings couldn't be saved." : undefined}
        onSave={(values) => void save({ name, values })}
        onReset={(key) => void reset({ name, key })}
      />
    </Box>
  );
}

/**
 * What a plugin asks to do with core data, and what it may actually use
 * (Specs/PluginDataAccess.md §C, D3).
 *
 * A plugin nobody has reviewed holds its install-time grant — installing it was the consent, since
 * it was already running in-process with its own schema. That shows as "not reviewed" rather than
 * silently reading as approval. Once an admin touches it, their decision stands, and a plugin that
 * later asks for MORE keeps what it had while the new request waits for a yes.
 */
function PluginCapabilities({ plugin }: { plugin: PluginStateDto }) {
  const [setGrants, { isLoading: saving }] = useSetPluginGrantsMutation();
  const requested = [...plugin.requiredCapabilities, ...plugin.optionalCapabilities];

  if (requested.length === 0 && !plugin.requiresSystemActor) {
    return null; // asks for nothing — nothing to approve
  }

  const granted = new Set(plugin.grantedCapabilities);
  const toggle = (cap: string, on: boolean) => {
    const next = new Set(granted);
    if (on) next.add(cap);
    else next.delete(cap);
    void setGrants({ name: plugin.name, capabilities: [...next] });
  };

  return (
    <Box sx={{ mt: 1, pt: 1, borderTop: 1, borderColor: "divider" }}>
      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap mb={0.5}>
        <Typography variant="caption" color="text.secondary">
          Core data access
        </Typography>
        {plugin.autoGranted && (
          <Chip
            size="small"
            color="info"
            variant="outlined"
            label="Not reviewed"
            title="These came from installing the plugin, not from a decision. Approve or revoke any of them to record yours."
          />
        )}
        {plugin.needsReapproval && (
          <Chip
            size="small"
            color="warning"
            label="Asks for more — review"
            title="This plugin now requests something beyond what was approved. What it already had keeps working; the new request is denied until you approve it."
          />
        )}
      </Stack>

      {plugin.capabilityRationale && (
        <Typography variant="caption" color="text.secondary" display="block" mb={0.5}>
          {plugin.capabilityRationale}
        </Typography>
      )}

      <Stack direction="row" spacing={0.5} flexWrap="wrap" useFlexGap>
        {requested.map((cap) => {
          const required = plugin.requiredCapabilities.includes(cap);
          const on = granted.has(cap);
          // Destructive capabilities are never granted on install, so a required one showing as off
          // is the policy working — say that, or it reads as a bug.
          const needsApproval = plugin.capabilitiesNeedingApproval.includes(cap);
          return (
            <Chip
              key={cap}
              size="small"
              variant={on ? "filled" : "outlined"}
              color={on ? "success" : needsApproval ? "warning" : "default"}
              label={required ? `${cap} (required)` : cap}
              disabled={saving}
              onClick={() => toggle(cap, !on)}
              title={
                on
                  ? "Granted — click to revoke"
                  : needsApproval
                    ? "Not granted. This one can't be undone if it goes wrong, so it always needs an explicit yes — click to approve."
                    : "Not granted — click to approve"
              }
            />
          );
        })}
      </Stack>

      {plugin.requiresSystemActor && (
        <Typography variant="caption" color="text.secondary" display="block" mt={0.75}>
          Also asks to act on its own, without a user. That is decided per project by each
          project's admin, and is off until they turn it on.
        </Typography>
      )}
    </Box>
  );
}
