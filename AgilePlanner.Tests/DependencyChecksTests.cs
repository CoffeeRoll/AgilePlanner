using AgilePlanner.ApiService.Services.Dependencies;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// The rules a link that sets an order is checked against the plan by, one test per rule
/// (Specs/DependencyGraph.md, "Problems").
/// </summary>
public class DependencyChecksTests
{
    private const long Blocks = 1, RelatesTo = 3;
    private static readonly IReadOnlySet<long> OrderTypes = new HashSet<long> { Blocks };

    private const long Here = 1, There = 2;

    private static readonly DateTime Monday = new(2026, 12, 7);

    private readonly List<DependencyCardDto> _cards = [];
    private readonly List<CardLinkDto> _links = [];
    private readonly List<DependencySprintDto> _sprints = [];

    private DependencySprintDto Sprint(long id, int ordinal, long projectId = Here, DateTime? start = null, int days = 14)
    {
        var sprint = new DependencySprintDto
        {
            Id = id,
            ProjectId = projectId,
            Name = $"Sprint {id}",
            Ordinal = ordinal,
            StartDate = start,
            EndDate = start?.AddDays(days - 1),
        };
        _sprints.Add(sprint);
        return sprint;
    }

    private DependencyCardDto Card(long id, long? sprintId = null, bool done = false, DateTime? start = null, DateTime? due = null)
    {
        var card = new DependencyCardDto { Id = id, Ref = $"C-{id}", SprintId = sprintId, IsDone = done, StartDate = start, DueDate = due };
        _cards.Add(card);
        return card;
    }

    private void Link(long id, long from, long to, long type = Blocks)
        => _links.Add(new CardLinkDto { Id = id, SourceCardId = from, TargetCardId = to, LinkTypeId = type });

    private List<DependencyProblemDto> Problems() => DependencyChecks.Find(_cards, _links, _sprints, OrderTypes);

    private (string Kind, string Severity) Only()
    {
        var problem = Assert.Single(Problems());
        return (problem.Kind, problem.Severity);
    }

    [Fact]
    public void A_prerequisite_in_an_earlier_sprint_is_fine()
    {
        Sprint(10, ordinal: 0);
        Sprint(11, ordinal: 1);
        Card(1, sprintId: 10);
        Card(2, sprintId: 11);
        Link(100, 1, 2);

        Assert.Empty(Problems());
    }

    [Fact]
    public void A_prerequisite_in_a_later_sprint_of_the_project_is_out_of_order()
    {
        Sprint(10, ordinal: 0);
        Sprint(11, ordinal: 1);
        Card(1, sprintId: 11);
        Card(2, sprintId: 10);
        Link(100, 1, 2);

        Assert.Equal((DependencyChecks.OutOfOrder, DependencyChecks.Error), Only());
        Assert.Equal([1L, 2L], Problems()[0].CardIds);
        Assert.Equal([100L], Problems()[0].LinkIds);
    }

    [Fact]
    public void Two_cards_in_the_same_sprint_are_a_warning()
    {
        Sprint(10, ordinal: 0);
        Card(1, sprintId: 10);
        Card(2, sprintId: 10);
        Link(100, 1, 2);

        Assert.Equal((DependencyChecks.SameSprint, DependencyChecks.Warning), Only());
    }

    [Fact]
    public void A_planned_card_waiting_on_an_unplanned_one_is_an_error()
    {
        Sprint(10, ordinal: 0);
        Card(1);
        Card(2, sprintId: 10);
        Link(100, 1, 2);

        Assert.Equal((DependencyChecks.NotPlanned, DependencyChecks.Error), Only());
    }

