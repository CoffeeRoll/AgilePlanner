using System;
using System.IO;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// Reports: a sprint's figures, its charts, and its export.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class ReportsTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    /// <summary>
    /// A running sprint, started three days ago, with three points of open work and two of
    /// finished work.
    /// </summary>
    private async Task<(ProjectDto Project, SprintDto Sprint, CardDto Open, CardDto Done)> SprintUnderwayAsync()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var start = DateTime.UtcNow.Date.AddDays(-3);
        var sprint = await _seed.SprintAsync(project, $"Sprint {Seed.Unique()}", start, start.AddDays(14));
        var open = await _seed.CardAsync(project, $"Open {Seed.Unique()}", c => { c.SprintId = sprint.Id; c.StoryPoints = 3; });
        var done = await _seed.CardAsync(project, $"Done {Seed.Unique()}", c => { c.SprintId = sprint.Id; c.StoryPoints = 2; });
        await _seed.SendAsync(System.Net.Http.HttpMethod.Post, $"/api/v1/sprints/{sprint.Id}/activate");
        await _seed.SetStateAsync(done.Id, "Closed");
        return (project, await _seed.GetSprintAsync(sprint.Id), open, done);
    }

    private static ILocator Figure(ILocator main, string caption) =>
        main.GetByText(caption, new() { Exact = true }).Locator("..").GetByRole(AriaRole.Heading);

    [Fact]
    public async Task ASprintsReportGivesItsFiguresAndItsWork()
    {
        var (project, sprint, open, done) = await SprintUnderwayAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ASprintsReportGivesItsFiguresAndItsWork), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/reports");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Combobox, new() { Name = "Sprint" })).ToContainTextAsync($"{sprint.Name} (active)");

            await Expect(Figure(main, "Committed")).ToHaveTextAsync("5 pts");
            await Expect(Figure(main, "Completed")).ToHaveTextAsync("2 pts");
            await Expect(Figure(main, "Remaining")).ToHaveTextAsync("3 pts");
            await Expect(Figure(main, "Progress")).ToHaveTextAsync("40%");

            await Expect(main.GetByRole(AriaRole.Row).Filter(new() { HasText = done.Title })).ToHaveCountAsync(1);
            await Expect(main.GetByText("Not completed (1)")).ToBeVisibleAsync();
            await Expect(main.GetByText(open.Title)).ToBeVisibleAsync();

            // The same figures counted in tasks.
            await main.GetByRole(AriaRole.Group, new() { Name = "Chart measure" })
                .GetByRole(AriaRole.Button, new() { Name = "Tasks", Exact = true }).ClickAsync();
            await Expect(Figure(main, "Committed")).ToHaveTextAsync("2 tasks");
            await Expect(Figure(main, "Completed")).ToHaveTextAsync("1 tasks");
        });
    }

    [Fact]
    public async Task ASprintsReportExportsAsCsv()
    {
        var (project, sprint, open, done) = await SprintUnderwayAsync();
        var browser = await api.BrowserAsync();
        string? csv = null;

        await browser.RunAsync(nameof(ASprintsReportExportsAsCsv), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/reports");
            await Expect(page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Combobox, new() { Name = "Sprint" }))
                .ToContainTextAsync(sprint.Name);

            var download = await page.RunAndWaitForDownloadAsync(() =>
                page.GetByRole(AriaRole.Button, new() { Name = "Export CSV", Exact = true }).ClickAsync());
            Assert.EndsWith("-report.csv", download.SuggestedFilename);
            // Read while the session is open: Playwright deletes a download when it closes.
            csv = await File.ReadAllTextAsync(await download.PathAsync(), TestContext.Current.CancellationToken);
        });

        Assert.Contains("Sprint report", csv);
        Assert.Contains(sprint.Name, csv);
        Assert.Contains(open.Title, csv);
        Assert.Contains(done.Title, csv);
    }

    /// <summary>
    /// Velocity charts completed sprints, so it waits for the first one.
    /// </summary>
    [Fact]
    public async Task VelocityChartsCompletedSprints()
    {
        var (project, sprint, _, _) = await SprintUnderwayAsync();
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(VelocityChartsCompletedSprints), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/reports");
            var main = page.GetByRole(AriaRole.Main);
            await main.GetByRole(AriaRole.Tab, new() { Name = "Velocity", Exact = true }).ClickAsync();
            await Expect(main.GetByText("Velocity appears once at least one sprint has been completed.")).ToBeVisibleAsync();

            await _seed.CompleteSprintAsync(sprint.Id);
            await page.ReloadAsync();
            await main.GetByRole(AriaRole.Tab, new() { Name = "Velocity", Exact = true }).ClickAsync();

            await Expect(main.GetByText("Committed points by completed sprint")).ToBeVisibleAsync();
            await Expect(main.GetByText("Velocity appears once at least one sprint has been completed.")).ToHaveCountAsync(0);
        });
    }
}
