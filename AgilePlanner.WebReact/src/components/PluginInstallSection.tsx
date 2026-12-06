import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  AlertTitle,
  Box,
  Button,
  Chip,
  DialogActions,
  DialogContent,
  DialogTitle,
  Link,
  MenuItem,
  Paper,
  Stack,
  TextField,
  Tooltip,
  Typography,
} from "@mui/material";
import ArrowDropDownIcon from "@mui/icons-material/ArrowDropDown";
import {
  useAddPluginCatalogMutation,
  useGetAvailablePluginsQuery,
  useInstallPluginMutation,
  useRemovePluginCatalogMutation,
  useRestartApiMutation,
  useUninstallPluginMutation,
} from "../store/api";
import type { AvailablePluginDto, PluginCatalogSourceDto, PluginVersionDto } from "../types";
import { formatList } from "../format";
import { apiErrorMessage, apiMessageText } from "../apiError";
import ResponsiveDialog from "./ResponsiveDialog";

/**
 * The plugin sources, and the list of what they offer.
 *
 * Rendered by PluginBrowsePage, which owns the search box and the filter - this keeps the fetch
 * and the states around it (unreachable sources, pending restart, the install dialog) in one
 * place, while the page decides what slice of the list is on screen.
 */
export default function PluginInstallSection({
  query = "",
  filter = "all",
}: {
  query?: string;
  filter?: "all" | "available" | "installed" | "updates";
} = {}) {
  const { data, isLoading, isError, refetch, isFetching } = useGetAvailablePluginsQuery();
  const [pending, setPending] = useState<{ plugin: AvailablePluginDto; version: PluginVersionDto } | null>(null);
  // Progress for "update all", so a run of several installs reports where it got to rather than
  // spinning silently.
  const [bulk, setBulk] = useState<{ done: number; total: number; failed: string[] } | null>(null);
  const [installPlugin] = useInstallPluginMutation();
  const { t } = useTranslation();

  if (isLoading) {
    return null;
  }
  if (isError || !data) {
    return <Alert severity="error">{t("plugins.install.catalogsFailed")}</Alert>;
  }

  const needle = query.trim().toLowerCase();
  // Every installed plugin with a newer COMPATIBLE version. Incompatible ones are excluded by
  // construction: updateAvailable is computed against the latest compatible version, so "update
  // all" can never quietly move a plugin to something this host refuses to load.
  const updatable = data.plugins.filter(
    (p) => p.updateAvailable && p.latestCompatibleVersion,
  );

  const updateAll = async () => {
    setBulk({ done: 0, total: updatable.length, failed: [] });
    const failed: string[] = [];
    // Sequential on purpose. These download and unpack into the same directory, and a failure
    // part way through should leave a clear "3 of 6 updated" rather than an unknown mixture.
    for (const [index, plugin] of updatable.entries()) {
      try {
        const outcome = await installPlugin({
          packageId: plugin.id,
          version: plugin.latestCompatibleVersion!,
        }).unwrap();
        if (!outcome.installed) failed.push(plugin.name);
      } catch {
        failed.push(plugin.name);
      }
      setBulk({ done: index + 1, total: updatable.length, failed: [...failed] });
    }
    void refetch();
  };

  const matching = data.plugins.filter((p) => {
    if (filter === "available" && p.installed) return false;
    if (filter === "installed" && !p.installed) return false;
    if (filter === "updates" && !p.updateAvailable) return false;
    if (needle.length === 0) return true;
    // Name and summary only. Matching on the package id would surface a plugin for a search that
    // never appears on screen, which reads as a wrong result rather than a clever one.
    return p.name.toLowerCase().includes(needle) || p.summary.toLowerCase().includes(needle);
  });

  return (
    <Box>
      <RestartBanner pending={data.pendingRestart} canRestart={data.canRestart} />

      {updatable.length > 0 && (
        <Alert
          severity="info"
          variant="outlined"
          sx={{ mb: 1 }}
          action={
            <Button size="small" onClick={() => void updateAll()} disabled={bulk !== null}>
              {bulk ? t("plugins.install.updating", { done: bulk.done, total: bulk.total }) : t("plugins.install.updateAll", { count: updatable.length })}
            </Button>
          }
        >
          {t("plugins.install.updates", { count: updatable.length })}
        </Alert>
      )}

      {bulk && bulk.done === bulk.total && (
        <Alert
          severity={bulk.failed.length > 0 ? "warning" : "success"}
          variant="outlined"
          sx={{ mb: 1 }}
          onClose={() => setBulk(null)}
        >
          {bulk.failed.length > 0
            ? t("plugins.install.updatedSome", {
                done: bulk.total - bulk.failed.length,
                total: bulk.total,
                failed: formatList(bulk.failed),
              })
            : t("plugins.install.updatedAll", { count: bulk.total })}
        </Alert>
      )}
      <Sources sources={data.sources} onRetry={() => void refetch()} retrying={isFetching} />

      <Box sx={{ mt: 2 }}>
        {data.plugins.length === 0 ? (
          <EmptyState sources={data.sources} />
        ) : matching.length === 0 ? (
          // Distinct from having nothing at all: the sources are fine, the search excluded
          // everything, and the fix is to change the search rather than the configuration.
          <Alert severity="info" variant="outlined">
            {t("plugins.install.noMatch", { count: data.plugins.length })}
          </Alert>
        ) : (
          <Stack spacing={1}>
            {matching.map((plugin) => (
              <AvailablePlugin key={plugin.id} plugin={plugin} onInstall={(v) => setPending({ plugin, version: v })} />
            ))}
          </Stack>
        )}
      </Box>

      <ConfirmInstall pending={pending} onClose={() => setPending(null)} />
    </Box>
  );
}

