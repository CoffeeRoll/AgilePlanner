using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// Programs: projects of projects, planned on a timeline of their own, with their children's
/// progress rolled up.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class ProgramTests(AuthenticatedApi api)
{
    private const int ProgramType = 5;

    private readonly Seed _seed = new(api.Admin);

    private Task<ProjectDto> ProgramAsync() =>
        _seed.SendAsync<ProjectDto>(System.Net.Http.HttpMethod.Post, "/api/v1/projects",
            new CreateProjectDto { Name = $"E2E program {Seed.Unique()}", Type = ProgramType });

    /// <summary>
    /// A program has no backlog or board: opening it lands on its timeline.
    /// </summary>
    [Fact]
    public async Task AProgramMadeFromTheDashboardOpensOnItsTimeline()
    {
        var name = $"E2E program {Seed.Unique()}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AProgramMadeFromTheDashboardOpensOnItsTimeline), async page =>
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "New program", Exact = true }).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "New program" });
            await dialog.GetByLabel("Name").FillAsync(name);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();

            var main = page.GetByRole(AriaRole.Main);
            await main.GetByRole(AriaRole.Link, new() { Name = "Open project", Exact = true }).ClickAsync();
            await page.WaitForURLAsync(new Regex("/projects/[0-9]+/timeline$"));
            await Expect(main.GetByText("Program timeline")).ToBeVisibleAsync();
            await Expect(main.GetByText($"The master timeline for {name}.")).ToBeVisibleAsync();
        });
    }

    /// <summary>
    /// A project added to a program plans under it: an epic of the child's that belongs to one of
    /// the program's epics brings its tasks into the program's progress.
    /// </summary>
    [Fact]
    public async Task AChildProjectsWorkRollsUpToTheProgram()
    {
        var program = await ProgramAsync();
        var child = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var today = DateTime.UtcNow.Date;
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AChildProjectsWorkRollsUpToTheProgram), async page =>
        {
            await page.GotoAsync($"/projects/{program.Id}/settings");
            var main = page.GetByRole(AriaRole.Main);
            await main.GetByLabel("Add a project or program you administer").FillAsync(child.Name);
            await page.GetByRole(AriaRole.Option, new() { Name = $"{child.Key} \u00b7 {child.Name}" }).ClickAsync();
            await main.GetByRole(AriaRole.Button, new() { Name = "Add", Exact = true }).ClickAsync();
            await Expect(main.GetByText(child.Name)).ToBeVisibleAsync();

            // Planned once the child is under the program: a Program Epic, an epic of the child's
            // inside it, and two tasks in that, one done.
            var programEpic = await _seed.CardAsync(program, $"Program epic {Seed.Unique()}", c =>
            {
                c.Type = (int)Seed.CardType.ProgramEpic;
                c.StartDate = today;
                c.DueDate = today.AddDays(60);
            });
            var epic = await _seed.CardAsync(child, $"Epic {Seed.Unique()}", c =>
            {
                c.Type = (int)Seed.CardType.Epic;
                c.ProgramEpicId = programEpic.Id;
                c.StartDate = today;
                c.DueDate = today.AddDays(30);
            });
            await _seed.CardAsync(child, $"Open {Seed.Unique()}", c => c.EpicId = epic.Id);
            var done = await _seed.CardAsync(child, $"Done {Seed.Unique()}", c => c.EpicId = epic.Id);
            await _seed.SetStateAsync(done.Id, "Closed");

            await page.GotoAsync($"/projects/{program.Id}/dashboard");
            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = $"{program.Name} dashboard" })).ToBeVisibleAsync();
            await Expect(main.GetByText(programEpic.Title)).ToBeVisibleAsync();
            await Expect(main.GetByText("1/2 tasks (50%)")).ToBeVisibleAsync();
        });

        Assert.Equal(program.Id, (await _seed.GetProjectAsync(child.Id)).ParentProjectId);
    }

    [Fact]
    public async Task AProgramEpicIsPlannedOnTheProgramTimeline()
    {
        var program = await ProgramAsync();
        var title = $"Program epic {Seed.Unique()}";
        var today = DateTime.UtcNow.Date;
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AProgramEpicIsPlannedOnTheProgramTimeline), async page =>
        {
            await page.GotoAsync($"/projects/{program.Id}/timeline");
            var main = page.GetByRole(AriaRole.Main);
            await main.GetByRole(AriaRole.Button, new() { Name = "Program Epic", Exact = true }).ClickAsync();

            var dialog = page.GetByRole(AriaRole.Dialog);
            await dialog.GetByLabel("Title").FillAsync(title);
            await dialog.GetByLabel("Start date").FillAsync(today.ToString("yyyy-MM-dd"));
            await dialog.GetByLabel("Due date").FillAsync(today.AddDays(30).ToString("yyyy-MM-dd"));
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();

            await Expect(main.GetByText(title).First).ToBeVisibleAsync();
        });
    }
}
