using System.Collections.Generic;

namespace AgilePlanner.Dtos.Account
{
    /// <summary>
    /// What the System health tab shows: whether telemetry is available at all, the health checks
    /// this instance runs, and the metrics when there is somewhere to read them from.
    /// </summary>
    public class SystemHealthDto
    {
        public TelemetryStatusDto Telemetry { get; set; } = new();

        /// <summary>
        /// The API's own health checks. Deliberately NOT sourced from the metrics pipeline: they
        /// work with telemetry switched off entirely, which is what stops the tab being blank on a
        /// deployment that never turned it on.
        /// </summary>
        public List<HealthCheckDto> Checks { get; set; } = [];

        /// <summary>
        /// Null when there is nothing to query. Distinct from a populated object whose values are
        /// all null, which means the query worked and the deployment is simply idle.
        /// </summary>
        public HealthMetricsDto? Metrics { get; set; }
    }

    /// <summary>
    /// Why the tab can or cannot show metrics.
    /// </summary>
    /// <remarks>
    /// Four fields rather than one boolean because the failures are different and want different
    /// answers. "Nobody turned it on in the chart" and "it is configured and not responding" are
    /// one flag apart and nothing alike: the first is a deployment change, the second is something
    /// being broken right now.
    /// </remarks>
    public class TelemetryStatusDto
    {
        /// <summary>The system setting an administrator controls from this page.</summary>
        public bool SettingEnabled { get; set; }

        /// <summary>OTEL_EXPORTER_OTLP_ENDPOINT is set, so the API is exporting.</summary>
        public bool ExportConfigured { get; set; }

        /// <summary>Telemetry:PrometheusUrl is set, so there is something to query.</summary>
        public bool QueryConfigured { get; set; }

        /// <summary>That query endpoint answered.</summary>
        public bool QueryReachable { get; set; }

        /// <summary>
        /// One sentence for a human, when something is off. Written server-side because the reason
        /// is a deployment fact the browser has no way to know.
        /// </summary>
        public string? Detail { get; set; }

        /// <summary>
        /// The same sentence with its code and arguments, so the web client can write it in the
        /// reader's language. Added beside the English rather than in place of it: the DTOs are
        /// part of the plugin contract, where a member changing type is a breaking change.
        /// </summary>
        public MessageDto? DetailCoded { get; set; }
    }

    public class HealthCheckDto
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>"Healthy", "Degraded" or "Unhealthy".</summary>
        public string Status { get; set; } = string.Empty;

        public string? Description { get; set; }

        public double DurationMs { get; set; }
    }

    /// <summary>
    /// Every value is nullable, and null means THE QUERY RETURNED NOTHING rather than zero.
    /// </summary>
    /// <remarks>
    /// The difference is the whole point. There is no 95th percentile of no requests, and rendering
    /// that as 0 ms tells an administrator the system is fast when it is merely idle. Zero requests
    /// per second IS a real zero and shows as one.
    /// </remarks>
    public class HealthMetricsDto
    {
        public double? RequestsPerSecond { get; set; }
        public double? ErrorRate { get; set; }
        public double? LatencyP50Seconds { get; set; }
        public double? LatencyP95Seconds { get; set; }
        public double? ActiveRequests { get; set; }
        public double? DbConnectionsUsed { get; set; }
        public double? DbConnectionsMax { get; set; }
        public double? DbQueryP95Seconds { get; set; }

        /// <summary>Scrape targets, so a companion that stops answering is visible here.</summary>
        public List<ScrapeTargetDto> Targets { get; set; } = [];
    }

    public class ScrapeTargetDto
    {
        public string Job { get; set; } = string.Empty;
        public bool Up { get; set; }
    }

    public class SetSystemHealthEnabledDto
    {
        public bool Enabled { get; set; }
    }
}
