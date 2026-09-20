import { describe, expect, it } from "vitest";
import {
  NO_DATA,
  checkSeverity,
  formatCount,
  formatDuration,
  formatPercent,
  formatRate,
  formatRatio,
  overallStatus,
  telemetryState,
} from "./health";
import type { TelemetryStatusDto } from "./types/health";

/**
 * The System health tab's two jobs: say which state it is in, and never turn absent data into a
 * measurement.
 *
 * Both are easy to get subtly wrong in a way nothing complains about. A missing value rendered as
 * "0 ms" tells an administrator the system is fast when it is idle; collapsing "not configured"
 * into "not working" sends them to fix something that is not broken.
 */

const status = (over: Partial<TelemetryStatusDto> = {}): TelemetryStatusDto => ({
  settingEnabled: true,
  exportConfigured: true,
  queryConfigured: true,
  queryReachable: true,
  ...over,
});

describe("telemetryState", () => {
  it("is off when the setting is off, whatever the deployment has", () => {
    // The setting wins even on a fully configured deployment: it is the switch an administrator
    // controls, and ignoring it would make the toggle look broken.
    expect(telemetryState(status({ settingEnabled: false }))).toBe("off");
  });

  it("is off when there is no status at all", () => {
    expect(telemetryState(undefined)).toBe("off");
  });

  it("separates 'nothing to query' from 'query target is down'", () => {
    // The distinction this whole shape exists for. One is a deployment change, the other is
    // something broken right now, and one boolean apart is not one message apart.
    expect(telemetryState(status({ queryConfigured: false }))).toBe("unconfigured");
    expect(telemetryState(status({ queryReachable: false }))).toBe("unreachable");
  });

  it("reports unconfigured before unreachable", () => {
    // With nothing configured, reachability is meaningless and false by default. Reporting that as
    // "not responding" would name a store that does not exist.
    expect(telemetryState(status({ queryConfigured: false, queryReachable: false })))
      .toBe("unconfigured");
  });

  it("is ready when configured and reachable", () => {
    expect(telemetryState(status())).toBe("ready");
  });
});

describe("no data is not zero", () => {
  const absent = [null, undefined, NaN];

  it.each(absent)("formatRate(%s) is a dash", (v) => {
    expect(formatRate(v as number | null | undefined)).toBe(NO_DATA);
  });

  it.each(absent)("formatDuration(%s) is a dash", (v) => {
    expect(formatDuration(v as number | null | undefined)).toBe(NO_DATA);
  });

  it.each(absent)("formatPercent(%s) is a dash", (v) => {
    expect(formatPercent(v as number | null | undefined)).toBe(NO_DATA);
  });

  it.each(absent)("formatCount(%s) is a dash", (v) => {
    expect(formatCount(v as number | null | undefined)).toBe(NO_DATA);
  });

  it("but a real zero is shown as zero", () => {
    // An idle system genuinely serves 0 requests per second, and that is a measurement. Only an
    // absent value gets the dash.
    expect(formatRate(0)).toBe("0.00/s");
    expect(formatPercent(0)).toBe("0.0%");
    expect(formatCount(0)).toBe("0");
    expect(formatDuration(0)).toBe("0.0 ms");
  });
});

describe("formatting", () => {
  it("writes small rates with precision and large ones without", () => {
    expect(formatRate(0.25)).toBe("0.25/s");
    expect(formatRate(1234.6)).toBe("1235/s");
  });

  it("keeps a small error rate from rounding away to zero", () => {
    // 0.4% rendered as "0%" reads as "no errors", which is the one reading it must not have.
    expect(formatPercent(0.004)).toBe("0.40%");
    expect(formatPercent(0.0001)).toBe("0.01%");
    expect(formatPercent(0.25)).toBe("25.0%");
  });

  it("switches units at a second", () => {
    expect(formatDuration(0.004)).toBe("4.0 ms");
    expect(formatDuration(0.125)).toBe("125 ms");
    expect(formatDuration(2.5)).toBe("2.50 s");
  });

  it("shows a connection count alone when the maximum is unknown", () => {
    // The maximum by itself is configuration, not a measurement, so it is never shown alone.
    expect(formatRatio(3, 100)).toBe("3 / 100");
    expect(formatRatio(3, null)).toBe("3");
    expect(formatRatio(null, 100)).toBe(NO_DATA);
  });
});

describe("check status", () => {
  it("maps the three health states onto severities", () => {
    expect(checkSeverity("Healthy")).toBe("success");
    expect(checkSeverity("Degraded")).toBe("warning");
    expect(checkSeverity("Unhealthy")).toBe("error");
  });

  it("treats anything unrecognised as an error rather than a success", () => {
    // A status this build does not know about is not evidence of health, and colouring it green
    // would be the wrong way to be wrong.
    expect(checkSeverity("Weird")).toBe("error");
  });

  it("takes the worst check as the overall status", () => {
    const check = (status: string) => ({ name: status, status, durationMs: 1 });
    expect(overallStatus([check("Healthy"), check("Healthy")])).toBe("Healthy");
    expect(overallStatus([check("Healthy"), check("Degraded")])).toBe("Degraded");
    expect(overallStatus([check("Degraded"), check("Unhealthy")])).toBe("Unhealthy");
  });

  it("does not claim health when there are no checks", () => {
    // An empty list means the instance reported nothing, which is not the same as reporting that
    // it is fine.
    expect(overallStatus([])).toBe("Unknown");
  });
});
