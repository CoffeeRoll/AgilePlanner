using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The Sprints page, which lists a project's sprints with their progress, and a sprint's own page.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class SprintsTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static ILocator Row(IPage page, string name) =>
        page.GetByRole(AriaRole.Row).Filter(new() { HasText = name });

    /// <summary>
    /// A running sprint with three points of open work and two of finished work.
    /// </summary>
    private async Task<(ProjectDto Project, SprintDto Sprint, CardDto Open, CardDto Done)> RunningSprintAsync()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var sprint = await _seed.ActiveSprintAsync(project, $"Running {Seed.Unique()}");
        var open = await _seed.CardAsync(project, $"Open {Seed.Unique()}", c => { c.SprintId = sprint.Id; c.StoryPoints = 3; });
        var done = await _seed.CardAsync(project, $"Done {Seed.Unique()}", c => { c.SprintId = sprint.Id; c.StoryPoints = 2; });
        await _seed.SetStateAsync(done.Id, "Closed");
        return (project, sprint, open, done);
    }

    [Fact]
    public async Task TheListShowsLiveSprintsWithTheirProgressAndFinishedOnesOnRequest()
    {
        var (project, running, _, _) = await RunningSprintAsync();
        var planned = await _seed.SprintAsync(project, $"Planned {Seed.Unique()}");
        var finished = await _seed.ActiveSprintAsync(project, $"Finished {Seed.Unique()}");
        await _seed.CompleteSprintAsync(finished.Id);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheListShowsLiveSprintsWithTheirProgressAndFinishedOnesOnRequest), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/sprints");
            await page.GetByRole(AriaRole.Button, new() { Name = "Table view", Exact = true }).ClickAsync();

            await Expect(Row(page, running.Name)).ToContainTextAsync("Active");
            await Expect(Row(page, running.Name)).ToContainTextAsync("2/5 pts");
            await Expect(Row(page, planned.Name)).ToContainTextAsync("Planned");
            await Expect(Row(page, finished.Name)).ToHaveCountAsync(0);

            // The same progress, counted in tasks rather than points.
            await page.GetByRole(AriaRole.Button, new() { Name = "Tasks", Exact = true }).ClickAsync();
            await Expect(Row(page, running.Name)).ToContainTextAsync("1/2 tasks");

            await page.GetByRole(AriaRole.Combobox, new() { Name = "Status" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Any status", Exact = true }).ClickAsync();
            await Expect(Row(page, finished.Name)).ToContainTextAsync("Completed");
        });
    }

    [Fact]
    public async Task ASearchNarrowsTheList()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var wanted = await _seed.SprintAsync(project, $"Wanted {Seed.Unique()}");
        var other = await _seed.SprintAsync(project, $"Other {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASearchNarrowsTheList), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/sprints");
            await page.GetByRole(AriaRole.Button, new() { Name = "Table view", Exact = true }).ClickAsync();
            await Expect(Row(page, other.Name)).ToHaveCountAsync(1);

            await page.GetByPlaceholder("Search sprints\u2026").FillAsync(wanted.Name);

            await Expect(Row(page, wanted.Name)).ToHaveCountAsync(1);
            await Expect(Row(page, other.Name)).ToHaveCountAsync(0);
        });
    }

    [Fact]
    public async Task ASprintOpensToItsProgressAndContents()
    {
        var (project, sprint, open, done) = await RunningSprintAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASprintOpensToItsProgressAndContents), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/sprints");
            await page.GetByRole(AriaRole.Main).GetByText(sprint.Name, new() { Exact = true }).ClickAsync();

            await page.WaitForURLAsync($"**/projects/{project.Id}/sprints/{sprint.Id}");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = sprint.Name, Exact = true })).ToBeVisibleAsync();
            await Expect(main.GetByText("2/5 pts done")).ToBeVisibleAsync();
            await Expect(main.GetByText("Contents (2)")).ToBeVisibleAsync();
            await Expect(main.GetByText(open.Title)).ToBeVisibleAsync();
            await Expect(main.GetByText(done.Title)).ToBeVisibleAsync();

            // Any item opens in the card editor, over the sprint.
            await main.GetByText(open.Title).ClickAsync();
            await Expect(page.GetByRole(AriaRole.Dialog).GetByLabel("Title", new() { Exact = true }))
                .ToHaveValueAsync(open.Title);
        });
    }

    [Fact]
    public async Task ASprintIsRenamedFromItsOwnPage()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var sprint = await _seed.SprintAsync(project, $"Before {Seed.Unique()}");
        var renamed = $"After {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASprintIsRenamedFromItsOwnPage), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/sprints/{sprint.Id}");
            await page.GetByRole(AriaRole.Button, new() { Name = "Edit", Exact = true }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Edit sprint" });
            await dialog.GetByLabel("Name").FillAsync(renamed);
            await dialog.GetByLabel("Goal (optional)").FillAsync("A goal worth having");
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();

            await Expect(dialog).ToBeHiddenAsync();
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = renamed, Exact = true })).ToBeVisibleAsync();
            await Expect(main.GetByText("A goal worth having")).ToBeVisibleAsync();
        });

        var saved = await _seed.GetSprintAsync(sprint.Id);
        Assert.Equal((renamed, "A goal worth having"), (saved.Name, saved.Goal));
    }

    [Fact]
    public async Task ASprintIsCompletedFromItsOwnPage()
    {
        var (project, sprint, open, _) = await RunningSprintAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASprintIsCompletedFromItsOwnPage), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/sprints/{sprint.Id}");
            await page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Button, new() { Name = "Complete", Exact = true }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = $"Complete \u201c{sprint.Name}\u201d?" });
            await Expect(dialog).ToContainTextAsync("1 unfinished item (3 pts) will return to the backlog for re-planning.");
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Complete sprint", Exact = true }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
        });

        Assert.Equal((int)Seed.SprintStatus.Completed, (await _seed.GetSprintAsync(sprint.Id)).Status);
        Assert.Null((await _seed.GetCardAsync(open.Id)).SprintId);
    }
}
