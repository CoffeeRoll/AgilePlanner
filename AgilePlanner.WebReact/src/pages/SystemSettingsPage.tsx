import { useState } from "react";
import { Trans, useTranslation } from "react-i18next";
import { Link as RouterLink } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  Collapse,
  FormControlLabel,
  IconButton,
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
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
} from "@mui/material";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import SettingsIcon from "@mui/icons-material/Settings";
import {
  PLUGIN_ROW_STATE_LABEL,
  comparePluginRows,
  pluginMatches,
  pluginRowState,
  type PluginRowState,
} from "../pluginRows";
import {
  useGetMeQuery,
  useGetSystemPluginsQuery,
  useGetSystemUsersQuery,
  useSetPluginEnabledMutation,
  useSetPluginGrantsMutation,
  useSetUserPermissionsMutation,
} from "../store/api";
import type { PluginStateDto, UserDto } from "../types";
import BannerSettings from "../components/BannerSettings";
import PartnerAppsSettings from "../components/PartnerAppsSettings";
import LinkTypesSettings from "../components/LinkTypesSettings";
import CardHierarchySettings from "../components/CardHierarchySettings";
import SystemHealthSettings from "../components/SystemHealthSettings";
import PluginSettingsDialog from "../components/PluginSettingsDialog";
import UserAvatar from "../components/UserAvatar";

/**
 * System-level administration, visible only to system admins (the Keycloak realm role
 * "admin" - held by the seeded default admin).
 *
 * Split across tabs because the areas are unrelated: which integrations are loaded and what they
 * may touch, who may create projects and programs, the shared link vocabulary, and how the instance
 * is behaving. Stacking them made the page tall enough that the ones below the fold were easy to
 * miss entirely.
 */
export default function SystemSettingsPage() {
  const { data: me } = useGetMeQuery();
  const isSystemAdmin = Boolean(me?.isSystemAdmin);
  const [tab, setTab] = useState(0);
  const { t } = useTranslation();

  if (me && !isSystemAdmin) {
    return (
      <Alert severity="warning">
        {t("systemSettings.adminOnly")}
      </Alert>
    );
  }

  return (
    <Box sx={{ maxWidth: 860 }}>
      <Typography variant="h4">{t("systemSettings.title")}</Typography>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 2
        }}>
        {t("systemSettings.intro")}
      </Typography>

      <Tabs
        value={tab}
        onChange={(_, v) => setTab(v)}
        variant="scrollable"
        allowScrollButtonsMobile
        sx={{ borderBottom: 1, borderColor: "divider", mb: 3 }}
      >
        <Tab label={t("systemSettings.tabs.plugins")} />
        <Tab label={t("systemSettings.tabs.users")} />
        <Tab label={t("systemSettings.tabs.linkTypes")} />
        <Tab label={t("systemSettings.tabs.health")} />
        <Tab label={t("systemSettings.tabs.banners")} />
        <Tab label={t("systemSettings.tabs.otherApps")} />
        <Tab label={t("systemSettings.tabs.hierarchy")} />
      </Tabs>

      {/* Settings live behind the gear on each row rather than on a tab of their own. The tab
          existed because the forms were once rendered INLINE in every row, which made the list
          unreadable; a dialog keeps the list one line per plugin without making someone find the
          same plugin again in a second list. */}
      {tab === 0 && <Plugins enabled={isSystemAdmin} />}
      {tab === 1 && <UserPermissions enabled={isSystemAdmin} />}
      {/* Link relations are one application-wide pool shared by every project. */}
      {tab === 2 && <LinkTypesSettings />}
      {/* Always present for a system admin, even when the feature is off: the switch that turns it
          on lives inside it, and a tab that only appears once the thing is enabled leaves nowhere
          to enable it from (Specs/Telemetry.md section 11). */}
      {tab === 3 && <SystemHealthSettings />}
      {/* Notices shown to every user beneath the navigation bar. */}
      {tab === 4 && <BannerSettings />}
      {/* The waffle menu's links. System administrators only: every user sees the same menu. */}
      {tab === 5 && <PartnerAppsSettings />}
      {/* The levels of the card hierarchy and the built-in types, shared by every project. */}
      {tab === 6 && <CardHierarchySettings />}
    </Box>
  );
}

