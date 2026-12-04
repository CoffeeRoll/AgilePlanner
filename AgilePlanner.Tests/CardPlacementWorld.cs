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
        foreach (var add in Batches(projectId, boardId, columnId, laneId, sprintId))
        {
            add(db);
            db.SaveChanges();
        }
    }

    /// <summary>
    /// The same world in a database migrated to an older point, for a test of a migration
    /// (<see cref="PostgresTestDatabase.SaveIntoOlderTablesAsync"/>).
    /// </summary>
    internal static async Task SeedIntoOlderTablesAsync(
        ApplicationDbContext db, long projectId, long boardId, long columnId, long laneId, long sprintId, CancellationToken cancel)
    {
        foreach (var add in Batches(projectId, boardId, columnId, laneId, sprintId))
        {
            add(db);
            await PostgresTestDatabase.SaveIntoOlderTablesAsync(db, cancel);
        }
    }

    /// <summary>
    /// The rows in the order they can be saved: each batch's references are saved before it.
    /// </summary>
    private static Action<ApplicationDbContext>[] Batches(long projectId, long boardId, long columnId, long laneId, long sprintId) =>
    [
        db => db.Projects.Add(new Project { Id = projectId, Name = "Agile", Key = "AGP", CreatedByName = "admin" }),
        db =>
        {
            db.Boards.Add(new Board { Id = boardId, ProjectId = projectId, Name = "Board", CreatedByName = "admin" });
            db.Sprints.Add(new Sprint { Id = sprintId, ProjectId = projectId, Name = "Sprint 1", CreatedByName = "admin" });
        },
        db =>
        {
            db.Columns.Add(new BoardColumn { Id = columnId, BoardId = boardId, Name = "Doing", Position = 0 });
            db.Swimlanes.Add(new Swimlane { Id = laneId, BoardId = boardId, Name = "Expedite", Position = 0 });
        },
    ];
}
