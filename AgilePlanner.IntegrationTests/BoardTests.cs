using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The board: cards added and dragged between columns, the columns and swimlanes themselves, WIP
/// limits, and flagging a card.
/// </summary>
/// <remarks>
/// A board cell is named for its column (a group with the column's name, and its lane's when the
/// board has lanes), which is how a screen reader tells one from another and how these find it.
/// A column's own controls are named for it in the same way.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class BoardTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static ILocator Cell(IPage page, string column) =>
        page.GetByRole(AriaRole.Group, new() { Name = column, Exact = true });

    private static ILocator Button(IPage page, string name) =>
        page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    private static Task OpenAsync(IPage page, ProjectDto project) =>
        page.GotoAsync($"/projects/{project.Id}/board");

    [Fact]
    public async Task ACardAddedInAColumnIsShownThereAndStartsInItsState()
    {
        var project = await _seed.ProjectAsync();
        var title = $"Added on the board {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACardAddedInAColumnIsShownThereAndStartsInItsState), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/board");
            var backlog = Cell(page, "Backlog");
            await backlog.GetByRole(AriaRole.Button, new() { Name = "Add a card" }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Add an item" });
            await dialog.GetByLabel("Title").FillAsync(title);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(backlog.GetByText(title)).ToBeVisibleAsync();
        });
    }

    [Fact]
    public async Task ACardDraggedToAnotherColumnTakesItsState()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Dragged {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACardDraggedToAnotherColumnTakesItsState), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/board");
            var inBacklog = Cell(page, "Backlog").GetByText(card.Title);
            await Expect(inBacklog).ToBeVisibleAsync();

            await inBacklog.DragToAsync(Cell(page, "In Progress"));

            await Expect(Cell(page, "In Progress").GetByText(card.Title)).ToBeVisibleAsync();
            await Expect(Cell(page, "Backlog").GetByText(card.Title)).ToHaveCountAsync(0);
        });

        Assert.Equal("In Progress", (await _seed.GetCardAsync(card.Id)).State);
    }

    [Fact]
    public async Task AColumnAddedToTheBoardIsThereAfterAReload()
    {
        var project = await _seed.ProjectAsync();
        var column = $"Review {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AColumnAddedToTheBoardIsThereAfterAReload), async page =>
        {
            await OpenAsync(page, project);
            await Button(page, "Column").ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Add column" });
            await dialog.GetByLabel("Column name").FillAsync(column);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(Cell(page, column)).ToBeVisibleAsync();

            await page.ReloadAsync();
            await Expect(Cell(page, column)).ToBeVisibleAsync();
        });
    }

    [Fact]
    public async Task AColumnMovedLeftKeepsItsNewPlace()
    {
        var project = await _seed.ProjectAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AColumnMovedLeftKeepsItsNewPlace), async page =>
        {
            await OpenAsync(page, project);
            Assert.True(await LeftOfAsync(Cell(page, "To Do"), Cell(page, "In Progress")));

            // The move saves both columns' places, in two requests; the board is reloaded once
            // both are answered, to see that they were saved.
            var saved = 0;
            page.Response += (_, response) =>
            {
                if (response.Request.Method == "PUT" && response.Url.Contains("/api/v1/columns/"))
                {
                    System.Threading.Interlocked.Increment(ref saved);
                }
            };
            await Button(page, "Move In Progress left").ClickAsync();
            await WaitUntilAsync(() => Task.FromResult(System.Threading.Volatile.Read(ref saved) >= 2));
            await page.ReloadAsync();
            await Expect(Cell(page, "In Progress")).ToBeVisibleAsync();

            Assert.True(await LeftOfAsync(Cell(page, "In Progress"), Cell(page, "To Do")));
        });
    }

    /// <summary>
    /// A Kanban project enforces its WIP limits: a column at its limit refuses another card, and
    /// says why.
    /// </summary>
    [Fact]
    public async Task AColumnAtItsWipLimitRefusesAnotherCard()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Kanban);
        var first = await _seed.CardAsync(project, $"First {Seed.Unique()}");
        var second = await _seed.CardAsync(project, $"Second {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AColumnAtItsWipLimitRefusesAnotherCard), async page =>
        {
            await OpenAsync(page, project);
            await Button(page, "Set the WIP limit of In Progress").ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "WIP limit - In Progress" });
            await Expect(dialog).ToContainTextAsync("moves into a full column are blocked");
            await dialog.GetByLabel("Maximum items in this column").FillAsync("1");
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();

            await Cell(page, "Backlog").GetByText(first.Title).DragToAsync(Cell(page, "In Progress"));
            await Expect(Cell(page, "In Progress").GetByText(first.Title)).ToBeVisibleAsync();

            await Cell(page, "Backlog").GetByText(second.Title).DragToAsync(Cell(page, "In Progress"));
            await Expect(page.GetByRole(AriaRole.Alert))
                .ToContainTextAsync("\u201cIn Progress\u201d is at its WIP limit (1). Finish something first.");
            await Expect(Cell(page, "Backlog").GetByText(second.Title)).ToBeVisibleAsync();
        });

        Assert.Equal("In Progress", (await _seed.GetCardAsync(first.Id)).State);
        Assert.Equal(second.State, (await _seed.GetCardAsync(second.Id)).State);
    }

    /// <summary>
    /// A swimlane splits every column; a card added in the new lane's cell is in that lane.
    /// </summary>
    [Fact]
    public async Task ASwimlaneSplitsTheBoardIntoLanes()
    {
        var project = await _seed.ProjectAsync();
        var lane = $"Lane {Seed.Unique()}";
        var title = $"In the lane {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASwimlaneSplitsTheBoardIntoLanes), async page =>
        {
            await OpenAsync(page, project);
            await Button(page, "Swimlane").ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Add swimlane" });
            await dialog.GetByLabel("Swimlane name").FillAsync(lane);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();

            var cell = Cell(page, $"To Do, {lane}");
            await Expect(Button(page, $"Collapse the {lane} swimlane")).ToBeVisibleAsync();
            await cell.GetByRole(AriaRole.Button, new() { Name = "Add a card" }).ClickAsync();
            var add = page.GetByRole(AriaRole.Dialog, new() { Name = "Add an item" });
            await add.GetByLabel("Title").FillAsync(title);
            await add.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
            await Expect(cell.GetByText(title)).ToBeVisibleAsync();

            // A lane collapses out of the way, and its cards with it.
            await Button(page, $"Collapse the {lane} swimlane").ClickAsync();
            await Expect(cell.GetByText(title)).ToBeHiddenAsync();
            await Expect(Button(page, $"Expand the {lane} swimlane")).ToBeVisibleAsync();
        });
    }

    /// <summary>
    /// The board can be split by assignee instead: a lane for each person with work on it, and one
    /// for the unassigned.
    /// </summary>
    [Fact]
    public async Task TheBoardSplitByAssigneeGivesEachPersonALane()
    {
        var project = await _seed.ProjectAsync();
        var me = await _seed.MeAsync();
        var mine = await _seed.CardAsync(project, $"Mine {Seed.Unique()}", c => c.AssignedUserId = me.Id);
        var nobodys = await _seed.CardAsync(project, $"Nobody's {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheBoardSplitByAssigneeGivesEachPersonALane), async page =>
        {
            await OpenAsync(page, project);
            await page.GetByRole(AriaRole.Group, new() { Name = "Swimlane mode" })
                .GetByRole(AriaRole.Button, new() { Name = "By assignee", Exact = true }).ClickAsync();

            await Expect(Cell(page, "Backlog, Unassigned").GetByText(nobodys.Title)).ToBeVisibleAsync();
            await Expect(Cell(page, "Backlog, Unassigned").GetByText(mine.Title)).ToHaveCountAsync(0);
            await Expect(page.GetByRole(AriaRole.Group, new() { NameRegex = new System.Text.RegularExpressions.Regex("^Backlog, (?!Unassigned)") })
                .GetByText(mine.Title)).ToBeVisibleAsync();
        });
    }

    /// <summary>
    /// A card's menu, on a right click, flags it or marks it blocked with a reason, and the card
    /// shows both.
    /// </summary>
    [Fact]
    public async Task ACardIsFlaggedAndMarkedBlockedFromItsMenu()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Stuck {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACardIsFlaggedAndMarkedBlockedFromItsMenu), async page =>
        {
            await OpenAsync(page, project);
            var tile = Cell(page, "Backlog").GetByText(card.Title);

            await tile.ClickAsync(new() { Button = MouseButton.Right });
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Add flag" }).ClickAsync();
            await Expect(Cell(page, "Backlog").GetByRole(AriaRole.Img, new() { Name = "Flagged" })).ToBeVisibleAsync();

            await tile.ClickAsync(new() { Button = MouseButton.Right });
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Mark as blocked\u2026" }).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = $"Mark \"{card.Title}\" as blocked" });
            await dialog.GetByLabel("Reason (optional)").FillAsync("Waiting on the vendor");
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Mark blocked", Exact = true }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(Cell(page, "Backlog").GetByRole(AriaRole.Img, new() { Name = "Blocked: Waiting on the vendor" }))
                .ToBeVisibleAsync();
        });

        var saved = await _seed.GetCardAsync(card.Id);
        Assert.True(saved.IsFlagged);
        Assert.Equal((true, "Waiting on the vendor"), (saved.IsBlocked, saved.BlockedReason));
    }

    private static async Task WaitUntilAsync(System.Func<Task<bool>> condition)
    {
        var deadline = System.DateTime.UtcNow.AddSeconds(20);
        while (!await condition())
        {
            Assert.True(System.DateTime.UtcNow < deadline, "Waited 20 seconds for the board's change to be saved.");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Whether one element sits to the left of another on the page.
    /// </summary>
    private static async Task<bool> LeftOfAsync(ILocator left, ILocator right)
    {
        var a = await left.BoundingBoxAsync();
        var b = await right.BoundingBoxAsync();
        return a is not null && b is not null && a.X < b.X;
    }
}
