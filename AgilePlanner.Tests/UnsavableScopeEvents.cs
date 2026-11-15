using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// A store of sprint scope events that fails on every save, for tests of what an operation leaves
/// behind when it fails part-way.
/// </summary>
/// <remarks>
/// A scope event is the first thing an operation writes after the card itself, so it is where a
/// half-saved operation would show.
/// </remarks>
internal sealed class UnsavableScopeEvents : ISprintScopeEventRepository
{
    public Task AddAsync(SprintScopeEvent scopeEvent) => throw new StoreDown();

    public Task<IReadOnlyList<SprintScopeEvent>> GetBySprintAsync(long sprintId) =>
        Task.FromResult<IReadOnlyList<SprintScopeEvent>>([]);

    /// <summary>
    /// The failure it causes. A type of its own, so that a test expecting it cannot be satisfied
    /// by some other failure, such as a transaction that could not be started.
    /// </summary>
    internal sealed class StoreDown() : Exception("The scope event could not be saved.");
}
