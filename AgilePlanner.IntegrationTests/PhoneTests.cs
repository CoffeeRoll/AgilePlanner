using System;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The app on a phone (Specs/MobileLayout.md, Testing): every page fits the screen, the top bar
/// fits, a dialog fills the screen and a card opens as its page, and the two things a phone is for,
/// capture and "Move to...", work by taps.
/// </summary>
/// <remarks>
/// These are checks on the layout rather than pictures of it, so each one fails on its own when a
/// page stops fitting. Emulated touch is not a finger, though: what a real phone does with a long
/// press, a lifted card and the safe areas is checked on a real device.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class PhoneTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static string Ref(CardDto card) => $"{card.ProjectKey}-{card.Number}";

    private static ILocator Cell(IPage page, string column) =>
        page.GetByRole(AriaRole.Group, new() { Name = column, Exact = true });

    private async Task RunOnPhoneAsync(
        string testName, Func<IPage, Task> steps, WebBrowser.Screen screen = WebBrowser.Screen.Phone)
    {
        var browser = await api.BrowserAsync();
        await browser.RunAsync(testName, steps, screen: screen);
    }

    /// <summary>
    /// The pages a phone gets, each with something to lay out: the placeholders in a path stand for
    /// the card, sprint, epic and test run <see cref="FitsAsync"/> seeds. Left out are the reports,
    /// which Specs/MobileLayout.md D8 leaves to be scrolled, and the pages phones do not get (D12),
    /// which <see cref="ADeskPageTellsAPhoneItNeedsABiggerScreen"/> covers.
    /// </summary>
    public static TheoryData<string> PhonePages { get; } = new()
    {
        "/",
        "/search?q={word}",
        "/cards/{card}",
        "/profile",
        "/projects/{project}",
        "/projects/{project}/board",
        "/projects/{project}/sprints",
        "/projects/{project}/sprints/{sprint}",
        "/projects/{project}/containers",
        "/projects/{project}/epics/{epic}",
        "/projects/{project}/requirements",
        "/projects/{project}/testplans",
        "/projects/{project}/testruns/{run}",
        "/projects/{project}/team",
    };

    /// <summary>
    /// No page is wider than the phone, so none scrolls sideways. A board, a timeline or a table
    /// may scroll sideways inside its own box; the page around it may not.
    /// </summary>
    [Theory]
    [MemberData(nameof(PhonePages))]
    public Task APageFitsAPhone(string path) =>
        FitsAsync(nameof(APageFitsAPhone), path, WebBrowser.Screen.Phone, WebBrowser.PhoneViewport.Width);

    /// <summary>
    /// The same pages fit the phone on its side, where it is a phone still (Specs/MobileLayout.md
    /// D1): what is sized to a phone's screen, such as the board's columns, is sized to this one.
    /// </summary>
    [Theory]
    [MemberData(nameof(PhonePages))]
    public Task APageFitsAPhoneOnItsSide(string path) =>
        FitsAsync(nameof(APageFitsAPhoneOnItsSide), path, WebBrowser.Screen.PhoneOnItsSide, WebBrowser.PhoneOnItsSideViewport.Width);

    /// <summary>
    /// Opens one of <see cref="PhonePages"/> on the screen and checks that the page is no wider
    /// than it. The project is Generic, which has every feature turned on, and holds a card, a
    /// sprint, an epic, a requirement and a test run.
    /// </summary>
    private async Task FitsAsync(string testName, string path, WebBrowser.Screen screen, int screenWidth)
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var word = Seed.Unique();
        var card = await _seed.CardAsync(project, $"Fits {word} with a title long enough to wrap on a phone");
        var epic = await _seed.EpicAsync(project, $"Epic {word}", card);
        var sprint = await _seed.SprintAsync(project, $"Sprint {word}");
        await _seed.RequirementAsync(project, $"Requirement {word}");
        var plan = await _seed.TestPlanAsync(project, $"Plan {word}", ("Open the page", "It opens"), ("Tap the button", "It answers"));
        var run = await _seed.SendAsync<TestRunDto>(HttpMethod.Post, "/api/v1/testruns", new CreateTestRunDto { TestPlanId = plan.Id });
        var address = path
            .Replace("{project}", project.Id.ToString())
            .Replace("{card}", Ref(card))
            .Replace("{epic}", epic.Id.ToString())
            .Replace("{sprint}", sprint.Id.ToString())
            .Replace("{run}", run.Id.ToString())
            .Replace("{word}", word);

        await RunOnPhoneAsync($"{testName}{path}", async page =>
        {
            await page.GotoAsync(address);
            // A page's heading, or the board's columns, which it has in place of one; then its
            // requests settle, so that what they fill in is laid out before the page is measured.
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Heading).Or(main.GetByRole(AriaRole.Group)).First).ToBeVisibleAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Against the phone's own width rather than the window's: a phone's browser widens its
            // layout to fit a page that overflows, and the window's width grows with it.
            var width = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth");
            Assert.True(width <= screenWidth,
                $"{address} is {width}px wide on a {screenWidth}px phone, so it scrolls sideways.");
        }, screen);
    }

    /// <summary>
    /// A page phones do not get (Specs/MobileLayout.md D12) says so on a phone, with the way back,
    /// in place of the page.
    /// </summary>
    [Theory]
    [InlineData("/projects/{project}/gantt", "Go to the project")]
    [InlineData("/projects/{project}/timeline", "Go to the project")]
    [InlineData("/projects/{project}/dependencies", "Go to the project")]
    [InlineData("/projects/{project}/archive", "Go to the project")]
    [InlineData("/projects/{project}/settings", "Go to the project")]
    [InlineData("/system", "Go to the dashboard")]
    [InlineData("/system/plugins", "Go to the dashboard")]
    public async Task ADeskPageTellsAPhoneItNeedsABiggerScreen(string path, string back)
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var address = path.Replace("{project}", project.Id.ToString());

        await RunOnPhoneAsync($"{nameof(ADeskPageTellsAPhoneItNeedsABiggerScreen)}{path}", async page =>
        {
            await page.GotoAsync(address);
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = "This page needs a bigger screen" })).ToBeVisibleAsync();
            await Expect(main.GetByRole(AriaRole.Link, new() { Name = back, Exact = true })).ToBeVisibleAsync();
        });
    }

    /// <summary>
    /// A phone's menu leaves out the pages phones do not get, and its top bar the system settings,
    /// for a project with every feature on and an administrator who could open them all on a
    /// desktop.
    /// </summary>
    [Fact]
    public async Task APhonesMenuLeavesOutTheDeskPages()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);

        await RunOnPhoneAsync(nameof(APhonesMenuLeavesOutTheDeskPages), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}");
            await page.GetByRole(AriaRole.Button, new() { Name = "Open navigation", Exact = true }).TapAsync();
            await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Board", Exact = true })).ToBeVisibleAsync();
            await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Team", Exact = true })).ToBeVisibleAsync();
            foreach (var name in new[] { "Timeline", "Dependencies", "Archive", "Settings", "System settings" })
            {
                await Expect(page.GetByRole(AriaRole.Link, new() { Name = name, Exact = true })).ToHaveCountAsync(0);
            }
        });
    }

    /// <summary>
    /// A phone gets no way into the dependency graph (Specs/MobileLayout.md D12), though the
    /// project has the graph on and a sprint has a problem to count. The planning page has no
    /// "Show dependencies" and no problem count, a sprint's and a container's page have no
    /// "Show dependencies", and a card's page has no "Show in graph".
    /// </summary>
    [Fact]
    public async Task APhoneHasNoWayIntoTheDependencyGraph()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var now = await _seed.ActiveSprintAsync(project, $"Now {Seed.Unique()}");
        var today = DateTime.UtcNow.Date;
        var next = await _seed.SprintAsync(project, $"Next {Seed.Unique()}", today.AddDays(14), today.AddDays(28));
        var waiting = await _seed.CardAsync(project, $"Checkout page {Seed.Unique()}", c => c.SprintId = now.Id);
        var later = await _seed.CardAsync(project, $"Fraud check {Seed.Unique()}", c => c.SprintId = next.Id);
        await _seed.SendAsync<CardLinkDto>(HttpMethod.Post, "/api/v1/cardlinks",
            new CreateCardLinkDto { SourceCardId = later.Id, TargetCardId = waiting.Id, LinkTypeId = 1 });
        var epic = await _seed.EpicAsync(project, $"Checkout {Seed.Unique()}", waiting);

        await RunOnPhoneAsync(nameof(APhoneHasNoWayIntoTheDependencyGraph), async page =>
        {
            var main = page.GetByRole(AriaRole.Main);
            var showDependencies = main.GetByRole(AriaRole.Link, new() { Name = "Show dependencies" });

            await page.GotoAsync($"/projects/{project.Id}");
            await main.GetByRole(AriaRole.Tab, new() { Name = "Sprints", Exact = true }).TapAsync();
            await Expect(main.GetByText(now.Name).First).ToBeVisibleAsync();
            await Expect(showDependencies).ToHaveCountAsync(0);
            await Expect(main.GetByRole(AriaRole.Link, new() { Name = "1 dependency problem in this sprint" })).ToHaveCountAsync(0);

            await page.GotoAsync($"/projects/{project.Id}/sprints/{now.Id}");
            await Expect(main.GetByText(waiting.Title).First).ToBeVisibleAsync();
            await Expect(showDependencies).ToHaveCountAsync(0);

            await page.GotoAsync($"/projects/{project.Id}/epics/{epic.Id}");
            await Expect(main.GetByText(waiting.Title).First).ToBeVisibleAsync();
            await Expect(showDependencies).ToHaveCountAsync(0);

            await page.GotoAsync($"/cards/{Ref(waiting)}");
            await Expect(main.GetByText(later.Title).First).ToBeVisibleAsync();
            await Expect(main.GetByRole(AriaRole.Button, new() { Name = "Show in graph" })).ToHaveCountAsync(0);
        });
    }

    /// <summary>
    /// Opening a program on a phone lands on its dashboard, since phones do not get its timeline.
    /// </summary>
    [Fact]
    public async Task AProgramOpensAtItsDashboardOnAPhone()
    {
        var program = await _seed.SendAsync<ProjectDto>(HttpMethod.Post, "/api/v1/projects",
            new CreateProjectDto { Name = $"E2E program {Seed.Unique()}", Type = 5 });

        await RunOnPhoneAsync(nameof(AProgramOpensAtItsDashboardOnAPhone), async page =>
        {
            await page.GotoAsync($"/projects/{program.Id}");
            await Expect(page).ToHaveURLAsync(new Regex($"/projects/{program.Id}/dashboard$"));
        });
    }

    /// <summary>
    /// The sign-in page fits the smallest screen a phone shows it on, an iPhone SE's with Safari's
    /// bars taken off, either way up, with nothing to scroll to (Specs/MobileLayout.md D8).
    /// </summary>
    [Theory]
    [InlineData(375, 548)]
    [InlineData(667, 320)]
    public async Task TheSignInPageFitsAPhoneWithoutScrolling(int width, int height)
    {
        var browser = await api.BrowserAsync();

        await browser.RunAsync($"{nameof(TheSignInPageFitsAPhoneWithoutScrolling)}{width}x{height}", async page =>
        {
            await page.SetViewportSizeAsync(width, height);
            await page.GotoAsync("/");
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }))
                .ToBeInViewportAsync(new() { Ratio = 1 });

            var overflow = await page.EvaluateAsync<int>("() => document.documentElement.scrollHeight - window.innerHeight");
            Assert.True(overflow <= 0, $"The sign-in page scrolls by {overflow}px on a phone.");
        }, screen: WebBrowser.Screen.Phone, signedIn: false);
    }

    /// <summary>
    /// A phone on its side is a phone still (Specs/MobileLayout.md D1), though it is wider than the
    /// `sm` breakpoint that once gave it the desktop: its board has the column tabs and no editing,
    /// its menu leaves out the desk pages, and a desk page says it needs a bigger screen.
    /// </summary>
    [Fact]
    public async Task APhoneOnItsSideIsStillAPhone()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        await _seed.CardAsync(project, $"Card {Seed.Unique()}");

        await RunOnPhoneAsync(nameof(APhoneOnItsSideIsStillAPhone), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/board");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Tablist, new() { Name = "Board columns" })).ToBeVisibleAsync();
            await Expect(main.GetByRole(AriaRole.Button, new() { Name = "Column", Exact = true })).ToHaveCountAsync(0);

            await page.GetByRole(AriaRole.Button, new() { Name = "Open navigation", Exact = true }).TapAsync();
            await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Board", Exact = true })).ToBeVisibleAsync();
            await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Timeline", Exact = true })).ToHaveCountAsync(0);

            await page.GotoAsync($"/projects/{project.Id}/timeline");
            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = "This page needs a bigger screen" })).ToBeVisibleAsync();
        }, WebBrowser.Screen.PhoneOnItsSide);
    }

    /// <summary>
    /// A short screen is a phone only if it is a touch screen under 960px wide
    /// (Specs/MobileLayout.md D1). A desktop window made short keeps the desktop, and so does a
    /// phone on its side showing the desktop site, whose page is 980px wide: the board has its
    /// editing and no tabs.
    /// </summary>
    [Theory]
    [InlineData(900, 450, false)]
    [InlineData(980, 452, true)]
    public async Task AShortScreenThatIsNoPhoneKeepsTheDesktop(int width, int height, bool touch)
    {
        var project = await _seed.ProjectAsync();
        await _seed.CardAsync(project, $"Card {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync($"{nameof(AShortScreenThatIsNoPhoneKeepsTheDesktop)}{width}x{height}", async page =>
        {
            await page.SetViewportSizeAsync(width, height);
            await page.GotoAsync($"/projects/{project.Id}/board");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Button, new() { Name = "Column", Exact = true })).ToBeVisibleAsync();
            await Expect(main.GetByRole(AriaRole.Tablist, new() { Name = "Board columns" })).ToHaveCountAsync(0);
        }, screen: touch ? WebBrowser.Screen.PhoneOnItsSide : WebBrowser.Screen.Desktop);
    }

    /// <summary>
    /// A list keeps its search in view on a phone and tucks its other filters behind an arrow
    /// (Specs/MobileLayout.md D13). While they are tucked, a dot on the arrow says one of them is
    /// narrowing the list.
    /// </summary>
    [Fact]
    public async Task AListsFiltersAreTuckedBehindAnArrow()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        await _seed.SprintAsync(project, $"Sprint {Seed.Unique()}");

        await RunOnPhoneAsync(nameof(AListsFiltersAreTuckedBehindAnArrow), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/sprints");
            var main = page.GetByRole(AriaRole.Main);
            var status = main.GetByRole(AriaRole.Combobox, new() { Name = "Status" });
            var show = main.GetByRole(AriaRole.Button, new() { Name = "Show filters", Exact = true });
            var dot = show.Locator(".MuiBadge-badge");
            await Expect(main.GetByPlaceholder("Search sprints\u2026")).ToBeVisibleAsync();
            await Expect(status).ToHaveCountAsync(0);
            await Expect(dot).ToBeHiddenAsync();

            await show.ClickAsync();
            await status.ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Any status", Exact = true }).ClickAsync();
            await Expect(page.GetByRole(AriaRole.Listbox)).ToBeHiddenAsync();
            await main.GetByRole(AriaRole.Button, new() { Name = "Hide filters", Exact = true }).ClickAsync();

            await Expect(status).ToHaveCountAsync(0);
            await Expect(dot).ToBeVisibleAsync();
        });
    }

    /// <summary>
    /// A page's title keeps its Points/Tasks toggle on its row on a phone, as on a desktop, rather
    /// than wrapping it below (Specs/MobileLayout.md D14), even on a phone 320px wide. The reports
    /// give their sprint picker a row of its own to make the room.
    /// </summary>
    [Theory]
    [InlineData("/sprints", "Progress measure")]
    [InlineData("/containers", "Progress measure")]
    [InlineData("/reports", "Chart measure")]
    public async Task ATitleKeepsItsMeasureToggleBesideIt(string path, string toggle)
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);

        await RunOnPhoneAsync($"{nameof(ATitleKeepsItsMeasureToggleBesideIt)}{path}", async page =>
        {
            await page.SetViewportSizeAsync(320, 640);
            await page.GotoAsync($"/projects/{project.Id}{path}");
            var main = page.GetByRole(AriaRole.Main);
            var measure = main.GetByRole(AriaRole.Group, new() { Name = toggle, Exact = true });
            await Expect(measure).ToBeVisibleAsync();

            var title = await main.Locator("h4").First.BoundingBoxAsync();
            var box = await measure.BoundingBoxAsync();
            Assert.True(box!.Y < title!.Y + title.Height, $"The toggle sits at {box.Y}, below the title's row ({title.Y} to {title.Y + title.Height}).");
            Assert.True(box.X + box.Width <= 320, $"The toggle ends at {box.X + box.Width}, past the screen.");
        });
    }

    /// <summary>
    /// Every button and link in the top bar sits on the screen.
    /// </summary>
    [Fact]
    public async Task TheTopBarFitsAPhone()
    {
        var project = await _seed.ProjectAsync();

        await RunOnPhoneAsync(nameof(TheTopBarFitsAPhone), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}");
            var bar = page.GetByRole(AriaRole.Banner);
            await Expect(bar.GetByRole(AriaRole.Button, new() { Name = "Account menu", Exact = true })).ToBeVisibleAsync();

            var outside = await bar.EvaluateAsync<string[]>(
                """
                (bar, width) => [...bar.querySelectorAll("a, button")]
                  .filter((el) => {
                    const box = el.getBoundingClientRect();
                    return box.width > 0 && (box.left < 0 || box.right > width);
                  })
                  .map((el) => el.getAttribute("aria-label") ?? el.textContent)
                """,
                WebBrowser.PhoneViewport.Width);
            Assert.Empty(outside);
        });
    }

    /// <summary>
    /// A dialog with a form in it takes the whole screen, so its fields get the full width and its
    /// buttons stay in reach.
    /// </summary>
    [Fact]
    public async Task ADialogFillsAPhone()
    {
        var project = await _seed.ProjectAsync();

        await RunOnPhoneAsync(nameof(ADialogFillsAPhone), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/board");
            await Cell(page, "Backlog").GetByRole(AriaRole.Button, new() { Name = "Add a card" }).TapAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Add an item" });
            await Expect(dialog).ToBeVisibleAsync();
            var box = await dialog.BoundingBoxAsync();
            Assert.NotNull(box);
            Assert.Equal(
                (0f, 0f, (float)WebBrowser.PhoneViewport.Width, (float)WebBrowser.PhoneViewport.Height),
                (box.X, box.Y, box.Width, box.Height));
        });
    }

    /// <summary>
    /// A card tapped on the board opens as its own page rather than in a dialog over the board, and
    /// Back returns to the board.
    /// </summary>
    [Fact]
    public async Task ACardOpensAsItsPageOnAPhone()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Opened {Seed.Unique()}");

        await RunOnPhoneAsync(nameof(ACardOpensAsItsPageOnAPhone), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/board");
            await Cell(page, "Backlog").GetByText(card.Title).TapAsync();

            await page.WaitForURLAsync($"**/cards/{Ref(card)}");
            await Expect(page.GetByRole(AriaRole.Main).GetByLabel("Title", new() { Exact = true })).ToHaveValueAsync(card.Title);
            await Expect(page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);

            await page.GoBackAsync();
            await page.WaitForURLAsync($"**/projects/{project.Id}/board");
            await Expect(page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
        });
    }

    /// <summary>
    /// Capture end to end: the "+" button, a title, and the card in the project's backlog, tagged to
    /// be sorted later (Specs/MobileLayout.md D9, D10).
    /// </summary>
    [Fact]
    public async Task ACapturedCardLandsInTheBacklogToBeTriaged()
    {
        var project = await _seed.ProjectAsync();
        var title = $"Captured {Seed.Unique()}";

        await RunOnPhoneAsync(nameof(ACapturedCardLandsInTheBacklogToBeTriaged), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}");
            await page.GetByRole(AriaRole.Button, new() { Name = "Add to the backlog", Exact = true }).TapAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Add to the backlog" });
            await dialog.GetByLabel("Title").FillAsync(title);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).TapAsync();
            await Expect(dialog).ToBeHiddenAsync();
        });

        var captured = (await _seed.BacklogAsync(project)).Single(c => c.Title == title);
        Assert.Contains("needs-triage", captured.Tags);
    }

    /// <summary>
    /// A phone's board moves and opens cards and leaves the board itself alone: an administrator
    /// gets no buttons there to add, move, limit or delete its columns and lanes
    /// (Specs/MobileLayout.md D12).
    /// </summary>
    [Fact]
    public async Task APhonesBoardOffersNoBoardEditing()
    {
        var project = await _seed.ProjectAsync();
        await _seed.CardAsync(project, $"Card {Seed.Unique()}");

        await RunOnPhoneAsync(nameof(APhonesBoardOffersNoBoardEditing), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/board");
            await Expect(Cell(page, "Backlog")).ToBeVisibleAsync();

            var main = page.GetByRole(AriaRole.Main);
            foreach (var name in new[] { "Column", "Swimlane", "Move Backlog right", "Set the WIP limit of Backlog", "Delete the Backlog column" })
            {
                await Expect(main.GetByRole(AriaRole.Button, new() { Name = name, Exact = true })).ToHaveCountAsync(0);
            }
        });
    }

    /// <summary>
    /// A phone's board has a tab for each column, with its count. A tap on one brings its column on
    /// screen, and swiping the board along moves the marked tab with it (Specs/MobileLayout.md D2).
    /// </summary>
    [Fact]
    public async Task APhonesBoardTabsFollowItsColumns()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Doing {Seed.Unique()}");
        await _seed.SetStateAsync(card.Id, "In Progress");

        await RunOnPhoneAsync(nameof(APhonesBoardTabsFollowItsColumns), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/board");
            var tabs = page.GetByRole(AriaRole.Tablist, new() { Name = "Board columns" });
            var inProgress = tabs.GetByRole(AriaRole.Tab, new() { Name = "In Progress 1", Exact = true });
            await inProgress.TapAsync();
            await Expect(inProgress).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(Cell(page, "In Progress").GetByText(card.Title)).ToBeInViewportAsync(new() { Ratio = 1 });

            await Cell(page, "Done").EvaluateAsync(
                """
                (cell) => {
                  let box = cell.parentElement;
                  while (box && getComputedStyle(box).overflowX !== "auto") box = box.parentElement;
                  box.scrollTo({ left: box.scrollWidth });
                }
                """);
            await Expect(tabs.GetByRole(AriaRole.Tab, new() { Name = "Done 0", Exact = true })).ToHaveAttributeAsync("aria-selected", "true");
        });
    }

    /// <summary>
    /// "Move to..." moves a card to another column by taps alone: the card's menu button, the menu
    /// item, and the column (Specs/MobileLayout.md D6).
    /// </summary>
    [Fact]
    public async Task MoveToMovesACardToAnotherColumn()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Moved {Seed.Unique()}");

        await RunOnPhoneAsync(nameof(MoveToMovesACardToAnotherColumn), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/board");
            await Cell(page, "Backlog").GetByRole(AriaRole.Button, new() { Name = $"Actions for {card.Title}", Exact = true }).TapAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Move to\u2026" }).TapAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = $"Move {Ref(card)} to" });
            await dialog.GetByRole(AriaRole.Button, new() { Name = "In Progress" }).TapAsync();
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(Cell(page, "In Progress").GetByText(card.Title)).ToBeVisibleAsync();
        });

        Assert.Equal("In Progress", (await _seed.GetCardAsync(card.Id)).State);
    }

    /// <summary>
    /// "Move to..." on the planning page puts a story in a feature from a layout with no Features
    /// column. A phone shows one column at a time, so the list offers every level whatever the
    /// layout's columns are.
    /// </summary>
    [Fact]
    public async Task MoveToPutsAStoryInAFeatureFromAnyLayout()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var feature = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Feature);
        var story = await _seed.CardAsync(project, $"Story {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Story);

        await RunOnPhoneAsync(nameof(MoveToPutsAStoryInAFeatureFromAnyLayout), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}");
            await page.GetByRole(AriaRole.Button, new() { Name = $"Actions for {story.Title}", Exact = true }).TapAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Move to…" }).TapAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = $"Move {Ref(story)} to" });
            await page.RunAndWaitForResponseAsync(
                () => dialog.GetByRole(AriaRole.Button, new() { Name = feature.Title }).TapAsync(),
                response => response.Url.EndsWith($"/cards/{story.Id}/parent", StringComparison.Ordinal) && response.Ok);
            await Expect(dialog).ToBeHiddenAsync();
        });

        Assert.Equal(feature.Id, (await _seed.GetCardAsync(story.Id)).ParentId);
    }

    /// <summary>
    /// A phone starts the Containers page on cards, and can switch to the outline: an indented list
    /// that opens to what is inside, still a phone's width (Specs/SprintAndContainerPages.md S6).
    /// </summary>
    [Fact]
    public async Task APhoneOpensTheContainersOutline()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var epic = await _seed.EpicAsync(project, $"Epic {Seed.Unique()}");
        var feature = await _seed.CardAsync(project, $"Feature {Seed.Unique()} with a title long enough to wrap", c =>
        {
            c.Type = (int)Seed.CardType.Feature;
            c.ParentId = epic.Id;
        });

        await RunOnPhoneAsync(nameof(APhoneOpensTheContainersOutline), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/containers");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByText(epic.Title)).ToBeVisibleAsync();
            await Expect(main.GetByRole(AriaRole.Treegrid)).ToHaveCountAsync(0);

            await main.GetByRole(AriaRole.Button, new() { Name = "Show filters" }).ClickAsync();
            await main.GetByRole(AriaRole.Button, new() { Name = "Outline view" }).ClickAsync();
            var outline = main.GetByRole(AriaRole.Treegrid);
            await outline.GetByRole(AriaRole.Button, new() { Name = $"Open {epic.Title}" }).ClickAsync();
            await Expect(outline.GetByRole(AriaRole.Row).Filter(new() { HasText = feature.Title })).ToBeVisibleAsync();

            var width = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth");
            Assert.True(width <= WebBrowser.PhoneViewport.Width, $"The outline is {width}px wide on a phone.");
        });
    }

    /// <summary>
    /// A phone does not drag in the outline. Each row has "Move" instead, which offers the
    /// containers that may hold it.
    /// </summary>
    [Fact]
    public async Task APhoneMovesAContainerFromTheOutline()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var epic = await _seed.EpicAsync(project, $"Epic {Seed.Unique()}");
        var feature = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Feature);

        await RunOnPhoneAsync(nameof(APhoneMovesAContainerFromTheOutline), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/containers");
            var main = page.GetByRole(AriaRole.Main);
            await main.GetByRole(AriaRole.Button, new() { Name = "Show filters" }).ClickAsync();
            await main.GetByRole(AriaRole.Button, new() { Name = "Outline view" }).ClickAsync();
            var outline = main.GetByRole(AriaRole.Treegrid);

            await outline.GetByRole(AriaRole.Button, new() { Name = $"Move {feature.Title}", Exact = true }).ClickAsync();
            await page.GetByRole(AriaRole.Dialog).GetByText(epic.Title, new() { Exact = true }).ClickAsync();

            await Expect(outline.GetByRole(AriaRole.Row).Filter(new() { HasText = feature.Title }))
                .ToHaveAttributeAsync("aria-level", "2");
        });

        Assert.Equal(epic.Id, (await _seed.GetCardAsync(feature.Id)).ParentId);
    }
}