/** Loaded integrations: the enable switch, and what each may do with core data. */
function Plugins({ enabled }: { enabled: boolean }) {
  const { data: plugins = [], isLoading, isError } = useGetSystemPluginsQuery(undefined, {
    skip: !enabled,
  });
  const [setEnabled, { isLoading: saving }] = useSetPluginEnabledMutation();
  const { t } = useTranslation();

  return (
    <Box>
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 1.5
        }}>
        {t("plugins.list.intro")}
      </Typography>

      {/* At the top: finding a new plugin is a thing you arrive here wanting to do, and at the
          bottom it sat below a list that grows without limit. */}
      {enabled && (
        <Box sx={{ mb: 2 }}>
          <Button component={RouterLink} to="/system/plugins" variant="outlined">
            {t("plugins.list.browse")}
          </Button>
        </Box>
      )}

      {isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("common.loading")}</Typography>
      ) : isError ? (
        <Alert severity="error">{t("plugins.list.loadFailed")}</Alert>
      ) : plugins.length === 0 ? (
        <Typography variant="body2" sx={{
          color: "text.secondary"
        }}>
          <Trans i18nKey="plugins.list.none" components={{ code: <code /> }} />
        </Typography>
      ) : (
        <PluginList
          plugins={plugins}
          saving={saving}
          enabled={enabled}
          onToggle={(name, on) => void setEnabled({ name, enabled: on })}
        />
      )}


    </Box>
  );
}


const STATE_COLOR: Record<PluginRowState, "success" | "warning" | "default"> = {
  approval: "warning",
  disabled: "default",
  loaded: "success",
};

function PluginList({
  plugins,
  saving,
  enabled,
  onToggle,
}: {
  plugins: PluginStateDto[];
  saving: boolean;
  enabled: boolean;
  onToggle: (name: string, enabled: boolean) => void;
}) {
  // Which plugin's settings dialog is open, if any.
  const [configuring, setConfiguring] = useState<string | null>(null);
  const [query, setQuery] = useState("");
  const [filter, setFilter] = useState<"all" | "enabled" | "disabled" | "attention">("all");
  // One row open at a time, so the page never becomes a wall of expanded panels.
  const [open, setOpen] = useState<string | null>(null);
  const { t } = useTranslation();

  const rows = plugins
    .map((p) => ({ plugin: p, state: pluginRowState(p) }))
    .sort(comparePluginRows);

  const attention = rows.filter((r) => r.state === "approval").length;
  const disabled = rows.filter((r) => r.state === "disabled").length;

  const needle = query.trim().toLowerCase();
  const shown = rows.filter(({ plugin, state }) => {
    if (filter === "enabled" && !plugin.enabled) return false;
    if (filter === "disabled" && plugin.enabled) return false;
    if (filter === "attention" && state !== "approval") return false;
    return pluginMatches(plugin, needle);
  });

  return (
    <Box>
      {/* The three questions someone arrives with, answered before they read anything else.
          Counts at zero say nothing rather than showing a zero. */}
      <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 1, flexWrap: "wrap" }}>
        <Typography variant="body2" sx={{ color: "text.secondary" }}>
          {disabled > 0
            ? t("plugins.list.countDisabled", { count: plugins.length, disabled })
            : t("plugins.list.count", { count: plugins.length })}
        </Typography>
        {attention > 0 && (
          <Chip
            size="small"
            color="warning"
            label={t("plugins.list.needsApproval", { count: attention })}
            onClick={() => setFilter("attention")}
          />
        )}
      </Stack>

      <Stack direction="row" spacing={1} sx={{ mb: 1.5, flexWrap: "wrap", gap: 1 }}>
        <TextField
          size="small"
          placeholder={t("plugins.list.search")}
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          sx={{ flexGrow: 1, minWidth: 200 }}
        />
        <ToggleButtonGroup
          size="small"
          exclusive
          value={filter}
          onChange={(_, v) => v && setFilter(v)}
        >
          <ToggleButton value="all">{t("plugins.list.filters.all")}</ToggleButton>
          <ToggleButton value="enabled">{t("plugins.list.filters.enabled")}</ToggleButton>
          <ToggleButton value="disabled">{t("plugins.list.filters.disabled")}</ToggleButton>
          <ToggleButton value="attention">{t("plugins.list.filters.attention")}</ToggleButton>
        </ToggleButtonGroup>
      </Stack>

      {shown.length === 0 ? (
        // Distinct from having none installed: the fix is to change the search.
        <Alert severity="info" variant="outlined">
          {t("plugins.list.noMatch", { count: plugins.length })}
        </Alert>
      ) : (
        <Stack spacing={0.5}>
          {shown.map(({ plugin, state }) => (
            <PluginRow
              key={plugin.name}
              plugin={plugin}
              state={state}
              saving={saving}
              expanded={open === plugin.name}
              onExpand={() => setOpen(open === plugin.name ? null : plugin.name)}
              onConfigure={() => setConfiguring(plugin.name)}
              onToggle={onToggle}
            />
          ))}
        </Stack>
      )}

      <PluginSettingsDialog
        name={configuring}
        enabled={enabled}
        open={configuring !== null}
        onClose={() => setConfiguring(null)}
      />
    </Box>
  );
}

