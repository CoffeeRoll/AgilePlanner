using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// The parent-chain rules that project settings inheritance and cycle validation
/// hang off. Pure logic - no database.
/// </summary>
public class ProjectHierarchyTests
{
    private static Dictionary<long, Project> Graph(params (long Id, long? Parent, bool? Archive)[] projects)
        => projects.ToDictionary(
            p => p.Id,
            p => new Project { Id = p.Id, ParentProjectId = p.Parent, ArchiveDeletedCards = p.Archive });

    [Fact]
    public void ResolveArchiveDeletedCards_defaults_to_archive()
    {
        var all = Graph((1, null, null));
        Assert.True(ProjectHierarchy.ResolveArchiveDeletedCards(1, all));
    }

    [Fact]
    public void ResolveArchiveDeletedCards_uses_own_explicit_setting()
    {
        var all = Graph((1, null, false));
        Assert.False(ProjectHierarchy.ResolveArchiveDeletedCards(1, all));
    }

    [Fact]
    public void ResolveArchiveDeletedCards_inherits_from_nearest_ancestor()
    {
        // 3 -> 2 (unset) -> 1 (delete-permanently): the chain answers false.
        var all = Graph((1, null, false), (2, 1, null), (3, 2, null));
        Assert.False(ProjectHierarchy.ResolveArchiveDeletedCards(3, all));
    }

    [Fact]
    public void ResolveArchiveDeletedCards_nearest_setting_wins_over_grandparent()
    {
        var all = Graph((1, null, false), (2, 1, true), (3, 2, null));
        Assert.True(ProjectHierarchy.ResolveArchiveDeletedCards(3, all));
    }

    [Fact]
    public void ResolveArchiveDeletedCards_survives_a_cycle_in_stored_data()
    {
        // Defensive: cycles shouldn't exist (validation), but stored data might be bad.
        var all = Graph((1, 2, null), (2, 1, null));
        Assert.True(ProjectHierarchy.ResolveArchiveDeletedCards(1, all));
    }

    [Fact]
    public void AncestorChain_lists_nearest_first_and_stops_on_cycles()
    {
        var all = Graph((1, null, null), (2, 1, null), (3, 2, null));
        Assert.Equal(new long[] { 3, 2, 1 }, ProjectHierarchy.AncestorChain(3, all));

        var cyclic = Graph((1, 2, null), (2, 1, null));
        Assert.Equal(new long[] { 1, 2 }, ProjectHierarchy.AncestorChain(1, cyclic));
    }

    [Fact]
    public void WouldCreateCycle_detects_direct_and_transitive_cycles()
    {
        var all = Graph((1, null, null), (2, 1, null), (3, 2, null));

        // Making 1's parent its own descendant closes a loop at any depth.
        Assert.True(ProjectHierarchy.WouldCreateCycle(1, 2, all));
        Assert.True(ProjectHierarchy.WouldCreateCycle(1, 3, all));

        // Re-parenting deeper under an unrelated line is fine.
        Assert.False(ProjectHierarchy.WouldCreateCycle(3, 1, all));
    }

    [Fact]
    public void SubtreeIds_returns_root_and_every_descendant()
    {
        // 1 --- 2 --- 4
        //  \--- 3       5 is an unrelated root and must not appear.
        var all = Graph((1, null, null), (2, 1, null), (3, 1, null), (4, 2, null), (5, null, null));

        var subtree = ProjectHierarchy.SubtreeIds(1, all);

        Assert.Equal(new long[] { 1, 2, 3, 4 }, subtree.OrderBy(id => id));
        Assert.Equal(new long[] { 2, 4 }, ProjectHierarchy.SubtreeIds(2, all).OrderBy(id => id));
    }

    [Fact]
    public void SubtreeIds_of_a_leaf_is_just_the_leaf()
    {
        var all = Graph((1, null, null), (2, 1, null));
        Assert.Equal(new long[] { 2 }, ProjectHierarchy.SubtreeIds(2, all));
    }

    [Fact]
    public void SubtreeIds_survives_a_cycle_in_stored_data()
    {
        var cyclic = Graph((1, 2, null), (2, 1, null));
        Assert.Equal(new long[] { 1, 2 }, ProjectHierarchy.SubtreeIds(1, cyclic).OrderBy(id => id));
    }
}