/**
 * Why there is nothing to install, in terms of what the reader can act on.
 *
 * This said "Configure a catalog with Plugins__Catalogs__0", which names an environment variable
 * an administrator has very likely never seen and cannot change from here anyway. The three
 * reasons the list is empty have different answers, and only one of them is anybody's to fix from
 * this screen.
 */
function EmptyState({ sources }: { sources: { read: boolean }[] }) {
  const { t } = useTranslation();
  if (sources.length === 0) {
    return (
      <Alert severity="info" variant="outlined">
        <AlertTitle>{t("plugins.install.empty.noSourcesTitle")}</AlertTitle>
        {t("plugins.install.empty.noSources")}
      </Alert>
    );
  }

  if (sources.every((s) => !s.read)) {
    return (
      <Alert severity="warning" variant="outlined">
        <AlertTitle>{t("plugins.install.empty.unreachableTitle")}</AlertTitle>
        {t("plugins.install.empty.unreachable")}
      </Alert>
    );
  }

  return (
    <Alert severity="info" variant="outlined">
      <AlertTitle>{t("plugins.install.empty.nothingTitle")}</AlertTitle>
      {t("plugins.install.empty.nothing")}
    </Alert>
  );
}

/**
 * Plugins on disk that produced no loaded plugin.
 *
 * The app cannot restart the API - nor should it be able to. So it says what to do, and because
 * the condition is computed rather than remembered, this clears itself once the restart happens
 * and STAYS if a plugin fails to load, instead of the plugin quietly never appearing.
 */
function RestartBanner({ pending, canRestart }: { pending: string[]; canRestart: boolean }) {
  const [restart, { isLoading, isSuccess, error }] = useRestartApiMutation();
  const { t } = useTranslation();

  if (pending.length === 0) {
    return null;
  }

  return (
    <Alert severity="warning" sx={{ mb: 2 }}>
      <AlertTitle>{t("plugins.install.restartTitle")}</AlertTitle>
      <Typography variant="body2" gutterBottom>
        {t("plugins.install.restartPending", { count: pending.length, names: formatList(pending) })}
      </Typography>

      {isSuccess ? (
        <Typography variant="body2">{t("plugins.install.restarting")}</Typography>
      ) : canRestart ? (
        <Stack direction="row" spacing={1} sx={{
          alignItems: "center"
        }}>
          <Button size="small" variant="outlined" color="inherit" disabled={isLoading}
                  onClick={() => void restart()}>
            {isLoading ? t("plugins.install.restartingButton") : t("plugins.install.restartNow")}
          </Button>
          <Typography variant="caption">{t("plugins.install.restartHint")}</Typography>
          {error != null && (
            <Typography variant="caption" color="error">
              {apiErrorMessage(error, t("plugins.install.restartFailed"))}
            </Typography>
          )}
        </Stack>
      ) : (
        // Not offered where nothing would bring the API back: one click would be an outage.
        <Typography variant="caption" component="pre" sx={{ m: 0 }}>
          {/* i18n-exempt: a shell command, typed exactly as written whatever the language */}
          docker compose restart api
        </Typography>
      )}
    </Alert>
  );
}