/**
 * One plugin, at a FIXED height when collapsed.
 *
 * The height is the point rather than a detail: rows that size themselves to their contents make a
 * list look cluttered however good each row is. It also forces the capability detail off the row,
 * which is what keeps the state column scannable.
 */
function PluginRow({
  plugin,
  state,
  saving,
  expanded,
  onExpand,
  onConfigure,
  onToggle,
}: {
  plugin: PluginStateDto;
  state: PluginRowState;
  saving: boolean;
  expanded: boolean;
  onExpand: () => void;
  onConfigure: () => void;
  onToggle: (name: string, enabled: boolean) => void;
}) {
  const { t } = useTranslation();
  // Two chips, then a count. All of them are in the expansion, so nothing is lost.
  const shownKeys = plugin.providerKeys.slice(0, 2);
  const extraKeys = plugin.providerKeys.length - shownKeys.length;

  return (
    <Paper variant="outlined">
      <Stack
        direction="row"
        spacing={1.5}
        onClick={onExpand}
        sx={{ alignItems: "center", height: 48, px: 1.5, cursor: "pointer" }}
      >
        <Typography noWrap title={plugin.name} sx={{ fontWeight: 600, flexBasis: 180, flexShrink: 0 }}>
          {plugin.name}
        </Typography>

        {/* The version that is RUNNING. Without it the list says a plugin is loaded but not which
            build, and after an update the only way to tell was to open the browse page. */}
        <Typography
          variant="caption"
          noWrap
          title={plugin.version ? t("plugins.list.loadedVersion", { version: plugin.version }) : t("plugins.list.noVersion")}
          sx={{ color: "text.secondary", flexShrink: 0, fontVariantNumeric: "tabular-nums" }}
        >
          {plugin.version ?? "-"}
        </Typography>

        <Stack direction="row" spacing={0.5} sx={{ flexGrow: 1, minWidth: 0, overflow: "hidden" }}>
          {shownKeys.map((key) => (
            <Chip key={key} size="small" variant="outlined" label={key} />
          ))}
          {extraKeys > 0 && <Chip size="small" variant="outlined" label={`+${extraKeys}`} />}
        </Stack>

        {/* Never truncates: this is the column the page is scanned for. */}
        <Chip size="small" color={STATE_COLOR[state]} label={t(PLUGIN_ROW_STATE_LABEL[state])} sx={{ flexShrink: 0 }} />
        <Tooltip title={t("plugins.list.configure", { name: plugin.name })}>
          <IconButton
            size="small"
            sx={{ flexShrink: 0 }}
            onClick={(e) => {
              // The whole row toggles the expansion, so the gear has to keep its click.
              e.stopPropagation();
              onConfigure();
            }}
          >
            <SettingsIcon fontSize="small" />
          </IconButton>
        </Tooltip>
        <ExpandMoreIcon
          fontSize="small"
          sx={{ flexShrink: 0, transform: expanded ? "rotate(180deg)" : undefined }}
        />
      </Stack>

      {/* Exempt from the fixed height: someone opened this to read detail. */}
      <Collapse in={expanded} unmountOnExit>
        <Box sx={{ px: 1.5, pb: 1.5, pt: 0.5, borderTop: 1, borderColor: "divider" }}>
          <Stack direction="row" spacing={1.5} sx={{ alignItems: "center", mb: 1 }}>
            <Switch
              checked={plugin.enabled}
              disabled={saving}
              onChange={(_, checked) => onToggle(plugin.name, checked)}
              slotProps={{ input: { "aria-label": t("plugins.list.enable", { name: plugin.name }) } }}
            />
            <Typography variant="body2" sx={{ color: "text.secondary" }}>
              {plugin.enabled
                ? t("plugins.list.enabledAssembly", { assembly: plugin.assemblyName })
                : t("plugins.list.disabledAssembly", { assembly: plugin.assemblyName })}
            </Typography>
          </Stack>
          <PluginCapabilities plugin={plugin} />
        </Box>
      </Collapse>
    </Paper>
  );
}

