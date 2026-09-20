using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Reads instant values out of Prometheus for the System health tab.
/// </summary>
/// <remarks>
/// SERVER-SIDE, deliberately. The browser could query Prometheus directly and this class would not
/// exist, but that means exposing Prometheus to every administrator's browser: an ingress, a
/// hostname, and an authentication story for a service that answers arbitrary PromQL about the
/// whole deployment. Going through the API keeps Prometheus on the cluster network, reuses the
/// authentication already in front of this endpoint, and limits callers to the handful of queries
/// below rather than any query they can compose (Specs/Telemetry.md, sequencing step 4).
/// <para>
/// Deliberately small. This is not a Prometheus client library: it runs instant queries and reads
/// one scalar, because that is the shape of every number on the tab.
/// </para>
/// </remarks>
public sealed class PrometheusQuery(
    IHttpClientFactory httpClientFactory,
    ILogger<PrometheusQuery> logger)
{
    public const string HttpClientName = "prometheus";

    /// <summary>
    /// Runs a query and returns the first sample's value, or null.
    /// </summary>
    /// <remarks>
    /// NULL MEANS "NO DATA", never zero. Prometheus answers a query matching no series with an
    /// empty result rather than an error, and the two are not the same thing: there is no 95th
    /// percentile of no requests, and reporting that as 0 tells an administrator the system is fast
    /// when it is idle.
    /// </remarks>
    public async Task<double?> ScalarAsync(string query, CancellationToken ct)
    {
        var doc = await QueryAsync(query, ct);
        if (doc is null)
        {
            return null;
        }
        using (doc)
        {
            foreach (var value in ResultValues(doc))
            {
                return value.Item2;
            }
        }
        return null;
    }

    /// <summary>
    /// Runs a query and returns (labelValue, sample) for each series, keyed on one label.
    /// </summary>
    public async Task<List<(string Label, double Value)>> ByLabelAsync(
        string query, string label, CancellationToken ct)
    {
        var results = new List<(string, double)>();
        var doc = await QueryAsync(query, ct);
        if (doc is null)
        {
            return results;
        }
        using (doc)
        {
            if (!doc.RootElement.TryGetProperty("data", out var data)
                || !data.TryGetProperty("result", out var result)
                || result.ValueKind != JsonValueKind.Array)
            {
                return results;
            }
            foreach (var series in result.EnumerateArray())
            {
                var name = series.TryGetProperty("metric", out var metric)
                    && metric.TryGetProperty(label, out var labelValue)
                        ? labelValue.GetString() ?? ""
                        : "";
                if (TryReadSample(series, out var value))
                {
                    results.Add((name, value));
                }
            }
        }
        return results;
    }

    /// <summary>
    /// Whether the endpoint answers at all. Used to tell "not configured" from "not responding".
    /// </summary>
    public async Task<bool> ReachableAsync(CancellationToken ct)
    {
        // `vector(1)` needs no data to exist, so this tests the SERVER rather than whether anything
        // has ever been scraped. Probing a real metric would report a healthy, freshly started
        // Prometheus as unreachable.
        return await ScalarAsync("vector(1)", ct) is not null;
    }

    private async Task<JsonDocument?> QueryAsync(string query, CancellationToken ct)
    {
        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            if (client.BaseAddress is null)
            {
                return null;
            }
            var url = "api/v1/query?query=" + Uri.EscapeDataString(query);
            using var response = await client.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogDebug("Prometheus query returned {Status} for {Query}.",
                    response.StatusCode, query);
                return null;
            }
            var json = await response.Content.ReadAsStringAsync(ct);
            return JsonDocument.Parse(json);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // A monitoring page that throws when monitoring is down is worse than one that says so.
            // The caller renders "not responding"; this stays at Debug because an unreachable
            // Prometheus on a deployment that never enabled it is normal, not an incident.
            logger.LogDebug(ex, "Prometheus query failed for {Query}.", query);
            return null;
        }
    }

    private static IEnumerable<(string, double)> ResultValues(JsonDocument doc)
    {
        if (!doc.RootElement.TryGetProperty("data", out var data)
            || !data.TryGetProperty("result", out var result)
            || result.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }
        foreach (var series in result.EnumerateArray())
        {
            if (TryReadSample(series, out var value))
            {
                yield return ("", value);
            }
        }
    }

    /// <summary>
    /// Reads the sample out of `"value": [ &lt;timestamp&gt;, "&lt;number as string&gt;" ]`.
    /// </summary>
    /// <remarks>
    /// The number is a STRING in Prometheus' JSON, and it can be "NaN", "+Inf" or "-Inf" - which is
    /// what an empty histogram quantile and a divide-by-zero produce. Those are not values an
    /// administrator can read, so they are treated as no data rather than passed through to render
    /// as "NaN" on a dashboard.
    /// </remarks>
    private static bool TryReadSample(JsonElement series, out double value)
    {
        value = 0;
        if (!series.TryGetProperty("value", out var pair)
            || pair.ValueKind != JsonValueKind.Array
            || pair.GetArrayLength() < 2)
        {
            return false;
        }
        var raw = pair[1].GetString();
        if (raw is null
            || !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            || double.IsNaN(parsed)
            || double.IsInfinity(parsed))
        {
            return false;
        }
        value = parsed;
        return true;
    }
}
