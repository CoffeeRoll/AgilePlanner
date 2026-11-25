using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// A card's checklist travels with it through an export file and back, and a file from before
/// checklists brings its subtasks in as checklist lines rather than as cards.
/// </summary>
public class ChecklistTransferTests : IDisposable
{
    private readonly TaskTransferFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    private TaskExportScope Whole => new() { ProjectId = _fixture.Project.Id, Kind = TaskExportScopeKind.Project };

    private void AddLine(long cardId, string title, bool done, int position)
    {
        _fixture.Db.CardChecklistItems.Add(new CardChecklistItem
        {
            CardId = cardId, Title = title, IsDone = done, Position = position,
        });
        _fixture.Db.SaveChanges();
    }

    private static TaskExportDocument File(params TaskExportItemDto[] items) => new()
    {
        Schema = 1,
        ExportedAt = DateTime.UtcNow,
        Mode = "full",
        Items = [.. items],
    };

    [Fact]
    public async Task A_full_export_carries_the_checklist_in_order_and_a_minimal_one_does_not()
    {
        var card = _fixture.AddCard("Release");
        AddLine(card.Id, "Tag the build", done: false, position: 1);
        AddLine(card.Id, "Write the notes", done: true, position: 0);

        var full = await _fixture.Export().ExportAsync(Whole, new TaskExportOptionsDto());
        var minimal = await _fixture.Export().ExportAsync(Whole, new TaskExportOptionsDto { Mode = "minimal" });

        var lines = Assert.Single(full.Items).Checklist;
        Assert.Equal([("Write the notes", true), ("Tag the build", false)], lines.Select(l => (l.Title, l.Done)));
        Assert.Empty(Assert.Single(minimal.Items).Checklist);
    }

    [Fact]
    public async Task An_imported_card_gets_the_files_checklist()
    {
        var item = new TaskExportItemDto
        {
            Ref = "X-1", Title = "Release", Type = "Task",
            Checklist = [new() { Title = "Write the notes", Done = true }, new() { Title = " Tag the build " }],
        };

        await _fixture.Import().ImportAsync(_fixture.Project.Id, File(item), new ImportDecisionsDto(), "importer");

        var card = Assert.Single(_fixture.Db.Cards);
        var lines = _fixture.Db.CardChecklistItems.Where(i => i.CardId == card.Id).OrderBy(i => i.Position).ToList();
        Assert.Equal([("Write the notes", true, 0), ("Tag the build", false, 1)], lines.Select(l => (l.Title, l.IsDone, l.Position)));
    }

    /// <summary>
    /// Before checklists, a task's subtasks were exported as rows naming the task as their parent.
    /// </summary>
    [Fact]
    public async Task Subtask_rows_of_an_older_file_become_lines_of_their_parent()
    {
        var document = File(
            new TaskExportItemDto { Ref = "X-1", Title = "Release", Type = "Task" },
            new TaskExportItemDto { Ref = "X-2", Title = "Write the notes", Type = "Subtask", Parent = "X-1", State = "Closed" },
            new TaskExportItemDto { Ref = "X-3", Title = "Tag the build", Type = "Subtask", Parent = "X-1" });

        var preview = await _fixture.Import().PreviewAsync(_fixture.Project.Id, document, new ImportDecisionsDto());
        Assert.Equal(1, preview.CreateCount);
        var notice = Assert.Single(preview.Attention, n => n.Kind == "checklist");
        Assert.Equal(2, notice.Count);

        await _fixture.Import().ImportAsync(_fixture.Project.Id, document, new ImportDecisionsDto(), "importer");

        var card = Assert.Single(_fixture.Db.Cards);
        Assert.Equal("Release", card.Title);
        var lines = _fixture.Db.CardChecklistItems.Where(i => i.CardId == card.Id).OrderBy(i => i.Position).ToList();
        Assert.Equal([("Write the notes", true), ("Tag the build", false)], lines.Select(l => (l.Title, l.IsDone)));
    }
}
