using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// Every card arrives with how much of its checklist is done, so a board can show "2/5" without
/// asking for each card's list.
/// </summary>
public class CardChecklistCountTests : IDisposable
{
    private const long ProjectId = 1;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());
    private readonly CardService _cards;
    private readonly ChecklistService _checklist;

    public CardChecklistCountTests()
    {
        _db.Projects.Add(new Project { Id = ProjectId, Name = "Planner", Key = "AGP", CreatedByName = "tester" });
        _db.SaveChanges();
        _cards = CardServiceHarness.Build(_db);
        _checklist = new ChecklistService(new ChecklistRepository(_db), TestMapper.Instance, NullLogger<ChecklistService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private Task<CardDto> AddCardAsync() =>
        _cards.AddAsync(new CreateCardDto { ProjectId = ProjectId, Title = "Task", Type = (int)CardType.Task }, "tester");

    [Fact]
    public async Task A_card_counts_its_done_and_total_items()
    {
        var card = await AddCardAsync();
        var first = await _checklist.AddAsync(card.Id, new CreateChecklistItemDto { Title = "One" });
        await _checklist.AddAsync(card.Id, new CreateChecklistItemDto { Title = "Two" });
        await _checklist.AddAsync(card.Id, new CreateChecklistItemDto { Title = "Three" });
        await _checklist.UpdateAsync(card.Id, first.Id, new UpdateChecklistItemDto { IsDone = true });

        var read = await _cards.GetDtoAsync(card.Id);

        Assert.Equal(1, read!.ChecklistDone);
        Assert.Equal(3, read.ChecklistTotal);
    }

    [Fact]
    public async Task A_card_with_no_checklist_counts_nothing_and_does_not_see_another_cards()
    {
        var bare = await AddCardAsync();
        var other = await AddCardAsync();
        await _checklist.AddAsync(other.Id, new CreateChecklistItemDto { Title = "Not yours" });

        var cards = await _cards.GetByProjectAsync(ProjectId);

        var read = Assert.Single(cards, c => c.Id == bare.Id);
        Assert.Equal(0, read.ChecklistDone);
        Assert.Equal(0, read.ChecklistTotal);
        Assert.Equal(1, Assert.Single(cards, c => c.Id == other.Id).ChecklistTotal);
    }
}
