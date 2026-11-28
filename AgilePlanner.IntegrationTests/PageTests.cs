using System;
using System.Threading;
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
    [InlineData("/epics", "Epics")]
    [InlineData("/epics/none", "No epic")]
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
            var requests = new RequestsInFlight(page);
            await page.GotoAsync($"/projects/{project.Id}{path}");
            await ExpectHeadingAsync(page, heading.Replace("{project}", project.Name), requests);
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
            var requests = new RequestsInFlight(page);
            await page.GotoAsync(path);
            await ExpectHeadingAsync(page, heading, requests);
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
            var requests = new RequestsInFlight(page);
            await page.GotoAsync("/no/such/page");
            await ExpectHeadingAsync(page, "Your assigned tasks", requests);
            Assert.EndsWith("/", page.Url);
        });
    }

    /// <summary>
    /// Waits for the page's heading, and then for its requests to settle, so that a request that
    /// fails after the heading shows is still seen.
    /// </summary>
    private static async Task ExpectHeadingAsync(IPage page, string heading, RequestsInFlight requests)
    {
        await Expect(page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Heading, new() { Name = heading, Exact = true }))
            .ToBeVisibleAsync();
        await requests.SettledAsync();
    }

    /// <summary>
    /// The page's requests, counted from before it navigates, apart from its live stream.
    /// </summary>
    /// <remarks>
    /// Playwright's NetworkIdle cannot be used for this on a project page. It waits for a moment
    /// with no request open, and a project page holds its live stream open for as long as it is
    /// shown (Specs/SSE.md), so that moment never comes.
    /// </remarks>
    private sealed class RequestsInFlight
    {
        private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(500);
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

        private int _open;
        private long _lastChange = Environment.TickCount64;

        public RequestsInFlight(IPage page)
        {
            page.Request += (_, request) => Change(request, +1);
            page.RequestFinished += (_, request) => Change(request, -1);
            page.RequestFailed += (_, request) => Change(request, -1);
        }

        private void Change(IRequest request, int by)
        {
            if (new Uri(request.Url).AbsolutePath.EndsWith("/events", StringComparison.Ordinal))
            {
                return;
            }
            Interlocked.Add(ref _open, by);
            Interlocked.Exchange(ref _lastChange, Environment.TickCount64);
        }

        /// <summary>
        /// Returns once no request has been open for half a second.
        /// </summary>
        public async Task SettledAsync()
        {
            var started = Environment.TickCount64;
            while (Volatile.Read(ref _open) > 0 ||
                   Environment.TickCount64 - Interlocked.Read(ref _lastChange) < Quiet.TotalMilliseconds)
            {
                Assert.True(Environment.TickCount64 - started < Limit.TotalMilliseconds, $"Requests still open after {Limit.TotalSeconds} seconds.");
                await Task.Delay(50);
            }
        }
    }
}
