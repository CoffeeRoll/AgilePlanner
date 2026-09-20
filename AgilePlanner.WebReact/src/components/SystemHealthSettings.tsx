import {
  Alert,
  AlertTitle,
  Box,
  Chip,
  CircularProgress,
  FormControlLabel,
  Paper,
  Stack,
  Switch,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tooltip,
  Typography,
} from "@mui/material";
import {
  checkSeverity,
  formatCount,
  formatDuration,
  formatPercent,
  formatRate,
  formatRatio,
  overallStatus,
  telemetryState,
} from "../health";
import {
  useGetSystemHealthQuery,
  useSetSystemHealthEnabledMutation,
} from "../store/api";
import type { HealthMetricsDto } from "../types";

/**
 * System health: is anything wrong, and is the system keeping up.
 *
 * Deliberately NARROW. The audience is an administrator who is here because something felt slow or
 * a plugin misbehaved - not an SRE, and not somebody who is going to write PromQL. So: a handful of
 * numbers with a clear reading, and Grafana one link away for everything else. Reproducing Grafana
 * here is how a planning tool grows a second-rate metrics UI nobody uses (Specs/Telemetry.md).
 *
 * The awkward part this page has to handle honestly: an administrator can switch the VIEW on and
 * still have nothing to show, because COLLECTION is decided by the chart and read once at startup.
 * So the API sends back why, and each reason gets its own message rather than a tab of empty
 * charts that reads as a broken feature.
 */
export default function SystemHealthSettings() {
  const { data, isLoading, isError, refetch } = useGetSystemHealthQuery();
  const [setEnabled, { isLoading: saving }] = useSetSystemHealthEnabledMutation();

  const state = telemetryState(data?.telemetry);
  const enabled = Boolean(data?.telemetry.settingEnabled);

  return (
    <Box>
      <Typography variant="body2" sx={{ color: "text.secondary", mb: 2 }}>
        How this instance is behaving right now. Health checks run regardless; the rest needs
        telemetry enabled on the deployment.
      </Typography>

      <Paper variant="outlined" sx={{ p: 2, mb: 3 }}>
        <FormControlLabel
          control={
            <Switch
              checked={enabled}
              disabled={saving || isLoading}
              onChange={(e) => setEnabled(e.target.checked)}
            />
          }
          label="Show system health for this instance"
        />
        <Typography variant="caption" sx={{ display: "block", color: "text.secondary" }}>
          {/* Says plainly what this switch does NOT do. Somebody who expects it to start
              collecting metrics will otherwise read the empty state below as a bug. */}
          This controls whether the numbers are shown. It does not start or stop collecting them:
          that is a deployment setting, read once when the service starts.
        </Typography>
      </Paper>

      {isLoading && <CircularProgress size={24} />}
      {isError && (
        <Alert severity="error">
          Could not read system health from the API.
        </Alert>
      )}

      {data && (
        <Stack spacing={3}>
          <Checks checks={data.checks} />

          {state === "off" && (
            <Alert severity="info">
              System health is switched off for this instance. Turn it on above to see request
              rates, latency and database activity.
            </Alert>
          )}

          {state === "unconfigured" && (
            <Alert severity="info">
              <AlertTitle>No metrics to show</AlertTitle>
              {data.telemetry.detail}
            </Alert>
          )}

          {state === "unreachable" && (
            <Alert severity="warning" onClose={() => refetch()}>
              <AlertTitle>The metrics store is not responding</AlertTitle>
              {data.telemetry.detail}
            </Alert>
          )}

          {state === "ready" && data.metrics && <Metrics metrics={data.metrics} />}
        </Stack>
      )}
    </Box>
  );
}

/**
 * The API's own health checks.
 *
 * First, and shown in every state, because "can this instance reach its database" is the first
 * question and it does not need a metrics stack to answer. It is what makes this tab worth opening
 * on a deployment that never enabled telemetry.
 */
