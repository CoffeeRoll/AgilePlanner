import { useState } from "react";
import {
  Alert,
  AlertTitle,
  Box,
  Button,
  Chip,
  Dialog,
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

  if (isLoading) {
    return null;
  }
  if (isError || !data) {
    return <Alert severity="error">The plugin catalogs couldn't be read.</Alert>;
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
              {bulk ? `Updating ${bulk.done}/${bulk.total}...` : `Update all (${updatable.length})`}
            </Button>
          }
        >
          {updatable.length === 1
            ? "1 plugin has a compatible update."
            : `${updatable.length} plugins have compatible updates.`}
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
            ? `Updated ${bulk.total - bulk.failed.length} of ${bulk.total}. Failed: ${bulk.failed.join(", ")}.`
            : `Updated ${bulk.total}. Restart the API to finish.`}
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
            No plugins match. {data.plugins.length} available in total.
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
  if (sources.length === 0) {
    return (
      <Alert severity="info" variant="outlined">
        <AlertTitle>No plugin sources are set up</AlertTitle>
        Plugins come from a source you point this server at. Add one below - whoever publishes
        the plugins you want will tell you its address.
      </Alert>
    );
  }

  if (sources.every((s) => !s.read)) {
    return (
      <Alert severity="warning" variant="outlined">
        <AlertTitle>The plugin sources could not be reached</AlertTitle>
        Nothing can be listed until at least one of them answers. The errors are shown above; Retry
        once whatever they point at is reachable.
      </Alert>
    );
  }

  return (
    <Alert severity="info" variant="outlined">
      <AlertTitle>Nothing to install</AlertTitle>
      The plugin sources were read successfully and list no plugins.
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

  if (pending.length === 0) {
    return null;
  }

  return (
    <Alert severity="warning" sx={{ mb: 2 }}>
      <AlertTitle>Restart the API to finish</AlertTitle>
      <Typography variant="body2" gutterBottom>
        {pending.join(", ")} {pending.length === 1 ? "is" : "are"} waiting for a restart. Pages
        contributed by a plugin already work; anything a plugin does on the server starts - or
        stops, if it was removed - once the API restarts.
      </Typography>

      {isSuccess ? (
        <Typography variant="body2">Restarting. Reload this page in a few seconds.</Typography>
      ) : canRestart ? (
        <Stack direction="row" spacing={1} sx={{
          alignItems: "center"
        }}>
          <Button size="small" variant="outlined" color="inherit" disabled={isLoading}
                  onClick={() => void restart()}>
            {isLoading ? "Restarting…" : "Restart now"}
          </Button>
          <Typography variant="caption">Takes a few seconds. Anyone using AgilePlanner will see it reconnect.</Typography>
          {error != null && (
            <Typography variant="caption" color="error">
              {(error as { data?: { message?: string } })?.data?.message ?? "The restart couldn't be started."}
            </Typography>
          )}
        </Stack>
      ) : (
        // Not offered where nothing would bring the API back: one click would be an outage.
        <Typography variant="caption" component="pre" sx={{ m: 0 }}>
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

  const failed = sources.filter((s) => !s.read);

  return (
    <Stack spacing={1}>
      <Typography variant="subtitle2">Plugin sources</Typography>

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
            <Tooltip title="Set up by whoever runs this server. Change it there.">
              <Chip size="small" variant="outlined" label="From the server" />
            </Tooltip>
          ) : (
            <Button size="small" color="error" onClick={() => void remove({ url: source.url })}>
              Remove
            </Button>
          )}
        </Stack>
      ))}

      {addError != null && (
        <Alert severity="error">
          {(addError as { data?: { message?: string } })?.data?.message ?? "That catalog couldn't be added."}
        </Alert>
      )}

      <Stack direction="row" spacing={1} sx={{
        alignItems: "flex-start"
      }}>
        <TextField
          size="small"
          fullWidth
          label="Add a plugin source"
          placeholder="https://example.com/catalog.json"
          helperText="The address of a catalog. Whoever publishes the plugins you want will tell you what it is."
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
          {adding ? "Adding…" : "Add"}
        </Button>
        {failed.length > 0 && (
          <Button size="small" sx={{ mt: 0.5 }} onClick={onRetry} disabled={retrying}>
            {retrying ? "Retrying…" : "Retry"}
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
            {plugin.installed && <Chip size="small" label={`Installed ${plugin.installedVersion ?? ""}`} />}
            {plugin.updateAvailable && <Chip size="small" color="info" label="Update available" />}
          </Stack>
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
            {plugin.summary}
          </Typography>
          <Typography variant="caption" sx={{
            color: "text.secondary"
          }}>
            {plugin.publisher ? `${plugin.publisher} · ` : ""}
            from {plugin.catalogName}
          </Typography>
        </Box>

        <Stack direction="row" spacing={1} sx={{
          alignItems: "center"
        }}>
          {showAll ? (
            <TextField
              select
              size="small"
              label="Version"
              value={selected}
              onChange={(e) => setSelected(e.target.value)}
              sx={{ minWidth: 190 }}
            >
              {plugin.versions.map((v) => (
                // Incompatible versions are LISTED and disabled. Hiding them makes an
                // administrator looking for a version they know exists think the catalog is broken.
                <MenuItem key={v.version} value={v.version} disabled={!v.compatible}>
                  {v.version}
                  {!v.compatible ? " - incompatible" : ""}
                  {v.deprecated ? " - deprecated" : ""}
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

          <Tooltip title={version && !version.compatible ? (version.incompatibleReason ?? "") : ""}>
            <span>
              <Button
                variant="contained"
                size="small"
                disabled={!version?.compatible}
                onClick={() => version && onInstall(version)}
              >
                {plugin.updateAvailable ? "Update" : plugin.installed ? "Reinstall" : "Install"}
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
          {version.version} {version.incompatibleReason}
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

  return (
    <>
      <Button size="small" color="error" disabled={isLoading} onClick={() => setAsking(true)}>
        {isLoading ? "Removing…" : "Remove"}
      </Button>
      <Dialog open={asking} onClose={() => setAsking(false)} maxWidth="xs" fullWidth>
        <DialogTitle>Remove {plugin.name}?</DialogTitle>
        <DialogContent dividers>
          <Typography variant="body2" gutterBottom>
            Its pages disappear straight away. Anything it does on the server keeps working until
            the API is restarted.
          </Typography>
          <Typography variant="body2" sx={{
            color: "text.secondary"
          }}>
            Anything it has stored is kept - its settings, its permissions, and any data of its own.
            Installing it again picks up where you left off.
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setAsking(false)}>Cancel</Button>
          <Button
            color="error"
            variant="contained"
            onClick={() => {
              void uninstall({ packageId: plugin.id });
              setAsking(false);
            }}
          >
            Remove
          </Button>
        </DialogActions>
      </Dialog>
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
    <Dialog open onClose={close} maxWidth="sm" fullWidth>
      <DialogTitle>
        Install {plugin.name} {version.version}?
      </DialogTitle>
      <DialogContent dividers>
        {result?.installed ? (
          <Alert severity="success">
            <AlertTitle>{result.message}</AlertTitle>
          </Alert>
        ) : (
          <Stack spacing={2}>
            {error != null && (
              <Alert severity="error">
                {(error as { data?: { message?: string } })?.data?.message ?? "The plugin couldn't be installed."}
              </Alert>
            )}

            <Box>
              <Typography variant="subtitle2">From</Typography>
              <Typography variant="body2" sx={{
                color: "text.secondary"
              }}>
                {plugin.publisher ? `${plugin.publisher}, via ` : ""}
                {plugin.catalogName}
              </Typography>
            </Box>

            <Box>
              <Typography variant="subtitle2">Permissions</Typography>
              {capabilities.length === 0 && !version.requiresSystemActor ? (
                <Typography variant="body2" sx={{
                  color: "text.secondary"
                }}>
                  Asks for no access to your projects' data.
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
                      Asks to act with no user present. Off until a project turns it on.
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
                Covers what the plugin's server code may touch. Its pages run inside AgilePlanner
                with no sandbox, so installing one means trusting its author with this instance.
              </Typography>
            </Box>

            <Box>
              <Typography variant="subtitle2">License</Typography>
              <Typography variant="body2" sx={{
                color: "text.secondary"
              }}>
                {version.license ?? "Not stated"}
                {version.licenseUrl && (
                  <>
                    {" - "}
                    <Link href={version.licenseUrl} target="_blank" rel="noopener noreferrer">
                      full text
                    </Link>
                  </>
                )}
              </Typography>
            </Box>

            <Alert severity="info">
              Runs with the server's permissions. Its pages work as soon as it is installed; anything
              it does on the server starts after the API is restarted.
              {version.ownsTables && " It creates its own database tables on first start."}
            </Alert>
          </Stack>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={close}>{result?.installed ? "Close" : "Cancel"}</Button>
        {!result?.installed && (
          <Button
            variant="contained"
            disabled={isLoading}
            onClick={() => void install({ packageId: plugin.id, version: version.version })}
          >
            {isLoading ? "Installing…" : "Install"}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}
