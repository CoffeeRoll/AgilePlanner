using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace AgilePlanner.Tests;

/// <summary>
/// An editor's save is refused when the card was written after the editor loaded it.
/// </summary>
/// <remarks>
/// The editor's save replaces every field with what the editor holds, column and lane included.
/// Left open while a colleague dragged the card across the board, it saved the card back where it
/// had been, and neither of them was told.
///
/// Against a real PostgreSQL, because the version is the database's own: the in-memory provider
/// has none to compare. Each step uses a context of its own, as each request does.
/// </remarks>
public class CardEditConflictPostgresTests
{
    private const long ProjectId = 1;
    private const long BoardId = 10;
    private const long Todo = 20;
    private const long Doing = 21;
    private const long SprintId = 40;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// A board with two columns and one card in the first, as an editor would load it.
    /// </summary>
    private static async Task<(PostgresTestDatabase Database, CardDto Opened)> OpenedAsync()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        var database = PostgresTestDatabase.Create("agp_conflict");
        await using var db = database.NewContext();
        await db.Database.MigrateAsync(Cancel);
        CardPlacementWorld.Seed(db, ProjectId, BoardId, Todo, laneId: 30, SprintId);
        db.Columns.Add(new BoardColumn { Id = Doing, BoardId = BoardId, Name = "Doing", Position = 1 });
        await db.SaveChangesAsync(Cancel);

