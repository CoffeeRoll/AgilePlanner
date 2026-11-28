using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// A card's checklist keeps its order, belongs to its card alone, and refuses a line that says
/// nothing. Each test is one of those promises.
/// </summary>
public class ChecklistServiceTests : IDisposable
{
    private const long CardId = 1;
    private const long OtherCardId = 2;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());
    private readonly ChecklistService _service;

    public ChecklistServiceTests()
    {
        _service = new ChecklistService(new ChecklistRepository(_db), TestMapper.Instance, NullLogger<ChecklistService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private Task<ChecklistItemDto> AddAsync(string title, long cardId = CardId) =>
        _service.AddAsync(cardId, new CreateChecklistItemDto { Title = title });

    [Fact]
    public async Task New_items_go_at_the_end_open_and_trimmed()
    {
        await AddAsync("Write the migration");
        var second = await AddAsync("  Test it  ");

        Assert.Equal("Test it", second.Title);
        Assert.False(second.IsDone);
        Assert.Null(second.CompletedAt);
        Assert.Equal(["Write the migration", "Test it"], (await _service.GetAsync(CardId)).Select(i => i.Title));
        Assert.Equal([0, 1], (await _service.GetAsync(CardId)).Select(i => i.Position));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_title_is_refused(string title)
    {
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => AddAsync(title));

        Assert.Equal("checklist.titleRequired", refused.Error.Code);
    }

    [Fact]
    public async Task A_title_past_the_limit_is_refused()
    {
        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => AddAsync(new string('x', CardChecklistItem.TitleMaxLength + 1)));

        Assert.Equal("checklist.titleTooLong", refused.Error.Code);
    }

    [Fact]
    public async Task Ticking_an_item_off_stamps_when_and_unticking_clears_it()
    {
        var item = await AddAsync("Review");

        var done = await _service.UpdateAsync(CardId, item.Id, new UpdateChecklistItemDto { IsDone = true });
        Assert.True(done!.IsDone);
        Assert.NotNull(done.CompletedAt);
        Assert.Equal("Review", done.Title);

        var open = await _service.UpdateAsync(CardId, item.Id, new UpdateChecklistItemDto { IsDone = false });
        Assert.False(open!.IsDone);
        Assert.Null(open.CompletedAt);
    }

    [Fact]
    public async Task Renaming_leaves_the_done_state_alone()
    {
        var item = await AddAsync("Reveiw");
        await _service.UpdateAsync(CardId, item.Id, new UpdateChecklistItemDto { IsDone = true });

        var renamed = await _service.UpdateAsync(CardId, item.Id, new UpdateChecklistItemDto { Title = "Review" });

        Assert.Equal("Review", renamed!.Title);
        Assert.True(renamed.IsDone);
    }

    [Fact]
    public async Task An_item_is_reached_only_through_its_own_card()
    {
        var elsewhere = await AddAsync("Not this card's", OtherCardId);

        Assert.Null(await _service.UpdateAsync(CardId, elsewhere.Id, new UpdateChecklistItemDto { IsDone = true }));
        Assert.False(await _service.DeleteAsync(CardId, elsewhere.Id));
        Assert.False(Assert.Single(await _service.GetAsync(OtherCardId)).IsDone);
    }

    [Fact]
    public async Task Deleting_an_item_closes_the_gap_it_leaves()
    {
        await AddAsync("One");
        var two = await AddAsync("Two");
        await AddAsync("Three");

        Assert.True(await _service.DeleteAsync(CardId, two.Id));

        var left = await _service.GetAsync(CardId);
        Assert.Equal(["One", "Three"], left.Select(i => i.Title));
        Assert.Equal([0, 1], left.Select(i => i.Position));
    }

    [Fact]
    public async Task Reordering_puts_the_items_in_the_order_given()
    {
        var one = await AddAsync("One");
        var two = await AddAsync("Two");
        var three = await AddAsync("Three");

        await _service.ReorderAsync(CardId, [three.Id, one.Id, two.Id]);

        Assert.Equal(["Three", "One", "Two"], (await _service.GetAsync(CardId)).Select(i => i.Title));
    }

    [Fact]
    public async Task An_order_that_leaves_out_repeats_or_borrows_an_item_is_refused()
    {
        var one = await AddAsync("One");
        var two = await AddAsync("Two");
        var elsewhere = await AddAsync("Other card", OtherCardId);

        foreach (IReadOnlyList<long> order in new[] { new[] { one.Id }, [one.Id, one.Id], [one.Id, elsewhere.Id] })
        {
            var refused = await Assert.ThrowsAsync<ApiErrorException>(() => _service.ReorderAsync(CardId, order));
            Assert.Equal("checklist.orderMismatch", refused.Error.Code);
        }
        Assert.Equal([one.Id, two.Id], (await _service.GetAsync(CardId)).Select(i => i.Id));
    }
}
