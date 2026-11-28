using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The Epics page, which lists a project's epics with their progress, and an epic's own page. The
/// old /epics routes lead to the Epic level's page and the container page.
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
            await page.GetByRole(AriaRole.Button, new() { Name = "Table view", Exact = true }).ClickAsync();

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
    /// Features have a page of their own in the navigation, where several are picked and moved
    /// into an epic together.
    /// </summary>
    [Fact]
    public async Task FeaturesPickedOnTheirPageMoveIntoAnEpicTogether()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var epic = await _seed.EpicAsync(project, $"Epic {Seed.Unique()}");
        var first = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Feature);
        var second = await _seed.CardAsync(project, $"Feature {Seed.Unique()}", c => c.Type = (int)Seed.CardType.Feature);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(FeaturesPickedOnTheirPageMoveIntoAnEpicTogether), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}");
            await page.GetByRole(AriaRole.Navigation).GetByRole(AriaRole.Link, new() { Name = "Features", Exact = true }).ClickAsync();
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByRole(AriaRole.Heading, new() { Name = "Features", Exact = true })).ToBeVisibleAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Table view", Exact = true }).ClickAsync();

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
}