/** Assign PROJECT_CREATOR / PROGRAM_CREATOR. System admins hold both implicitly, shown as
 * fixed "Admin" chips rather than editable switches. */
function UserPermissions({ enabled }: { enabled: boolean }) {
  const { data: users = [], isLoading, isError } = useGetSystemUsersQuery(undefined, { skip: !enabled });
  const [setPermissions, { isLoading: saving }] = useSetUserPermissionsMutation();
  const { t } = useTranslation();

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
      <Typography
        variant="body2"
        sx={{
          color: "text.secondary",
          mb: 1.5
        }}>
        {t("systemSettings.users.intro")}
      </Typography>
      {isLoading ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{t("common.loading")}</Typography>
      ) : isError ? (
        <Alert severity="error">{t("systemSettings.users.loadFailed")}</Alert>
      ) : (
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>{t("systemSettings.users.columns.user")}</TableCell>
              <TableCell align="center">{t("systemSettings.users.columns.createProjects")}</TableCell>
              <TableCell align="center">{t("systemSettings.users.columns.createPrograms")}</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {users.map((u) => (
              <TableRow key={u.id}>
                <TableCell>
                  <Stack direction="row" spacing={1} sx={{
                    alignItems: "center"
                  }}>
                    <UserAvatar name={displayName(u)} imageUrl={u.profileImageUrl} size={28} tooltip={false} />
                    <Box sx={{ minWidth: 0 }}>
                      <Typography variant="body2" noWrap>
                        {displayName(u)}
                      </Typography>
                      <Typography variant="caption" noWrap sx={{
                        color: "text.secondary"
                      }}>
                        {u.email}
                      </Typography>
                    </Box>
                  </Stack>
                </TableCell>
                <TableCell align="center">
                  {u.isSystemAdmin ? (
                    <Chip size="small" label={t("systemSettings.users.admin")} />
                  ) : (
                    <FormControlLabel
                      control={
                        <Switch
                          size="small"
                          checked={Boolean(u.isProjectCreator)}
                          disabled={saving}
                          onChange={(_, c) => toggle(u, "isProjectCreator", c)}
                          // The form label is empty (the column heading says what it is), so the
                          // switch is named for its user and its permission.
                          slotProps={{ input: { "aria-label": t("systemSettings.users.createProjectsNamed", { name: displayName(u) }) } }}
                        />
                      }
                      label=""
                      sx={{ m: 0 }}
                    />
                  )}
                </TableCell>
                <TableCell align="center">
                  {u.isSystemAdmin ? (
                    <Chip size="small" label={t("systemSettings.users.admin")} />
                  ) : (
                    <FormControlLabel
                      control={
                        <Switch
                          size="small"
                          checked={Boolean(u.isProgramCreator)}
                          disabled={saving}
                          onChange={(_, c) => toggle(u, "isProgramCreator", c)}
                          slotProps={{ input: { "aria-label": t("systemSettings.users.createProgramsNamed", { name: displayName(u) }) } }}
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
 * What a plugin asks to do with core data, and what it may actually use
 * (Specs/PluginDataAccess.md section C, D3).
 *
 * A plugin nobody has reviewed holds its install-time grant - installing it was the consent, since
 * it was already running in-process with its own schema. That shows as "not reviewed" rather than
 * silently reading as approval. Once an admin touches it, their decision stands, and a plugin that
 * later asks for MORE keeps what it had while the new request waits for a yes.
 */
function PluginCapabilities({ plugin }: { plugin: PluginStateDto }) {
  const [setGrants, { isLoading: saving }] = useSetPluginGrantsMutation();
  const { t } = useTranslation();
  const requested = [...plugin.requiredCapabilities, ...plugin.optionalCapabilities];

  if (requested.length === 0 && !plugin.requiresSystemActor) {
    return null; // asks for nothing - nothing to approve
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
      <Stack
        direction="row"
        spacing={1}
        useFlexGap
        sx={{
          alignItems: "center",
          flexWrap: "wrap",
          mb: 0.5
        }}>
        <Typography variant="caption" sx={{
          color: "text.secondary"
        }}>
          {t("plugins.capabilities.title")}
        </Typography>
        {plugin.autoGranted && (
          <Chip
            size="small"
            color="info"
            variant="outlined"
            label={t("plugins.capabilities.notReviewed")}
            title={t("plugins.capabilities.notReviewedHint")}
          />
        )}
        {plugin.needsReapproval && (
          <Chip
            size="small"
            color="warning"
            label={t("plugins.capabilities.asksForMore")}
            title={t("plugins.capabilities.asksForMoreHint")}
          />
        )}
      </Stack>

      {plugin.capabilityRationale && (
        <Typography
          variant="caption"
          sx={{
            color: "text.secondary",
            display: "block",
            mb: 0.5
          }}>
          {plugin.capabilityRationale}
        </Typography>
      )}

      <Stack direction="row" spacing={0.5} useFlexGap sx={{
        flexWrap: "wrap"
      }}>
        {requested.map((cap) => {
          const required = plugin.requiredCapabilities.includes(cap);
          const on = granted.has(cap);
          // Destructive capabilities are never granted on install, so a required one showing as off
          // is the policy working - say that, or it reads as a bug.
          const needsApproval = plugin.capabilitiesNeedingApproval.includes(cap);
          return (
            <Chip
              key={cap}
              size="small"
              variant={on ? "filled" : "outlined"}
              color={on ? "success" : needsApproval ? "warning" : "default"}
              label={required ? t("plugins.capabilities.required", { capability: cap }) : cap}
              disabled={saving}
              onClick={() => toggle(cap, !on)}
              title={
                on
                  ? t("plugins.capabilities.granted")
                  : needsApproval
                    ? t("plugins.capabilities.needsExplicitYes")
                    : t("plugins.capabilities.notGranted")
              }
            />
          );
        })}
      </Stack>

      {plugin.requiresSystemActor && (
        <Typography
          variant="caption"
          sx={{
            color: "text.secondary",
            display: "block",
            mt: 0.75
          }}>
          {t("plugins.capabilities.systemActor")}
        </Typography>
      )}
    </Box>
  );
}
