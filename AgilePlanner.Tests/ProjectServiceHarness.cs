using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Resources.Providers;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// A <see cref="ProjectService"/> over the real repositories, for the paths that touch more than
/// one of them.
/// </summary>
/// <remarks>
/// The reference graph is wired up for real rather than stubbed, because renaming a project's key
/// re-titles its card nodes THROUGH the card provider - stubbing that would leave the test asserting
/// its own fake. Only the member service is left out: it is reached solely when a project turns
/// private, which none of these tests do.
/// </remarks>
internal static class ProjectServiceHarness
{
    internal static ProjectService Build(ApplicationDbContext db)
    {
        var projects = new ProjectRepository(db);
        return new ProjectService(
            projects,
            new ProjectGraphCache(projects),
            new BoardRepository(db),
            new ColumnRepository(db),
            new ProjectFavoriteRepository(db),
            _members: null!,
            Resources(db),
            TestMapper.Instance,
            NullLogger<ProjectService>.Instance);
    }

    /// <summary>
    /// The graph with the built-in card provider only - the one whose titles quote a
    /// project key.
    /// </summary>
    internal static ResourceService Resources(ApplicationDbContext db) => new(
        new ResourceRepository(db),
        new CardRepository(db),
        new ProjectRepository(db),
        new RequirementRepository(db),
        new TestPlanRepository(db),
        new ResourceProviderRegistry(
            new IResourceProvider[] { new CardResourceProvider(db) },
            new PluginGate(db),
            NullLogger<ResourceProviderRegistry>.Instance),
        NullLogger<ResourceService>.Instance,
        TestMapper.Instance);
}
