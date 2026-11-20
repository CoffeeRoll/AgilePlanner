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
