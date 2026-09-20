using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// Board templates drive the state system's invariants: the first column of every
/// template maps to "New" and the last to "Closed" (completion = state, never position).
/// </summary>
public class BoardTemplatesTests
{
    [Theory]
    [InlineData(ProjectType.Kanban)]
    [InlineData(ProjectType.Scrum)]
    [InlineData(ProjectType.Waterfall)]
    [InlineData(ProjectType.IssueTracker)]
    [InlineData(ProjectType.Generic)]
    public void Every_template_maps_first_to_New_and_last_to_Closed(ProjectType type)
    {
        var columns = BoardTemplates.ColumnsFor(type);
        Assert.True(columns.Count >= 2);

        Assert.Equal(WorkflowState.NewName, BoardTemplates.MappedStateFor(0, columns.Count, columns[0]));
        Assert.Equal(WorkflowState.ClosedName, BoardTemplates.MappedStateFor(columns.Count - 1, columns.Count, columns[^1]));
    }

    [Fact]
    public void Middle_columns_map_to_their_own_names()
    {
        Assert.Equal("In Progress", BoardTemplates.MappedStateFor(1, 4, "In Progress"));
    }
}
