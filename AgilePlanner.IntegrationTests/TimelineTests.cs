using System;
using System.Threading.Tasks;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The timeline: a project's dated work laid out over time, and where it is turned off.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class TimelineTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    /// <summary>
    /// A dated epic is a bar on the timeline, and opens in the card editor; an undated one waits
    /// to be scheduled.
    /// </summary>
    [Fact]
    public async Task DatedWorkIsOnTheTimelineAndUndatedWorkWaitsForDates()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var today = DateTime.UtcNow.Date;
        var dated = await _seed.CardAsync(project, $"Dated {Seed.Unique()}", c =>
        {
            c.Type = (int)Seed.CardType.Epic;
            c.StartDate = today;
            c.DueDate = today.AddDays(10);
        });
        var undated = await _seed.CardAsync(project, $"Undated {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Epic);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(DatedWorkIsOnTheTimelineAndUndatedWorkWaitsForDates), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/timeline");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByText(dated.Title).First).ToBeVisibleAsync();
            await Expect(main.GetByText(undated.Title).First).ToBeVisibleAsync();
            await Expect(main.GetByText("+ Schedule").First).ToBeVisibleAsync();

            await main.GetByText(dated.Title).First.ClickAsync();
            await Expect(page.GetByRole(AriaRole.Dialog).GetByLabel("Title", new() { Exact = true }))
                .ToHaveValueAsync(dated.Title);
        });
    }

    /// <summary>
    /// An epic with no dates of its own is drawn where its work falls and takes those dates in one
    /// click, and the depth control hides and shows the work under it. The feature in it has dates,
    /// and its story falls inside them, so the epic is the only row offering its work's dates.
    /// </summary>
    [Fact]
    public async Task AnUndatedEpicIsDrawnFromItsWorkAndTakesItsDates()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var today = DateTime.UtcNow.Date;
        var epic = await _seed.CardAsync(project, $"Epic {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Epic);
        var feature = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c =>
        {
            c.Type = (int)Seed.CardType.Feature;
            c.ParentId = epic.Id;
            c.StartDate = today.AddDays(1);
            c.DueDate = today.AddDays(8);
        });
        var story = await _seed.CardAsync(project, $"Story {Seed.Unique()}", c =>
        {
            c.Type = (int)Seed.CardType.Story;
            c.ParentId = feature.Id;
            c.StartDate = today.AddDays(2);
            c.DueDate = today.AddDays(6);
        });
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AnUndatedEpicIsDrawnFromItsWorkAndTakesItsDates), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/timeline");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByText(story.Title).First).ToBeVisibleAsync();

            await main.GetByRole(AriaRole.Button, new() { Name = "Epics", Exact = true }).ClickAsync();
            await Expect(main.GetByText(story.Title)).ToHaveCountAsync(0);
            await main.GetByRole(AriaRole.Button, new() { Name = "+ Work", Exact = true }).ClickAsync();
            await Expect(main.GetByText(story.Title).First).ToBeVisibleAsync();

            await main.GetByRole(AriaRole.Button, new() { Name = "Set dates from work", Exact = true }).ClickAsync();
            await Expect(main.GetByRole(AriaRole.Button, new() { Name = "Set dates from work", Exact = true })).ToHaveCountAsync(0);
        });

        var dated = await _seed.GetCardAsync(epic.Id);
        Assert.Equal((today.AddDays(1), today.AddDays(8)), (dated.StartDate?.Date, dated.DueDate?.Date));
    }

    /// <summary>
    /// A Kanban project has no timeline unless it is turned on, and its admin is told where.
    /// </summary>
    [Fact]
    public async Task AProjectWithoutATimelineSaysWhereToTurnItOn()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Kanban);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AProjectWithoutATimelineSaysWhereToTurnItOn), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/timeline");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByText("The timeline is disabled for this project.", new() { Exact = false })).ToBeVisibleAsync();

            await main.GetByRole(AriaRole.Link, new() { Name = "Settings \u2192 Features" }).ClickAsync();
            await page.WaitForURLAsync(new System.Text.RegularExpressions.Regex($"/projects/{project.Id}/settings"));
        });
    }
}
