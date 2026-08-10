using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// The completion-rollup rule: a container (epic / program epic) closes when all its children
/// are closed and reopens when any child is open. This is the fix for "all the epic's work is
/// done but the epic did nothing".
/// </summary>
public class CardRollupTests
{
    private const string New = WorkflowState.NewName;
    private const string Closed = WorkflowState.ClosedName;

    [Fact]
    public void Closes_when_all_children_closed_and_it_is_open()
    {
        Assert.Equal(Closed, CardRollup.ResolveState([Closed, Closed], currentState: New));
    }

    [Fact]
    public void Reopens_when_a_child_is_open_and_it_is_closed()
    {
        Assert.Equal(New, CardRollup.ResolveState([Closed, New], currentState: Closed));
    }

    [Fact]
    public void No_change_when_already_correct()
    {
        Assert.Null(CardRollup.ResolveState([Closed, Closed], currentState: Closed)); // stays closed
        Assert.Null(CardRollup.ResolveState([Closed, New], currentState: New));       // stays open
    }

    [Fact]
    public void Empty_container_never_auto_closes_or_reopens()
    {
        Assert.Null(CardRollup.ResolveState([], currentState: New));
        Assert.Null(CardRollup.ResolveState([], currentState: Closed));
    }

    [Fact]
    public void Intermediate_child_states_count_as_open()
    {
        Assert.Null(CardRollup.ResolveState([Closed, "In Progress"], currentState: New)); // not all closed -> stays open
        Assert.Equal(New, CardRollup.ResolveState(["In Progress"], currentState: Closed)); // reopen
    }
}
