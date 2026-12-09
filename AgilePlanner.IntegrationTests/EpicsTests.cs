using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The Containers page, which lists a project's epics, features and other containers with their
/// progress, and a container's own page. The old /epics routes lead to the Containers page showing
/// the Epic level, and to the container page.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class EpicsTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static ILocator Row(IPage page, string name) =>
        page.GetByRole(AriaRole.Row).Filter(new() { HasText = name });

    [Fact]
    public async Task TheListShowsOpenEpicsWithTheirProgressAndClosedOnesOnRequest()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var inside = await _seed.CardAsync(project, $"Inside {Seed.Unique()}", c => c.StoryPoints = 3);
        var open = await _seed.EpicAsync(project, $"Open epic {Seed.Unique()}", inside);
        var closed = await _seed.EpicAsync(project, $"Closed epic {Seed.Unique()}");
        await _seed.SetStateAsync(closed.Id, "Closed");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheListShowsOpenEpicsWithTheirProgressAndClosedOnesOnRequest), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/epics");

            await Expect(Row(page, open.Title)).ToContainTextAsync("0/3 pts");
            await Expect(Row(page, closed.Title)).ToHaveCountAsync(0);

            await page.GetByRole(AriaRole.Combobox, new() { Name = "Status" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Any status", Exact = true }).ClickAsync();
            await Expect(Row(page, closed.Title)).ToHaveCountAsync(1);
        });
    }

    [Fact]
    public async Task AnEpicOpensToTheWorkInIt()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var inside = await _seed.CardAsync(project, $"Inside {Seed.Unique()}", c => c.StoryPoints = 3);
        var outside = await _seed.CardAsync(project, $"Outside {Seed.Unique()}");
        var epic = await _seed.EpicAsync(project, $"Epic {Seed.Unique()}", inside);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AnEpicOpensToTheWorkInIt), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/epics");
            await page.GetByRole(AriaRole.Main).GetByText(epic.Title, new() { Exact = true }).ClickAsync();

            await page.WaitForURLAsync($"**/projects/{project.Id}/containers/{epic.Id}");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = epic.Title, Exact = true })).ToBeVisibleAsync();
            await Expect(main.GetByText("0/3 pts done")).ToBeVisibleAsync();
            await Expect(main.GetByText("Work in this Epic (1)")).ToBeVisibleAsync();
            await Expect(main.GetByText(inside.Title)).ToBeVisibleAsync();
            await Expect(main.GetByText(outside.Title)).ToHaveCountAsync(0);
        });
    }

    /// <summary>
    /// Every level is on the one page, each row saying which it is, and the type filter narrows it
    /// to one level. The level stays in the address, so a reload keeps it.
    /// </summary>
    [Fact]
    public async Task EveryLevelIsListedTogetherAndNarrowedByType()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var epic = await _seed.EpicAsync(project, $"Epic {Seed.Unique()}");
        var feature = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Feature);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(EveryLevelIsListedTogetherAndNarrowedByType), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}");
            await page.GetByRole(AriaRole.Navigation).GetByRole(AriaRole.Link, new() { Name = "Containers", Exact = true }).ClickAsync();
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = "Containers", Exact = true })).ToBeVisibleAsync();
            await Expect(Row(page, epic.Title)).ToContainTextAsync("Epic");
            await Expect(Row(page, feature.Title)).ToContainTextAsync("Feature");

            await ChooseTypeAsync(page, "Epics");
            await Expect(Row(page, feature.Title)).ToHaveCountAsync(0);
            await page.ReloadAsync();
            await Expect(Row(page, epic.Title)).ToHaveCountAsync(1);
            await Expect(Row(page, feature.Title)).ToHaveCountAsync(0);
        });
    }

    /// <summary>
    /// Features picked on the Containers page move into an epic together.
    /// </summary>
    [Fact]
    public async Task FeaturesPickedTogetherMoveIntoAnEpic()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var epic = await _seed.EpicAsync(project, $"Epic {Seed.Unique()}");
        var first = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Feature);
        var second = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Feature);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(FeaturesPickedTogetherMoveIntoAnEpic), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/containers");
            var main = page.GetByRole(AriaRole.Main);
            // One level shows the column for the level above, where the move shows.
            await ChooseTypeAsync(page, "Features");

            await main.GetByRole(AriaRole.Checkbox, new() { Name = $"Select {first.Title}", Exact = true }).CheckAsync();
            await main.GetByRole(AriaRole.Checkbox, new() { Name = $"Select {second.Title}", Exact = true }).CheckAsync();
            await main.GetByRole(AriaRole.Button, new() { Name = "Move to\u2026", Exact = true }).ClickAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = $"{epic.ProjectKey}-{epic.Number} \u00b7 {epic.Title}", Exact = true }).ClickAsync();

            await Expect(Row(page, first.Title)).ToContainTextAsync(epic.Title);
            await Expect(Row(page, second.Title)).ToContainTextAsync(epic.Title);
        });

        Assert.Equal(epic.Id, (await _seed.GetCardAsync(first.Id)).ParentId);
        Assert.Equal(epic.Id, (await _seed.GetCardAsync(second.Id)).ParentId);
    }

    /// <summary>
    /// An epic picked with a feature has nothing in the project above both, so there is nowhere to
    /// move them, rather than an empty menu, and the row of actions says why. That row takes the
    /// place of the counts above the table, so picking moves no row of it.
    /// </summary>
    [Fact]
    public async Task PicksFromTwoLevelsWithNothingAboveBothCannotMove()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var epic = await _seed.EpicAsync(project, $"Epic {Seed.Unique()}");
        var feature = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Feature);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(PicksFromTwoLevelsWithNothingAboveBothCannotMove), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/containers");
            var main = page.GetByRole(AriaRole.Main);
            var move = main.GetByRole(AriaRole.Button, new() { Name = "Move to\u2026", Exact = true });

            var featureRow = main.GetByRole(AriaRole.Row).Filter(new() { HasText = feature.Title });
            var before = (await featureRow.BoundingBoxAsync())!.Y;

            await main.GetByRole(AriaRole.Checkbox, new() { Name = $"Select {feature.Title}", Exact = true }).CheckAsync();
            await Expect(move).ToBeEnabledAsync();
            Assert.Equal(before, (await featureRow.BoundingBoxAsync())!.Y);
            await main.GetByRole(AriaRole.Checkbox, new() { Name = $"Select {epic.Title}", Exact = true }).CheckAsync();
            await Expect(move).ToBeDisabledAsync();
            await Expect(move).ToHaveAccessibleDescriptionAsync("Epics are the top level, so nothing can hold them.");
        });
    }

    /// <summary>
    /// "No epic" is a page of its own: the work no epic holds.
    /// </summary>
    [Fact]
    public async Task WorkInNoEpicHasAPageOfItsOwn()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var inside = await _seed.CardAsync(project, $"Inside {Seed.Unique()}");
        var outside = await _seed.CardAsync(project, $"Outside {Seed.Unique()}");
        await _seed.EpicAsync(project, $"Epic {Seed.Unique()}", inside);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(WorkInNoEpicHasAPageOfItsOwn), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/epics");
            await page.GetByRole(AriaRole.Main).GetByText("No Epic", new() { Exact = true }).ClickAsync();

            await page.WaitForURLAsync($"**/projects/{project.Id}/levels/*/none");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByText("Work in no Epic (1)")).ToBeVisibleAsync();
            await Expect(main.GetByText(outside.Title)).ToBeVisibleAsync();
            await Expect(main.GetByText(inside.Title)).ToHaveCountAsync(0);
        });
    }

    // ------------------------------------------------------------------ the outline

    private static ILocator Outline(IPage page) => page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Treegrid);

    private static ILocator OutlineRow(IPage page, string title) =>
        Outline(page).GetByRole(AriaRole.Row).Filter(new() { HasText = title });

    /// <summary>
    /// An epic holding a feature holding a story, and a feature in no epic.
    /// </summary>
    private async Task<(CardDto Epic, CardDto Feature, CardDto Story, CardDto Loose)> NestedAsync(ProjectDto project)
    {
        var word = Seed.Unique();
        var epic = await _seed.EpicAsync(project, $"Epic {word}");
        var feature = await _seed.CardAsync(project, $"Feature {word}", c =>
        {
            c.Type = (int)Seed.CardType.Feature;
            c.ParentId = epic.Id;
        });
        var story = await _seed.CardAsync(project, $"Story {word}", c =>
        {
            c.ParentId = feature.Id;
            c.StoryPoints = 3;
        });
        var loose = await _seed.CardAsync(project, $"Loose {word}", c => c.Type = (int)Seed.CardType.Feature);
        return (epic, feature, story, loose);
    }

    /// <summary>
    /// With every level shown, the table is an outline: top rows closed on a first visit, each
    /// opening to its containers and then its work, and left as it was on the next visit. The
    /// header's button opens or closes them all.
    /// </summary>
    [Fact]
    public async Task TheOutlineOpensToTheWorkAndRemembersItsRows()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var (epic, feature, story, loose) = await NestedAsync(project);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheOutlineOpensToTheWorkAndRemembersItsRows), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/containers");
            await Expect(OutlineRow(page, epic.Title)).ToHaveAttributeAsync("aria-expanded", "false");
            await Expect(OutlineRow(page, loose.Title)).ToHaveAttributeAsync("aria-level", "1");
            await Expect(OutlineRow(page, feature.Title)).ToHaveCountAsync(0);

            await Outline(page).GetByRole(AriaRole.Button, new() { Name = $"Open {epic.Title}" }).ClickAsync();
            await Expect(OutlineRow(page, feature.Title)).ToHaveAttributeAsync("aria-level", "2");
            await Outline(page).GetByRole(AriaRole.Button, new() { Name = $"Open {feature.Title}" }).ClickAsync();
            await Expect(OutlineRow(page, story.Title)).ToHaveAttributeAsync("aria-level", "3");
            await Expect(OutlineRow(page, story.Title)).ToContainTextAsync("3 pts");

            await page.ReloadAsync();
            await Expect(OutlineRow(page, story.Title)).ToBeVisibleAsync();

            await Outline(page).GetByRole(AriaRole.Button, new() { Name = "Collapse all", Exact = true }).ClickAsync();
            await Expect(OutlineRow(page, feature.Title)).ToHaveCountAsync(0);
            await Outline(page).GetByRole(AriaRole.Button, new() { Name = "Expand all", Exact = true }).ClickAsync();
            await Expect(OutlineRow(page, story.Title)).ToBeVisibleAsync();

            await OutlineRow(page, story.Title).ClickAsync();
            await page.WaitForURLAsync($"**/cards/{story.ProjectKey}-{story.Number}");
        });
    }

    /// <summary>
    /// The outline is a tree grid: the arrows move between rows, Right opens a row and Left closes
    /// it or steps out to the row holding it.
    /// </summary>
    [Fact]
    public async Task TheOutlineIsWalkedWithTheArrowKeys()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var (epic, feature, _, _) = await NestedAsync(project);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheOutlineIsWalkedWithTheArrowKeys), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/containers");
            var epicRow = OutlineRow(page, epic.Title);
            await epicRow.FocusAsync();

            await page.Keyboard.PressAsync("ArrowRight");
            await Expect(epicRow).ToHaveAttributeAsync("aria-expanded", "true");
            await page.Keyboard.PressAsync("ArrowDown");
            await Expect(OutlineRow(page, feature.Title)).ToBeFocusedAsync();
            await page.Keyboard.PressAsync("ArrowLeft");
            await Expect(epicRow).ToBeFocusedAsync();
            await page.Keyboard.PressAsync("ArrowLeft");
            await Expect(epicRow).ToHaveAttributeAsync("aria-expanded", "false");
            await Expect(OutlineRow(page, feature.Title)).ToHaveCountAsync(0);
        });
    }

    /// <summary>
    /// A search keeps the containers above a match on screen, muted, and opens the way down to it.
    /// </summary>
    [Fact]
    public async Task ASearchShowsAMatchInsideTheContainersAboveIt()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var (epic, feature, _, loose) = await NestedAsync(project);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASearchShowsAMatchInsideTheContainersAboveIt), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/containers");
            await page.GetByRole(AriaRole.Main).GetByPlaceholder("Search containers").FillAsync(feature.Title);

            await Expect(OutlineRow(page, feature.Title)).ToHaveAttributeAsync("aria-level", "2");
            await Expect(OutlineRow(page, epic.Title)).ToHaveCSSAsync("opacity", "0.55");
            await Expect(OutlineRow(page, loose.Title)).ToHaveCountAsync(0);
        });
    }

    /// <summary>
    /// A feature dragged onto an epic goes into it, the epic opens to show it, and the move can be
    /// undone from the notice it leaves.
    /// </summary>
    [Fact]
    public async Task AFeatureDraggedOntoAnEpicGoesIntoItAndComesBackOnUndo()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var (epic, _, _, loose) = await NestedAsync(project);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AFeatureDraggedOntoAnEpicGoesIntoItAndComesBackOnUndo), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/containers");
            await OutlineRow(page, loose.Title).DragToAsync(OutlineRow(page, epic.Title));

            await Expect(page.GetByText($"{loose.Title} moved into {epic.Title}.")).ToBeVisibleAsync();
            await Expect(OutlineRow(page, epic.Title)).ToHaveAttributeAsync("aria-expanded", "true");
            await Expect(OutlineRow(page, loose.Title)).ToHaveAttributeAsync("aria-level", "2");
            Assert.Equal(epic.Id, (await _seed.GetCardAsync(loose.Id)).ParentId);

            await page.GetByRole(AriaRole.Button, new() { Name = "Undo", Exact = true }).ClickAsync();
            await Expect(OutlineRow(page, loose.Title)).ToHaveAttributeAsync("aria-level", "1");
        });

        Assert.Null((await _seed.GetCardAsync(loose.Id)).ParentId);
    }

    /// <summary>
    /// While a row in a container is dragged, the outline's header becomes the place to drop it
    /// out of its container. Rows that cannot take it dim: a feature holds no epic.
    /// </summary>
    [Fact]
    public async Task ARowDroppedOnTheHeaderLeavesItsContainer()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var (epic, feature, _, loose) = await NestedAsync(project);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ARowDroppedOnTheHeaderLeavesItsContainer), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/containers");

            // An epic lifted: the loose feature cannot hold it.
            var epicBox = (await OutlineRow(page, epic.Title).BoundingBoxAsync())!;
            // On the grip, clear of the row's checkbox.
            await page.Mouse.MoveAsync(epicBox.X + 66, epicBox.Y + epicBox.Height / 2);
            await page.Mouse.DownAsync();
            await page.Mouse.MoveAsync(epicBox.X + 86, epicBox.Y + epicBox.Height / 2 + 30, new() { Steps = 5 });
            await Expect(OutlineRow(page, loose.Title)).ToHaveCSSAsync("opacity", "0.35");
            await page.Keyboard.PressAsync("Escape");
            await page.Mouse.UpAsync();
            await Expect(OutlineRow(page, loose.Title)).ToHaveCSSAsync("opacity", "1");

            await Outline(page).GetByRole(AriaRole.Button, new() { Name = $"Open {epic.Title}" }).ClickAsync();
            var header = Outline(page).GetByRole(AriaRole.Row).First;
            await OutlineRow(page, feature.Title).DragToAsync(header);

            await Expect(page.GetByText($"{feature.Title} moved out of its container.")).ToBeVisibleAsync();
            await Expect(OutlineRow(page, feature.Title)).ToHaveAttributeAsync("aria-level", "1");
        });

        Assert.Null((await _seed.GetCardAsync(feature.Id)).ParentId);
    }

    /// <summary>
    /// An epic is created from the page's "New", then broken into a feature and the feature into a
    /// story, each typed into the last row of the container it goes in, without leaving the page.
    /// </summary>
    [Fact]
    public async Task AnEpicIsCreatedAndBrokenDownOnThePage()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var word = Seed.Unique();
        var (epic, feature, story) = ($"Epic {word}", $"Feature {word}", $"Story {word}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AnEpicIsCreatedAndBrokenDownOnThePage), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/containers");
            var main = page.GetByRole(AriaRole.Main);
            await main.GetByRole(AriaRole.Button, new() { Name = "New", Exact = true }).ClickAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "New Epic", Exact = true }).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "New Epic" });
            await dialog.GetByLabel("Title").FillAsync(epic);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();
            await Expect(dialog).ToHaveCountAsync(0);

            await Outline(page).GetByRole(AriaRole.Button, new() { Name = $"Open {epic}" }).ClickAsync();
            var addToEpic = Outline(page).GetByRole(AriaRole.Textbox, new() { Name = $"Add to {epic}" });
            await addToEpic.FillAsync(feature);
            await addToEpic.PressAsync("Enter");
            await Expect(OutlineRow(page, feature)).ToHaveAttributeAsync("aria-level", "2");
            await Expect(addToEpic).ToHaveValueAsync("");

            await Outline(page).GetByRole(AriaRole.Button, new() { Name = $"Open {feature}" }).ClickAsync();
            await Outline(page).GetByRole(AriaRole.Combobox, new() { Name = $"Type of what to add to {feature}" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Story", Exact = true }).ClickAsync();
            var addToFeature = Outline(page).GetByRole(AriaRole.Textbox, new() { Name = $"Add to {feature}" });
            await addToFeature.FillAsync(story);
            await addToFeature.PressAsync("Enter");
            await Expect(OutlineRow(page, story)).ToHaveAttributeAsync("aria-level", "3");
            await Expect(OutlineRow(page, story)).ToContainTextAsync("Story");
        });
    }

    private static async Task ChooseTypeAsync(IPage page, string type)
    {
        await page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Combobox, new() { Name = "Type" }).ClickAsync();
        await page.GetByRole(AriaRole.Option, new() { Name = type, Exact = true }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Listbox)).ToBeHiddenAsync();
    }
}
