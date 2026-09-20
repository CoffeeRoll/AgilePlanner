/**
 * Reading the System health payload: which state the tab is in, and how a number is written when
 * there is no number.
 *
 * Pure functions, separate from the component, because this is where the decisions are. The panel
 * that renders "no data" instead of "0 ms" is the difference between telling an administrator the
 * system is idle and telling them it is fast, and that is worth a test rather than a glance
 * (Specs/Telemetry.md).
 */
import type { HealthCheckDto, TelemetryStatusDto } from "./types/health";

/**
 * The four states the tab can be in, in the order they resolve.
 *
 * Deliberately not a boolean. "Off", "nothing to query", "cannot reach what was configured" and
 * "working" need four different things said to the reader, and collapsing the middle two is how a
 * page ends up telling somebody to enable a feature that is already enabled.
 */
export type TelemetryState = "off" | "unconfigured" | "unreachable" | "ready";

export function telemetryState(status: TelemetryStatusDto | undefined): TelemetryState {
  if (!status?.settingEnabled) {
    return "off";
  }
  if (!status.queryConfigured) {
    return "unconfigured";
  }
  return status.queryReachable ? "ready" : "unreachable";
}

/** MUI severity for a health check's status string. */
export function checkSeverity(status: string): "success" | "warning" | "error" {
  if (status === "Healthy") {
    return "success";
  }
  return status === "Degraded" ? "warning" : "error";
}

/**
 * What a panel shows when the query came back with nothing.
 *
 * A dash rather than "0". The value is genuinely absent, and every alternative reads as a
 * measurement: "0 ms" says fast, "0%" says no errors, and both are claims the data does not make.
 */
export const NO_DATA = "\u2013";

function missing(value: number | null | undefined): boolean {
  return value === null || value === undefined || Number.isNaN(value);
}

/** A rate, per second. Zero is a real zero here and is shown as one. */
export function formatRate(value: number | null | undefined): string {
  if (missing(value)) {
    return NO_DATA;
  }
  const v = value as number;
  return `${v < 10 ? v.toFixed(2) : Math.round(v)}/s`;
}

/** A ratio in 0..1, as a percentage. */
export function formatPercent(value: number | null | undefined): string {
  if (missing(value)) {
    return NO_DATA;
  }
  const pct = (value as number) * 100;
  // Two decimals below 1% so a small but non-zero error rate does not round to "0%", which reads
  // as "no errors" - the one reading it must not have.
  return `${pct > 0 && pct < 1 ? pct.toFixed(2) : pct.toFixed(1)}%`;
}

/** A duration in SECONDS, written in whichever unit reads better. */
export function formatDuration(seconds: number | null | undefined): string {
  if (missing(seconds)) {
    return NO_DATA;
  }
  const s = seconds as number;
  if (s < 1) {
    const ms = s * 1000;
    return `${ms < 10 ? ms.toFixed(1) : Math.round(ms)} ms`;
  }
  return `${s.toFixed(2)} s`;
}

/** A plain count. */
export function formatCount(value: number | null | undefined): string {
  return missing(value) ? NO_DATA : String(Math.round(value as number));
}

/** "3 / 100", or a dash when either half is unknown. */
export function formatRatio(
  used: number | null | undefined,
  max: number | null | undefined,
): string {
  if (missing(used)) {
    return NO_DATA;
  }
  // The maximum alone is not worth showing: without the numerator it is a configuration value, not
  // a measurement.
  return missing(max)
    ? formatCount(used)
    : `${formatCount(used)} / ${formatCount(max)}`;
}

/**
 * Worst status across the checks, for the summary line.
 */
export function overallStatus(checks: HealthCheckDto[]): string {
  if (checks.length === 0) {
    return "Unknown";
  }
  if (checks.some((c) => c.status === "Unhealthy")) {
    return "Unhealthy";
  }
  return checks.some((c) => c.status === "Degraded") ? "Degraded" : "Healthy";
}
