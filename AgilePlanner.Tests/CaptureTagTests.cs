using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// What the server does with a card from the phone's capture screen (Specs/MobileLayout.md D9,
/// D10): a title, a type and one tag, <c>needs-triage</c>, and nothing that places it.
/// </summary>
/// <remarks>
/// Capture needs no server change, so these pin the behaviour it relies on rather than anything
/// new. If the tag were dropped, or the card landed anywhere but the backlog, the triage queue
/// would be empty while the cards sat somewhere nobody looks.
/// </remarks>
public class CaptureTagTests : IDisposable
{
    private const long ProjectId = 1;
    private const string TriageTag = "needs-triage";

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    public CaptureTagTests()
    {
        _db.Projects.Add(new Project { Id = ProjectId, Name = "Planner", Key = "AGP", CreatedByName = "tester" });
        _db.SaveChanges();
    }

    private Task<CardDto> CaptureAsync() =>
        CardServiceHarness.Build(_db).AddAsync(
            new CreateCardDto
            {
                ProjectId = ProjectId,
                Title = "Login times out on 4G",
                Type = (int)CardType.Bug,
                Tags = [TriageTag],
            },
            "alice");

    [Fact]
    public async Task A_captured_card_keeps_its_only_tag()
    {
        var card = await CaptureAsync();

        Assert.Equal([TriageTag], card.Tags);
        Assert.Equal([TriageTag], _db.Cards.Single().Tags);
    }

    [Fact]
    public async Task A_captured_card_lands_in_the_backlog_as_new()
    {
        await CaptureAsync();

        var stored = _db.Cards.Single();
        Assert.Equal(WorkflowState.NewName, stored.State);
        Assert.Null(stored.SprintId);
        Assert.Null(stored.ColumnId);
    }
}
