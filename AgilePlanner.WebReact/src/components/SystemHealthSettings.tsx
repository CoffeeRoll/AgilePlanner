import { useTranslation } from "react-i18next";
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
import { apiMessageText } from "../apiError";
import type { HealthMetricsDto } from "../types";
import { formatList } from "../format";
import { i18n } from "../i18n";

const STATUS_KEYS = {
  Healthy: "systemSettings.health.status.healthy",
  Degraded: "systemSettings.health.status.degraded",
  Unhealthy: "systemSettings.health.status.unhealthy",
  Unknown: "systemSettings.health.status.unknown",
} as const;

/** A health status in the reader's language. One this does not know is shown as the API sent it. */
const statusLabel = (status: string) =>
  status in STATUS_KEYS ? i18n.t(STATUS_KEYS[status as keyof typeof STATUS_KEYS]) : status;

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
  const { t } = useTranslation();

  const state = telemetryState(data?.telemetry);
  const enabled = Boolean(data?.telemetry.settingEnabled);

  return (
    <Box>
      <Typography variant="body2" sx={{ color: "text.secondary", mb: 2 }}>
        {t("systemSettings.health.intro")}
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
          label={t("systemSettings.health.show")}
        />
        <Typography variant="caption" sx={{ display: "block", color: "text.secondary" }}>
          {/* Says plainly what this switch does NOT do. Somebody who expects it to start
              collecting metrics will otherwise read the empty state below as a bug. */}
          {t("systemSettings.health.showHint")}
        </Typography>
      </Paper>

      {isLoading && <CircularProgress size={24} />}
      {isError && (
        <Alert severity="error">
          {t("systemSettings.health.loadFailed")}
        </Alert>
      )}

      {data && (
        <Stack spacing={3}>
          <Checks checks={data.checks} />

          {state === "off" && (
            <Alert severity="info">
              {t("systemSettings.health.off")}
            </Alert>
          )}

          {state === "unconfigured" && (
            <Alert severity="info">
              <AlertTitle>{t("systemSettings.health.noMetrics")}</AlertTitle>
              {data.telemetry.detailCoded && apiMessageText(data.telemetry.detailCoded)}
            </Alert>
          )}

          {state === "unreachable" && (
            <Alert severity="warning" onClose={() => refetch()}>
              <AlertTitle>{t("systemSettings.health.unreachable")}</AlertTitle>
              {data.telemetry.detailCoded && apiMessageText(data.telemetry.detailCoded)}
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
  const { t } = useTranslation();
  const overall = overallStatus(checks);
  return (
    <Box>
      <Stack direction="row" spacing={1} sx={{ alignItems: "center", mb: 1 }}>
        <Typography variant="h6">{t("systemSettings.health.serviceStatus")}</Typography>
        <Chip
          size="small"
          label={statusLabel(overall)}
          color={overall === "Healthy" ? "success" : overall === "Degraded" ? "warning" : "error"}
        />
      </Stack>
      {checks.length === 0 ? (
        <Alert severity="warning">{t("systemSettings.health.noChecks")}</Alert>
      ) : (
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>{t("systemSettings.health.columns.check")}</TableCell>
              <TableCell>{t("systemSettings.health.columns.status")}</TableCell>
              <TableCell align="right">{t("systemSettings.health.columns.took")}</TableCell>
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
                  <Chip size="small" label={statusLabel(c.status)} color={checkSeverity(c.status)} />
                </TableCell>
                <TableCell align="right">{t("systemSettings.health.duration", { value: Math.round(c.durationMs) })}</TableCell>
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
  const { t } = useTranslation();
  const down = metrics.targets.filter((target) => !target.up);
  return (
    <Stack spacing={3}>
      <Box>
        <Typography variant="h6" sx={{ mb: 1 }}>
          {t("systemSettings.health.traffic")}
        </Typography>
        <Stack direction="row" spacing={2} useFlexGap sx={{ flexWrap: "wrap" }}>
          <Stat
            label={t("systemSettings.health.requests")}
            value={formatRate(metrics.requestsPerSecond)}
            hint={t("systemSettings.health.requestsHint")}
          />
          <Stat
            label={t("systemSettings.health.errors")}
            value={formatPercent(metrics.errorRate)}
            hint={t("systemSettings.health.errorsHint")}
          />
          <Stat label={t("systemSettings.health.median")} value={formatDuration(metrics.latencyP50Seconds)} />
          <Stat
            label={t("systemSettings.health.p95")}
            value={formatDuration(metrics.latencyP95Seconds)}
            hint={t("systemSettings.health.p95Hint")}
          />
          <Stat label={t("systemSettings.health.inFlight")} value={formatCount(metrics.activeRequests)} />
        </Stack>
      </Box>

      <Box>
        <Typography variant="h6" sx={{ mb: 1 }}>
          {t("systemSettings.health.database")}
        </Typography>
        <Stack direction="row" spacing={2} useFlexGap sx={{ flexWrap: "wrap" }}>
          <Stat
            label={t("systemSettings.health.connections")}
            value={formatRatio(metrics.dbConnectionsUsed, metrics.dbConnectionsMax)}
            hint={t("systemSettings.health.connectionsHint")}
          />
          <Stat label={t("systemSettings.health.queryP95")} value={formatDuration(metrics.dbQueryP95Seconds)} />
        </Stack>
      </Box>

      <Box>
        <Typography variant="h6" sx={{ mb: 1 }}>
          {t("systemSettings.health.services")}
        </Typography>
        {metrics.targets.length === 0 ? (
          <Alert severity="info">{t("systemSettings.health.noTargets")}</Alert>
        ) : (
          <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: "wrap" }}>
            {metrics.targets.map((target) => (
              <Chip
                key={target.job}
                size="small"
                label={target.job}
                color={target.up ? "success" : "error"}
                variant={target.up ? "outlined" : "filled"}
              />
            ))}
          </Stack>
        )}
        {down.length > 0 && (
          <Alert severity="warning" sx={{ mt: 1 }}>
            {t("systemSettings.health.notResponding", { list: formatList(down.map((target) => target.job)) })}
          </Alert>
        )}
      </Box>
    </Stack>
  );
}
