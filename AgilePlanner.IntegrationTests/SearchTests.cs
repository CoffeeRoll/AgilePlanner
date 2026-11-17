using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// The search page: both of its modes find a card, and a search exports as a file.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class SearchTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static ILocator Row(IPage page, string title) =>
        page.GetByRole(AriaRole.Row).Filter(new() { HasText = title });

    [Fact]
    public async Task TheBasicSearchFindsACardByTheWordsInItsTitle()
    {
        var project = await _seed.ProjectAsync();
        var word = Seed.Unique();
        var wanted = await _seed.CardAsync(project, $"Wanted {word}");
        var other = await _seed.CardAsync(project, $"Other {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheBasicSearchFindsACardByTheWordsInItsTitle), async page =>
        {
            await page.GotoAsync("/search");
            await page.GetByPlaceholder("Search by title or ref").FillAsync(word);

            await Expect(Row(page, wanted.Title)).ToHaveCountAsync(1);
            await Expect(Row(page, other.Title)).ToHaveCountAsync(0);
        });
    }

    [Fact]
    public async Task TheAdvancedSearchFindsACardFromTypedSyntax()
    {
        var project = await _seed.ProjectAsync();
        var word = Seed.Unique();
        var wanted = await _seed.CardAsync(project, $"Wanted {word}");
        var other = await _seed.CardAsync(project, $"Other {Seed.Unique()}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheAdvancedSearchFindsACardFromTypedSyntax), async page =>
        {
            await page.GotoAsync("/search");
            await page.GetByRole(AriaRole.Button, new() { Name = "Advanced", Exact = true }).ClickAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Text", Exact = true }).ClickAsync();

            var query = page.GetByRole(AriaRole.Combobox, new() { Name = "Search", Exact = true });
            await query.FillAsync($"project:{project.Key} {word}");
            await query.PressAsync("Escape");
            await query.PressAsync("Enter");

            await Expect(Row(page, wanted.Title)).ToHaveCountAsync(1);
            await Expect(Row(page, other.Title)).ToHaveCountAsync(0);
        });
    }

    /// <summary>
    /// An export takes every match of the search, not the page on screen, and is a file the
    /// browser saves.
    /// </summary>
    [Fact]
    public async Task ASearchOfOneProjectExportsItsCardsAsAFile()
    {
        var project = await _seed.ProjectAsync();
        var first = await _seed.CardAsync(project, $"Exported {Seed.Unique()}");
        var second = await _seed.CardAsync(project, $"Exported {Seed.Unique()}");
        var browser = await api.BrowserAsync();
        string? exported = null;

        await browser.RunAsync(nameof(ASearchOfOneProjectExportsItsCardsAsAFile), async page =>
        {
            await page.GotoAsync("/search");
            await page.GetByRole(AriaRole.Combobox, new() { Name = "Project" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = project.Name, Exact = false }).ClickAsync();
            await Expect(Row(page, first.Title)).ToHaveCountAsync(1);

            await page.GetByRole(AriaRole.Button, new() { Name = "Export 2 results" }).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog);
            await Expect(dialog.GetByText("2 items")).ToBeVisibleAsync();

            var download = await page.RunAndWaitForDownloadAsync(() =>
                dialog.GetByRole(AriaRole.Button, new() { Name = "Export JSON" }).ClickAsync());
            // Read while the session is open: Playwright deletes a download when it closes.
            exported = await File.ReadAllTextAsync(await download.PathAsync(), TestContext.Current.CancellationToken);
        });

        using var export = JsonDocument.Parse(exported!);
        var titles = export.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("title").GetString())
            .Order()
            .ToList();
        Assert.Equal(new[] { first.Title, second.Title }.Order(), titles);
    }
}