function Checks({ checks }: { checks: { name: string; status: string; description?: string | null; durationMs: number }[] }) {
  const overall = overallStatus(checks);
  return (
    <Box>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 1 }}>
        <Typography variant="h6">Service status</Typography>
        <Chip
          size="small"
          label={overall}
          color={overall === "Healthy" ? "success" : overall === "Degraded" ? "warning" : "error"}
        />
      </Stack>
      {checks.length === 0 ? (
        <Alert severity="warning">This instance reported no health checks.</Alert>
      ) : (
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>Check</TableCell>
              <TableCell>Status</TableCell>
              <TableCell align="right">Took</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {checks.map((c) => (
              <TableRow key={c.name}>
                <TableCell>
                  {c.name}
                  {c.description && (
                    <Typography variant="caption" sx={{ display: "block", color: "text.secondary" }}>
                      {c.description}
                    </Typography>
                  )}
                </TableCell>
                <TableCell>
                  <Chip size="small" label={c.status} color={checkSeverity(c.status)} />
                </TableCell>
                <TableCell align="right">{Math.round(c.durationMs)} ms</TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}
    </Box>
  );
}

function Stat({ label, value, hint }: { label: string; value: string; hint?: string }) {
  const body = (
    <Paper variant="outlined" sx={{ p: 2, minWidth: 140, flex: "1 1 140px" }}>
      <Typography variant="caption" sx={{ color: "text.secondary" }}>
        {label}
      </Typography>
      <Typography variant="h5">{value}</Typography>
    </Paper>
  );
  return hint ? <Tooltip title={hint}>{body}</Tooltip> : body;
}

function Metrics({ metrics }: { metrics: HealthMetricsDto }) {
  const down = metrics.targets.filter((t) => !t.up);
  return (
    <Stack spacing={3}>
      <Box>
        <Typography variant="h6" sx={{ mb: 1 }}>
          Traffic, last 5 minutes
        </Typography>
        <Stack direction="row" spacing={2} useFlexGap sx={{ flexWrap: "wrap" }}>
          <Stat
            label="Requests"
            value={formatRate(metrics.requestsPerSecond)}
            hint="Health probes are excluded, so an idle system reads zero."
          />
          <Stat
            label="Errors"
            value={formatPercent(metrics.errorRate)}
            hint="Server errors only. A rejected login or a stale link is the API working."
          />
          <Stat label="Median" value={formatDuration(metrics.latencyP50Seconds)} />
          <Stat
            label="95th percentile"
            value={formatDuration(metrics.latencyP95Seconds)}
            hint="Distinguishes slow for everyone from slow for some."
          />
          <Stat label="In flight" value={formatCount(metrics.activeRequests)} />
        </Stack>
      </Box>

      <Box>
        <Typography variant="h6" sx={{ mb: 1 }}>
          Database
        </Typography>
        <Stack direction="row" spacing={2} useFlexGap sx={{ flexWrap: "wrap" }}>
          <Stat
            label="Connections in use"
            value={formatRatio(metrics.dbConnectionsUsed, metrics.dbConnectionsMax)}
            hint="Approaching the maximum is the usual cause of latency that looks like a slow database."
          />
          <Stat label="Query 95th percentile" value={formatDuration(metrics.dbQueryP95Seconds)} />
        </Stack>
      </Box>

      <Box>
        <Typography variant="h6" sx={{ mb: 1 }}>
          Monitored services
        </Typography>
        {metrics.targets.length === 0 ? (
          <Alert severity="info">Nothing is being scraped yet.</Alert>
        ) : (
          <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: "wrap" }}>
            {metrics.targets.map((t) => (
              <Chip
                key={t.job}
                size="small"
                label={t.job}
                color={t.up ? "success" : "error"}
                variant={t.up ? "outlined" : "filled"}
              />
            ))}
          </Stack>
        )}
        {down.length > 0 && (
          <Alert severity="warning" sx={{ mt: 1 }}>
            Not responding: {down.map((t) => t.job).join(", ")}.
          </Alert>
        )}
      </Box>
    </Stack>
  );
}
