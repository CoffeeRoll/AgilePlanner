using System;
using System.Net.Http;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The dependency graph: the links among a scope's cards, checked against the plan, and edited in
/// place (Specs/DependencyGraph.md).
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class DependencyTests(AuthenticatedApi api)
{
    private const long Blocks = 1;

    private readonly Seed _seed = new(api.Admin);

    private Task<CardLinkDto> LinkAsync(CardDto from, CardDto to, long type = Blocks) =>
        _seed.SendAsync<CardLinkDto>(HttpMethod.Post, "/api/v1/cardlinks",
            new CreateCardLinkDto { SourceCardId = from.Id, TargetCardId = to.Id, LinkTypeId = type });

    private Task<CardLinkDto[]> LinksOfAsync(CardDto card) =>
        _seed.SendAsync<CardLinkDto[]>(HttpMethod.Get, $"/api/v1/cardlinks?cardId={card.Id}");

    private static ILocator Node(IPage page, long cardId) =>
        page.Locator($".react-flow__node[data-id='{cardId}']");

    /// <summary>
    /// A project with a running sprint and the one planned after it, two cards in the first and
    /// one in the second.
    /// </summary>
    private async Task<(ProjectDto Project, SprintDto Now, SprintDto Next, CardDto A, CardDto B, CardDto Later)> PlannedAsync()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var now = await _seed.ActiveSprintAsync(project, $"Now {Seed.Unique()}");
        var today = DateTime.UtcNow.Date;
        var next = await _seed.SprintAsync(project, $"Next {Seed.Unique()}", today.AddDays(14), today.AddDays(28));
        var a = await _seed.CardAsync(project, $"Cart totals {Seed.Unique()}", c => c.SprintId = now.Id);
        var b = await _seed.CardAsync(project, $"Checkout page {Seed.Unique()}", c => c.SprintId = now.Id);
        var later = await _seed.CardAsync(project, $"Fraud check {Seed.Unique()}", c => c.SprintId = next.Id);
        return (project, now, next, a, b, later);
    }

    /// <summary>
    /// Work that waits on a card planned in the next sprint is out of order, and two linked cards
    /// in one sprint are a pair the team has to sequence.
    /// </summary>
    [Fact]
    public async Task ASprintShowsWhatWaitsOnWorkPlannedAfterIt()
    {
        var (project, now, _, a, b, later) = await PlannedAsync();
        await LinkAsync(a, b);
        await LinkAsync(later, b);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASprintShowsWhatWaitsOnWorkPlannedAfterIt), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/dependencies?sprint={now.Id}");
            var main = page.GetByRole(AriaRole.Main);

            await Expect(Node(page, a.Id)).ToBeVisibleAsync();
            await Expect(Node(page, later.Id)).ToContainTextAsync("outside");
            await Expect(main.GetByTestId("dependency-summary")).ToContainTextAsync("1 out of order");
            await Expect(main.GetByTestId("dependency-summary")).ToContainTextAsync("1 pair in the same sprint");

            var problem = main.Locator("[data-problem-kind='outOfOrder']");
            await Expect(problem).ToContainTextAsync($"{b.ProjectKey}-{b.Number} waits on {later.ProjectKey}-{later.Number}");
            await Expect(main.Locator("[data-problem-kind='sameSprint']")).ToBeVisibleAsync();
        });
    }

    /// <summary>
    /// A card from the side list is linked without dragging, through "Link to...", and the link
    /// is the one the relation names.
    /// </summary>
    [Fact]
    public async Task ACardInTheListIsLinkedToACardOnTheGraph()
    {
        var (project, now, _, a, b, _) = await PlannedAsync();
        await LinkAsync(a, b);
        var loose = await _seed.CardAsync(project, $"Promo codes {Seed.Unique()}", c => c.SprintId = now.Id);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACardInTheListIsLinkedToACardOnTheGraph), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/dependencies?sprint={now.Id}");
            var main = page.GetByRole(AriaRole.Main);
            var looseRef = $"{loose.ProjectKey}-{loose.Number}";

            await main.GetByRole(AriaRole.Button, new() { Name = $"Link {looseRef} to\u2026" }).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog);
            await dialog.GetByRole(AriaRole.Combobox, new() { Name = "Card" }).FillAsync(a.Title);
            await page.GetByRole(AriaRole.Option, new() { Name = a.Title, Exact = false }).First.ClickAsync();
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Link", Exact = true }).ClickAsync();

            await Expect(page.GetByText($"Linked: {looseRef} blocks {a.ProjectKey}-{a.Number}.")).ToBeVisibleAsync();
            await Expect(Node(page, loose.Id)).ToBeVisibleAsync();
        });

        var link = Assert.Single(await LinksOfAsync(loose));
        Assert.Equal((loose.Id, a.Id, Blocks), (link.SourceCardId, link.TargetCardId, link.LinkTypeId));
    }

    /// <summary>
    /// Dragging from one card's dot to another card links them, the way it was drawn.
    /// </summary>
    [Fact]
    public async Task ALinkIsDrawnFromOneCardToAnother()
    {
        var (project, now, _, a, b, later) = await PlannedAsync();
        await LinkAsync(a, b);
        await LinkAsync(later, a, type: 3);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ALinkIsDrawnFromOneCardToAnother), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/dependencies?sprint={now.Id}");
            await Expect(Node(page, later.Id)).ToBeVisibleAsync();

            var from = await Node(page, b.Id).Locator(".react-flow__handle-right").BoundingBoxAsync();
            var to = await Node(page, later.Id).BoundingBoxAsync();
            await page.Mouse.MoveAsync(from!.X + from.Width / 2, from.Y + from.Height / 2);
            await page.Mouse.DownAsync();
            await page.Mouse.MoveAsync(to!.X + to.Width / 2, to.Y + to.Height / 2, new() { Steps = 12 });
            await page.Mouse.UpAsync();

            await Expect(page.GetByText($"Linked: {b.ProjectKey}-{b.Number} blocks {later.ProjectKey}-{later.Number}.")).ToBeVisibleAsync();
        });

        Assert.Contains(await LinksOfAsync(b), l => l.SourceCardId == b.Id && l.TargetCardId == later.Id && l.LinkTypeId == Blocks);
    }

    /// <summary>
    /// The table reverses a link in place, and removing one can be undone.
    /// </summary>
    [Fact]
    public async Task TheTableReversesALinkAndUndoesARemoval()
    {
        var (project, now, _, a, b, _) = await PlannedAsync();
        var link = await LinkAsync(a, b);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheTableReversesALinkAndUndoesARemoval), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/dependencies?sprint={now.Id}");
            var main = page.GetByRole(AriaRole.Main);
            await main.GetByRole(AriaRole.Button, new() { Name = "Table", Exact = true }).ClickAsync();

            var row = main.Locator($"tr[data-link-id='{link.Id}']");
            await row.GetByRole(AriaRole.Combobox, new() { Name = "Type" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Is blocked by", Exact = true }).ClickAsync();
            await Expect(row).ToContainTextAsync($"{b.ProjectKey}-{b.Number}");
            await Expect(row.Locator("td").Nth(1)).ToContainTextAsync($"{b.ProjectKey}-{b.Number}");

            await row.GetByRole(AriaRole.Button, new() { Name = "Remove the link", Exact = false }).ClickAsync();
            await Expect(page.GetByText("Link removed.")).ToBeVisibleAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Undo", Exact = true }).ClickAsync();
            await Expect(main.Locator("tr[data-link-id]")).ToHaveCountAsync(1);
        });

        var restored = Assert.Single(await LinksOfAsync(a));
        Assert.Equal((b.Id, a.Id), (restored.SourceCardId, restored.TargetCardId));
    }

    /// <summary>
    /// In Sprint lanes, dragging a card into another sprint's lane plans it there, which settles
    /// the problem it was part of.
    /// </summary>
    [Fact]
    public async Task ACardDraggedIntoAnotherLaneIsPlannedThere()
    {
        var (project, now, _, _, b, later) = await PlannedAsync();
        await LinkAsync(later, b);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACardDraggedIntoAnotherLaneIsPlannedThere), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/dependencies?sprint={now.Id}");
            var main = page.GetByRole(AriaRole.Main);
            await main.GetByRole(AriaRole.Button, new() { Name = "Sprint lanes", Exact = true }).ClickAsync();
            await Expect(main.GetByTestId("dependency-summary")).ToContainTextAsync("1 out of order");

            var card = await Node(page, later.Id).BoundingBoxAsync();
            var lane = await page.Locator($".react-flow__node[data-id='lane:sprint:{now.Id}']").BoundingBoxAsync();
            await page.Mouse.MoveAsync(card!.X + 40, card.Y + 50);
            await page.Mouse.DownAsync();
            await page.Mouse.MoveAsync(lane!.X + 60, lane.Y + lane.Height - 60, new() { Steps = 15 });
            await page.Mouse.UpAsync();

            await Expect(page.GetByText($"{later.ProjectKey}-{later.Number} moved to", new() { Exact = false })).ToBeVisibleAsync();
            await Expect(main.GetByTestId("dependency-summary")).ToContainTextAsync("1 pair in the same sprint");
        });

        Assert.Equal(now.Id, (await _seed.GetCardAsync(later.Id)).SprintId);
    }

    /// <summary>
    /// Sprint lanes puts the backlog after the sprints until the user moves it before them, and
    /// remembers that choice.
    /// </summary>
    [Fact]
    public async Task TheBacklogIsAfterTheSprintsUnlessMovedFirst()
    {
        var (project, now, _, _, b, _) = await PlannedAsync();
        var loose = await _seed.CardAsync(project, $"Mail templates {Seed.Unique()}");
        await LinkAsync(loose, b);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheBacklogIsAfterTheSprintsUnlessMovedFirst), async page =>
        {
            const string backlogAfter =
                "id => { const backlog = document.querySelector(\".react-flow__node[data-id='lane:backlog']\");"
                + " const lane = document.querySelector(\".react-flow__node[data-id='lane:sprint:\" + id + \"']\");"
                + " return !!backlog && !!lane && backlog.getBoundingClientRect().left >= lane.getBoundingClientRect().right; }";
            const string backlogBefore =
                "id => { const backlog = document.querySelector(\".react-flow__node[data-id='lane:backlog']\");"
                + " const lane = document.querySelector(\".react-flow__node[data-id='lane:sprint:\" + id + \"']\");"
                + " return !!backlog && !!lane && backlog.getBoundingClientRect().right <= lane.getBoundingClientRect().left; }";

            await page.GotoAsync($"/projects/{project.Id}/dependencies?sprint={now.Id}");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Button, new() { Name = "Sprint lanes", Exact = true })).ToHaveAttributeAsync("aria-pressed", "true");
            await Expect(main.GetByRole(AriaRole.Combobox, new() { Name = "Backlog" })).ToHaveTextAsync("On the right");
            await page.WaitForFunctionAsync(backlogAfter, now.Id);

            await main.GetByRole(AriaRole.Combobox, new() { Name = "Backlog" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "On the left", Exact = true }).ClickAsync();
            await page.ReloadAsync();
            await Expect(main.GetByRole(AriaRole.Combobox, new() { Name = "Backlog" })).ToHaveTextAsync("On the left");
            await page.WaitForFunctionAsync(backlogBefore, now.Id);
        });
    }

    /// <summary>
    /// Sprint lanes can put the backlog in a row below the sprints instead of a column. The choice
    /// is remembered, and a card dragged into that row goes back to the backlog.
    /// </summary>
    [Fact]
    public async Task TheBacklogCanSitBelowTheSprints()
    {
        var (project, now, _, _, b, _) = await PlannedAsync();
        var loose = await _seed.CardAsync(project, $"Mail templates {Seed.Unique()}");
        await LinkAsync(loose, b);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheBacklogCanSitBelowTheSprints), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/dependencies?sprint={now.Id}");
            var main = page.GetByRole(AriaRole.Main);
            await main.GetByRole(AriaRole.Button, new() { Name = "Sprint lanes", Exact = true }).ClickAsync();
            await Expect(main.GetByTestId("dependency-summary")).ToContainTextAsync("1 not planned");
            await main.GetByRole(AriaRole.Combobox, new() { Name = "Backlog" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Below the sprints", Exact = true }).ClickAsync();

            await page.ReloadAsync();
            await Expect(main.GetByRole(AriaRole.Combobox, new() { Name = "Backlog" })).ToHaveTextAsync("Below the sprints");
            await page.WaitForFunctionAsync(
                "id => { const row = document.querySelector(\".react-flow__node[data-id='lane:backlog']\");"
                + " const lane = document.querySelector(\".react-flow__node[data-id='lane:sprint:\" + id + \"']\");"
                + " return !!row && !!lane && row.getBoundingClientRect().top >= lane.getBoundingClientRect().bottom; }",
                now.Id);

            var card = await Node(page, b.Id).BoundingBoxAsync();
            var row = await page.Locator(".react-flow__node[data-id='lane:backlog']").BoundingBoxAsync();
            await page.Mouse.MoveAsync(card!.X + 40, card.Y + 50);
            await page.Mouse.DownAsync();
            await page.Mouse.MoveAsync(row!.X + row.Width - 80, row.Y + row.Height / 2, new() { Steps = 15 });
            await page.Mouse.UpAsync();

            await Expect(page.GetByText($"{b.ProjectKey}-{b.Number} moved to Backlog", new() { Exact = false })).ToBeVisibleAsync();
            await Expect(main.GetByTestId("dependency-summary")).Not.ToContainTextAsync("not planned");
        });

        Assert.Null((await _seed.GetCardAsync(b.Id)).SprintId);
    }

    /// <summary>
    /// "Everything" shows the backlog with every sprint, so a backlog card dragged into a sprint
    /// stays on the graph, and the problem it fixed is seen to go.
    /// </summary>
    [Fact]
    public async Task EverythingKeepsACardMovedFromTheBacklogIntoASprint()
    {
        var (project, now, _, _, b, _) = await PlannedAsync();
        var loose = await _seed.CardAsync(project, $"Mail templates {Seed.Unique()}");
        await LinkAsync(loose, b);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(EverythingKeepsACardMovedFromTheBacklogIntoASprint), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/dependencies");
            var main = page.GetByRole(AriaRole.Main);
            await main.GetByRole(AriaRole.Combobox, new() { Name = "Show" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Everything", Exact = false }).ClickAsync();
            await page.WaitForURLAsync(new System.Text.RegularExpressions.Regex(@"dependencies\?all$"));
            await Expect(main.GetByTestId("dependency-summary")).ToContainTextAsync("1 not planned");

            var card = await Node(page, loose.Id).BoundingBoxAsync();
            var lane = await page.Locator($".react-flow__node[data-id='lane:sprint:{now.Id}']").BoundingBoxAsync();
            await page.Mouse.MoveAsync(card!.X + 40, card.Y + 50);
            await page.Mouse.DownAsync();
            await page.Mouse.MoveAsync(lane!.X + 60, lane.Y + lane.Height - 60, new() { Steps = 15 });
            await page.Mouse.UpAsync();

            await Expect(page.GetByText($"{loose.ProjectKey}-{loose.Number} moved to", new() { Exact = false })).ToBeVisibleAsync();
            await Expect(main.GetByTestId("dependency-summary")).ToContainTextAsync("1 pair in the same sprint");
            await Expect(Node(page, loose.Id)).ToBeVisibleAsync();
        });

        Assert.Equal(now.Id, (await _seed.GetCardAsync(loose.Id)).SprintId);
    }

    /// <summary>
    /// A container opens in Sprint lanes with a lane for every open sprint, even an empty one, so
    /// its cards can be planned from there; and an admin can add a sprint without leaving.
    /// </summary>
    [Fact]
    public async Task AContainerShowsEverySprintAndCanAddOne()
    {
        var (project, _, next, _, b, _) = await PlannedAsync();
        var loose = await _seed.CardAsync(project, $"Mail templates {Seed.Unique()}");
        var epic = await _seed.EpicAsync(project, $"Checkout {Seed.Unique()}", b, loose);
        await LinkAsync(loose, b);
        var name = $"Hardening {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AContainerShowsEverySprintAndCanAddOne), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/dependencies?container={epic.Id}");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Button, new() { Name = "Sprint lanes", Exact = true })).ToHaveAttributeAsync("aria-pressed", "true");
            await Expect(main.GetByRole(AriaRole.Checkbox, new() { Name = "Every sprint" })).ToBeCheckedAsync();
            await Expect(main.GetByTestId("dependency-summary")).ToContainTextAsync("1 not planned");

            // The next sprint holds none of the epic's cards, and still has a lane to drop one in.
            var card = await Node(page, loose.Id).BoundingBoxAsync();
            var lane = await page.Locator($".react-flow__node[data-id='lane:sprint:{next.Id}']").BoundingBoxAsync();
            await page.Mouse.MoveAsync(card!.X + 40, card.Y + 50);
            await page.Mouse.DownAsync();
            await page.Mouse.MoveAsync(lane!.X + 60, lane.Y + lane.Height - 60, new() { Steps = 15 });
            await page.Mouse.UpAsync();
            await Expect(main.GetByTestId("dependency-summary")).ToContainTextAsync("1 out of order");

            await main.GetByRole(AriaRole.Button, new() { Name = "New sprint" }).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog);
            await dialog.GetByRole(AriaRole.Textbox, new() { Name = "Name" }).FillAsync(name);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();
            await Expect(page.GetByText($"{name} added.")).ToBeVisibleAsync();

            var sprints = await _seed.SendAsync<SprintDto[]>(HttpMethod.Get, $"/api/v1/sprints?projectId={project.Id}");
            var made = Assert.Single(sprints, s => s.Name == name);
            await Expect(page.Locator($".react-flow__node[data-id='lane:sprint:{made.Id}']")).ToContainTextAsync(name);
        });

        Assert.Equal(next.Id, (await _seed.GetCardAsync(loose.Id)).SprintId);
    }

    /// <summary>
    /// A project can turn the graph off in its settings. Its navigation entry and the planning
    /// page's shortcuts go, and the page itself says where to turn it back on.
    /// </summary>
    [Fact]
    public async Task AProjectCanTurnTheGraphOff()
    {
        var (project, now, _, _, b, later) = await PlannedAsync();
        await LinkAsync(later, b);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AProjectCanTurnTheGraphOff), async page =>
        {
            var main = page.GetByRole(AriaRole.Main);
            var navigation = page.GetByRole(AriaRole.Navigation);
            var badge = main.GetByRole(AriaRole.Link, new() { Name = "1 dependency problem in this sprint" });
            await page.GotoAsync($"/projects/{project.Id}");
            await Expect(badge.First).ToBeVisibleAsync();
            await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = "Dependencies", Exact = true })).ToBeVisibleAsync();

            await page.GotoAsync($"/projects/{project.Id}/settings");
            await main.GetByRole(AriaRole.Tab, new() { Name = "Features", Exact = true }).ClickAsync();
            await main.GetByRole(AriaRole.Switch, new() { Name = "Dependencies", Exact = true }).ClickAsync();
            await main.GetByRole(AriaRole.Button, new() { Name = "Save features", Exact = true }).ClickAsync();
            await Expect(navigation.GetByRole(AriaRole.Link, new() { Name = "Dependencies", Exact = true })).ToHaveCountAsync(0);

            await page.GotoAsync($"/projects/{project.Id}");
            await Expect(main.GetByText(now.Name).First).ToBeVisibleAsync();
            await Expect(badge).ToHaveCountAsync(0);
            await Expect(main.GetByRole(AriaRole.Link, new() { Name = "Show dependencies" })).ToHaveCountAsync(0);

            await page.GotoAsync($"/projects/{project.Id}/dependencies");
            await Expect(main.GetByText("The dependency graph is turned off for this project.", new() { Exact = false })).ToBeVisibleAsync();
            await main.GetByRole(AriaRole.Link, new() { Name = "Settings → Features" }).ClickAsync();
            await page.WaitForURLAsync(new System.Text.RegularExpressions.Regex($"/projects/{project.Id}/settings"));
        });

        Assert.False((await _seed.GetProjectAsync(project.Id)).EnableDependencies);
    }

    /// <summary>
    /// A link that would make cards wait on each other is asked about before it is made.
    /// </summary>
    [Fact]
    public async Task ALinkThatClosesALoopIsAskedAboutFirst()
    {
        var (project, now, _, a, b, later) = await PlannedAsync();
        await LinkAsync(a, b);
        await LinkAsync(b, later);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ALinkThatClosesALoopIsAskedAboutFirst), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/dependencies?sprint={now.Id}");
            var main = page.GetByRole(AriaRole.Main);
            await main.GetByRole(AriaRole.Button, new() { Name = "Table", Exact = true }).ClickAsync();
            await main.GetByRole(AriaRole.Combobox, new() { Name = "From", Exact = true }).FillAsync(later.Title);
            await page.GetByRole(AriaRole.Option, new() { Name = later.Title, Exact = false }).First.ClickAsync();
            await main.GetByRole(AriaRole.Combobox, new() { Name = "To", Exact = true }).FillAsync(a.Title);
            await page.GetByRole(AriaRole.Option, new() { Name = a.Title, Exact = false }).First.ClickAsync();
            await main.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog);
            await Expect(dialog).ToContainTextAsync("This makes a loop");
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Link anyway" }).ClickAsync();
            await Expect(main.GetByTestId("dependency-summary")).ToContainTextAsync("1 loop");
        });

        Assert.Equal(2, (await LinksOfAsync(a)).Length);
    }

    /// <summary>
    /// A sprint's header on the planning page counts its dependency problems, and the count opens
    /// the sprint's graph with only its problems shown.
    /// </summary>
    [Fact]
    public async Task ASprintHeaderCountsItsDependencyProblems()
    {
        var (project, now, _, _, b, later) = await PlannedAsync();
        await LinkAsync(later, b);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASprintHeaderCountsItsDependencyProblems), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}");
            var main = page.GetByRole(AriaRole.Main);

            var badge = main.GetByRole(AriaRole.Link, new() { Name = "1 dependency problem in this sprint" }).First;
            await badge.ClickAsync();

            await page.WaitForURLAsync(new System.Text.RegularExpressions.Regex($@"/projects/{project.Id}/dependencies\?sprint=\d+&problems"));
            await Expect(page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Checkbox, new() { Name = "Only problems" })).ToBeCheckedAsync();
            await Expect(page.GetByRole(AriaRole.Main).Locator("[data-problem-kind='outOfOrder']")).ToBeVisibleAsync();
        });
    }
}
