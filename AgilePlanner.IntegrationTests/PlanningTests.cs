using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The planning page: the backlog, sprints and epics, and moving work between them.
/// </summary>
/// <remarks>
/// Each bucket (the backlog, a sprint, an epic) is a group named for what it holds, which is how
/// a screen reader tells them apart and how these find one. The projects are Scrum projects, which
/// plan in sprints.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class PlanningTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static ILocator Bucket(IPage page, string name) =>
        page.GetByRole(AriaRole.Group, new() { Name = name, Exact = true });

    private static Task OpenAsync(IPage page, ProjectDto project) =>
        page.GotoAsync($"/projects/{project.Id}");

    /// <summary>
    /// Switches the planning page to a layout from its menu.
    /// </summary>
    private static async Task ChooseLayoutAsync(IPage page, string name)
    {
        await page.GetByRole(AriaRole.Button, new() { Name = "Planning layout", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Menuitem, new() { Name = name, Exact = true }).ClickAsync();
    }

    private static Task ExpandAsync(ILocator bucket) =>
        bucket.GetByRole(AriaRole.Button, new() { Name = "Expand", Exact = true }).ClickAsync();

    [Fact]
    public async Task AnItemAddedToTheBacklogIsListedThere()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var title = $"Backlog item {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AnItemAddedToTheBacklogIsListedThere), async page =>
        {
            await OpenAsync(page, project);
            await page.GetByRole(AriaRole.Button, new() { Name = "Add a backlog item", Exact = true }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Add an item" });
            await dialog.GetByLabel("Title").FillAsync(title);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(Bucket(page, "Backlog").GetByText(title)).ToBeVisibleAsync();
        });
    }

    [Fact]
    public async Task ASprintNamedOnThePlanningPageIsAdded()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var name = $"Sprint {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASprintNamedOnThePlanningPageIsAdded), async page =>
        {
            await OpenAsync(page, project);
            var field = page.GetByPlaceholder("New sprint name");
            await field.FillAsync(name);
            await field.PressAsync("Enter");

            await Expect(Bucket(page, name)).ToBeVisibleAsync();
            await Expect(field).ToHaveValueAsync("");
        });

        var sprints = await _seed.SendAsync<SprintDto[]>(HttpMethod.Get, $"/api/v1/sprints?projectId={project.Id}");
        var sprint = Assert.Single(sprints);
        Assert.Equal((name, (int)Seed.SprintStatus.Planned), (sprint.Name, sprint.Status));
    }

    [Fact]
    public async Task AnItemDraggedIntoASprintIsPlannedInIt()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var sprint = await _seed.SprintAsync(project, $"Sprint {Seed.Unique()}");
        var card = await _seed.CardAsync(project, $"Planned {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AnItemDraggedIntoASprintIsPlannedInIt), async page =>
        {
            await OpenAsync(page, project);
            await Bucket(page, "Backlog").GetByText(card.Title).DragToAsync(Bucket(page, sprint.Name));

            // A sprint starts collapsed; it takes a drop all the same.
            await ExpandAsync(Bucket(page, sprint.Name));
            await Expect(Bucket(page, sprint.Name).GetByText(card.Title)).ToBeVisibleAsync();
            await Expect(Bucket(page, "Backlog").GetByText(card.Title)).ToHaveCountAsync(0);
        });

        Assert.Equal(sprint.Id, (await _seed.GetCardAsync(card.Id)).SprintId);
    }

    /// <summary>
    /// A sprint needs dates to run. Activating one without them opens its editor, filled with a
    /// two-week default, and saving that activates it.
    /// </summary>
    [Fact]
    public async Task ASprintWithoutDatesIsGivenThemAsItIsActivated()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var sprint = await _seed.SprintAsync(project, $"Sprint {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASprintWithoutDatesIsGivenThemAsItIsActivated), async page =>
        {
            await OpenAsync(page, project);
            var bucket = Bucket(page, sprint.Name);
            await bucket.GetByRole(AriaRole.Button, new() { Name = "Activate", Exact = true }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Edit sprint" });
            await Expect(dialog.GetByText("Start and end dates are required before this sprint can be activated."))
                .ToBeVisibleAsync();
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(bucket.GetByText("Active", new() { Exact = true })).ToBeVisibleAsync();
            await Expect(bucket.GetByRole(AriaRole.Button, new() { Name = "Complete", Exact = true })).ToBeVisibleAsync();
        });

        var saved = await _seed.GetSprintAsync(sprint.Id);
        Assert.True(saved.IsActive);
        Assert.NotNull(saved.StartDate);
        Assert.NotNull(saved.EndDate);
    }

    /// <summary>
    /// Completing a sprint says what happens to its work before it happens: the finished work is
    /// archived with it, and the unfinished work goes back to the backlog.
    /// </summary>
    [Fact]
    public async Task CompletingASprintSendsItsUnfinishedWorkBackToTheBacklog()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var sprint = await _seed.ActiveSprintAsync(project, $"Sprint {Seed.Unique()}");
        var unfinished = await _seed.CardAsync(project, $"Unfinished {Seed.Unique()}", c => c.SprintId = sprint.Id);
        var finished = await _seed.CardAsync(project, $"Finished {Seed.Unique()}", c => c.SprintId = sprint.Id);
        await _seed.SetStateAsync(finished.Id, "Closed");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(CompletingASprintSendsItsUnfinishedWorkBackToTheBacklog), async page =>
        {
            await OpenAsync(page, project);
            await Bucket(page, sprint.Name).GetByRole(AriaRole.Button, new() { Name = "Complete", Exact = true }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = $"Complete \u201c{sprint.Name}\u201d?" });
            await Expect(dialog).ToContainTextAsync("1 completed item (0 pts) will be archived with this sprint.");
            await Expect(dialog).ToContainTextAsync("1 unfinished item (0 pts) will return to the backlog for re-planning.");
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Complete sprint", Exact = true }).ClickAsync();

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(Bucket(page, sprint.Name)).ToHaveCountAsync(0);
            await Expect(Bucket(page, "Backlog").GetByText(unfinished.Title)).ToBeVisibleAsync();
        });

        Assert.Equal((int)Seed.SprintStatus.Completed, (await _seed.GetSprintAsync(sprint.Id)).Status);
        Assert.Null((await _seed.GetCardAsync(unfinished.Id)).SprintId);
        Assert.Equal(sprint.Id, (await _seed.GetCardAsync(finished.Id)).SprintId);
    }

    [Fact]
    public async Task AnEpicMadeOnThePlanningPageTakesAnItemDraggedIntoIt()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var card = await _seed.CardAsync(project, $"Grouped {Seed.Unique()}");
        var epic = $"Epic {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AnEpicMadeOnThePlanningPageTakesAnItemDraggedIntoIt), async page =>
        {
            await OpenAsync(page, project);
            // The page shows two of its three columns until asked for the third.
            await ChooseLayoutAsync(page, "Sprints and Epics");
            var field = page.GetByPlaceholder("New Epic title");
            await field.FillAsync(epic);
            await field.PressAsync("Enter");
            await Expect(Bucket(page, epic)).ToBeVisibleAsync();

            await Bucket(page, "Backlog").GetByText(card.Title).DragToAsync(Bucket(page, epic));

            await ExpandAsync(Bucket(page, epic));
            await Expect(Bucket(page, epic).GetByText(card.Title)).ToBeVisibleAsync();
        });

        Assert.Equal(epic, (await _seed.GetCardAsync(card.Id)).EpicTitle);
    }

    /// <summary>
    /// A plannable container dragged onto a sprint plans the open work in it, after a preview of
    /// what moves. The container itself stays out of the sprint.
    /// </summary>
    [Fact]
    public async Task AFeatureDraggedOntoASprintPlansTheWorkInIt()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var sprint = await _seed.SprintAsync(project, $"Sprint {Seed.Unique()}");
        var feature = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Feature);
        var story = await _seed.CardAsync(project, $"Story {Seed.Unique()}", c =>
        {
            c.Type = (int)Seed.CardType.Story;
            c.ParentId = feature.Id;
        });
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AFeatureDraggedOntoASprintPlansTheWorkInIt), async page =>
        {
            await OpenAsync(page, project);
            await ChooseLayoutAsync(page, "Plan Features");
            var handle = Bucket(page, feature.Title)
                .GetByRole(AriaRole.Img, new() { Name = "Drag onto a sprint to plan the open work in it, or into a container to move it" });
            await handle.DragToAsync(Bucket(page, sprint.Name));

            var preview = page.GetByRole(AriaRole.Dialog, new() { Name = $"Plan {feature.Title} into {sprint.Name}" });
            await Expect(preview.GetByText(story.Title)).ToBeVisibleAsync();
            await preview.GetByRole(AriaRole.Button, new() { Name = "Plan", Exact = true }).ClickAsync();
            await Expect(preview).ToBeHiddenAsync();

            await ExpandAsync(Bucket(page, sprint.Name));
            await Expect(Bucket(page, sprint.Name).GetByText(story.Title)).ToBeVisibleAsync();
        });

        Assert.Equal(sprint.Id, (await _seed.GetCardAsync(story.Id)).SprintId);
        Assert.Null((await _seed.GetCardAsync(feature.Id)).SprintId);
    }

    /// <summary>
    /// The Breakdown layout puts epics beside features, and a feature in no epic is dragged from
    /// the "No Epic" bucket into one.
    /// </summary>
    [Fact]
    public async Task AFeatureInNoEpicIsDraggedIntoAnEpic()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var epic = await _seed.EpicAsync(project, $"Epic {Seed.Unique()}");
        var feature = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Feature);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AFeatureInNoEpicIsDraggedIntoAnEpic), async page =>
        {
            await OpenAsync(page, project);
            await ChooseLayoutAsync(page, "Breakdown");

            await Bucket(page, "No Epic").GetByText(feature.Title).DragToAsync(Bucket(page, epic.Title));

            await ExpandAsync(Bucket(page, epic.Title));
            await Expect(Bucket(page, epic.Title).GetByText(feature.Title)).ToBeVisibleAsync();
        });

        Assert.Equal(epic.Id, (await _seed.GetCardAsync(feature.Id)).ParentId);
    }

    /// <summary>
    /// With every feature in an epic there is no "No Epic" bucket. It appears while a feature is
    /// dragged out of its epic, and the feature dropped on it is in no epic.
    /// </summary>
    [Fact]
    public async Task AFeatureDraggedOutOfItsEpicIsInNoEpic()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var feature = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Feature);
        var epic = await _seed.EpicAsync(project, $"Epic {Seed.Unique()}", feature);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AFeatureDraggedOutOfItsEpicIsInNoEpic), async page =>
        {
            await OpenAsync(page, project);
            await ChooseLayoutAsync(page, "Breakdown");
            await ExpandAsync(Bucket(page, epic.Title));
            var noEpic = Bucket(page, "No Epic");
            await Expect(noEpic).ToHaveCountAsync(0);

            // By hand rather than with DragToAsync, which waits for its target before the drag
            // starts, and this target appears only once it has. Hovering first waits for the row to
            // take the press: the bucket opens over 200ms with its rows clipped, and a press before
            // then lands on the bucket around the row and drags nothing.
            var title = Bucket(page, epic.Title).GetByText(feature.Title);
            await title.HoverAsync();
            var row = await title.BoundingBoxAsync();
            await page.Mouse.MoveAsync(row!.X + 10, row.Y + row.Height / 2);
            await page.Mouse.DownAsync();
            await page.Mouse.MoveAsync(row.X + 10, row.Y + row.Height / 2 + 20, new() { Steps = 4 });
            await Expect(noEpic).ToBeVisibleAsync();
            var target = await noEpic.BoundingBoxAsync();
            await page.Mouse.MoveAsync(target!.X + target.Width / 2, target.Y + target.Height / 2, new() { Steps = 8 });
            await page.Mouse.UpAsync();

            await Expect(noEpic.GetByText(feature.Title)).ToBeVisibleAsync();
        });

        Assert.Null((await _seed.GetCardAsync(feature.Id)).ParentId);
    }

    /// <summary>
    /// In an epic, a feature with nothing in it lines up with the story beside it: with nothing to
    /// open it has no arrow, and no space is kept for one.
    /// </summary>
    [Fact]
    public async Task AFeatureWithNothingInItLinesUpWithTheWorkBesideIt()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var feature = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Feature);
        var story = await _seed.CardAsync(project, $"Story {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Story);
        var epic = await _seed.EpicAsync(project, $"Epic {Seed.Unique()}", feature, story);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AFeatureWithNothingInItLinesUpWithTheWorkBesideIt), async page =>
        {
            await OpenAsync(page, project);
            await ChooseLayoutAsync(page, "Breakdown");
            var bucket = Bucket(page, epic.Title);
            await ExpandAsync(bucket);

            // The type chips, which start each row.
            var featureChip = await bucket.GetByText("Feature", new() { Exact = true }).BoundingBoxAsync();
            var storyChip = await bucket.GetByText("Story", new() { Exact = true }).BoundingBoxAsync();
            Assert.Equal(storyChip!.X, featureChip!.X);
        });
    }

    /// <summary>
    /// A column taken out on the page applies at once, and the columns left are saved as a layout
    /// of the user's own.
    /// </summary>
    [Fact]
    public async Task ColumnsChangedOnThePageAreSavedAsALayout()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var name = $"Mine {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ColumnsChangedOnThePageAreSavedAsALayout), async page =>
        {
            await OpenAsync(page, project);
            await page.GetByRole(AriaRole.Button, new() { Name = "Backlog column", Exact = true }).ClickAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Remove column", Exact = true }).ClickAsync();
            await Expect(Bucket(page, "Backlog")).ToHaveCountAsync(0);

            await page.GetByRole(AriaRole.Button, new() { Name = "Save as new layout\u2026", Exact = true }).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Save these columns as a layout" });
            await dialog.GetByLabel("Name").FillAsync(name);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Planning layout", Exact = true })).ToContainTextAsync(name);
        });

        var layouts = await _seed.SendAsync<PlanningLayoutDto[]>(HttpMethod.Get, $"/api/v1/projects/{project.Id}/planning-layouts");
        var saved = Assert.Single(layouts, l => l.Name == name);
        Assert.Equal(["sprints"], saved.Columns.Select(c => c.Kind));
        // Personal layouts follow the user everywhere, so this one is not left for the next run.
        await _seed.SendAsync(HttpMethod.Delete, $"/api/v1/planning-layouts/{saved.Id}");
    }

    /// <summary>
    /// Completed work is hidden by default, and the switch brings it back.
    /// </summary>
    [Fact]
    public async Task CompletedWorkIsHiddenUntilAskedFor()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var open = await _seed.CardAsync(project, $"Open {Seed.Unique()}");
        var done = await _seed.CardAsync(project, $"Done {Seed.Unique()}");
        await _seed.SetStateAsync(done.Id, "Closed");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(CompletedWorkIsHiddenUntilAskedFor), async page =>
        {
            await OpenAsync(page, project);
            var backlog = Bucket(page, "Backlog");
            await Expect(backlog.GetByText(open.Title)).ToBeVisibleAsync();
            await Expect(backlog.GetByText(done.Title)).ToHaveCountAsync(0);

            await page.GetByRole(AriaRole.Switch, new() { Name = "Hide completed" }).ClickAsync();

            await Expect(backlog.GetByText(done.Title)).ToBeVisibleAsync();
            await Expect(backlog.GetByText(open.Title)).ToBeVisibleAsync();
        });
    }
}
