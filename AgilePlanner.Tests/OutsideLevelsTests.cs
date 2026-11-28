using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// A level's "No {level}" page lists the work in no container on that level
/// (Specs/PlanningLayouts.md, "A browse page for every level").
/// </summary>
public class OutsideLevelsTests
{
    private const int Work = 0;
    private const int Feature = 1;
    private const int Epic = 2;

    private static (Card, CardTypeKind, int) Row(long id, CardTypeKind kind, int rank, long? parentId = null, int? points = null, bool done = false) =>
        (new Card { Id = id, ParentId = parentId, Title = $"Card {id}", CreatedByName = "tester", StoryPoints = points, CompletedAt = done ? DateTime.UtcNow : null },
         kind, rank);

    [Fact]
    public void Work_counts_for_each_level_it_is_not_held_by()
    {
        var counts = ContainerProgress.OutsideLevels(
        [
            Row(1, CardTypeKind.Container, Epic),
            Row(2, CardTypeKind.Container, Feature, parentId: 1),
            Row(3, CardTypeKind.WorkItem, Work, parentId: 2, points: 5),         // in a feature in an epic
            Row(4, CardTypeKind.WorkItem, Work, parentId: 1, points: 3),         // straight in the epic
            Row(5, CardTypeKind.WorkItem, Work, points: 2, done: true),          // in nothing
            Row(6, CardTypeKind.Container, Feature),                             // a feature in no epic
            Row(7, CardTypeKind.WorkItem, Work, parentId: 6),                    // in that feature
        ], [Feature, Epic]);

        Assert.Equal(new ContainerCounts(2, 1, 5, 2), counts[Feature]); // 4 and 5
        Assert.Equal(new ContainerCounts(2, 1, 2, 2), counts[Epic]);    // 5 and 7
    }

    [Fact]
    public void A_parent_outside_the_cards_given_ends_the_walk()
    {
        var counts = ContainerProgress.OutsideLevels([Row(1, CardTypeKind.WorkItem, Work, parentId: 99)], [Epic]);

        Assert.Equal(1, counts[Epic].ItemCount);
    }
}
