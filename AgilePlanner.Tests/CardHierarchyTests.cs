using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// The subtask parent-legality rule: a subtask may sit under a schedulable container (a Task),
/// never under an epic/milestone (not schedulable -> epic membership stays on EpicId), and the
/// child must be strictly below the parent in level. See Specs/CardTypes.md.
/// </summary>
public class CardHierarchyTests
{
    private static CardTypeInfo Info(CardType t) => BuiltInCardTypes.For(t);

    /// <summary>
    /// A work item holds a checklist, not cards, so not even the retired Subtask goes under one.
    /// </summary>
    [Fact]
    public void Nothing_goes_under_a_work_item()
    {
        Assert.False(CardHierarchy.CanParent(Info(CardType.Subtask), Info(CardType.Task)));
    }

    [Fact]
    public void Subtask_cannot_go_under_an_epic_or_program_epic()
    {
        // Epics aren't schedulable, so they're not subtask parents - epic membership is EpicId.
        Assert.False(CardHierarchy.CanParent(Info(CardType.Subtask), Info(CardType.Epic)));
        Assert.False(CardHierarchy.CanParent(Info(CardType.Subtask), Info(CardType.ProgramEpic)));
    }

    [Fact]
    public void Subtask_cannot_go_under_a_milestone()
    {
        Assert.False(CardHierarchy.CanParent(Info(CardType.Subtask), Info(CardType.Milestone)));
    }

    [Fact]
    public void Leaf_work_items_cannot_be_parents()
    {
        // Bug/Story can't contain children; only Task can.
        Assert.False(CardHierarchy.CanParent(Info(CardType.Subtask), Info(CardType.Bug)));
        Assert.False(CardHierarchy.CanParent(Info(CardType.Subtask), Info(CardType.Story)));
    }

    [Fact]
    public void A_task_cannot_be_a_subtask_of_a_task()
    {
        // Same level (10) - a task can't nest under a task; only the lower Subtask level (5) can.
        Assert.False(CardHierarchy.CanParent(Info(CardType.Task), Info(CardType.Task)));
    }

    [Fact]
    public void A_subtask_cannot_contain_children()
    {
        Assert.False(CardHierarchy.CanParent(Info(CardType.Subtask), Info(CardType.Subtask)));
    }
}
