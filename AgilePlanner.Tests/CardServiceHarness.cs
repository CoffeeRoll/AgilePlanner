using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// A <see cref="CardService"/> over the real repositories.
/// </summary>
/// <remarks>
/// Seventeen constructor parameters looks like a reason to stub, but all but two are repositories
/// that the in-memory provider serves perfectly well, and the two that are not (the lifecycle hooks
/// and field contributors) are plugin extension points with nothing registered in a core test.
/// Wiring it up for real means a test of the service exercises the validation, the type catalog and
/// the audit reader as the API does, rather than asserting against a mock of itself.
/// </remarks>
internal static class CardServiceHarness
{
    internal static CardService Build(ApplicationDbContext db)
    {
        var projects = new ProjectRepository(db);
        var graph = new ProjectGraphCache(projects);
        var cards = new CardRepository(db);
        return new CardService(
            cards,
            new CommentRepository(db),
            new ColumnRepository(db),
            new UserRepository(db),
            new MembershipRepository(db),
            projects,
            new SprintRepository(db),
            new SprintScopeEventRepository(db),
            graph,
            new CardLinkRepository(db),
            new CardTypeCatalog(new CardTypeDefinitionRepository(db), cards, graph, TestMapper.Instance),
            new AuditReader(db),
            [],
            [],
            new PluginGate(db),
            TestMapper.Instance,
            NullLogger<CardService>.Instance);
    }
}