        var opened = await CardServiceHarness.Build(db).AddAsync(
            new CreateCardDto { ProjectId = ProjectId, Title = "As opened", Type = (int)CardType.Task, ColumnId = Todo },
            "admin");
        return (database, opened);
    }

    /// <summary>
    /// What the editor sends on save: everything it loaded, with one field changed.
    /// </summary>
    private static UpdateCardDto EditorSave(CardDto opened, string title, uint? version) => new()
    {
        Title = title,
        Type = opened.Type,
        State = opened.State,
        BoardId = opened.BoardId,
        ColumnId = opened.ColumnId,
        SwimlaneId = opened.SwimlaneId,
        SortOrder = opened.SortOrder,
        Version = version,
    };

    [Fact]
    public async Task A_save_from_an_editor_that_holds_the_current_card_goes_through()
    {
        var (database, opened) = await OpenedAsync();
        await using var _ = database;

        await using var request = database.NewRetryingContext();
        var saved = await CardServiceHarness.Build(request).UpdateAsync(
            opened.Id, EditorSave(opened, "Renamed", opened.Version));

        Assert.Equal("Renamed", saved!.Title);
        // The editor now holds an older copy than the one it just wrote.
        Assert.NotEqual(opened.Version, saved.Version);
    }

    [Fact]
    public async Task A_save_from_an_editor_left_open_over_a_colleague_s_drag_is_refused_and_undoes_nothing()
    {
        var (database, opened) = await OpenedAsync();
        await using var _ = database;
        await using (var colleague = database.NewRetryingContext())
        {
            await CardServiceHarness.Build(colleague).MoveAsync(opened.Id, new MoveCardDto { ColumnId = Doing });
        }

        await using (var editor = database.NewRetryingContext())
        {
            var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
                CardServiceHarness.Build(editor).UpdateAsync(opened.Id, EditorSave(opened, "Renamed", opened.Version)));
            Assert.Equal((CardErrors.ChangedSinceLoaded().Code, StatusCodes.Status409Conflict), (refused.Error.Code, refused.Status));
        }

        await using var check = database.NewContext();
        var card = await check.Cards.SingleAsync(Cancel);
        Assert.Equal(("As opened", Doing), (card.Title, card.ColumnId));
    }

    /// <summary>
    /// A caller that does not say which copy it holds is not checked. That is every caller there
    /// was before the version existed, a plugin among them, and it behaves as it did.
    /// </summary>
    [Fact]
    public async Task A_save_that_names_no_version_goes_through_as_it_always_did()
    {
        var (database, opened) = await OpenedAsync();
        await using var _ = database;
        await using (var colleague = database.NewRetryingContext())
        {
            await CardServiceHarness.Build(colleague).MoveAsync(opened.Id, new MoveCardDto { ColumnId = Doing });
        }

        await using var request = database.NewRetryingContext();
        var saved = await CardServiceHarness.Build(request).UpdateAsync(opened.Id, EditorSave(opened, "Renamed", version: null));

        Assert.Equal(("Renamed", Todo), (saved!.Title, saved.ColumnId));
    }

    /// <summary>
    /// Two editors opened the same card and press Save in the same moment. Comparing the version
    /// and holding the card are one statement, so the second waits for the first to finish rather
    /// than comparing against a version that is about to change, and is then refused.
    /// </summary>
    /// <remarks>
    /// The first editor's save is driven by hand, so the test can stop it while it holds the
    /// card. Two saves simply started together would most often run one after the other, and
    /// would pass whether or not anything was held. Whether the second is waiting is asked of
    /// PostgreSQL, not judged from how long it has taken: opening a connection can itself take
    /// seconds.
    /// </remarks>
    [Fact]
    public async Task A_second_save_of_the_same_copy_waits_for_the_first_and_is_then_refused()
    {
        var (database, opened) = await OpenedAsync();
        await using var _ = database;
        await using var first = database.NewContext();
        await using var transaction = await first.Database.BeginTransactionAsync(Cancel);
        var card = await first.Cards.SingleAsync(Cancel);
        Assert.True(await new CardRepository(first).ClaimVersionAsync(card, opened.Version));

        var second = Task.Run(async () =>
        {
            await using var request = database.NewRetryingContext();
            return await CardServiceHarness.Build(request).UpdateAsync(opened.Id, EditorSave(opened, "Second", opened.Version));
        }, Cancel);

        var blocked = false;
        for (var waited = 0; waited < 300 && !second.IsCompleted && !blocked; waited++)
        {
            await Task.Delay(100, Cancel);
            blocked = await AnySessionWaitsOnALockAsync(database);
        }
        Assert.False(second.IsCompleted, "The second save went ahead while the first held the card.");
        Assert.True(blocked, "The second save never reached the card the first was holding.");

        card.Title = "First";
        await first.SaveChangesAsync(Cancel);
        await transaction.CommitAsync(Cancel);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => second);
        Assert.Equal(StatusCodes.Status409Conflict, refused.Status);
        await using var check = database.NewContext();
        Assert.Equal("First", (await check.Cards.SingleAsync(Cancel)).Title);
    }

    /// <summary>
    /// Whether some session on the test's database is waiting for a lock another one holds.
    /// </summary>
    private static async Task<bool> AnySessionWaitsOnALockAsync(PostgresTestDatabase database)
    {
        await using var probe = database.NewContext();
        return await probe.Database
            .SqlQueryRaw<int>(
                "SELECT count(*)::int AS \"Value\" FROM pg_stat_activity "
                + "WHERE datname = current_database() AND wait_event_type = 'Lock'")
            .SingleAsync(Cancel) > 0;
    }

    /// <summary>
    /// Any write moves the version on, not only the editor's: that is what makes it impossible
    /// to forget on a new write path.
    /// </summary>
    [Fact]
    public async Task Every_write_to_a_card_changes_its_version()
    {
        var (database, opened) = await OpenedAsync();
        await using var _ = database;
        var versions = new List<uint> { opened.Version };

        foreach (var write in new Func<ApiService.Services.Interfaces.ICardService, Task<CardDto?>>[]
        {
            service => service.SetStateAsync(opened.Id, "In Progress"),
            service => service.SetFlagsAsync(opened.Id, new FlagCardDto { IsFlagged = true }),
            service => service.AssignToSprintAsync(opened.Id, SprintId),
            service => service.MoveAsync(opened.Id, new MoveCardDto { ColumnId = Doing }),
        })
        {
            await using var request = database.NewRetryingContext();
            versions.Add((await write(CardServiceHarness.Build(request)))!.Version);
        }

        Assert.Equal(versions.Count, versions.Distinct().Count());
    }
}
