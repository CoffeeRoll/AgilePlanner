using System.Threading.Tasks;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace AgilePlanner.IntegrationTests;

/// <summary>
/// Every page opens, shows its heading, and does so without an error on the page or from the API.
/// </summary>
/// <remarks>
/// The cheapest check there is, and the widest: a page that crashes on load, or a request behind
/// it that fails, fails here even when no other test visits that page. The board is left to
/// <see cref="BoardTests"/>, which opens it in every test.
/// </remarks>
[Collection(nameof(AuthenticatedApiCollection))]
public class PageTests(AuthenticatedApi api)
{
    private readonly Seed _seed = new(api.Admin);

    /// <summary>
    /// A project's pages, for a Generic project, which has every feature turned on. The heading
    /// "{project}" stands for the project's own name.
    /// </summary>
    [Theory]
    [InlineData("", "{project}")]
    [InlineData("/sprints", "Sprints")]
    [InlineData("/containers", "Containers")]
    [InlineData("/epics/none", "No Epic")]
    [InlineData("/requirements", "Requirements")]
    [InlineData("/testplans", "Test plans")]
    [InlineData("/archive", "Archive")]
    [InlineData("/team", "Team")]
    [InlineData("/settings", "{project} - settings")]
    [InlineData("/reports", "Reports")]
    [InlineData("/timeline", "Timeline")]
    public async Task AProjectPageOpensWithoutAnError(string path, string heading)
    {
        var project = await _seed.ProjectAsync(Seed.ProjectType.Generic);
        var browser = await api.BrowserAsync();

        await browser.RunAsync($"{nameof(AProjectPageOpensWithoutAnError)}{path}", async page =>
        {
            await page.GotoAsync($"/projects/{project.Id}{path}");
            await ExpectHeadingAsync(page, heading.Replace("{project}", project.Name));
        });
    }

    [Theory]
    [InlineData("/", "Your assigned tasks")]
    [InlineData("/search", "Search")]
    [InlineData("/profile", "Settings")]
    [InlineData("/system", "System settings")]
    [InlineData("/system/plugins", "Browse plugins")]
    public async Task AnAppPageOpensWithoutAnError(string path, string heading)
    {
        var browser = await api.BrowserAsync();

        await browser.RunAsync($"{nameof(AnAppPageOpensWithoutAnError)}{path}", async page =>
        {
            await page.GotoAsync(path);
            await ExpectHeadingAsync(page, heading);
        });
    }

    /// <summary>
    /// An address the app does not have goes to the dashboard, rather than to a blank page.
    /// </summary>
    [Fact]
    public async Task AnUnknownAddressGoesToTheDashboard()
    {
        var browser = await api.BrowserAsync();

        await browser.RunAsync(nameof(AnUnknownAddressGoesToTheDashboard), async page =>
        {
            await page.GotoAsync("/no/such/page");
            await ExpectHeadingAsync(page, "Your assigned tasks");
            Assert.EndsWith("/", page.Url);
        });
    }

    /// <summary>
    /// Waits for the page's heading, and then for its requests to settle, so that a request that
    /// fails after the heading shows is still seen.
    /// </summary>
    private static async Task ExpectHeadingAsync(IPage page, string heading)
    {
        await Expect(page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Heading, new() { Name = heading, Exact = true }))
            .ToBeVisibleAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }
}