    [Fact]
    public void Nothing_is_wrong_while_the_waiting_card_is_not_planned()
    {
        Sprint(10, ordinal: 0);
        Card(1, sprintId: 10);
        Card(2);
        Link(100, 1, 2);
        Card(3);
        Card(4);
        Link(101, 3, 4);

        Assert.Empty(Problems());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_link_to_or_from_a_done_card_is_fine(bool prerequisiteDone, bool dependentDone)
    {
        Sprint(10, ordinal: 0);
        Sprint(11, ordinal: 1);
        Card(1, sprintId: 11, done: prerequisiteDone);
        Card(2, sprintId: 10, done: dependentDone);
        Link(100, 1, 2);

        Assert.Empty(Problems());
    }

    [Fact]
    public void A_link_that_sets_no_order_is_never_checked()
    {
        Sprint(10, ordinal: 0);
        Sprint(11, ordinal: 1);
        Card(1, sprintId: 11);
        Card(2, sprintId: 10);
        Link(100, 1, 2, type: RelatesTo);

        Assert.Empty(Problems());
    }

    [Fact]
    public void Another_projects_sprint_is_compared_by_its_dates()
    {
        // Their sprint 20 starts after ours ends: out of order. Their 21 overlaps ours: a warning.
        // Their 22 ends before ours starts: fine.
        Sprint(10, ordinal: 0, start: Monday);
        Sprint(20, ordinal: 0, projectId: There, start: Monday.AddDays(14));
        Sprint(21, ordinal: 1, projectId: There, start: Monday.AddDays(7));
        Sprint(22, ordinal: 2, projectId: There, start: Monday.AddDays(-14));
        Card(1, sprintId: 10);
        Card(2, sprintId: 20);
        Card(3, sprintId: 21);
        Card(4, sprintId: 22);
        Link(100, 2, 1);
        Link(101, 3, 1);
        Link(102, 4, 1);

        var problems = Problems();

        Assert.Equal(
            [(100L, DependencyChecks.OutOfOrder), (101L, DependencyChecks.Overlaps)],
            problems.Select(p => (p.LinkIds[0], p.Kind)).ToList());
        Assert.Equal(DependencyChecks.Warning, problems[1].Severity);
    }

    [Fact]
    public void A_sprint_without_dates_cannot_be_compared_with_another_projects()
    {
        Sprint(10, ordinal: 0, start: Monday);
        Sprint(20, ordinal: 0, projectId: There);
        Card(1, sprintId: 10);
        Card(2, sprintId: 20);
        Link(100, 2, 1);

        Assert.Empty(Problems());
    }

    [Fact]
    public void A_card_planned_by_its_own_dates_is_compared_by_them()
    {
        Sprint(10, ordinal: 0, start: Monday);
        Card(1, sprintId: 10);
        Card(2, start: Monday.AddDays(20), due: Monday.AddDays(25));
        Card(3, due: Monday.AddDays(-1));
        Link(100, 2, 1);
        Link(101, 3, 1);

        var problem = Assert.Single(Problems());
        Assert.Equal((100L, DependencyChecks.OutOfOrder), (problem.LinkIds[0], problem.Kind));
    }

    [Fact]
    public void Cards_that_wait_on_each_other_are_one_loop_and_nothing_else()
    {
        Sprint(10, ordinal: 0);
        Card(1, sprintId: 10);
        Card(2, sprintId: 10);
        Card(3, sprintId: 10);
        Link(100, 1, 2);
        Link(101, 2, 3);
        Link(102, 3, 1);

        var problem = Assert.Single(Problems());

        Assert.Equal((DependencyChecks.Loop, DependencyChecks.Error), (problem.Kind, problem.Severity));
        Assert.Equal([1L, 2L, 3L], problem.CardIds);
        Assert.Equal([100L, 101L, 102L], problem.LinkIds);
    }

    [Fact]
    public void A_done_card_breaks_a_loop()
    {
        Card(1);
        Card(2, done: true);
        Link(100, 1, 2);
        Link(101, 2, 1);

        Assert.Empty(Problems());
    }

    [Fact]
    public void A_loop_is_reported_with_a_way_round_it_when_it_has_more_links_than_that()
    {
        // 1 -> 2 -> 1 and 2 -> 3 -> 1: one group, every link of it marked, one way round shown.
        Card(1);
        Card(2);
        Card(3);
        Link(100, 1, 2);
        Link(101, 2, 1);
        Link(102, 2, 3);
        Link(103, 3, 1);

        var problem = Assert.Single(Problems());

        Assert.Equal([1L, 2L], problem.CardIds);
        Assert.Equal([100L, 101L, 102L, 103L], problem.LinkIds);
    }

    [Fact]
    public void The_longest_chain_counts_cards_in_one_line_inside_the_sprint()
    {
        Sprint(10, ordinal: 0);
        Sprint(11, ordinal: 1);
        Card(1, sprintId: 10);
        Card(2, sprintId: 10);
        Card(3, sprintId: 10);
        Card(4, sprintId: 10);
        Card(5, sprintId: 11);
        Card(6, sprintId: 10, done: true);
        Link(100, 1, 2);
        Link(101, 2, 3);
        Link(102, 4, 3);
        Link(103, 3, 5);
        Link(104, 6, 1);

        Assert.Equal(3, DependencyChecks.LongestChain(10, _cards, _links, OrderTypes));
        Assert.Equal(0, DependencyChecks.LongestChain(11, _cards, _links, OrderTypes));
    }
}
