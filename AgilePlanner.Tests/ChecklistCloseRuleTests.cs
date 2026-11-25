using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// A type can require a card's checklist done before the card closes. The rule guards the move
/// into Closed, by any path, and nothing else.
/// </summary>
public class ChecklistCloseRuleTests : IDisposable
{
    private const long ProjectId = 1;
    private const long StrictTypeId = 1000;
    private const long StrictContainerTypeId = 1001;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());
    private readonly CardService _cards;
    private readonly ChecklistService _checklist;

    public ChecklistCloseRuleTests()
    {
        _db.Projects.Add(new Project { Id = ProjectId, Name = "Planner", Key = "AGP", CreatedByName = "tester" });
        _db.CardTypeDefinitions.AddRange(
            new CardTypeDefinition
            {
                Id = StrictTypeId, ProjectId = ProjectId, Name = "Release task", Kind = CardTypeKind.WorkItem,
                Schedulable = true, Level = 10, ChecklistBlocksClose = true,
            },
            new CardTypeDefinition
            {
                Id = StrictContainerTypeId, ProjectId = ProjectId, Name = "Release", Kind = CardTypeKind.Container,
                CanContainChildren = true, RollUpCompletion = true, Level = 20, ChecklistBlocksClose = true,
            });
        _db.SaveChanges();
        _cards = CardServiceHarness.Build(_db);
        _checklist = new ChecklistService(new ChecklistRepository(_db), TestMapper.Instance, NullLogger<ChecklistService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private Task<CardDto> AddCardAsync(long typeId) =>
        _cards.AddAsync(new CreateCardDto { ProjectId = ProjectId, Title = "Ship it", Type = (int)typeId }, "tester");

    private async Task<ChecklistItemDto> AddItemAsync(long cardId, bool done = false)
    {
        var item = await _checklist.AddAsync(cardId, new CreateChecklistItemDto { Title = "Step" });
        return done ? (await _checklist.UpdateAsync(cardId, item.Id, new UpdateChecklistItemDto { IsDone = true }))! : item;
    }

    [Fact]
    public async Task A_card_with_open_items_cannot_be_closed_and_is_told_how_many()
    {
        var card = await AddCardAsync(StrictTypeId);
        await AddItemAsync(card.Id, done: true);
        await AddItemAsync(card.Id);
        await AddItemAsync(card.Id);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => _cards.SetStateAsync(card.Id, WorkflowState.ClosedName));

        Assert.Equal("cards.checklistIncomplete", refused.Error.Code);
        Assert.Equal(2, refused.Error.Args["open"]);
        Assert.Equal(3, refused.Error.Args["total"]);

        // A refused request's changes are never saved; the request's context goes with it.
        _db.ChangeTracker.Clear();
        Assert.Equal(WorkflowState.NewName, (await _cards.GetDtoAsync(card.Id))!.State);
    }

    [Fact]
    public async Task The_editor_save_is_held_to_the_same_rule()
    {
        var card = await AddCardAsync(StrictTypeId);
        await AddItemAsync(card.Id);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => _cards.UpdateAsync(card.Id, new UpdateCardDto
        {
            Title = card.Title, Type = card.Type, State = WorkflowState.ClosedName, Version = card.Version,
        }));

        Assert.Equal("cards.checklistIncomplete", refused.Error.Code);
    }

    [Fact]
    public async Task A_card_whose_items_are_all_done_closes()
    {
        var card = await AddCardAsync(StrictTypeId);
        await AddItemAsync(card.Id, done: true);

        var closed = await _cards.SetStateAsync(card.Id, WorkflowState.ClosedName);

        Assert.Equal(WorkflowState.ClosedName, closed!.State);
    }

    [Fact]
    public async Task A_type_without_the_rule_closes_with_items_open()
    {
        var card = await AddCardAsync((long)CardType.Task);
        await AddItemAsync(card.Id);

        var closed = await _cards.SetStateAsync(card.Id, WorkflowState.ClosedName);

        Assert.Equal(WorkflowState.ClosedName, closed!.State);
    }

    [Fact]
    public async Task Reopening_is_never_stopped_and_a_new_open_item_does_not_reopen()
    {
        var card = await AddCardAsync(StrictTypeId);
        await AddItemAsync(card.Id, done: true);
        await _cards.SetStateAsync(card.Id, WorkflowState.ClosedName);

        await AddItemAsync(card.Id);
        Assert.Equal(WorkflowState.ClosedName, (await _cards.GetDtoAsync(card.Id))!.State);

        var reopened = await _cards.SetStateAsync(card.Id, WorkflowState.NewName);
        Assert.Equal(WorkflowState.NewName, reopened!.State);
    }

    /// <summary>
    /// A container's own checklist keeps it open when its last child closes. The child did
    /// nothing wrong, so the child's close goes through.
    /// </summary>
    [Fact]
    public async Task A_container_held_open_by_its_checklist_does_not_refuse_its_childs_close()
    {
        var container = new Card
        {
            ProjectId = ProjectId, Number = 1, Title = "Release 1", CardTypeId = StrictContainerTypeId,
            CreatedByName = "tester",
        };
        _db.Cards.Add(container);
        _db.SaveChanges();
        var child = new Card
        {
            ProjectId = ProjectId, Number = 2, Title = "Last step", CardTypeId = (long)CardType.Task,
            EpicId = container.Id, CreatedByName = "tester",
        };
        _db.Cards.Add(child);
        _db.SaveChanges();
        await AddItemAsync(container.Id);

        var closed = await _cards.SetStateAsync(child.Id, WorkflowState.ClosedName);

        Assert.Equal(WorkflowState.ClosedName, closed!.State);
        Assert.Equal(WorkflowState.NewName, (await _cards.GetDtoAsync(container.Id))!.State);
    }
}
