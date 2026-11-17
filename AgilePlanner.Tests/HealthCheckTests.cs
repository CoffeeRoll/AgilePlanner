using AgilePlanner.DataAccess.PlannerContext.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using System.Reflection;

namespace AgilePlanner.Tests;

/// <summary>
/// Liveness and readiness, and the difference between them.
/// </summary>
/// <remarks>
/// The deployed API had no health endpoints at all: `MapDefaultEndpoints` registered them inside
/// `if (app.Environment.IsDevelopment())` and the chart runs Production, so `/health` and `/alive`
/// both answered 404 and the chart fell back to TCP probes (Specs/Telemetry.md section 6). A TCP
/// probe says a socket is listening; it cannot tell a healthy API from one that is up and unable
/// to reach its database.
///
/// What is pinned here is the TAGGING, because that is what separates the two endpoints and it is
/// invisible at the call site. `/alive` filters to checks tagged "live"; `/health` runs all of
/// them. Tag the database check "live" by accident and a database blip starts RESTARTING pods -
/// turning a recoverable outage into a crash loop, and removing the instance that would have
/// recovered on its own.
///
/// That failure needs load and a real outage to observe, so it is asserted on the registration
/// instead of being left to be discovered during one.
/// </remarks>
public class HealthCheckTests
{
    /// <summary>
    /// Registers the checks the API registers, without starting the app.
    /// </summary>
    private static IReadOnlyList<HealthCheckRegistration> Registrations()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase("health"));

        // Mirrors AddDefaultHealthChecks in ServiceDefaults plus the API's own database check.
        services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"])
            .AddDbContextCheck<ApplicationDbContext>("database", tags: ["ready"]);

        return services.BuildServiceProvider()
            .GetRequiredService<IOptions<HealthCheckServiceOptions>>()
            .Value.Registrations.ToList();
    }

    [Fact]
    public void A_liveness_check_exists_and_is_tagged_live()
    {
        var self = Registrations().Single(r => r.Name == "self");

        Assert.Contains("live", self.Tags);
    }

    [Fact]
    public void The_database_is_checked_for_readiness()
    {
        var database = Registrations().SingleOrDefault(r => r.Name == "database");

        Assert.True(
            database is not null,
            "No database health check is registered, so /health would answer identically to "
                + "/alive and readiness would be decorative: the pod stays in the Service while "
                + "every request fails.");
    }

    /// <summary>
    /// The rule this file exists for. Liveness must not depend on anything the process does not
    /// control, or Kubernetes restarts a healthy process because something else is down.
    /// </summary>
    [Fact]
    public void No_dependency_check_is_tagged_live()
    {
        var offenders = Registrations()
            .Where(r => r.Name != "self" && r.Tags.Contains("live"))
            .Select(r => r.Name)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These checks are tagged \"live\", so a failure restarts the pod rather than removing "
                + "it from the Service. Liveness must not test dependencies: " + string.Join(", ", offenders));
    }

    /// <summary>
    /// `/alive` is mapped with `Predicate = r => r.Tags.Contains("live")`, so this is the set it
    /// actually runs. Stated as a test because a check added without tags silently joins it.
    /// </summary>
    [Fact]
    public void Liveness_runs_only_the_self_check()
    {
        var live = Registrations().Where(r => r.Tags.Contains("live")).Select(r => r.Name);

        Assert.Equal(["self"], live);
    }

    /// <summary>
    /// The tests above register the checks themselves, which makes them a statement about the
    /// intended shape and NOT proof that the API still registers a database check. Deleting that
    /// line from `Program` would leave every one of them green.
    /// </summary>
    /// <remarks>
    /// So this reads the real thing. Scanning IL rather than source because a moved file or a
    /// renamed directory makes source scanning pass by finding nothing - and `AddWeb`, where
    /// the check is registered, is not async, so the written code is in the method itself
    /// rather than a state machine (the trap that made the ErrorShapeTests scanner vacuous).
    /// </remarks>
    [Fact]
    public void The_API_itself_registers_a_database_health_check()
    {
        var registers = typeof(ApiService.Program).GetMethod(
            nameof(ApiService.Program.AddWeb),
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.NotNull(registers);

        var il = registers!.GetMethodBody()?.GetILAsByteArray();
        Assert.NotNull(il);

        var module = registers.Module;
        var calls = new List<string>();
        for (var i = 0; i < il!.Length - 4; i++)
        {
            if (il[i] != 0x28 && il[i] != 0x6F)
            {
                continue;
            }
            try
            {
                calls.Add(module.ResolveMethod(BitConverter.ToInt32(il, i + 1))?.Name ?? "");
            }
            catch
            {
                // Not every byte at that offset is an opcode; a false token resolves to nothing.
            }
        }

        Assert.Contains("AddDbContextCheck", calls);
    }

    [Fact]
    public void Readiness_runs_more_than_liveness_does()
    {
        var all = Registrations().Count;
        var live = Registrations().Count(r => r.Tags.Contains("live"));

        // If these were equal the two endpoints would be the same endpoint under two names.
        Assert.True(all > live, "Every check is tagged \"live\", so /health and /alive are identical.");
    }
}
