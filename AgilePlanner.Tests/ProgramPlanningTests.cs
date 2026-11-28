using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// The pure program-planning rules: Program Epic date containment, overdue
/// detection, and the report rollup. Pure logic - no database.
/// </summary>
public class ProgramPlanningTests
{
    private static readonly DateTime Today = new(2026, 7, 17, 0, 0, 0, DateTimeKind.Utc);
    private static DateTime Day(int d) => new(2026, 7, d, 0, 0, 0, DateTimeKind.Utc);

    // ---- OutsideRange (Program Epic date containment) ----

    [Fact]
    public void OutsideRange_accepts_dates_inside_the_parent_window()
    {
        Assert.False(ProgramPlanning.OutsideRange(Day(1), Day(31), Day(5), Day(20)));
        Assert.False(ProgramPlanning.OutsideRange(Day(1), Day(31), Day(1), Day(31))); // bounds inclusive
    }

    [Fact]
    public void OutsideRange_rejects_starting_early_or_ending_late()
    {
        Assert.True(ProgramPlanning.OutsideRange(Day(10), Day(31), Day(9), Day(20)));
        Assert.True(ProgramPlanning.OutsideRange(Day(1), Day(20), Day(5), Day(21)));
    }

    [Fact]
    public void OutsideRange_open_bounds_constrain_nothing()
    {
        // Parent without dates accepts anything; a child without dates can't be outside.
        Assert.False(ProgramPlanning.OutsideRange(null, null, Day(1), Day(31)));
        Assert.False(ProgramPlanning.OutsideRange(Day(10), Day(20), null, null));
        // One open side leaves only the other constrained.
        Assert.False(ProgramPlanning.OutsideRange(null, Day(20), Day(1), Day(20)));
        Assert.True(ProgramPlanning.OutsideRange(null, Day(20), Day(1), Day(21)));
    }

    // ---- IsOverdue ----

    [Fact]
    public void IsOverdue_is_past_due_and_incomplete()
    {
        Assert.True(ProgramPlanning.IsOverdue(Day(16), completedAt: null, Today));
        Assert.False(ProgramPlanning.IsOverdue(Day(16), completedAt: Day(16), Today)); // done
        Assert.False(ProgramPlanning.IsOverdue(Day(17), completedAt: null, Today)); // due today
        Assert.False(ProgramPlanning.IsOverdue(null, completedAt: null, Today)); // undated
    }

    // ---- Apply (report rollup) ----

    private static CardTypeKind KindOf(CardType type) => BuiltInCardTypes.For(type).Kind;

    private static Card Card(CardType type, DateTime? due = null, bool done = false, string title = "x")
        => new() { CardTypeId = (long)type, Title = title, DueDate = due, CompletedAt = done ? due ?? Today : null };

    [Fact]
    public void Apply_classifies_tasks_epics_and_milestones()
    {
        var row = new ProgramReportRowDto();
        ProgramPlanning.Apply(row, Card(CardType.Task, done: true), KindOf(CardType.Task), Today);
        ProgramPlanning.Apply(row, Card(CardType.Bug), KindOf(CardType.Bug), Today);
        ProgramPlanning.Apply(row, Card(CardType.Epic, due: Day(1)), KindOf(CardType.Epic), Today); // overdue epic
        ProgramPlanning.Apply(row, Card(CardType.ProgramEpic, done: true), KindOf(CardType.ProgramEpic), Today);
        ProgramPlanning.Apply(row, Card(CardType.Milestone, due: Day(20)), KindOf(CardType.Milestone), Today);

        Assert.Equal((1, 2), (row.DoneTasks, row.TotalTasks));
        Assert.Equal((1, 2, 1), (row.CompletedEpics, row.TotalEpics, row.OverdueEpics));
        Assert.Equal((0, 1, 0), (row.CompletedMilestones, row.TotalMilestones, row.OverdueMilestones));
    }

    [Fact]
    public void Apply_elects_the_earliest_incomplete_milestone_as_next()
    {
        var row = new ProgramReportRowDto();
        ProgramPlanning.Apply(row, Card(CardType.Milestone, due: Day(25), title: "later"), KindOf(CardType.Milestone), Today);
        ProgramPlanning.Apply(row, Card(CardType.Milestone, due: Day(20), title: "sooner"), KindOf(CardType.Milestone), Today);
        ProgramPlanning.Apply(row, Card(CardType.Milestone, due: Day(1), title: "done early", done: true), KindOf(CardType.Milestone), Today);

        Assert.Equal("sooner", row.NextMilestoneTitle);
        Assert.Equal(Day(20), row.NextMilestoneDate);
        Assert.False(row.NextMilestoneOverdue);
    }

    [Fact]
    public void Apply_flags_an_overdue_next_milestone()
    {
        // An overdue incomplete milestone still wins "next" - it's the one needing attention.
        var row = new ProgramReportRowDto();
        ProgramPlanning.Apply(row, Card(CardType.Milestone, due: Day(10), title: "slipped"), KindOf(CardType.Milestone), Today);
        ProgramPlanning.Apply(row, Card(CardType.Milestone, due: Day(25), title: "upcoming"), KindOf(CardType.Milestone), Today);

        Assert.Equal("slipped", row.NextMilestoneTitle);
        Assert.True(row.NextMilestoneOverdue);
        Assert.Equal(1, row.OverdueMilestones);
    }

    [Fact]
    public void Apply_ignores_undated_milestones_for_next()
    {
        var row = new ProgramReportRowDto();
        ProgramPlanning.Apply(row, Card(CardType.Milestone, title: "undated"), KindOf(CardType.Milestone), Today);

        Assert.Null(row.NextMilestoneTitle);
        Assert.Equal(1, row.TotalMilestones);
        Assert.Equal(0, row.OverdueMilestones);
    }
}
