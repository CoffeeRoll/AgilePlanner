using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgilePlanner.ApiService.Errors;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.Dtos;
using AgilePlanner.Dtos.Account;
using AgilePlanner.PluginSdk;
using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Assembles the System health tab: whether telemetry is available, this instance's health checks,
/// and the metrics when there is somewhere to read them from.
/// </summary>
public sealed class SystemHealthReader(
    ApplicationDbContext db,
    IConfiguration configuration,
    HealthCheckService healthChecks,
    PrometheusQuery prometheus,
    IMapper mapper)
{
    /// <summary>
    /// The system setting an administrator toggles on this page. Same key/value table the plugin
    /// switches use.
    /// </summary>
    public const string SettingKey = "system:health:enabled";

    /// <summary>
    /// Set by the chart when telemetry is on. Its ABSENCE is what "telemetry is not enabled on
    /// this deployment" means, and it is a deployment fact the browser cannot discover.
    /// </summary>
    public const string PrometheusUrlKey = "Telemetry:PrometheusUrl";

    private const string ApiJob = "agileplanner-api";

    public async Task<bool> IsEnabledAsync(CancellationToken ct)
    {
        var setting = await db.SystemSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == SettingKey, ct);
        // OFF until somebody turns it on: telemetry is a core concern but not an assumed one, so a
        // deployment that never asked for it does not grow a tab of numbers.
        return setting is not null && setting.Value == "true";
    }

    public async Task<SystemHealthDto> ReadAsync(CancellationToken ct)
    {
        var enabled = await IsEnabledAsync(ct);
        var status = new TelemetryStatusDto
        {
            SettingEnabled = enabled,
            ExportConfigured = !string.IsNullOrWhiteSpace(
                configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]),
            QueryConfigured = !string.IsNullOrWhiteSpace(configuration[PrometheusUrlKey]),
        };

        var result = new SystemHealthDto { Telemetry = status };

        // Health checks run whatever telemetry says. They are the reason the tab is worth opening
        // on a deployment with no metrics stack at all: "is the database reachable" is the first
        // question and it does not need Prometheus to answer.
        var report = await healthChecks.CheckHealthAsync(ct);
        result.Checks = [.. report.Entries.Select(e => new HealthCheckDto
        {
            Name = e.Key,
            Status = e.Value.Status.ToString(),
            Description = e.Value.Description,
            DurationMs = e.Value.Duration.TotalMilliseconds,
        }).OrderBy(c => c.Name, StringComparer.Ordinal)];

        if (!enabled)
        {
            Explain(status, SystemHealthErrors.SwitchedOff());
            return result;
        }
        if (!status.QueryConfigured)
        {
            // THE CASE THIS WHOLE SHAPE EXISTS FOR. An administrator can turn the setting on; they
            // cannot turn on collection, because the chart decides that and the API reads it once
            // at startup. Saying so beats a tab of empty charts that reads as a broken feature.
            Explain(status, status.ExportConfigured
                ? SystemHealthErrors.NoMetricsStore()
                : SystemHealthErrors.TelemetryNotEnabled());
            return result;
        }

        status.QueryReachable = await prometheus.ReachableAsync(ct);
        if (!status.QueryReachable)
        {
            // Deliberately a DIFFERENT message from the one above. "Nobody configured it" and "it
            // is configured and not answering" are one flag apart and nothing alike: the first is a
            // deployment change, the second is something broken right now.
            Explain(status, SystemHealthErrors.MetricsStoreDown(configuration[PrometheusUrlKey] ?? ""));
            return result;
        }

        result.Metrics = await ReadMetricsAsync(ct);
        return result;
    }

    /// <summary>
    /// Why the tab has nothing to show, as English for the API's other readers and coded beside it
    /// for the web client.
    /// </summary>
    private void Explain(TelemetryStatusDto status, ApiError reason)
    {
        status.Detail = reason.Detail;
        status.DetailCoded = mapper.Map<MessageDto>(reason);
    }

    private async Task<HealthMetricsDto> ReadMetricsAsync(CancellationToken ct)
    {
        // The metric names and labels here were read off a running deployment rather than taken
        // from documentation (Specs/Telemetry.md section 9). Probe traffic is already excluded
        // upstream by the collector's filter processor, so these describe real requests.
        var requests = $"http_server_request_duration_seconds_count{{job=\"{ApiJob}\"}}";
        var buckets = $"http_server_request_duration_seconds_bucket{{job=\"{ApiJob}\"}}";

        var metrics = new HealthMetricsDto
        {
            RequestsPerSecond = await prometheus.ScalarAsync($"sum(rate({requests}[5m]))", ct),
            // 5xx only. A 401 from an expired token or a 404 from a stale link is the API working,
            // and counting those moves the number for reasons nobody can act on.
            ErrorRate = await prometheus.ScalarAsync(
                $"sum(rate(http_server_request_duration_seconds_count{{job=\"{ApiJob}\","
                + "http_response_status_code=~\"5..\"}[5m])) "
                + $"/ clamp_min(sum(rate({requests}[5m])), 0.0001)", ct),
            LatencyP50Seconds = await prometheus.ScalarAsync(
                $"histogram_quantile(0.50, sum by (le) (rate({buckets}[5m])))", ct),
            LatencyP95Seconds = await prometheus.ScalarAsync(
                $"histogram_quantile(0.95, sum by (le) (rate({buckets}[5m])))", ct),
            ActiveRequests = await prometheus.ScalarAsync(
                $"sum(http_server_active_requests{{job=\"{ApiJob}\"}})", ct),
            DbConnectionsUsed = await prometheus.ScalarAsync(
                $"sum(db_client_connection_count{{job=\"{ApiJob}\","
                + "db_client_connection_state=\"used\"})", ct),
            DbConnectionsMax = await prometheus.ScalarAsync(
                $"max(db_client_connection_max{{job=\"{ApiJob}\"}})", ct),
            DbQueryP95Seconds = await prometheus.ScalarAsync(
                "histogram_quantile(0.95, sum by (le) "
                + $"(rate(db_client_operation_duration_seconds_bucket{{job=\"{ApiJob}\"}}[5m])))", ct),
        };

        var targets = await prometheus.ByLabelAsync("up", "job", ct);
        metrics.Targets = [.. targets
            .Select(t => new ScrapeTargetDto { Job = t.Label, Up = t.Value > 0 })
            .OrderBy(t => t.Job, StringComparer.Ordinal)];

        return metrics;
    }
}