/**
 * The configured catalogs and their state.
 *
 * An unreadable one is shown rather than dropped: fewer plugins in the list is indistinguishable
 * from a plugin having been withdrawn, and sends an administrator looking in the wrong place.
 */
function Sources({
  sources,
  onRetry,
  retrying,
}: {
  sources: PluginCatalogSourceDto[];
  onRetry: () => void;
  retrying: boolean;
}) {
  const [add, { isLoading: adding, error: addError }] = useAddPluginCatalogMutation();
  const [remove] = useRemovePluginCatalogMutation();
  const [url, setUrl] = useState("");
  const { t } = useTranslation();

  const failed = sources.filter((s) => !s.read);

  return (
    <Stack spacing={1}>
      <Typography variant="subtitle2">{t("plugins.install.sources")}</Typography>

      {sources.map((source) => (
        <Stack
          key={source.url}
          direction="row"
          spacing={1}
          useFlexGap
          sx={{
            alignItems: "center",
            flexWrap: "wrap"
          }}>
          <Chip
            size="small"
            variant="outlined"
            color={source.read ? "default" : "error"}
            label={source.name ?? source.url}
          />
          <Typography
            variant="caption"
            sx={{
              color: "text.secondary",
              wordBreak: "break-all",
              flexGrow: 1
            }}>
            {source.url}
          </Typography>
          {!source.read && (
            <Typography variant="caption" color="error">
              {source.error}
            </Typography>
          )}
          {/* Set by the deployment: removable on the server, not from here. Shown rather than
              hidden, so the list explains itself instead of looking arbitrarily inconsistent. */}
          {source.locked ? (
            <Tooltip title={t("plugins.install.lockedHint")}>
              <Chip size="small" variant="outlined" label={t("plugins.install.locked")} />
            </Tooltip>
          ) : (
            <Button size="small" color="error" onClick={() => void remove({ url: source.url })}>
              {t("plugins.install.remove")}
            </Button>
          )}
        </Stack>
      ))}

      {addError != null && (
        <Alert severity="error">
          {apiErrorMessage(addError, t("plugins.install.addFailed"))}
        </Alert>
      )}

      <Stack direction="row" spacing={1} sx={{
        alignItems: "flex-start"
      }}>
        <TextField
          size="small"
          fullWidth
          label={t("plugins.install.addSource")}
          placeholder="https://example.com/catalog.json" // i18n-exempt: an example address, the same in every language
          helperText={t("plugins.install.addSourceHint")}
          value={url}
          onChange={(e) => setUrl(e.target.value)}
        />
        <Button
          size="small"
          variant="outlined"
          sx={{ mt: 0.5 }}
          disabled={adding || url.trim().length === 0}
          onClick={() => void add({ url: url.trim() }).unwrap().then(() => setUrl("")).catch(() => {})}
        >
          {adding ? t("plugins.install.adding") : t("common.add")}
        </Button>
        {failed.length > 0 && (
          <Button size="small" sx={{ mt: 0.5 }} onClick={onRetry} disabled={retrying}>
            {retrying ? t("plugins.install.retrying") : t("plugins.install.retry")}
          </Button>
        )}
      </Stack>
    </Stack>
  );
}

