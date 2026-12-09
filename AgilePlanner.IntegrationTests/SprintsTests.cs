using System;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;
using Account = AgilePlanner.IntegrationTests.WebBrowser.Account;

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

    /// <summary>
    /// A row's pencil edits its sprint where it is, without opening the sprint's page.
    /// </summary>
    [Fact]
    public async Task ASprintIsEditedFromItsRowInTheList()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var sprint = await _seed.SprintAsync(project, $"Before {Seed.Unique()}");
        var renamed = $"After {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASprintIsEditedFromItsRowInTheList), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/sprints");
            await page.GetByRole(AriaRole.Button, new() { Name = $"Edit {sprint.Name}", Exact = true }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Edit sprint" });
            await dialog.GetByLabel("Name").FillAsync(renamed);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(Row(page, renamed)).ToBeVisibleAsync();
            Assert.EndsWith($"/projects/{project.Id}/sprints", new Uri(page.Url).AbsolutePath);
        });

        Assert.Equal(renamed, (await _seed.GetSprintAsync(sprint.Id)).Name);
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

    /// <summary>
    /// "New sprint" offers the next sprint in the series: the next name, from the day after the last
    /// one ends, as long as it was. Dates over the last one's are flagged, and do not stop it.
    /// </summary>
    [Fact]
    public async Task ANewSprintFollowsTheLastOne()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var series = $"Run {Seed.Unique()}";
        // Two weeks ending tomorrow, first and last day counted, so the next sprint is offered from
        // the day after for two weeks more.
        var today = DateTime.UtcNow.Date;
        var last = await _seed.SprintAsync(project, $"{series} 7", today.AddDays(-12), today.AddDays(1));
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ANewSprintFollowsTheLastOne), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/sprints");
            await page.GetByRole(AriaRole.Button, new() { Name = "New sprint", Exact = true }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "New sprint" });
            var start = dialog.GetByLabel("Start date");
            await Expect(dialog.GetByLabel("Name")).ToHaveValueAsync($"{series} 8");
            await Expect(start).ToHaveValueAsync(today.AddDays(2).ToString("yyyy-MM-dd"));
            await Expect(dialog.GetByLabel("End date")).ToHaveValueAsync(today.AddDays(15).ToString("yyyy-MM-dd"));
            await Expect(dialog).ToContainTextAsync("2 weeks");

            await start.FillAsync(today.ToString("yyyy-MM-dd"));
            await Expect(dialog).ToContainTextAsync("These dates overlap another sprint:");
            await Expect(dialog).ToContainTextAsync(last.Name);

            await start.FillAsync(today.AddDays(2).ToString("yyyy-MM-dd"));
            await Expect(dialog).Not.ToContainTextAsync("overlap");
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();

            await Expect(dialog).ToHaveCountAsync(0);
            await Expect(Row(page, $"{series} 8")).ToContainTextAsync("Planned");
        });
    }

    /// <summary>
    /// "Plan several..." lays out a run of sprints after the last one, each as long as it was, shows
    /// them before creating them, and creates them all at once.
    /// </summary>
    [Fact]
    public async Task SeveralSprintsArePlannedBackToBack()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var series = $"Run {Seed.Unique()}";
        var today = DateTime.UtcNow.Date;
        await _seed.SprintAsync(project, $"{series} 3", today.AddDays(-13), today);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(SeveralSprintsArePlannedBackToBack), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/sprints");
            await page.GetByRole(AriaRole.Button, new() { Name = "More ways to create sprints" }).ClickAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Plan several" }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Plan sprints" });
            await Expect(dialog.GetByLabel("First start")).ToHaveValueAsync(today.AddDays(1).ToString("yyyy-MM-dd"));
            await Expect(dialog.GetByRole(AriaRole.Combobox, new() { Name = "Length" })).ToHaveTextAsync("2 weeks");
            await dialog.GetByRole(AriaRole.Combobox, new() { Name = "How many" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "3", Exact = true }).ClickAsync();

            var preview = dialog.GetByRole(AriaRole.List, new() { Name = "Sprints to create" });
            await Expect(preview.GetByRole(AriaRole.Listitem)).ToHaveCountAsync(3);
            await Expect(preview).ToContainTextAsync($"{series} 4");
            await Expect(preview).ToContainTextAsync($"{series} 6");
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Create 3 sprints" }).ClickAsync();

            await Expect(dialog).ToHaveCountAsync(0);
            foreach (var n in new[] { 4, 5, 6 })
            {
                await Expect(Row(page, $"{series} {n}")).ToContainTextAsync("Planned");
            }
        });
    }

    /// <summary>
    /// Creating sprints is a project admin's, on this page as on the planning page and the server.
    /// A member sees the sprints and no way to make one.
    /// </summary>
    [Fact]
    public async Task AMemberSeesTheSprintsButCannotCreateOne()
    {
        const int memberRole = 0;
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var planned = await _seed.SprintAsync(project, $"Planned {Seed.Unique()}");
        await _seed.AddMemberAsync(project, Account.Alice, memberRole);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AMemberSeesTheSprintsButCannotCreateOne), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/sprints");
            await Expect(Row(page, planned.Name)).ToContainTextAsync("Planned");
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "New sprint" })).ToHaveCountAsync(0);
        }, Account.Alice);
    }
}
