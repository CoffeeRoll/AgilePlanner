using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Interfaces;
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
/// That many constructor parameters looks like a reason to stub, but nearly all are repositories
/// that the in-memory provider serves perfectly well, and the ones that are not (the lifecycle
/// hooks and field contributors) are plugin extension points with nothing registered in most tests.
/// Wiring it up for real means a test of the service exercises the validation, the type catalog and
/// the audit reader as the API does, rather than asserting against a mock of itself.
/// </remarks>
internal static class CardServiceHarness
{
    /// <param name="db">The database the service reads and writes.</param>
    /// <param name="hooks">Plugin hooks to tell of card changes. None, unless a test is about them.</param>
    /// <param name="scopeEvents">Where sprint scope changes are recorded, for a test that needs that to fail.</param>
    /// <param name="entityHooks">Hooks that observe every kind of thing, cards among them.</param>
    internal static CardService Build(
        ApplicationDbContext db,
        ICardLifecycleHook[]? hooks = null,
        ISprintScopeEventRepository? scopeEvents = null,
        IEntityLifecycleHook[]? entityHooks = null)
    {
        var projects = new ProjectRepository(db);
        var graph = new ProjectGraphCache(projects);
        var cards = new CardRepository(db);
        var sprints = new SprintRepository(db);
        var types = new CardTypeCatalog(new CardTypeDefinitionRepository(db), cards, graph, TestMapper.Instance);
        var gate = new PluginGate(db);
        var changes = Changes(db, hooks, scopeEvents, entityHooks);
        return new CardService(
            cards,
            new CommentRepository(db),
            new ChecklistRepository(db),
            new ColumnRepository(db),
            new UserRepository(db),
            new MembershipRepository(db),
            projects,
            sprints,
            graph,
            new CardLinkRepository(db),
            types,
            new CardParents(cards, types, graph),
            new AuditReader(db),
            changes,
            new PlannerTransaction(db),
            [],
            gate,
            TestMapper.Instance,
            NullLogger<CardService>.Instance);
    }

    /// <summary>
    /// The step every card write ends with, for a service other than the card service that
    /// writes cards too: completing a sprint, importing a file.
    /// </summary>
    internal static CardChanges Changes(
        ApplicationDbContext db,
        ICardLifecycleHook[]? hooks = null,
        ISprintScopeEventRepository? scopeEvents = null,
        IEntityLifecycleHook[]? entityHooks = null)
    {
        var cards = new CardRepository(db);
        var types = new CardTypeCatalog(
            new CardTypeDefinitionRepository(db), cards, new ProjectGraphCache(new ProjectRepository(db)),
            TestMapper.Instance);
        var gate = new PluginGate(db);
        return new CardChanges(
            cards, new SprintRepository(db), scopeEvents ?? new SprintScopeEventRepository(db),
            new ChecklistRepository(db), types,
            hooks ?? [], gate,
            new EntityLifecycle(entityHooks ?? [], gate, NullLogger<EntityLifecycle>.Instance),
            new ChangeOrigin(db),
            NullLogger<CardChanges>.Instance);
    }
}
