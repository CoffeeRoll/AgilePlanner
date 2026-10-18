using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// Why the System health tab has nothing to show.
/// </summary>
/// <remarks>
/// Not refusals: they arrive in a successful response, as the telemetry status's detail. Each
/// names its fix, because the reason is a deployment fact the browser has no way to see.
/// </remarks>
public static class SystemHealthErrors
{
    public static ApiError SwitchedOff() => new(
        "systemHealth.switchedOff",
        "System health is switched off for this instance.");

    public static ApiError NoMetricsStore() => new(
        "systemHealth.noMetricsStore",
        "This instance exports telemetry, but no metrics store is configured to read it back. " +
        "Set telemetry.prometheus.deploy or telemetry.prometheus.externalUrl in the chart.");

    public static ApiError TelemetryNotEnabled() => new(
        "systemHealth.telemetryNotEnabled",
        "Telemetry is not enabled on this deployment. Set telemetry.enabled=true in the chart and " +
        "redeploy; it is read once at startup, so it cannot be switched on from here.");

    public static ApiError MetricsStoreDown(string url) => new(
        "systemHealth.metricsStoreDown",
        $"The metrics store at {url} is configured but not responding.",
        ("url", url));
}