function AvailablePlugin({
  plugin,
  onInstall,
}: {
  plugin: AvailablePluginDto;
  onInstall: (version: PluginVersionDto) => void;
}) {
  // Defaults to the newest COMPATIBLE version, not the newest - which may need a server upgrade.
  const [selected, setSelected] = useState(plugin.latestCompatibleVersion ?? plugin.versions[0]?.version ?? "");
  const [showAll, setShowAll] = useState(false);
  const { t } = useTranslation();
  const version = plugin.versions.find((v) => v.version === selected);

  return (
    <Paper variant="outlined" sx={{ px: 1.5, py: 1 }}>
      <Stack
        direction="row"
        spacing={1.5}
        useFlexGap
        sx={{
          alignItems: "flex-start",
          flexWrap: "wrap"
        }}>
        <Box sx={{ minWidth: 0, flexGrow: 1 }}>
          <Stack
            direction="row"
            spacing={1}
            useFlexGap
            sx={{
              alignItems: "center",
              flexWrap: "wrap"
            }}>
            <Typography sx={{
              fontWeight: 600
            }}>{plugin.name}</Typography>
            {plugin.installed && <Chip size="small" label={t("plugins.install.installedVersion", { version: plugin.installedVersion ?? "" })} />}
            {plugin.updateAvailable && <Chip size="small" color="info" label={t("plugins.install.updateAvailable")} />}
          </Stack>
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
            {plugin.summary}
          </Typography>
          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            {plugin.publisher
              ? t("plugins.install.fromPublisher", { publisher: plugin.publisher, catalog: plugin.catalogName })
              : t("plugins.install.fromCatalog", { catalog: plugin.catalogName })}
          </Typography>
        </Box>

        <Stack direction="row" spacing={1} sx={{
          alignItems: "center"
        }}>
          {showAll ? (
            <TextField
              select
              size="small"
              label={t("plugins.install.version")}
              value={selected}
              onChange={(e) => setSelected(e.target.value)}
              sx={{ minWidth: 190 }}
            >
              {plugin.versions.map((v) => (
                // Incompatible versions are LISTED and disabled. Hiding them makes an
                // administrator looking for a version they know exists think the catalog is broken.
                <MenuItem key={v.version} value={v.version} disabled={!v.compatible}>
                  {!v.compatible && v.deprecated
                    ? t("plugins.install.versionIncompatibleDeprecated", { version: v.version })
                    : !v.compatible
                      ? t("plugins.install.versionIncompatible", { version: v.version })
                      : v.deprecated
                        ? t("plugins.install.versionDeprecated", { version: v.version })
                        : v.version}
                </MenuItem>
              ))}
            </TextField>
          ) : (
            <Button
              size="small"
              onClick={() => setShowAll(true)}
              disabled={plugin.versions.length <= 1}
              endIcon={<ArrowDropDownIcon />}
            >
              {selected || "-"}
            </Button>
          )}

          <Tooltip title={version?.incompatibleReasonCoded && !version.compatible ? apiMessageText(version.incompatibleReasonCoded) : ""}>
            <span>
              <Button
                variant="contained"
                size="small"
                disabled={!version?.compatible}
                onClick={() => version && onInstall(version)}
              >
                {plugin.updateAvailable ? t("plugins.install.update") : plugin.installed ? t("plugins.install.reinstall") : t("plugins.install.install")}
              </Button>
            </span>
          </Tooltip>

          {plugin.installed && <RemoveButton plugin={plugin} />}
        </Stack>
      </Stack>

      {version && !version.compatible && (
        <Typography
          variant="caption"
          color="error"
          sx={{
            display: "block",
            mt: 0.5
          }}>
          {version.incompatibleReasonCoded && apiMessageText(version.incompatibleReasonCoded)}
        </Typography>
      )}
    </Paper>
  );
}

/**
 * Removing an installed plugin.
 *
 * Confirmed, because it is destructive-looking and people hesitate over exactly one question -
 * whether their data goes with it. It does not, and saying so in the prompt is the difference
 * between a decision and a gamble.
 */
function RemoveButton({ plugin }: { plugin: AvailablePluginDto }) {
  const [uninstall, { isLoading }] = useUninstallPluginMutation();
  const [asking, setAsking] = useState(false);
  const { t } = useTranslation();

  return (
    <>
      <Button size="small" color="error" disabled={isLoading} onClick={() => setAsking(true)}>
        {isLoading ? t("plugins.install.removing") : t("plugins.install.remove")}
      </Button>
      <ResponsiveDialog open={asking} onClose={() => setAsking(false)} maxWidth="xs" fullWidth>
        <DialogTitle>{t("plugins.install.removeTitle", { name: plugin.name })}</DialogTitle>
        <DialogContent dividers>
          <Typography variant="body2" gutterBottom>
            {t("plugins.install.removePages")}
          </Typography>
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
            {t("plugins.install.removeKeeps")}
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setAsking(false)}>{t("common.cancel")}</Button>
          <Button
            color="error"
            variant="contained"
            onClick={() => {
              void uninstall({ packageId: plugin.id });
              setAsking(false);
            }}
          >
            {t("plugins.install.remove")}
          </Button>
        </DialogActions>
      </ResponsiveDialog>
    </>
  );
}

/**
 * What an administrator agrees to.
 *
 * Every plugin confirms identically, first-party or not: a dialog that varies by publisher teaches
 * people that some installs need no reading, which is the habit that lets the dangerous one
 * through. Shown before anything is downloaded.
 */
