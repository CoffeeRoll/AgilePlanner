using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// A container's span is the days its open work falls on, at any depth (Specs/PlanningLayouts.md,
/// "Dates roll up").
/// </summary>
public class ContainerSpansTests
{
    private static readonly DateTime Nov1 = new(2026, 11, 1);

    private static Card Card(long id, long? parentId = null, int? start = null, int? due = null, bool closed = false) => new()
    {
        Id = id, ParentId = parentId, Title = $"Card {id}", CreatedByName = "tester",
        StartDate = start is int s ? Nov1.AddDays(s) : null,
        DueDate = due is int d ? Nov1.AddDays(d) : null,
        CompletedAt = closed ? Nov1 : null,
    };

    [Fact]
    public void An_epic_spans_the_work_in_its_features_and_the_features_own_dates()
    {
        var epic = Card(1);
        var feature = Card(2, parentId: 1, start: 10, due: 20);
        var story = Card(3, parentId: 2, start: 5, due: 8);
        var late = Card(4, parentId: 2, start: 18, due: 30);

        var spans = ContainerSpans.Of([
            (epic, CardTypeKind.Container), (feature, CardTypeKind.Container),
            (story, CardTypeKind.WorkItem), (late, CardTypeKind.WorkItem),
        ]);

        Assert.Equal(new DateSpan(Nov1.AddDays(5), Nov1.AddDays(30)), spans[1]);
        Assert.Equal(new DateSpan(Nov1.AddDays(5), Nov1.AddDays(30)), spans[2]);
        Assert.False(spans.ContainsKey(3));
    }

    [Fact]
    public void One_date_alone_counts_as_that_day()
    {
        var spans = ContainerSpans.Of([(Card(1), CardTypeKind.Container), (Card(2, parentId: 1, due: 4), CardTypeKind.WorkItem)]);

        Assert.Equal(new DateSpan(Nov1.AddDays(4), Nov1.AddDays(4)), spans[1]);
    }

    /// <summary>
    /// The span is where the work still to do falls, so finished work and dates on a timeline do
    /// not stretch it.
    /// </summary>
    [Fact]
    public void Closed_cards_markers_and_undated_cards_do_not_count()
    {
        var spans = ContainerSpans.Of([
            (Card(1), CardTypeKind.Container),
            (Card(2, parentId: 1, start: 1, due: 2, closed: true), CardTypeKind.WorkItem),
            (Card(3, parentId: 1, due: 40), CardTypeKind.Marker),
            (Card(4, parentId: 1), CardTypeKind.WorkItem),
        ]);

        Assert.False(spans.ContainsKey(1));
    }

    [Fact]
    public void A_loop_the_rules_forbid_is_followed_once()
    {
        var spans = ContainerSpans.Of([
            (Card(1, parentId: 2), CardTypeKind.Container),
            (Card(2, parentId: 1, start: 3, due: 3), CardTypeKind.Container),
        ]);

        Assert.Equal(new DateSpan(Nov1.AddDays(3), Nov1.AddDays(3)), spans[1]);
    }
}
