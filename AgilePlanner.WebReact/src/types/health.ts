/**
 * System health: what the fourth tab of System settings renders (Specs/Telemetry.md).
 */

import type { MessageDto } from "./messages";

/**
 * Why the tab can or cannot show metrics.
 *
 * Four flags rather than one, because the failures want different answers. "Nobody turned it on in
 * the chart" and "it is configured and not answering" are one flag apart and nothing alike: the
 * first is a deployment change, the second is something broken right now.
 */
export interface TelemetryStatusDto {
  /** The system setting an administrator controls from this page. */
  settingEnabled: boolean;
  /** The API is exporting telemetry. */
  exportConfigured: boolean;
  /** There is a metrics store to query. */
  queryConfigured: boolean;
  /** That store answered. */
  queryReachable: boolean;
  /**
   * One sentence for a human, written server-side because the reason is a deployment fact the
   * browser has no way to know.
   */
  detail?: string | null;
  /** The same, coded, which is what the client shows (apiMessageText). */
  detailCoded?: MessageDto | null;
}

export interface HealthCheckDto {
  name: string;
  /** "Healthy", "Degraded" or "Unhealthy". */
  status: string;
  description?: string | null;
  durationMs: number;
}

export interface ScrapeTargetDto {
  job: string;
  up: boolean;
}

/**
 * Every number is nullable, and null means NO DATA rather than zero.
 *
 * There is no 95th percentile of no requests, and rendering that as 0 ms tells an administrator the
 * system is fast when it is merely idle. Zero requests per second is a real zero and shows as one.
 */
export interface HealthMetricsDto {
  requestsPerSecond?: number | null;
  errorRate?: number | null;
  latencyP50Seconds?: number | null;
  latencyP95Seconds?: number | null;
  activeRequests?: number | null;
  dbConnectionsUsed?: number | null;
  dbConnectionsMax?: number | null;
  dbQueryP95Seconds?: number | null;
  targets: ScrapeTargetDto[];
}

export interface SystemHealthDto {
  telemetry: TelemetryStatusDto;
  /** Runs whether or not telemetry is on, which is what stops the tab being blank. */
  checks: HealthCheckDto[];
  /**
   * Null when there was nothing to query. Distinct from an object whose values are all null, which
   * means the query worked and the deployment is idle.
   */
  metrics?: HealthMetricsDto | null;
}

export interface SetSystemHealthEnabledDto {
  enabled: boolean;
}
