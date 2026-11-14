using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// One project with a board, a column, a lane and a sprint: everywhere a card can be placed.
/// </summary>
internal static class CardPlacementWorld
{
    internal static void Seed(
        ApplicationDbContext db, long projectId, long boardId, long columnId, long laneId, long sprintId)
    {
        db.Projects.Add(new Project { Id = projectId, Name = "Agile", Key = "AGP", CreatedByName = "admin" });
        db.SaveChanges();
        db.Boards.Add(new Board { Id = boardId, ProjectId = projectId, Name = "Board", CreatedByName = "admin" });
        db.Sprints.Add(new Sprint { Id = sprintId, ProjectId = projectId, Name = "Sprint 1", CreatedByName = "admin" });
        db.SaveChanges();
        db.Columns.Add(new BoardColumn { Id = columnId, BoardId = boardId, Name = "Doing", Position = 0 });
        db.Swimlanes.Add(new Swimlane { Id = laneId, BoardId = boardId, Name = "Expedite", Position = 0 });
        db.SaveChanges();
    }
}