function ConfirmInstall({
  pending,
  onClose,
}: {
  pending: { plugin: AvailablePluginDto; version: PluginVersionDto } | null;
  onClose: () => void;
}) {
  const [install, { isLoading, data: result, error, reset }] = useInstallPluginMutation();
  const { t } = useTranslation();

  const close = () => {
    reset();
    onClose();
  };

  if (!pending) {
    return null;
  }
  const { plugin, version } = pending;
  const capabilities = [...version.requiredCapabilities, ...version.optionalCapabilities];

  return (
    <ResponsiveDialog open onClose={close} maxWidth="sm" fullWidth>
      <DialogTitle>
        {t("plugins.install.confirmTitle", { name: plugin.name, version: version.version })}
      </DialogTitle>
      <DialogContent dividers>
        {result?.installed ? (
          <Alert severity="success">
            <AlertTitle>{t("plugins.install.installed", { name: plugin.name, version: result.version ?? version.version })}</AlertTitle>
          </Alert>
        ) : (
          <Stack spacing={2}>
            {error != null && (
              <Alert severity="error">
                {apiErrorMessage(error, t("plugins.install.installFailed"))}
              </Alert>
            )}

            <Box>
              <Typography variant="subtitle2">{t("plugins.install.from")}</Typography>
              <Typography variant="body2" sx={{
                color: "text.secondary"
              }}>
                {plugin.publisher
                  ? t("plugins.install.viaPublisher", { publisher: plugin.publisher, catalog: plugin.catalogName })
                  : plugin.catalogName}
              </Typography>
            </Box>

            <Box>
              <Typography variant="subtitle2">{t("plugins.install.permissions")}</Typography>
              {capabilities.length === 0 && !version.requiresSystemActor ? (
                <Typography variant="body2" sx={{
                  color: "text.secondary"
                }}>
                  {t("plugins.install.noAccess")}
                </Typography>
              ) : (
                <>
                  {version.capabilityRationale && (
                    <Typography variant="body2" gutterBottom sx={{
                      color: "text.secondary"
                    }}>
                      {version.capabilityRationale}
                    </Typography>
                  )}
                  <Stack direction="row" spacing={0.5} useFlexGap sx={{
                    flexWrap: "wrap"
                  }}>
                    {capabilities.map((c) => (
                      <Chip
                        key={c}
                        size="small"
                        variant="outlined"
                        color={version.requiredCapabilities.includes(c) ? "warning" : "default"}
                        label={c}
                      />
                    ))}
                  </Stack>
                  {/* Its own line: acting with no user present is a different kind of ask. */}
                  {version.requiresSystemActor && (
                    <Typography
                      variant="body2"
                      sx={{
                        color: "warning.main",
                        mt: 1
                      }}>
                      {t("plugins.install.noUser")}
                    </Typography>
                  )}
                </>
              )}
              {/* The permissions above govern the plugin's SERVER half only. Its frontend is a
                  script running in this page with no sandbox, so it can do anything the signed-in
                  user can. Saying so here is the whole mitigation while that remains true - a
                  permissions list that quietly covers half the plugin is worse than none, because
                  it reads as a boundary. See Specs/PluginArchitecture.md, "Trust model". */}
              <Typography variant="caption" sx={{ color: "text.secondary", display: "block", mt: 1 }}>
                {t("plugins.install.trust")}
              </Typography>
            </Box>

            <Box>
              <Typography variant="subtitle2">{t("plugins.install.license")}</Typography>
              <Typography variant="body2" sx={{
                color: "text.secondary"
              }}>
                {version.license ?? t("plugins.install.notStated")}
                {version.licenseUrl && (
                  <>
                    {" - "}
                    <Link href={version.licenseUrl} target="_blank" rel="noopener noreferrer">
                      {t("plugins.install.fullText")}
                    </Link>
                  </>
                )}
              </Typography>
            </Box>

            <Alert severity="info">
              {version.ownsTables ? t("plugins.install.runsWithTables") : t("plugins.install.runsWith")}
            </Alert>
          </Stack>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={close}>{result?.installed ? t("plugins.install.close") : t("common.cancel")}</Button>
        {!result?.installed && (
          <Button
            variant="contained"
            disabled={isLoading}
            onClick={() => void install({ packageId: plugin.id, version: version.version })}
          >
            {isLoading ? t("plugins.install.installing") : t("plugins.install.install")}
          </Button>
        )}
      </DialogActions>
    </ResponsiveDialog>
  );
}
