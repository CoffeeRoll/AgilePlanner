using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// What surrounds every page: the quick search in the top bar, the account menu, and the
/// sidebar.
/// </summary>
[Collection(nameof(AuthenticatedApiCollection))]
public class ShellTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    private static ILocator QuickSearch(IPage page) =>
        page.GetByRole(AriaRole.Banner).GetByPlaceholder("Search cards\u2026 (title or AGP-42)");

    /// <summary>
    /// A card picked from the quick search opens in the editor over the page, by its ref, though
    /// every project has a card of the same number.
    /// </summary>
    [Fact]
    public async Task TheQuickSearchOpensACardFoundByItsRef()
    {
        var project = await _seed.ProjectAsync();
        var card = await _seed.CardAsync(project, $"Found {Seed.Unique()}");
        var reference = $"{card.ProjectKey}-{card.Number}";
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheQuickSearchOpensACardFoundByItsRef), async page =>
        {
            await QuickSearch(page).FillAsync(reference);
            await page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex(Regex.Escape(card.Title)) }).ClickAsync();

            var editor = page.GetByRole(AriaRole.Dialog);
            await Expect(editor.GetByLabel("Title", new() { Exact = true })).ToHaveValueAsync(card.Title);
            await Expect(editor.GetByText(reference, new() { Exact = true })).ToBeVisibleAsync();
        });
    }

    /// <summary>
    /// Enter in the quick search goes to the search page with what was typed, for every match.
    /// </summary>
    [Fact]
    public async Task TheQuickSearchHandsOverToTheSearchPage()
    {
        var project = await _seed.ProjectAsync();
        var word = Seed.Unique();
        var first = await _seed.CardAsync(project, $"First {word}");
        var second = await _seed.CardAsync(project, $"Second {word}");
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheQuickSearchHandsOverToTheSearchPage), async page =>
        {
            await QuickSearch(page).FillAsync(word);
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "All results\u2026" })).ToBeVisibleAsync();
            await QuickSearch(page).PressAsync("Enter");

            await page.WaitForURLAsync($"**/search?q={word}");
            await Expect(page.GetByRole(AriaRole.Row).Filter(new() { HasText = first.Title })).ToHaveCountAsync(1);
            await Expect(page.GetByRole(AriaRole.Row).Filter(new() { HasText = second.Title })).ToHaveCountAsync(1);
        });
    }

    /// <summary>
    /// The theme is this browser's choice (kept in its own storage), so switching it here touches
    /// no other session.
    /// </summary>
    [Fact]
    public async Task TheAccountMenuSwitchesTheThemeAndSignsOut()
    {
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheAccountMenuSwitchesTheThemeAndSignsOut), async page =>
        {
            var account = page.GetByRole(AriaRole.Button, new() { Name = "Account menu", Exact = true });
            var light = await BackgroundAsync(page);

            // The menu stays open across a switch, so the change can be seen and undone at once.
            await account.ClickAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Dark mode" }).ClickAsync();
            await page.WaitForFunctionAsync("light => getComputedStyle(document.body).backgroundColor !== light", light);
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Light mode" }).ClickAsync();
            await page.WaitForFunctionAsync("light => getComputedStyle(document.body).backgroundColor === light", light);
            await page.Keyboard.PressAsync("Escape");

            await account.ClickAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Log out" }).ClickAsync();
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true })).ToBeVisibleAsync();
        });
    }

    private static Task<string> BackgroundAsync(IPage page) =>
        page.EvaluateAsync<string>("() => getComputedStyle(document.body).backgroundColor");

    [Fact]
    public async Task TheSidebarStaysCollapsedOnceCollapsed()
    {
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(TheSidebarStaysCollapsedOnceCollapsed), async page =>
        {
            var navigation = page.GetByRole(AriaRole.Navigation);
            await navigation.GetByText("Collapse menu").ClickAsync();
            await Expect(navigation.GetByText("Collapse menu")).ToHaveCountAsync(0);

            await page.ReloadAsync();
            await Expect(page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Heading, new() { Name = "Your assigned tasks" })).ToBeVisibleAsync();
            await Expect(navigation.GetByText("Collapse menu")).ToHaveCountAsync(0);
        });
    }
}
