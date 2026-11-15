using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.EntityFrameworkCore;

namespace AgilePlanner.Tests;

/// <summary>
/// Every way of writing a card ends in the same step, and what follows from a change is decided by
/// what changed, not by which method made it.
/// </summary>
/// <remarks>
/// The card service has fourteen write methods. Each used to pick its own side effects, so a
/// board drag told no plugin, an editor save that moved a card between epics rolled up only one
/// of them, and nothing would have noticed a fifteenth method that picked none.
///
/// <see cref="Writes"/> lists every one with a call that exercises it. A method added to the
/// service and not to the list fails the first test, and a method in the list that does not tell
/// plugins fails the second, which is what going around the step looks like from outside.
/// </remarks>
public class CardChangesTests : IDisposable
{
    private const long ProjectId = 1;
    private const long BoardId = 10;
    private const long ColumnId = 20;
    private const long LaneId = 30;
    private const long SprintId = 40;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());
    private readonly Recorder _plugin = new();
    private readonly ICardService _service;

    public CardChangesTests()
    {
        CardPlacementWorld.Seed(_db, ProjectId, BoardId, ColumnId, LaneId, SprintId);
        _service = CardServiceHarness.Build(_db, hooks: [_plugin]);
    }

    public void Dispose() => _db.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // ---- Every write goes through the step ----

    /// <summary>
    /// Each write method, with a call that exercises it on a card from <see cref="World"/>. Returns
    /// the id of the card written, or null when the write creates it.
    /// </summary>
    private static readonly Dictionary<string, Func<ICardService, World, Task<long?>>> Writes = new()
    {
        [nameof(ICardService.AddAsync)] = async (s, w) =>
        {
            await s.AddAsync(new CreateCardDto { ProjectId = ProjectId, Title = "New", Type = (int)CardType.Task }, "admin");
            return null;
        },
        [nameof(ICardService.UpdateAsync)] = async (s, w) =>
        {
            await s.UpdateAsync(w.Task, new UpdateCardDto { Title = "Renamed", Type = (int)CardType.Task });
            return w.Task;
        },
        [nameof(ICardService.MoveAsync)] = async (s, w) =>
        {
            await s.MoveAsync(w.Task, new MoveCardDto { ColumnId = ColumnId, TargetIndex = 0 });
            return w.Task;
        },
        [nameof(ICardService.ReorderAsync)] = async (s, w) =>
        {
            await s.ReorderAsync(w.Task, new ReorderCardDto { AfterCardId = w.Other });
            return w.Task;
        },
        [nameof(ICardService.SetStateAsync)] = async (s, w) =>
        {
            await s.SetStateAsync(w.Task, WorkflowState.ClosedName);
            return w.Task;
        },
        [nameof(ICardService.SetFlagsAsync)] = async (s, w) =>
        {
            await s.SetFlagsAsync(w.Task, new FlagCardDto { IsFlagged = true });
            return w.Task;
        },
        [nameof(ICardService.ScheduleAsync)] = async (s, w) =>
        {
            await s.ScheduleAsync(w.Task, new ScheduleCardDto { StartDate = DateTime.UtcNow });
            return w.Task;
        },
        [nameof(ICardService.AssignToUserAsync)] = async (s, w) =>
        {
            await s.AssignToUserAsync(w.Task, null);
            return w.Task;
        },
        [nameof(ICardService.AssignToSprintAsync)] = async (s, w) =>
        {
            await s.AssignToSprintAsync(w.Task, SprintId);
            return w.Task;
        },
        [nameof(ICardService.AssignToEpicAsync)] = async (s, w) =>
        {
            await s.AssignToEpicAsync(w.Task, w.Epic);
            return w.Task;
        },
        [nameof(ICardService.AssignToParentAsync)] = async (s, w) =>
        {
            await s.AssignToParentAsync(w.Task, null);
            return w.Task;
        },
        [nameof(ICardService.AssignToProgramEpicAsync)] = async (s, w) =>
        {
            await s.AssignToProgramEpicAsync(w.Epic, null);
            return w.Epic;
        },
        [nameof(ICardService.RestoreAsync)] = async (s, w) =>
        {
            await s.RestoreAsync(w.Archived);
            return w.Archived;
        },
        [nameof(ICardService.DeleteAsync)] = async (s, w) =>
        {
            await s.DeleteAsync(w.Task);
            return w.Task;
        },
    };

    [Fact]
    public void Every_write_on_the_card_service_is_listed_here()
    {
        string[] reads = ["Get", "Search", "Query"];
        var writes = typeof(ICardService).GetMethods()
            .Select(method => method.Name)
            .Where(name => !reads.Any(name.StartsWith))
            .Distinct()
            .Order();

        Assert.Equal(writes, Writes.Keys.Order());
    }

    public static TheoryData<string> WriteNames() => [.. Writes.Keys];

    [Theory]
    [MemberData(nameof(WriteNames))]
    public async Task Every_write_tells_plugins_what_happened_to_the_card(string write)
    {
        var world = await SeedWorldAsync();

        var written = await Writes[write](_service, world);

        var expected = write switch
        {
            nameof(ICardService.AddAsync) => CardLifecycleEvent.Created,
            nameof(ICardService.DeleteAsync) => CardLifecycleEvent.Deleted,
            _ => CardLifecycleEvent.Updated,
        };
        var told = Assert.Single(_plugin.Seen, seen => written is null || seen.CardId == written);
        Assert.Equal(expected, told.Event);
    }

    // ---- What follows is decided by what changed ----

    [Fact]
    public async Task Closing_the_last_open_child_closes_its_epic_and_plugins_hear_of_both()
    {
        var epic = await AddAsync(Card("Epic", CardType.Epic));
        await AddAsync(Card("Done", state: WorkflowState.ClosedName, epicId: epic));
        var last = await AddAsync(Card("Last", epicId: epic));

        await _service.SetStateAsync(last, WorkflowState.ClosedName);

        var saved = await ReadAsync(epic);
        Assert.Equal(WorkflowState.ClosedName, saved.State);
        Assert.NotNull(saved.CompletedAt);
        Assert.Equal(
            [(CardLifecycleEvent.Updated, last, WorkflowState.ClosedName), (CardLifecycleEvent.Updated, epic, WorkflowState.ClosedName)],
            _plugin.Seen);
    }

    /// <summary>
    /// Both epics have a different set of children afterwards, so both are looked at again. The
    /// editor's save used to look only at the one the card arrived in.
    /// </summary>
    [Fact]
    public async Task The_editor_moving_a_card_between_epics_rolls_up_the_one_it_left_and_the_one_it_joined()
    {
        var left = await AddAsync(Card("Left", CardType.Epic));
        var joined = await AddAsync(Card("Joined", CardType.Epic, state: WorkflowState.ClosedName));
        await AddAsync(Card("Stays", state: WorkflowState.ClosedName, epicId: left));
        await AddAsync(Card("Already there", state: WorkflowState.ClosedName, epicId: joined));
        var moving = await AddAsync(Card("Moving", epicId: left));

        await _service.UpdateAsync(moving, new UpdateCardDto
        {
            Title = "Moving", Type = (int)CardType.Task, State = WorkflowState.NewName, EpicId = joined,
        });

        Assert.Equal(WorkflowState.ClosedName, (await ReadAsync(left)).State);
        Assert.NotEqual(WorkflowState.ClosedName, (await ReadAsync(joined)).State);
    }

    /// <summary>
    /// Nothing about the card's state or its epic changed, so nothing about the epic is
    /// reconsidered, including an epic somebody closed by hand over an open child.
    /// </summary>
    [Fact]
    public async Task A_change_to_neither_state_nor_container_sets_nothing_else_in_motion()
    {
        var epic = await AddAsync(Card("Closed by hand", CardType.Epic, state: WorkflowState.ClosedName));
        var child = await AddAsync(Card("Open", epicId: epic));

        await _service.UpdateAsync(child, new UpdateCardDto
        {
            Title = "Renamed", Type = (int)CardType.Task, State = WorkflowState.NewName, EpicId = epic,
        });
        await _service.SetFlagsAsync(child, new FlagCardDto { IsFlagged = true });

        Assert.Equal(WorkflowState.ClosedName, (await ReadAsync(epic)).State);
        Assert.All(_plugin.Seen, seen => Assert.Equal(child, seen.CardId));
    }

    [Fact]
    public async Task Entering_and_leaving_an_active_sprint_is_recorded_whichever_write_did_it()
    {
        await ActivateSprintAsync();
        var card = await AddAsync(Card("Planned"));

        await _service.AssignToSprintAsync(card, SprintId);
        await _service.UpdateAsync(card, new UpdateCardDto { Title = "Planned", Type = (int)CardType.Task, SprintId = null });
        await _service.AssignToSprintAsync(card, SprintId);
        await _service.DeleteAsync(card);

        var events = await _db.SprintScopeEvents.OrderBy(e => e.Id).Select(e => e.Added).ToListAsync(Cancel);
        Assert.Equal([true, false, true, false], events);
    }

    /// <summary>
    /// Deleting it already said it left. Coming back, it goes to the backlog, and is compared
    /// against nothing.
    /// </summary>
    [Fact]
    public async Task A_restored_card_is_not_recorded_as_leaving_its_sprint_a_second_time()
    {
        await ActivateSprintAsync();
        var epic = await AddAsync(Card("Epic", CardType.Epic, state: WorkflowState.ClosedName));
        var card = await AddAsync(Card("Was planned", sprintId: SprintId, epicId: epic, deleted: true));

        await _service.RestoreAsync(card);

        Assert.Empty(await _db.SprintScopeEvents.ToListAsync(Cancel));
        // An open card arrived in an epic that had closed.
        Assert.NotEqual(WorkflowState.ClosedName, (await ReadAsync(epic)).State);
    }

    // ---- The plugin's side ----

    [Fact]
    public async Task What_a_hook_returns_is_stored_on_the_card_by_the_same_save()
    {
        var card = await AddAsync(Card("Triaged"));
        _plugin.Returns = new Dictionary<string, object?> { ["seen"] = "yes" };

        await _service.SetStateAsync(card, "In Progress");

        var state = (await ReadAsync(card)).PluginState!.RootElement;
        Assert.Equal("yes", state.GetProperty("recorder").GetProperty("seen").GetString());
    }

    [Fact]
    public async Task A_hook_that_fails_does_not_fail_the_write()
    {
        var card = await AddAsync(Card("Unlucky"));
        _plugin.Throws = true;

        var saved = await _service.SetStateAsync(card, WorkflowState.ClosedName);

        Assert.Equal(WorkflowState.ClosedName, saved!.State);
        Assert.NotNull((await ReadAsync(card)).CompletedAt);
    }

    // ---- The cards ----

    private sealed record World(long Task, long Other, long Epic, long Archived);

    private async Task<World> SeedWorldAsync() => new(
        Task: await AddAsync(Card("Task", columnId: ColumnId)),
        Other: await AddAsync(Card("Other")),
        Epic: await AddAsync(Card("Epic", CardType.Epic)),
        Archived: await AddAsync(Card("Archived", deleted: true)));

    private int _number;

    private Card Card(
        string title,
        CardType type = CardType.Task,
        string state = WorkflowState.NewName,
        long? epicId = null,
        long? sprintId = null,
        long? columnId = null,
        bool deleted = false) => new()
        {
            ProjectId = ProjectId,
            Number = ++_number,
            Title = title,
            CardTypeId = (long)type,
            State = state,
            CompletedAt = state == WorkflowState.ClosedName ? DateTime.UtcNow : null,
            EpicId = epicId,
            SprintId = sprintId,
            BoardId = columnId is null ? null : BoardId,
            ColumnId = columnId,
            SortOrder = _number * 1000,
            IsDeleted = deleted,
            CreatedByName = "admin",
        };

    private async Task<long> AddAsync(Card card)
    {
        _db.Cards.Add(card);
        await _db.SaveChangesAsync(Cancel);
        return card.Id;
    }

    private Task<Card> ReadAsync(long id) => _db.Cards.AsNoTracking().SingleAsync(c => c.Id == id, Cancel);

    private async Task ActivateSprintAsync()
    {
        (await _db.Sprints.SingleAsync(s => s.Id == SprintId, Cancel)).IsActive = true;
        await _db.SaveChangesAsync(Cancel);
    }

    /// <summary>
    /// A plugin's hook that writes down what it is told.
    /// </summary>
    private sealed class Recorder : ICardLifecycleHook
    {
        public string Key => "recorder";

        public List<(CardLifecycleEvent Event, long CardId, string State)> Seen { get; } = [];

        public IReadOnlyDictionary<string, object?>? Returns { get; set; }

        public bool Throws { get; set; }

        public Task<IReadOnlyDictionary<string, object?>?> OnCardEventAsync(
            CardLifecycleEvent lifecycleEvent, CardSnapshot card, CancellationToken ct)
        {
            Seen.Add((lifecycleEvent, card.Id, card.State));
            return Throws
                ? throw new InvalidOperationException("A plugin that fails.")
                : Task.FromResult(Returns);
        }
    }
}
