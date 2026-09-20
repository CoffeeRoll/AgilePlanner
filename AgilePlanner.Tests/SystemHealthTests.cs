using System.Text;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// The System health tab's server side, and the distinctions it exists to preserve.
/// </summary>
/// <remarks>
/// The tab has a problem no other page has: an administrator can switch it ON and still have
/// nothing to show, because COLLECTION is decided by the chart and read once at startup while the
/// VIEW is a database row they control (Specs/Telemetry.md section 7). A tab of empty charts reads
/// as a broken feature rather than an unconfigured one, so the reason has to come back with the
/// data - and the reasons are not interchangeable:
///
///   - nothing configured        -> change the deployment
///   - configured, not answering -> something is broken right now
///
/// Those two are one flag apart in the code and nothing alike to whoever is reading the page.
/// </remarks>
public class SystemHealthTests
{
    /// <summary>The ambient test cancellation token, so a hung test can be cancelled.</summary>
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// An HTTP stack that answers every request the same way, or refuses to connect.
    /// </summary>
    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public static StubHandler Ok(string body) => new(HttpStatusCode.OK, body);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
    }

    /// <summary>
    /// Answers the reachability probe and returns an empty result for every real query: a
    /// perfectly healthy, completely idle deployment.
    /// </summary>
    private sealed class IdleHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // The query arrives URL-ESCAPED, so "vector(1)" is "vector%281%29" on the wire.
            // Matching the unescaped form finds nothing and reports a reachable store as dead -
            // which is how this test first passed while asserting the opposite of its own name.
            var query = Uri.UnescapeDataString(request.RequestUri?.Query ?? "");
            var probe = query.Contains("vector(1)", StringComparison.Ordinal);
            var body = probe
                ? """{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":[1,"1"]}]}}"""
                : """{"status":"success","data":{"resultType":"vector","result":[]}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed class DeadHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("connection refused");
    }

    private sealed class StubFactory(HttpMessageHandler handler, string? baseAddress) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false)
        {
            BaseAddress = baseAddress is null ? null : new Uri(baseAddress),
        };
    }

    /// <summary>A Prometheus instant-query response carrying one sample.</summary>
    private static string Sample(string value) =>
        """{"status":"success","data":{"resultType":"vector","result":[{"metric":{"job":"agileplanner-api"},"value":[1,"VALUE"]}]}}"""
            .Replace("VALUE", value, StringComparison.Ordinal);

    private static string Empty() =>
        """{"status":"success","data":{"resultType":"vector","result":[]}}""";

    private static HealthCheckService Checks()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"])
            .AddCheck("database", () => HealthCheckResult.Healthy("reachable"), ["ready"]);
        return services.BuildServiceProvider().GetRequiredService<HealthCheckService>();
    }

    private static SystemHealthReader Reader(
        ApplicationDbContext db,
        Dictionary<string, string?> config,
        HttpMessageHandler? handler = null,
        string? baseAddress = "http://prometheus:9090/")
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(config).Build();
        var factory = new StubFactory(handler ?? StubHandler.Ok(Empty()), baseAddress);
        var prometheus = new PrometheusQuery(factory, NullLogger<PrometheusQuery>.Instance);
        return new SystemHealthReader(db, cfg, Checks(), prometheus);
    }

    private static async Task EnableAsync(ApplicationDbContext db)
    {
        db.SystemSettings.Add(new SystemSetting
        {
            Key = SystemHealthReader.SettingKey,
            Value = "true",
        });
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task Is_off_until_somebody_turns_it_on()
    {
        using var db = InMemoryDb.NewContext(nameof(Is_off_until_somebody_turns_it_on));
        var reader = Reader(db, new Dictionary<string, string?>());

        var result = await reader.ReadAsync(Ct);

        Assert.False(result.Telemetry.SettingEnabled);
        Assert.Null(result.Metrics);
    }

    /// <summary>
    /// The reason the tab is worth opening on a deployment with no metrics stack at all.
    /// </summary>
    [Fact]
    public async Task Health_checks_are_reported_even_with_telemetry_switched_off()
    {
        using var db = InMemoryDb.NewContext(nameof(Health_checks_are_reported_even_with_telemetry_switched_off));
        var reader = Reader(db, new Dictionary<string, string?>());

        var result = await reader.ReadAsync(Ct);

        Assert.Contains(result.Checks, c => c.Name == "database");
        Assert.All(result.Checks, c => Assert.Equal("Healthy", c.Status));
    }

    /// <summary>
    /// THE CASE THIS SHAPE EXISTS FOR. Setting on, nothing configured: say so, and say what to
    /// change, rather than rendering a tab of empty charts.
    /// </summary>
    [Fact]
    public async Task Enabled_with_no_metrics_store_says_telemetry_is_not_enabled_on_this_deployment()
    {
        using var db = InMemoryDb.NewContext(nameof(Enabled_with_no_metrics_store_says_telemetry_is_not_enabled_on_this_deployment));
        await EnableAsync(db);
        var reader = Reader(db, new Dictionary<string, string?>(), baseAddress: null);

        var result = await reader.ReadAsync(Ct);

        Assert.True(result.Telemetry.SettingEnabled);
        Assert.False(result.Telemetry.QueryConfigured);
        Assert.Null(result.Metrics);
        Assert.NotNull(result.Telemetry.Detail);
        Assert.Contains("not enabled on this deployment", result.Telemetry.Detail!);
        // Names the setting to change. A message that only says "not enabled" leaves somebody
        // hunting for a switch that is not in this application.
        Assert.Contains("telemetry.enabled", result.Telemetry.Detail!);
    }

    /// <summary>
    /// Exporting but with nowhere to read it back is a THIRD state, and its fix is a different
    /// setting. Without this the message would send somebody to turn on something already on.
    /// </summary>
    [Fact]
    public async Task Exporting_with_no_store_asks_for_the_store_not_for_telemetry()
    {
        using var db = InMemoryDb.NewContext(nameof(Exporting_with_no_store_asks_for_the_store_not_for_telemetry));
        await EnableAsync(db);
        var reader = Reader(db, new Dictionary<string, string?>
        {
            ["OTEL_EXPORTER_OTLP_ENDPOINT"] = "http://collector:4317",
        }, baseAddress: null);

        var result = await reader.ReadAsync(Ct);

        Assert.True(result.Telemetry.ExportConfigured);
        Assert.False(result.Telemetry.QueryConfigured);
        Assert.Contains("no metrics store is configured", result.Telemetry.Detail!);
        Assert.DoesNotContain("not enabled on this deployment", result.Telemetry.Detail!);
    }

    /// <summary>
    /// Configured and not answering. A DIFFERENT message from "not configured", because the fix is
    /// different: one is a deployment change, the other is something broken right now.
    /// </summary>
    [Fact]
    public async Task Configured_but_unreachable_is_not_reported_as_unconfigured()
    {
        using var db = InMemoryDb.NewContext(nameof(Configured_but_unreachable_is_not_reported_as_unconfigured));
        await EnableAsync(db);
        var reader = Reader(db, new Dictionary<string, string?>
        {
            [SystemHealthReader.PrometheusUrlKey] = "http://prometheus:9090",
        }, new DeadHandler());

        var result = await reader.ReadAsync(Ct);

        Assert.True(result.Telemetry.QueryConfigured);
        Assert.False(result.Telemetry.QueryReachable);
        Assert.Null(result.Metrics);
        Assert.Contains("not responding", result.Telemetry.Detail!);
        Assert.DoesNotContain("not enabled on this deployment", result.Telemetry.Detail!);
    }

    [Fact]
    public async Task Reachable_store_produces_metrics()
    {
        using var db = InMemoryDb.NewContext(nameof(Reachable_store_produces_metrics));
        await EnableAsync(db);
        var reader = Reader(db, new Dictionary<string, string?>
        {
            [SystemHealthReader.PrometheusUrlKey] = "http://prometheus:9090",
        }, StubHandler.Ok(Sample("2.5")));

        var result = await reader.ReadAsync(Ct);

        Assert.True(result.Telemetry.QueryReachable);
        Assert.NotNull(result.Metrics);
        Assert.Equal(2.5, result.Metrics!.RequestsPerSecond);
        Assert.Single(result.Metrics.Targets);
    }

    /// <summary>
    /// An idle deployment: reachable, and every value NO DATA rather than zero.
    /// </summary>
    /// <remarks>
    /// There is no 95th percentile of no requests. Rendering that as 0 ms tells an administrator
    /// the system is fast when it is merely idle, which is the opposite of what a health page is
    /// for. Metrics must still be NON-null here, because the query worked - that is what separates
    /// "nothing happened" from "nothing to ask".
    /// </remarks>
    [Fact]
    public async Task An_idle_deployment_reports_no_data_rather_than_zero()
    {
        using var db = InMemoryDb.NewContext(nameof(An_idle_deployment_reports_no_data_rather_than_zero));
        await EnableAsync(db);
        var reader = Reader(db, new Dictionary<string, string?>
        {
            [SystemHealthReader.PrometheusUrlKey] = "http://prometheus:9090",
        }, new IdleHandler());

        var result = await reader.ReadAsync(Ct);

        Assert.True(result.Telemetry.QueryReachable);
        Assert.NotNull(result.Metrics);
        Assert.Null(result.Metrics!.LatencyP95Seconds);
        Assert.Null(result.Metrics.RequestsPerSecond);
        Assert.Empty(result.Metrics.Targets);
    }

    /// <summary>
    /// NaN and the infinities are what an empty histogram quantile and a divide-by-zero actually
    /// return, and Prometheus sends them as STRINGS inside a JSON number slot.
    /// </summary>
    /// <remarks>
    /// Passed through, they reach the browser and render as "NaN ms" on an administrator's health
    /// page. Treated as no data, the panel says so.
    /// </remarks>
    [Theory]
    [InlineData("NaN")]
    [InlineData("+Inf")]
    [InlineData("-Inf")]
    public async Task Non_finite_samples_are_treated_as_no_data(string raw)
    {
        var factory = new StubFactory(StubHandler.Ok(Sample(raw)), "http://prometheus:9090/");
        var prometheus = new PrometheusQuery(factory, NullLogger<PrometheusQuery>.Instance);

        Assert.Null(await prometheus.ScalarAsync("whatever", Ct));
    }

    [Fact]
    public async Task A_finite_sample_is_read()
    {
        var factory = new StubFactory(StubHandler.Ok(Sample("0.125")), "http://prometheus:9090/");
        var prometheus = new PrometheusQuery(factory, NullLogger<PrometheusQuery>.Instance);

        Assert.Equal(0.125, await prometheus.ScalarAsync("whatever", Ct));
    }

    /// <summary>
    /// A monitoring page that throws when the monitoring is down is worse than one that says so.
    /// </summary>
    [Fact]
    public async Task An_unreachable_store_does_not_throw()
    {
        var factory = new StubFactory(new DeadHandler(), "http://prometheus:9090/");
        var prometheus = new PrometheusQuery(factory, NullLogger<PrometheusQuery>.Instance);

        Assert.Null(await prometheus.ScalarAsync("whatever", Ct));
        Assert.False(await prometheus.ReachableAsync(Ct));
    }

    [Fact]
    public async Task No_base_address_means_no_query_rather_than_a_relative_request()
    {
        var factory = new StubFactory(StubHandler.Ok(Sample("1")), baseAddress: null);
        var prometheus = new PrometheusQuery(factory, NullLogger<PrometheusQuery>.Instance);

        Assert.Null(await prometheus.ScalarAsync("whatever", Ct));
    }

    [Fact]
    public async Task Targets_come_back_keyed_by_job()
    {
        const string body = """
            {"status":"success","data":{"resultType":"vector","result":[
              {"metric":{"job":"prometheus"},"value":[1,"1"]},
              {"metric":{"job":"otel-collector"},"value":[1,"0"]}
            ]}}
            """;
        var factory = new StubFactory(StubHandler.Ok(body), "http://prometheus:9090/");
        var prometheus = new PrometheusQuery(factory, NullLogger<PrometheusQuery>.Instance);

        var targets = await prometheus.ByLabelAsync("up", "job", Ct);

        Assert.Equal(2, targets.Count);
        Assert.Contains(targets, t => t.Label == "prometheus" && t.Value == 1);
        Assert.Contains(targets, t => t.Label == "otel-collector" && t.Value == 0);
    }
}
