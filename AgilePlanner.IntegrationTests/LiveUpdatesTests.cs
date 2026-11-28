using System.Threading.Tasks;
using AgilePlanner.Dtos.Planner;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// Live updates (Specs/SSE.md): a board open in the browser follows changes made by someone else,
/// here the test's own API client, which is a different reader from the page.
/// </summary>
/// <remarks>
/// These run through the real chain: the web container's nginx, which has to pass the stream
/// through as it is written. A proxy that buffered it would show here as a board that never moves.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class LiveUpdatesTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static ILocator Cell(IPage page, string column) =>
        page.GetByRole(AriaRole.Group, new() { Name = column, Exact = true });

    /// <summary>
    /// Opens the board and waits until its live stream has opened, so a change made after this is
    /// one the page can only learn of through the stream.
    /// </summary>
    private static async Task OpenLiveAsync(IPage page, ProjectDto project, CardDto card)
    {
        var stream = page.WaitForResponseAsync(r => r.Url.EndsWith($"/api/v1/projects/{project.Id}/events") && r.Status == 200);
        await page.GotoAsync($"/projects/{project.Id}/board");
        await stream;
        await Expect(Cell(page, "Backlog").GetByText(card.Title)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task ACardSomeoneElseMovesMovesOnAnOpenBoard()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Moved elsewhere {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACardSomeoneElseMovesMovesOnAnOpenBoard), async page =>
        {
            await OpenLiveAsync(page, project, card);

            await _seed.SetStateAsync(card.Id, "In Progress");

            await Expect(Cell(page, "In Progress").GetByText(card.Title)).ToBeVisibleAsync();
            await Expect(Cell(page, "Backlog").GetByText(card.Title)).ToHaveCountAsync(0);
        });
    }

    [Fact]
    public async Task ACardSomeoneElseAddsAppearsOnAnOpenBoard()
    {
        var project = await _seed.ProjectAsync();
        var first = await _seed.CardAsync(project, $"Already there {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(ACardSomeoneElseAddsAppearsOnAnOpenBoard), async page =>
        {
            await OpenLiveAsync(page, project, first);

            var added = await _seed.CardAsync(project, $"Added elsewhere {Seed.Unique()}");

            await Expect(Cell(page, "Backlog").GetByText(added.Title)).ToBeVisibleAsync();
        });
    }

    [Fact]
    public async Task WithLiveUpdatesOffTheBoardWaitsToBeAsked()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Waits {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(WithLiveUpdatesOffTheBoardWaitsToBeAsked), async page =>
        {
            await OpenLiveAsync(page, project, card);
            var live = page.GetByLabel("Live updates");
            await Expect(live).ToBeCheckedAsync();
            await live.ClickAsync();
            await Expect(live).Not.ToBeCheckedAsync();

            await _seed.SetStateAsync(card.Id, "In Progress");

            var refresh = page.GetByRole(AriaRole.Button, new() { Name = "1 change · Refresh" });
            await Expect(refresh).ToBeVisibleAsync();
            await Expect(Cell(page, "Backlog").GetByText(card.Title)).ToBeVisibleAsync();

            await refresh.ClickAsync();

            await Expect(Cell(page, "In Progress").GetByText(card.Title)).ToBeVisibleAsync();
            await Expect(refresh).ToBeHiddenAsync();
        });
    }

    [Fact]
    public async Task TheSwitchIsRememberedInThisBrowser()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Remembered {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheSwitchIsRememberedInThisBrowser), async page =>
        {
            await OpenLiveAsync(page, project, card);
            await page.GetByLabel("Live updates").ClickAsync();
            await Expect(page.GetByLabel("Live updates")).Not.ToBeCheckedAsync();

            await page.ReloadAsync();

            await Expect(page.GetByLabel("Live updates")).Not.ToBeCheckedAsync();
        });
    }
}
