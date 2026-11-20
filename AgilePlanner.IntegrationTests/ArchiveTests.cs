using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The archive: work that has left the board, and what can be brought back from it.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class ArchiveTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static string Ref(CardDto card) => $"{card.ProjectKey}-{card.Number}";

    private static ILocator Listed(IPage page, string title) =>
        page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Listitem).Filter(new() { HasText = title });

    /// <summary>
    /// Closed work is still a card, and opens on its own page; only deleted work opens read-only.
    /// </summary>
    [Fact]
    public async Task ClosedWorkIsListedAndOpensOnItsPage()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Finished {Seed.Unique()}", c => c.Description = "What was done.");
        await _seed.SetStateAsync(card.Id, "Closed");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ClosedWorkIsListedAndOpensOnItsPage), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/archive");
            await Expect(Listed(page, card.Title)).ToContainTextAsync("closed");

            await Listed(page, card.Title).GetByText(card.Title).ClickAsync();
            await page.WaitForURLAsync($"**/cards/{Ref(card)}");
            var main = page.GetByRole(AriaRole.Main);
            await Expect(main.GetByLabel("Title", new() { Exact = true })).ToHaveValueAsync(card.Title);
            await Expect(main.GetByText("What was done.")).ToBeVisibleAsync();
        });
    }

    [Fact]
    public async Task AClosedCardIsClonedBackToTheBacklog()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Again {Seed.Unique()}");
        await _seed.SetStateAsync(card.Id, "Closed");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AClosedCardIsClonedBackToTheBacklog), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/archive");
            await page.GetByRole(AriaRole.Button, new() { Name = $"Clone {Ref(card)} to the backlog", Exact = true }).ClickAsync();
            await Expect(page.GetByText($"\u201c{card.Title}\u201d cloned to the backlog.")).ToBeVisibleAsync();
        });

        var backlog = await _seed.BacklogAsync(project);
        var copy = Assert.Single(backlog, c => c.Title == card.Title && c.Id != card.Id);
        Assert.Null(copy.CompletedAt);
    }

    [Fact]
    public async Task ADeletedCardIsRestoredToTheBacklog()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Deleted {Seed.Unique()}");
        await _seed.DeleteCardAsync(card.Id);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ADeletedCardIsRestoredToTheBacklog), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/archive");
            await page.GetByRole(AriaRole.Tab, new() { Name = "Deleted", Exact = true }).ClickAsync();
            await Expect(Listed(page, card.Title)).ToContainTextAsync("deleted by");

            await page.GetByRole(AriaRole.Button, new() { Name = $"Restore {Ref(card)} to the backlog", Exact = true }).ClickAsync();

            await Expect(page.GetByText($"{Ref(card)} restored to the backlog.")).ToBeVisibleAsync();
            await Expect(Listed(page, card.Title)).ToHaveCountAsync(0);
        });

        Assert.Contains(await _seed.BacklogAsync(project), c => c.Id == card.Id);
    }

    [Fact]
    public async Task CompletedSprintsAreListedWithWhatTheyGotDone()
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Scrum);
        var sprint = await _seed.ActiveSprintAsync(project, $"Sprint {Seed.Unique()}");
        var done = await _seed.CardAsync(project, $"Done {Seed.Unique()}", c => { c.SprintId = sprint.Id; c.StoryPoints = 2; });
        await _seed.SetStateAsync(done.Id, "Closed");
        await _seed.CompleteSprintAsync(sprint.Id);
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(CompletedSprintsAreListedWithWhatTheyGotDone), async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}/archive");
            await page.GetByRole(AriaRole.Tab, new() { Name = "Completed sprints", Exact = true }).ClickAsync();

            var listed = Listed(page, sprint.Name);
            await Expect(listed).ToContainTextAsync("2/2 pts");
            await Expect(listed).ToContainTextAsync("1 item");
        });
    }
}
